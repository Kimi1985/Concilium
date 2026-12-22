// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;

namespace Concilium;

/// <summary>
/// Chi trasmette: server TCP che invia lo stesso flusso a ogni spettatore autorizzato.
/// Se uno spettatore è troppo lento si scartano i quadri in coda e gli si rimanda dal prossimo quadro chiave,
/// senza rallentare gli altri.
/// </summary>
public sealed class StreamHost : IDisposable
{
    public sealed record ViewerStat(uint Key, string Name, long QueuedBytes, long SentBytes, int Dropped);

    sealed class Session
    {
        public required TcpClient Client;
        public required uint Key;
        public string Name = "";
        public readonly Channel<byte[]> Queue = Channel.CreateUnbounded<byte[]>();
        public long Queued;
        public long Sent;
        public int Dropped;
        public volatile bool WaitKey = true;   // finché non arriva un quadro chiave non si mandano quadri video
        public readonly CancellationTokenSource Cts = new();
    }

    /// <summary>Byte in coda oltre i quali, per uno spettatore lento, si scarta e si riparte da un quadro chiave.</summary>
    public long MaxQueue { get; set; } = 1_500_000;
    /// <summary>true = condivisione schermo, false = webcam: serve alla gerarchia della banda (vedi <see cref="Bandwidth"/>).</summary>
    public bool IsScreen { get; init; }
    const int MaxViewers = 10;

    readonly IPAddress _bind;
    readonly uint _room;
    readonly Func<uint, bool> _isAllowed;
    readonly Dictionary<uint, Session> _sessions = new();
    readonly object _lock = new();
    readonly CancellationTokenSource _cts = new();
    TcpListener? _listener;
    volatile StreamInfo? _info;
    long _bytesTotal;
    bool _disposed;

    public event Action? ViewersChanged;
    public event Action? KeyFrameRequested;
    /// <summary>Evento di input da chi guarda (chiave del partecipante, dati). Chi lo riceve deve controllare che abbia il controllo.</summary>
    public event Action<uint, byte[]>? InputReceived;
    public event Action<uint, byte[]>? ClipReceived;
    /// <summary>Un partecipante ha aperto un nuovo collegamento di visione (anche se sostituisce uno precedente).</summary>
    public event Action<uint>? SessionOpened;

    public StreamHost(IPAddress bind, uint room, Func<uint, bool> isAllowed)
    {
        _bind = bind;
        _room = room;
        _isAllowed = isAllowed;
    }

    /// <summary>Si mette in ascolto. Restituisce la porta effettiva (se quella preferita è occupata ne usa un'altra).</summary>
    public int Start(int preferredPort)
    {
        try { _listener = new TcpListener(_bind, preferredPort); _listener.Start(); }
        catch (SocketException) { _listener = new TcpListener(_bind, 0); _listener.Start(); }
        int port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(AcceptLoop);
        return port;
    }

    public void SetInfo(StreamInfo info) => _info = info;

    public int ViewerCount { get { lock (_lock) return _sessions.Count; } }

    public long BytesSent => Interlocked.Read(ref _bytesTotal);

    public List<ViewerStat> Viewers()
    {
        lock (_lock)
            return _sessions.Values
                .Select(s => new ViewerStat(s.Key, s.Name, Interlocked.Read(ref s.Queued), Interlocked.Read(ref s.Sent), s.Dropped))
                .ToList();
    }

    // ---------------------------------------------------------------- collegamenti in ingresso

    async Task AcceptLoop()
    {
        var ct = _cts.Token;
        while (!ct.IsCancellationRequested)
        {
            TcpClient c;
            try { c = await _listener!.AcceptTcpClientAsync(ct); }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (SocketException) { await Task.Delay(100); continue; }
            _ = Task.Run(() => HandleClient(c));
        }
    }

