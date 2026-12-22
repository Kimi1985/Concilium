// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Concilium;

public enum TransferState { Waiting, Offered, Active, Done, Failed, Cancelled, Declined }

public sealed record OfferFile(string Name, long Size);

/// <summary>Un trasferimento (in invio o in ricezione), con avanzamento.</summary>
public sealed class TransferItem
{
    public int Id { get; init; }
    public bool Incoming { get; init; }
    public uint PeerKey { get; init; }
    public string PeerName { get; set; } = "";
    public string Title { get; set; } = "";
    public int FileCount { get; set; }
    public long Total { get; set; }
    public volatile TransferState State = TransferState.Waiting;
    public string? Error { get; set; }
    public string? Folder { get; set; }          // cartella dei file (destinazione se ricevi, origine se invii)
    public string? FirstPath { get; set; }       // primo file (salvato se ricevi, inviato se invii)
    public IReadOnlyList<OfferFile> Files { get; internal set; } = Array.Empty<OfferFile>();   // file proposti (ricezione)
    internal TaskCompletionSource<string?>? Answer;
    TaskCompletionSource? _gate;
    public volatile bool Paused;

    /// <summary>Accetta i file in arrivo: verranno salvati nella cartella indicata.</summary>
    public void Accept(string folder) => Answer?.TrySetResult(folder);
    /// <summary>Rifiuta i file in arrivo.</summary>
    public void Decline() => Answer?.TrySetResult(null);

    /// <summary>Mette in pausa / riprende la ricezione (il mittente aspetta: il trasferimento non si perde).</summary>
    public void SetPaused(bool pause)
    {
        lock (this)
        {
            if (pause) { if (State != TransferState.Active) return; Paused = true; _gate ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); }
            else { Paused = false; _gate?.TrySetResult(); _gate = null; }
        }
    }

    internal Task WaitIfPaused(CancellationToken ct)
    {
        TaskCompletionSource? g;
        lock (this) g = Paused ? _gate : null;
        return g == null ? Task.CompletedTask : g.Task.WaitAsync(ct);
    }
    public string CurrentFile { get; set; } = "";
    public double Speed { get; private set; }    // byte/s
    internal readonly CancellationTokenSource Cts = new();

    long _done, _lastBytes, _lastTick;
    public long Done => Interlocked.Read(ref _done);
    public bool Finished => State is TransferState.Done or TransferState.Failed or TransferState.Cancelled or TransferState.Declined;
    public void Cancel() { try { Cts.Cancel(); } catch { } lock (this) { Paused = false; _gate?.TrySetResult(); _gate = null; } }

    internal void Add(long n)
    {
        Interlocked.Add(ref _done, n);
        long now = Environment.TickCount64;
        if (_lastTick == 0) { _lastTick = now; return; }
        if (now - _lastTick >= 500)
        {
            double inst = (Done - _lastBytes) * 1000.0 / (now - _lastTick);
            Speed = Speed == 0 ? inst : Speed * 0.6 + inst * 0.4;
            _lastBytes = Done; _lastTick = now;
        }
    }
}

/// <summary>
/// Trasferimento di file diretto tra due PC (TCP, porta 47803): chi riceve deve accettare, i file arrivano interi
/// e verificati con SHA-256. Funziona sia per file singoli sia per intere cartelle.
/// </summary>
public sealed class FileTransferService : IDisposable
{
    public const int Port = 47803;
    const byte Version = 1;
    const int BufSize = 256 * 1024;
    const int MaxFiles = 20000;
    const int OfferWaitMs = 600_000;   // tempo concesso a chi riceve per accettare
    static readonly byte[] Magic = { (byte)'C', (byte)'F', (byte)'I', (byte)'L' };

    readonly IPAddress _self;
    readonly uint _room;
    readonly Func<IPAddress, uint?> _keyOf;      // IP di chi si collega -> chiave, se è davvero nella stanza
    readonly Func<uint, string?> _nameOf;
    readonly Func<uint, IPAddress?> _addrOf;
    readonly List<TransferItem> _items = new();
    readonly object _lock = new();
    readonly CancellationTokenSource _cts = new();
    TcpListener? _listener;
    int _nextId;
    bool _disposed;