    async Task HandleClient(TcpClient c)
    {
        Session? s = null;
        try
        {
            c.NoDelay = true;
            Stream stream = c.GetStream();
            using var hs = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            hs.CancelAfter(4000);
            var secure = await RoomSecurity.ServerAsync(stream, hs.Token);
            if (secure == null) return;   // password diversa o collegamento non cifrato
            stream = secure;

            var head = new byte[14];
            if (!await Wire.ReadExact(stream, head, head.Length, hs.Token)) return;
            if (head[0] != 'C' || head[1] != 'S' || head[2] != 'T' || head[3] != 'R' || head[4] != Wire.Version) return;
            uint room = BitConverter.ToUInt32(head, 5);
            uint streamId = BitConverter.ToUInt32(head, 9);
            int nl = head[13];
            var nb = new byte[nl];
            if (nl > 0 && !await Wire.ReadExact(stream, nb, nl, hs.Token)) return;
            string name = Encoding.UTF8.GetString(nb);

            uint key = RoomNet.Key(((IPEndPoint)c.Client.RemoteEndPoint!).Address);
            var info = _info;

            byte status = Wire.StatusOk;
            if (room != _room) status = Wire.StatusDenied;
            else if (info == null || info.Id != streamId) status = Wire.StatusNoStream;
            else if (!_isAllowed(key)) status = Wire.StatusDenied;
            else lock (_lock) { if (_sessions.Count >= MaxViewers && !_sessions.ContainsKey(key)) status = Wire.StatusFull; }

            if (status != Wire.StatusOk)
            {
                await stream.WriteAsync(new[] { status }, _cts.Token);
                return;
            }

            var reply = new byte[7];
            reply[0] = Wire.StatusOk;
            BitConverter.TryWriteBytes(new Span<byte>(reply, 1, 2), (ushort)info!.Width);
            BitConverter.TryWriteBytes(new Span<byte>(reply, 3, 2), (ushort)info.Height);
            reply[5] = (byte)info.Fps;
            reply[6] = (byte)(info.HasAudio ? 1 : 0);
            await stream.WriteAsync(reply, _cts.Token);

            s = new Session { Client = c, Key = key, Name = name };
            Session? old;
            lock (_lock)
            {
                _sessions.TryGetValue(key, out old);
                _sessions[key] = s;
            }
            if (old != null) CloseSession(old);

            SessionOpened?.Invoke(key);
            ViewersChanged?.Invoke();
            KeyFrameRequested?.Invoke();   // il nuovo spettatore parte da un quadro chiave

            await Task.WhenAny(WriteLoop(s, stream), ReadLoop(s, stream));
        }
        catch { /* collegamento chiuso o interrotto */ }
        finally
        {
            if (s != null) Remove(s);
            try { c.Close(); } catch { }
        }
    }

    async Task WriteLoop(Session s, Stream stream)
    {
        try
        {
            var rd = s.Queue.Reader;
            while (await rd.WaitToReadAsync(s.Cts.Token))
            {
                while (rd.TryRead(out var f))
                {
                    await stream.WriteAsync(f, s.Cts.Token);
                    Interlocked.Add(ref s.Queued, -f.Length);
                    Interlocked.Add(ref s.Sent, f.Length);
                    Interlocked.Add(ref _bytesTotal, f.Length);
                }
            }
        }
        catch { }
    }

    async Task ReadLoop(Session s, Stream stream)
    {
        var hdr = new byte[Wire.HeaderLen];
        try
        {
            while (true)
            {
                if (!await Wire.ReadExact(stream, hdr, hdr.Length, s.Cts.Token)) return;
                int len = BitConverter.ToInt32(hdr, 1);
                if (len < 0 || len > 65536) return;
                byte[] tmp = Array.Empty<byte>();
                if (len > 0)
                {
                    tmp = new byte[len];
                    if (!await Wire.ReadExact(stream, tmp, len, s.Cts.Token)) return;
                }
                if (hdr[0] == Wire.FrameKeyRequest)
                {
                    s.WaitKey = true;
                    KeyFrameRequested?.Invoke();
                }
                else if (hdr[0] == Wire.FrameInput && len > 0 && len <= 32)
                    InputReceived?.Invoke(s.Key, tmp);   // la chiave è quella verificata all'ingresso, non scelta da chi scrive
                else if (hdr[0] == Wire.FrameClip && len > 0)
                    ClipReceived?.Invoke(s.Key, tmp);
            }
        }
        catch { }
    }

    // ---------------------------------------------------------------- invio

    public void SendVideo(byte[] data, int len, bool key, uint ts)
    {
        var frame = Wire.Frame(key ? Wire.FrameVideoKey : Wire.FrameVideo, data, len, ts);
        foreach (var s in Snapshot())
        {
            if (s.WaitKey)
            {
                if (!key) continue;
                s.WaitKey = false;
            }
            Enqueue(s, frame, true);
        }
    }

    /// <summary>La risoluzione sta cambiando: chi guarda ricostruisce il decodificatore; poi deve arrivare un quadro chiave.</summary>
    public void SendFormat(int width, int height)
    {
        var payload = new byte[4];
        BitConverter.TryWriteBytes(new Span<byte>(payload, 0, 2), (ushort)width);
        BitConverter.TryWriteBytes(new Span<byte>(payload, 2, 2), (ushort)height);
        var frame = Wire.Frame(Wire.FrameFormat, payload, 4, 0);
        foreach (var s in Snapshot())
        {
            s.WaitKey = true;
            Enqueue(s, frame, false);
        }
    }

    public void SendAudio(byte[] data, int len, uint ts)
    {
        var frame = Wire.Frame(Wire.FrameAudio, data, len, ts);
        foreach (var s in Snapshot()) Enqueue(s, frame, false);
    }

    /// <summary>Avvisa chi guarda che la condivisione è in pausa (o è ripresa).</summary>
    public void SendPause(bool on)
    {
        var frame = Wire.Frame(Wire.FramePause, new[] { (byte)(on ? 1 : 0) }, 1, 0);
        foreach (var s in Snapshot()) Enqueue(s, frame, false);
    }

    /// <summary>Dice a un partecipante se ha (o non ha più) il controllo.</summary>
    public void SendControl(uint key, bool on)
    {
        Session? s;
        lock (_lock) _sessions.TryGetValue(key, out s);
        if (s != null) Enqueue(s, Wire.Frame(Wire.FrameControl, new[] { (byte)(on ? 1 : 0) }, 1, 0), false);
    }

    /// <summary>Manda del testo (appunti) a un partecipante.</summary>
    public void SendClip(uint key, byte[] utf8)
    {
        if (utf8.Length == 0 || utf8.Length > 65536) return;
        Session? s;
        lock (_lock) _sessions.TryGetValue(key, out s);
        if (s != null) Enqueue(s, Wire.Frame(Wire.FrameClip, utf8, utf8.Length, 0), false);
    }

    Session[] Snapshot()
    {
        lock (_lock) return _sessions.Values.ToArray();
    }

    void Enqueue(Session s, byte[] frame, bool video)
    {
        Bandwidth.Note(IsScreen, (float)Interlocked.Read(ref s.Queued) / MaxQueue);
        if (Interlocked.Read(ref s.Queued) > MaxQueue)
        {
            // spettatore troppo lento: butto la coda e lo faccio ripartire da un quadro chiave
            s.Dropped++;
            s.WaitKey = true;
            while (s.Queue.Reader.TryRead(out var f)) Interlocked.Add(ref s.Queued, -f.Length);
            KeyFrameRequested?.Invoke();
            if (video) return;
        }
        Interlocked.Add(ref s.Queued, frame.Length);
        s.Queue.Writer.TryWrite(frame);
    }

    // ---------------------------------------------------------------- chiusura

    /// <summary>Toglie subito la visione a un partecipante.</summary>
    public void Disconnect(uint key)
    {
        Session? s;
        lock (_lock) _sessions.TryGetValue(key, out s);
        if (s != null) CloseSession(s);
    }

    void CloseSession(Session s)
    {
        try { s.Cts.Cancel(); } catch { }
        try { s.Client.Close(); } catch { }
    }

    void Remove(Session s)
    {
        bool removed = false;
        lock (_lock)
        {
            if (_sessions.TryGetValue(s.Key, out var cur) && ReferenceEquals(cur, s)) { _sessions.Remove(s.Key); removed = true; }
        }
        CloseSession(s);
        if (removed) ViewersChanged?.Invoke();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _cts.Cancel();
        try { _listener?.Stop(); } catch { }
        Session[] all;
        lock (_lock) { all = _sessions.Values.ToArray(); _sessions.Clear(); }
        foreach (var s in all) CloseSession(s);
    }
}

/// <summary>
/// Gerarchia della banda in uscita, quando il collegamento non basta: 1) voce del microfono, 2) video della condivisione,
/// 3) audio della condivisione, 4) webcam. La voce pesa pochissimo e non si tocca mai: a farle posto sono gli altri,
/// che cedono dall'ultimo al primo man mano che le code d'invio si riempiono (la coda piena è il segnale che la rete non regge).
/// </summary>
public static class Bandwidth
{
    /// <summary>Con la coda dello schermo o della webcam oltre questa quota (0-1), la webcam manda la metà dei quadri.</summary>
    public const float WebcamHalf = 0.20f;
    /// <summary>Oltre questa quota la webcam si ferma del tutto (riparte da un quadro chiave appena la rete respira).</summary>
    public const float WebcamStop = 0.50f;
    /// <summary>Oltre questa quota, nella coda dello schermo, l'audio della condivisione salta: il video è l'ultimo a perdere qualcosa.</summary>
    public const float ScreenAudioStop = 0.70f;

    static float _screen, _cam;
    static long _screenTick, _camTick;

    public static void Note(bool screen, float fill)
    {
        long now = Environment.TickCount64;
        if (screen) { if (now - _screenTick > 1500 || fill >= _screen) { _screen = fill; _screenTick = now; } }
        else { if (now - _camTick > 1500 || fill >= _cam) { _cam = fill; _camTick = now; } }
    }

    /// <summary>Riempimento (recente) della coda peggiore della condivisione schermo.</summary>
    public static float Screen => Environment.TickCount64 - _screenTick > 1500 ? 0f : _screen;
    /// <summary>Il peggiore tra schermo e webcam: la rete di uscita è una sola.</summary>
    public static float Any => Math.Max(Screen, Environment.TickCount64 - _camTick > 1500 ? 0f : _cam);
}