    /// <summary>Qualcuno vuole inviarti dei file: compare nell'elenco; si risponde con item.Accept(cartella) o item.Decline().</summary>
    public event Action<TransferItem>? OfferReceived;
    public event Action? Changed;
    public event Action<TransferItem>? Finished;

    public FileTransferService(IPAddress self, uint room, Func<IPAddress, uint?> keyOf, Func<uint, string?> nameOf, Func<uint, IPAddress?> addrOf)
    {
        _self = self; _room = room; _keyOf = keyOf; _nameOf = nameOf; _addrOf = addrOf;
    }

    public List<TransferItem> Items() { lock (_lock) return _items.ToList(); }

    /// <summary>Si mette in ascolto. Restituisce false se la porta è occupata (si potrà inviare ma non ricevere).</summary>
    public bool Start(int port = Port)
    {
        try
        {
            _listener = new TcpListener(_self, port);
            _listener.Start();
        }
        catch (Exception e)
        {
            Diag.Log("File: porta " + port + " non disponibile: " + e.Message);
            _listener = null;
            return false;
        }
        _ = Task.Run(AcceptLoop);
        return true;
    }

    public int ListenPort => (_listener?.LocalEndpoint as IPEndPoint)?.Port ?? 0;

    TransferItem NewItem(bool incoming, uint key, int port = 0)
    {
        var it = new TransferItem { Id = Interlocked.Increment(ref _nextId), Incoming = incoming, PeerKey = key, PeerName = _nameOf(key) ?? "?" };
        lock (_lock) _items.Add(it);
        return it;
    }

    void Finish(TransferItem it, TransferState st, string? error = null)
    {
        it.Error = error;
        it.State = st;
        Changed?.Invoke();
        try { Finished?.Invoke(it); } catch { }
    }

    public void ClearFinished()
    {
        lock (_lock) _items.RemoveAll(i => i.Finished);
        Changed?.Invoke();
    }

    // ---------------------------------------------------------------- utilità

    static async Task ReadExactAsync(Stream s, byte[] buf, int count, CancellationToken ct)
    {
        int got = 0;
        while (got < count)
        {
            int n = await s.ReadAsync(buf.AsMemory(got, count - got), ct);
            if (n <= 0) throw new EndOfStreamException();
            got += n;
        }
    }

    static async Task<byte> ReadByteAsync(Stream s, int timeoutMs, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);
        var b = new byte[1];
        try { await ReadExactAsync(s, b, 1, cts.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new TimeoutException(); }
        return b[0];
    }

    static string Human(long n) => n >= 1L << 30 ? $"{n / (double)(1L << 30):0.0} GB" : n >= 1L << 20 ? $"{n / (double)(1L << 20):0.0} MB" : n >= 1024 ? $"{n / 1024.0:0} KB" : n + " B";
    public static string FormatSize(long n) => Human(n);

    static readonly HashSet<string> RiskyExt = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".scr", ".com", ".pif", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".hta",
        ".msi", ".msp", ".jar", ".lnk", ".reg", ".dll", ".cpl", ".appx", ".msix", ".chm", ".url", ".inf", ".gadget",
        ".docm", ".xlsm", ".pptm", ".iso", ".img", ".vhd", ".vhdx"
    };

    /// <summary>Programmi, script, collegamenti, documenti con macro: tipi di file che possono eseguire codice.</summary>
    public static bool IsRisky(string name) => RiskyExt.Contains(Path.GetExtension(name));

    static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };

    static bool SafeRelativeName(string name)
    {
        if (name.Length == 0 || name.Length > 400 || name.StartsWith('/') || name.Contains('\\') || name.Contains(':')) return false;
        var bad = Path.GetInvalidFileNameChars();
        foreach (var seg in name.Split('/'))
        {
            if (seg.Length == 0 || seg.Length > 200 || seg == "." || seg == "..") return false;
            if (seg.IndexOfAny(bad) >= 0) return false;
            if (seg.EndsWith('.') || seg.EndsWith(' ')) return false;
            foreach (char ch in seg)   // caratteri di controllo e di inversione del testo (trucco «fototxt.exe» scritto al contrario)
                if (ch < 32 || ch is '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069')) return false;
            if (Reserved.Contains(seg.Contains('.') ? seg[..seg.IndexOf('.')] : seg)) return false;
        }
        return true;
    }

    // ---------------------------------------------------------------- invio

    /// <summary>Invia file a una persona. files: percorso completo + nome relativo (con / per le cartelle).</summary>
    public TransferItem Send(uint key, IReadOnlyList<(string Full, string Rel)> files)
    {
        var it = NewItem(false, key);
        long total = 0;
        var list = new List<(string Full, string Rel, long Size)>();
        string? error = null;
        foreach (var (full, rel) in files)
        {
            try { var fi = new FileInfo(full); list.Add((full, rel.Replace('\\', '/'), fi.Length)); total += fi.Length; }
            catch (Exception e) { error = e.Message; }
        }
        it.FileCount = list.Count;
        it.Total = total;
        if (list.Count > 0) { it.FirstPath = list[0].Full; try { it.Folder = Path.GetDirectoryName(list[0].Full); } catch { } }   // «Mostra nella cartella» vale anche per ciò che invii
        it.Title = list.Count == 1 ? list[0].Rel : LN("{0} file", "{0} file", list.Count);
        Changed?.Invoke();

        var addr = _addrOf(key);
        if (list.Count == 0 || error != null && list.Count == 0) { Finish(it, TransferState.Failed, error ?? L("Nessun file da inviare.")); return it; }
        if (addr == null) { Finish(it, TransferState.Failed, L("La persona non è più nella stanza.")); return it; }
        _ = Task.Run(() => SendAsync(it, addr, list));
        return it;
    }

    async Task SendAsync(TransferItem it, IPAddress addr, List<(string Full, string Rel, long Size)> files)
    {
        var ct = it.Cts.Token;
        try
        {
            using var tc = new TcpClient(new IPEndPoint(_self, 0)) { NoDelay = true, SendBufferSize = 1 << 20 };
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                cts.CancelAfter(8000);
                try { await tc.ConnectAsync(addr, Port, cts.Token); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new IOException(LF("Il PC dell'altra persona non risponde (firewall? porta TCP {0}).", Port)); }
            }
            using var reg = ct.Register(() => { try { tc.Close(); } catch { } });
            Stream s = await RoomSecurity.ClientAsync(tc.GetStream(), ct);

            var ms = new MemoryStream();
            ms.Write(Magic);
            ms.WriteByte(Version);
            var t4 = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(t4, _room); ms.Write(t4);
            BinaryPrimitives.WriteUInt32BigEndian(t4, (uint)files.Count); ms.Write(t4);
            var t2 = new byte[2];
            var t8 = new byte[8];
            foreach (var f in files)
            {
                var nb = Encoding.UTF8.GetBytes(f.Rel);
                BinaryPrimitives.WriteUInt16BigEndian(t2, (ushort)nb.Length); ms.Write(t2);
                ms.Write(nb);
                BinaryPrimitives.WriteInt64BigEndian(t8, f.Size); ms.Write(t8);
            }
            await s.WriteAsync(ms.ToArray(), ct);

            byte reply;
            try { reply = await ReadByteAsync(s, OfferWaitMs + 30_000, ct); }
            catch (TimeoutException) { Finish(it, TransferState.Failed, L("Nessuna risposta dal destinatario.")); return; }
            if (reply == 1) { Finish(it, TransferState.Declined, L("Rifiutato dal destinatario.")); return; }
            if (reply != 0) { Finish(it, TransferState.Failed, L("Il destinatario non può ricevere questi file.")); return; }

            it.State = TransferState.Active;
            Changed?.Invoke();
            var buf = new byte[BufSize];
            foreach (var f in files)
            {
                it.CurrentFile = f.Rel;
                using var fs = new FileStream(f.Full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, BufSize, FileOptions.SequentialScan | FileOptions.Asynchronous);
                using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                long remaining = f.Size;
                while (remaining > 0)
                {
                    int n = await fs.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, remaining)), ct);
                    if (n <= 0) throw new IOException(LF("Il file «{0}» è cambiato durante l'invio.", f.Rel));
                    h.AppendData(buf, 0, n);
                    await s.WriteAsync(buf.AsMemory(0, n), ct);
                    remaining -= n;
                    it.Add(n);
                }
                await s.WriteAsync(h.GetHashAndReset(), ct);
                byte ack = await ReadByteAsync(s, 3_600_000, ct);   // il destinatario può avere messo in pausa
                if (ack != 0) throw new IOException(LF("Il file «{0}» è arrivato danneggiato.", f.Rel));
            }
            Finish(it, TransferState.Done);
        }
        catch (OperationCanceledException) { Finish(it, TransferState.Cancelled); }
        catch (Exception e) when (ct.IsCancellationRequested) { _ = e; Finish(it, TransferState.Cancelled); }
        catch (EndOfStreamException) { Finish(it, TransferState.Failed, L("Il destinatario ha interrotto il trasferimento.")); }
        catch (Exception e)
        {
            Diag.Log("File: invio fallito: " + e.Message);
            Finish(it, TransferState.Failed, e is IOException or SocketException ? LF("Connessione interrotta: {0}", e.Message) : e.Message);
        }
    }

    // ---------------------------------------------------------------- ricezione

    async Task AcceptLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient c;
            try { c = await _listener!.AcceptTcpClientAsync(_cts.Token); }
            catch { return; }
            _ = Task.Run(() => HandleClient(c));
        }
    }

    async Task HandleClient(TcpClient c)
    {
        TransferItem? it = null;
        try
        {
            using (c)
            {
                c.NoDelay = true;
                c.ReceiveBufferSize = 1 << 20;
                Stream s = c.GetStream();
                var remote = ((IPEndPoint)c.Client.RemoteEndPoint!).Address;
                uint? key = _keyOf(remote);
                if (key == null) return;   // non è nella stanza

                var ct = _cts.Token;
                using (var sc = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    sc.CancelAfter(10_000);
                    var sec = await RoomSecurity.ServerAsync(s, sc.Token);
                    if (sec == null) return;   // password diversa o collegamento non cifrato
                    s = sec;
                }
                var head = new byte[13];
                using (var hc = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    hc.CancelAfter(10_000);
                    await ReadExactAsync(s, head, 13, hc.Token);
                }
                if (!head.AsSpan(0, 4).SequenceEqual(Magic) || head[4] != Version || BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(5)) != _room) return;
                uint count = BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(9));
                if (count == 0 || count > MaxFiles) { await s.WriteAsync(new byte[] { 2 }, ct); return; }

                var files = new List<OfferFile>();
                long total = 0;
                var tmp = new byte[8];
                bool ok = true;
                using (var hc = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    hc.CancelAfter(20_000);
                    for (uint i = 0; i < count; i++)
                    {
                        await ReadExactAsync(s, tmp, 2, hc.Token);
                        int nl = BinaryPrimitives.ReadUInt16BigEndian(tmp);
                        var nb = new byte[nl];
                        await ReadExactAsync(s, nb, nl, hc.Token);
                        await ReadExactAsync(s, tmp, 8, hc.Token);
                        long size = BinaryPrimitives.ReadInt64BigEndian(tmp);
                        string name = Encoding.UTF8.GetString(nb);
                        if (size < 0 || !SafeRelativeName(name)) ok = false;
                        files.Add(new OfferFile(name, size));
                        total += Math.Max(0, size);
                    }
                }
                if (!ok) { await s.WriteAsync(new byte[] { 2 }, ct); return; }

                it = NewItem(true, key.Value);
                it.FileCount = files.Count;
                it.Total = total;
                it.Title = files.Count == 1 ? files[0].Name : LN("{0} file", "{0} file", files.Count);
                it.Files = files;
                it.State = TransferState.Offered;
                var answer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
                it.Answer = answer;
                Changed?.Invoke();
                var handler = OfferReceived;
                if (handler == null) answer.TrySetResult(null);
                else handler(it);

                var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                using var creg = it.Cts.Token.Register(() => cancelled.TrySetResult());
                var winner = await Task.WhenAny(answer.Task, Task.Delay(OfferWaitMs, ct), cancelled.Task);
                string? folder = winner == answer.Task ? answer.Task.Result : null;
                if (it.Cts.IsCancellationRequested) { Finish(it, TransferState.Cancelled); return; }
                if (folder == null)
                {
                    try { await s.WriteAsync(new byte[] { 1 }, ct); } catch { }
                    Finish(it, TransferState.Declined, L("Rifiutato."));
                    return;
                }

                string root = Path.GetFullPath(folder);
                Directory.CreateDirectory(root);
                it.Folder = root;
                await s.WriteAsync(new byte[] { 0 }, ct);
                it.State = TransferState.Active;
                Changed?.Invoke();

                using var reg = it.Cts.Token.Register(() => { try { c.Close(); } catch { } });
                var buf = new byte[BufSize];
                var hash = new byte[32];
                foreach (var f in files)
                {
                    it.CurrentFile = f.Name;
                    string target = Path.GetFullPath(Path.Combine(root, f.Name.Replace('/', Path.DirectorySeparatorChar)));
                    if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal)) throw new IOException(L("Percorso non valido."));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    target = UniqueName(target);
                    string part = target + ".part";
                    bool good = false;
                    try
                    {
                        using (var fs = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, BufSize, FileOptions.Asynchronous))
                        using (var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
                        {
                            long remaining = f.Size;
                            while (remaining > 0)
                            {
                                await it.WaitIfPaused(it.Cts.Token);
                                int n = await s.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, remaining)), it.Cts.Token);
                                if (n <= 0) throw new EndOfStreamException();
                                h.AppendData(buf, 0, n);
                                await fs.WriteAsync(buf.AsMemory(0, n), it.Cts.Token);
                                remaining -= n;
                                it.Add(n);
                            }
                            await ReadExactAsync(s, hash, 32, it.Cts.Token);
                            good = h.GetHashAndReset().AsSpan().SequenceEqual(hash);
                        }
                        if (good) { File.Move(part, target); MarkDownloaded(target); it.FirstPath ??= target; }
                    }
                    finally { if (!good) { try { File.Delete(part); } catch { } } }
                    await s.WriteAsync(new byte[] { (byte)(good ? 0 : 1) }, it.Cts.Token);
                    if (!good) throw new IOException(LF("Il file «{0}» è arrivato danneggiato.", f.Name));
                }
                Finish(it, TransferState.Done);
            }
        }
        catch (Exception e)
        {
            if (it == null || it.Finished) return;
            if (it.Cts.IsCancellationRequested) Finish(it, TransferState.Cancelled);
            else if (e is EndOfStreamException) Finish(it, TransferState.Failed, L("Il mittente ha interrotto il trasferimento."));
            else
            {
                Diag.Log("File: ricezione fallita: " + e.Message);
                Finish(it, TransferState.Failed, e.Message);
            }
        }
    }

    /// <summary>Segna il file come «scaricato da Internet/altro PC»: Windows (SmartScreen, Office) avvisa prima di eseguirlo.</summary>
    static void MarkDownloaded(string path)
    {
        if (!OperatingSystem.IsWindows()) return;
        try { File.WriteAllText(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n"); }
        catch (Exception e) { Diag.Log("File: marcatura di provenienza non riuscita: " + e.Message); }
    }

    static string UniqueName(string path)
    {
        if (!File.Exists(path)) return path;
        string dir = Path.GetDirectoryName(path)!, name = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
        for (int i = 1; i < 10000; i++)
        {
            string p = Path.Combine(dir, $"{name} ({i}){ext}");
            if (!File.Exists(p)) return p;
        }
        return path;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _cts.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        foreach (var i in Items()) i.Cancel();
    }
}
