// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;

namespace Concilium;

/// <summary>Un tratto disegnato sulla lavagna. Le coordinate sono logiche: la lavagna è sempre 1600 × 900.</summary>
public sealed class Stroke
{
    public ulong Id;
    public uint Author;
    public int Argb;          // colore con trasparenza (ARGB)
    public float Width;
    public List<PointF> Pts = new();
    public bool Done;
}

/// <summary>Un'immagine messa sulla lavagna (stesse coordinate logiche dei tratti). Dati = PNG o JPEG già ridimensionato.</summary>
public sealed class BoardImage
{
    public ulong Id;
    public uint Author;
    public float X, Y, W, H, Rot;     // centro, dimensioni e rotazione in gradi
    public byte[] Data = Array.Empty<byte>();
}

/// <summary>
/// Lavagna condivisa. Chi la avvia fa da "host": gli altri si collegano via TCP, l'host controlla i permessi (leggere / scrivere)
/// e inoltra ogni modifica a tutti. Chi entra dopo riceve subito lo stato completo.
/// </summary>
public sealed class BoardSession : IDisposable
{
    public const int Port = 47805;
    public const int BoardW = 1600, BoardH = 900;
    public const int MaxStrokes = 20000, MaxPoints = 20000;
    const int MaxFrame = 64 * 1024 * 1024;
    const int MaxQueue = 4000;

    const byte MBegin = 1, MPoints = 2, MEnd = 3, MRemove = 4, MClear = 5, MBackground = 6, MFull = 7, MPerm = 8, MImgAdd = 9, MImgSet = 10, MImgDel = 11, MPointer = 12;
    public const int MaxImages = 30, MaxImageBytes = 4 * 1024 * 1024, MaxTotalImageBytes = 48 * 1024 * 1024;

    public readonly bool IsHost;
    readonly IPAddress _self;
    readonly uint _room;
    readonly Func<IPAddress, uint?> _keyOf;
    readonly Func<uint, bool> _canRead, _canWrite;   // solo host
    readonly object _lock = new();
    readonly CancellationTokenSource _cts = new();
    TcpListener? _listener;
    bool _disposed;
    uint _selfKey;
    uint _counter;

    // stato della lavagna
    readonly List<Stroke> _strokes = new();
    readonly List<BoardImage> _images = new();
    int _bgKind, _bgArgb = unchecked((int)0xFFFFFFFF), _bgAlpha = 100;

    // client
    Conn? _upstream;
    volatile bool _canWriteSelf = true;

    // host
    readonly Dictionary<uint, Conn> _conns = new();

    sealed class Conn
    {
        public uint Key;
        public TcpClient Tcp = null!;
        public Stream S = null!;
        public Channel<byte[]> Q = Channel.CreateUnbounded<byte[]>();
        public int Pending;
        public bool Write;
        public volatile bool Dead;
    }

    /// <summary>La lavagna è cambiata nel suo insieme (tratto rimosso, pulita, sfondo, stato completo): ridisegna tutto.</summary>
    public event Action? Reset;
    /// <summary>Un'immagine è stata aggiunta, spostata o tolta.</summary>
    public event Action? ImagesChanged;
    /// <summary>Un tratto è stato iniziato, ha nuovi punti o è terminato.</summary>
    public event Action<Stroke>? StrokeChanged;
    /// <summary>Solo host: qualcuno indica un punto (chiave, posizione nella lavagna, acceso/spento). Il puntatore non si salva e non viene inoltrato agli altri.</summary>
    public event Action<uint, PointF, bool>? Pointer;
    /// <summary>I tuoi permessi di scrittura sono cambiati (solo client).</summary>
    public event Action? WriteChanged;
    /// <summary>Il collegamento è terminato (solo client) o la lavagna è stata chiusa.</summary>
    public event Action<string>? Closed;

    BoardSession(bool host, IPAddress self, uint selfKey, uint room, Func<IPAddress, uint?> keyOf, Func<uint, bool>? canRead, Func<uint, bool>? canWrite)
    {
        IsHost = host; _self = self; _room = room; _keyOf = keyOf;
        _canRead = canRead ?? (_ => true); _canWrite = canWrite ?? (_ => true);
        _selfKey = selfKey;
    }

    public static BoardSession CreateHost(IPAddress self, uint selfKey, uint room, Func<IPAddress, uint?> keyOf, Func<uint, bool> canRead, Func<uint, bool> canWrite) =>
        new(true, self, selfKey, room, keyOf, canRead, canWrite);

    /// <summary>Una lavagna solo tua, senza rete: serve per le annotazioni sullo schermo.</summary>
    public static BoardSession CreateLocal() =>
        new(true, System.Net.IPAddress.Loopback, 0, 0, _ => null, null, null);

    public bool CanWrite => IsHost || _canWriteSelf;
    public (int Kind, int Argb, int Alpha) Background { get { lock (_lock) return (_bgKind, _bgArgb, _bgAlpha); } }

    /// <summary>Copia dei tratti (per il disegno): i punti sono copiati, quindi si può usare senza blocchi.</summary>
    public List<Stroke> Snapshot()
    {
        lock (_lock)
            return _strokes.Select(s => new Stroke { Id = s.Id, Author = s.Author, Argb = s.Argb, Width = s.Width, Done = s.Done, Pts = new List<PointF>(s.Pts) }).ToList();
    }

    /// <summary>Copia dell'elenco delle immagini (i dati sono condivisi: non vanno modificati).</summary>
    public List<BoardImage> SnapshotImages()
    {
        lock (_lock)
            return _images.Select(i => new BoardImage { Id = i.Id, Author = i.Author, X = i.X, Y = i.Y, W = i.W, H = i.H, Rot = i.Rot, Data = i.Data }).ToList();
    }

    public Stroke? CopyStroke(ulong id)
    {
        lock (_lock)
        {
            var s = _strokes.LastOrDefault(x => x.Id == id);
            return s == null ? null : new Stroke { Id = s.Id, Author = s.Author, Argb = s.Argb, Width = s.Width, Done = s.Done, Pts = new List<PointF>(s.Pts) };
        }
    }

    public int StrokeCount { get { lock (_lock) return _strokes.Count; } }

    // ================================================================ host

    public bool Start(int port = Port)
    {
        try
        {
            _listener = new TcpListener(_self, port);
            _listener.Start();
        }
        catch { _listener = null; return false; }
        _ = Task.Run(AcceptLoop);
        return true;
    }

    public int ListenPort => (_listener?.LocalEndpoint as IPEndPoint)?.Port ?? 0;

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

    async Task HandleClient(TcpClient tcp)
    {
        Conn? conn = null;
        try
        {
            tcp.NoDelay = true;
            var ct = _cts.Token;
            Stream s = tcp.GetStream();
            var sec = await RoomSecurity.ServerAsync(s, ct);
            if (sec == null) { tcp.Close(); return; }
            s = sec;
            var hs = new byte[9];
            using (var to = CancellationTokenSource.CreateLinkedTokenSource(ct)) { to.CancelAfter(5000); await ReadExact(s, hs, 9, to.Token); }
            var remote = (tcp.Client.RemoteEndPoint as IPEndPoint)?.Address;
            uint? key = remote == null ? null : _keyOf(remote);
            byte status = 0;
            if (hs[0] != 'C' || hs[1] != 'B' || hs[2] != 'R' || hs[3] != 'D' || hs[4] != 1 || BitConverter.ToUInt32(hs, 5) != _room) status = 2;
            else if (key == null || !_canRead(key.Value)) status = 1;
            if (status != 0)
            {
                await s.WriteAsync(new byte[] { status, 0 }, ct);
                tcp.Close();
                return;
            }

            conn = new Conn { Key = key!.Value, Tcp = tcp, S = s, Write = _canWrite(key.Value) };
            await s.WriteAsync(new byte[] { 0, (byte)(conn.Write ? 1 : 0) }, ct);
            lock (_lock)
            {
                if (_conns.TryGetValue(conn.Key, out var old)) Kill(old);
                Enqueue(conn, Frame(MFull, EncodeFull()));   // stato completo e iscrizione ai prossimi messaggi: senza buchi
                _conns[conn.Key] = conn;
            }
            _ = Task.Run(() => WriteLoop(conn));
            while (!ct.IsCancellationRequested)
            {
                var (type, payload) = await ReadFrame(s, ct);
                if (conn.Dead) break;
                FromClient(conn, type, payload);
            }
        }
        catch { }
        finally
        {
            if (conn != null)
            {
                lock (_lock) if (_conns.TryGetValue(conn.Key, out var c) && c == conn) _conns.Remove(conn.Key);
                Kill(conn);
            }
            else { try { tcp.Close(); } catch { } }
        }
    }

    static void Kill(Conn c)
    {
        c.Dead = true;
        c.Q.Writer.TryComplete();
        try { c.Tcp.Close(); } catch { }
    }

    /// <summary>Dopo un cambio di permessi: chi non può più leggere viene scollegato, gli altri ricevono il loro nuovo permesso di scrittura.</summary>
    public void RefreshPermissions()
    {
        if (!IsHost) return;
        lock (_lock)
        {
            foreach (var c in _conns.Values.ToList())
            {
                if (!_canRead(c.Key)) { _conns.Remove(c.Key); Kill(c); continue; }
                bool w = _canWrite(c.Key);
                if (w != c.Write)
                {
                    c.Write = w;
                    Enqueue(c, Frame(MPerm, new[] { (byte)(w ? 1 : 0) }));
                    if (!w) FinishStrokesOf(c.Key);
                }
            }
        }
    }

    /// <summary>Se a qualcuno tolgo la scrittura mentre disegna, il suo tratto in corso viene chiuso.</summary>
    void FinishStrokesOf(uint key)
    {
        foreach (var s in _strokes.Where(x => x.Author == key && !x.Done).ToList())
        {
            s.Done = true;
            Broadcast(Frame(MEnd, U64(s.Id)), null);
            Ui(() => StrokeChanged?.Invoke(s));
        }
    }

    void FromClient(Conn from, byte type, byte[] p)
    {
        bool write;
        lock (_lock) write = from.Write;
        if (!write) return;   // solo chi può scrivere può modificare
        switch (type)
        {
            case MPointer:
                if (p.Length >= 9)
                {
                    float x = BitConverter.ToSingle(p, 0), y = BitConverter.ToSingle(p, 4);
                    if (float.IsFinite(x) && float.IsFinite(y)) { var pt = Clamp(new PointF(x, y)); bool on = p[8] == 1; Ui(() => Pointer?.Invoke(from.Key, pt, on)); }
                }
                break;
            case MBegin:
            case MPoints:
            case MEnd:
            case MRemove:
            case MImgAdd:
            case MImgSet:
            case MImgDel:
                if (ApplyEdit(type, p, from.Key)) lock (_lock) Broadcast(Frame(type, p), from);
                break;
        }
    }

    // ================================================================ client

    public static async Task<(BoardSession? Session, string? Error)> ConnectAsync(
        IPAddress self, uint selfKey, IPAddress host, int port, uint room, Func<IPAddress, uint?> keyOf, CancellationToken ct = default)
    {
        var s = new BoardSession(false, self, selfKey, room, keyOf, null, null);
        var tcp = new TcpClient(new IPEndPoint(self, 0)) { NoDelay = true };
        try
        {
            using var to = CancellationTokenSource.CreateLinkedTokenSource(ct);
            to.CancelAfter(6000);
            await tcp.ConnectAsync(host, port, to.Token);
            var st = await RoomSecurity.ClientAsync(tcp.GetStream(), to.Token);
            var hs = new byte[9] { (byte)'C', (byte)'B', (byte)'R', (byte)'D', 1, 0, 0, 0, 0 };
            BitConverter.TryWriteBytes(new Span<byte>(hs, 5, 4), room);
            await st.WriteAsync(hs, to.Token);
            var r = new byte[2];
            await ReadExact(st, r, 2, to.Token);
            if (r[0] == 1) { tcp.Close(); return (null, L("Il proprietario della lavagna non ti ha dato il permesso di vederla.")); }
            if (r[0] != 0) { tcp.Close(); return (null, L("Lavagna non compatibile.")); }
            s._canWriteSelf = r[1] == 1;
            s._upstream = new Conn { Tcp = tcp, S = st };
            // stato completo
            var (type, payload) = await ReadFrame(st, to.Token);
            if (type != MFull) { tcp.Close(); return (null, L("Risposta non valida.")); }
            s.DecodeFull(payload);
            _ = Task.Run(() => s.WriteLoop(s._upstream));
            _ = Task.Run(() => s.ClientReadLoop(st));
            return (s, null);
        }
        catch (Exception e)
        {
            try { tcp.Close(); } catch { }
            return (null, LF("Impossibile collegarsi alla lavagna: {0}", e.Message));
        }
    }

    async Task ClientReadLoop(Stream st)
    {
        string reason = L("La lavagna è stata chiusa.");
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                var (type, p) = await ReadFrame(st, _cts.Token);
                FromHost(type, p);
            }
        }
        catch { }
        if (!_disposed) Ui(() => Closed?.Invoke(reason));
    }

    void FromHost(byte type, byte[] p)
    {
        switch (type)
        {
            case MBegin: case MPoints: case MEnd: case MRemove: case MImgAdd: case MImgSet: case MImgDel:
                ApplyEdit(type, p, null);
                break;
            case MClear:
                lock (_lock) { _strokes.Clear(); _images.Clear(); }
                Ui(() => Reset?.Invoke());
                break;
            case MBackground:
                if (p.Length >= 6)
                {
                    lock (_lock) { _bgKind = Math.Clamp((int)p[0], 0, 4); _bgArgb = BitConverter.ToInt32(p, 1); _bgAlpha = Math.Clamp((int)p[5], 0, 100); }
                    Ui(() => Reset?.Invoke());
                }
                break;
            case MFull:
                DecodeFull(p);
                Ui(() => Reset?.Invoke());
                break;
            case MPerm:
                if (p.Length >= 1)
                {
                    _canWriteSelf = p[0] == 1;
                    Ui(() => WriteChanged?.Invoke());
                }
                break;
        }
    }

    // ================================================================ azioni locali (da chi sta usando la lavagna)

    /// <summary>Chi guarda: mostra a chi ha avviato la lavagna (e quindi a tutti) dove stai indicando; on = false lo toglie.</summary>
    public void SendPointer(PointF p, bool on)
    {
        if (IsHost || !CanWrite) return;
        var b = new byte[9];
        BitConverter.TryWriteBytes(new Span<byte>(b, 0, 4), p.X);
        BitConverter.TryWriteBytes(new Span<byte>(b, 4, 4), p.Y);
        b[8] = (byte)(on ? 1 : 0);
        lock (_lock) SendEdit(Frame(MPointer, b));
    }

    public ulong BeginStroke(int argb, float width, PointF p)
    {
        if (!CanWrite) return 0;
        Stroke s;
        lock (_lock)
        {
            if (_strokes.Count >= MaxStrokes) return 0;
            ulong id = ((ulong)_selfKey << 32) | ++_counter;
            s = new Stroke { Id = id, Author = _selfKey, Argb = argb, Width = Math.Clamp(width, 0.5f, 200f), Pts = new List<PointF> { Clamp(p) } };
            _strokes.Add(s);
            SendEdit(Frame(MBegin, EncodeBegin(s)));
        }
        StrokeChanged?.Invoke(s);
        return s.Id;
    }

    public void AddPoints(ulong id, IReadOnlyList<PointF> pts)
    {
        if (id == 0 || pts.Count == 0 || !CanWrite) return;
        Stroke? s;
        lock (_lock)
        {
            s = _strokes.LastOrDefault(x => x.Id == id);
            if (s == null || s.Done || s.Pts.Count + pts.Count > MaxPoints) return;
            foreach (var p in pts) s.Pts.Add(Clamp(p));
            var w = new MemoryStream();
            var bw = new BinaryWriter(w);
            bw.Write(id); bw.Write((ushort)pts.Count);
            foreach (var p in pts) { var c = Clamp(p); bw.Write(c.X); bw.Write(c.Y); }
            SendEdit(Frame(MPoints, w.ToArray()));
        }
        StrokeChanged?.Invoke(s);
    }

    public void EndStroke(ulong id)
    {
        if (id == 0) return;
        Stroke? s;
        lock (_lock)
        {
            s = _strokes.LastOrDefault(x => x.Id == id);
            if (s == null || s.Done) return;
            s.Done = true;
            SendEdit(Frame(MEnd, U64(id)));
        }
        StrokeChanged?.Invoke(s);
    }

    public void Remove(ulong id)
    {
        if (!CanWrite) return;
        lock (_lock)
        {
            if (_strokes.RemoveAll(x => x.Id == id) == 0) return;
            SendEdit(Frame(MRemove, U64(id)));
        }
        Reset?.Invoke();
    }

    /// <summary>Aggiunge un'immagine (PNG/JPEG). Restituisce l'id, 0 se non è possibile.</summary>
    public ulong AddImage(byte[] data, float x, float y, float w, float h)
    {
        if (!CanWrite || data.Length == 0 || data.Length > MaxImageBytes) return 0;
        BoardImage im;
        lock (_lock)
        {
            if (_images.Count >= MaxImages || _images.Sum(i => (long)i.Data.Length) + data.Length > MaxTotalImageBytes) return 0;
            ulong id = ((ulong)_selfKey << 32) | ++_counter;
            im = new BoardImage { Id = id, Author = _selfKey, X = x, Y = y, W = ClampSize(w), H = ClampSize(h), Data = data };
            _images.Add(im);
            SendEdit(Frame(MImgAdd, EncodeImage(im, true)));
        }
        ImagesChanged?.Invoke();
        return im.Id;
    }

    /// <summary>Sposta, ridimensiona o ruota un'immagine.</summary>
    public void SetImage(ulong id, float x, float y, float w, float h, float rot)
    {
        if (!CanWrite) return;
        lock (_lock)
        {
            var im = _images.FirstOrDefault(i => i.Id == id);
            if (im == null) return;
            im.X = x; im.Y = y; im.W = ClampSize(w); im.H = ClampSize(h); im.Rot = rot;
            SendEdit(Frame(MImgSet, EncodeImage(im, false)));
        }
    }

    public void RemoveImage(ulong id)
    {
        if (!CanWrite) return;
        lock (_lock)
        {
            if (_images.RemoveAll(i => i.Id == id) == 0) return;
            SendEdit(Frame(MImgDel, U64(id)));
        }
        ImagesChanged?.Invoke();
    }

    static float ClampSize(float v) => float.IsFinite(v) ? Math.Clamp(v, 10f, 4000f) : 100f;

    static byte[] EncodeImage(BoardImage im, bool withData)
    {
        var w = new MemoryStream();
        var bw = new BinaryWriter(w);
        bw.Write(im.Id); bw.Write(im.Author);
        bw.Write(im.X); bw.Write(im.Y); bw.Write(im.W); bw.Write(im.H); bw.Write(im.Rot);
        if (withData) { bw.Write(im.Data.Length); bw.Write(im.Data); }
        return w.ToArray();
    }

    /// <summary>Annulla il tuo ultimo tratto.</summary>
    public void UndoMine()
    {
        ulong id = 0;
        lock (_lock) { var s = _strokes.LastOrDefault(x => x.Author == _selfKey && x.Done); if (s != null) id = s.Id; }
        if (id != 0) Remove(id);
    }

    /// <summary>Cancella tutto quello che hai disegnato o aggiunto tu (tratti e immagini).</summary>
    public void ClearMine()
    {
        if (!CanWrite) return;
        List<ulong> strokes, images;
        lock (_lock)
        {
            strokes = _strokes.Where(x => x.Author == _selfKey).Select(x => x.Id).ToList();
            images = _images.Where(i => i.Author == _selfKey).Select(i => i.Id).ToList();
        }
        foreach (var id in strokes) Remove(id);
        foreach (var id in images) RemoveImage(id);
    }

    /// <summary>Solo chi ha avviato la lavagna.</summary>
    public void Clear()
    {
        if (!IsHost) return;
        lock (_lock) { _strokes.Clear(); _images.Clear(); Broadcast(Frame(MClear, Array.Empty<byte>()), null); }
        Reset?.Invoke();
    }

    // ================================================================ salvataggio su file

    static readonly byte[] FileMagic = { (byte)'C', (byte)'B', (byte)'R', (byte)'D', 1 };

    /// <summary>Contenuto della lavagna (sfondo, tratti, immagini) in un file compresso: lo può salvare chiunque.</summary>
    public byte[] ExportFile()
    {
        byte[] full;
        lock (_lock) full = EncodeFull();
        using var ms = new MemoryStream();
        ms.Write(FileMagic);
        using (var ds = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionLevel.Optimal, true)) ds.Write(full);
        return ms.ToArray();
    }

    /// <summary>Solo chi ha avviato la lavagna: sostituisce il contenuto con quello del file, per tutti. Restituisce un messaggio d'errore o null.</summary>
    public string? ImportFile(byte[] file)
    {
        if (!IsHost) return L("Solo chi ha avviato la lavagna può aprirne una.");
        if (file.Length < FileMagic.Length + 2 || !file.AsSpan(0, FileMagic.Length).SequenceEqual(FileMagic)) return L("Il file non è una lavagna di Concilium.");
        byte[] full;
        try
        {
            using var ds = new System.IO.Compression.DeflateStream(new MemoryStream(file, FileMagic.Length, file.Length - FileMagic.Length), System.IO.Compression.CompressionMode.Decompress);
            using var o = new MemoryStream();
            var buf = new byte[81920];
            int n;
            while ((n = ds.Read(buf, 0, buf.Length)) > 0)
            {
                o.Write(buf, 0, n);
                if (o.Length > MaxFrame) return L("Il file è troppo grande.");
            }
            full = o.ToArray();
            DecodeFull(full);   // se non è valido lancia prima di toccare la lavagna
        }
        catch (Exception) { return L("Il file è danneggiato o non valido."); }
        lock (_lock)
        {
            // tratti e immagini diventano miei: nuovi identificativi, così non si confondono con quelli futuri
            foreach (var st in _strokes) { st.Id = ((ulong)_selfKey << 32) | ++_counter; st.Author = _selfKey; st.Done = true; }
            foreach (var im in _images) { im.Id = ((ulong)_selfKey << 32) | ++_counter; im.Author = _selfKey; }
            Broadcast(Frame(MFull, EncodeFull()), null);
        }
        Reset?.Invoke();
        return null;
    }

    public void SetBackground(int kind, int argb, int alpha)
    {
        if (!IsHost) return;
        lock (_lock)
        {
            _bgKind = Math.Clamp(kind, 0, 3); _bgArgb = argb; _bgAlpha = Math.Clamp(alpha, 0, 100);
            var b = new byte[6];
            b[0] = (byte)_bgKind; BitConverter.TryWriteBytes(new Span<byte>(b, 1, 4), _bgArgb); b[5] = (byte)_bgAlpha;
            Broadcast(Frame(MBackground, b), null);
        }
        Reset?.Invoke();
    }

    // ================================================================ applicazione dei messaggi

    /// <summary>Applica una modifica di tratti. sender != null = arriva da un client (si controlla che sia suo).</summary>
    bool ApplyEdit(byte type, byte[] p, uint? sender)
    {
        try
        {
            var r = new BinaryReader(new MemoryStream(p));
            Stroke? changed = null;
            bool reset = false, images = false;
            lock (_lock)
            {
                switch (type)
                {
                    case MBegin:
                    {
                        ulong id = r.ReadUInt64(); uint author = r.ReadUInt32(); int argb = r.ReadInt32(); float w = r.ReadSingle();
                        float x = r.ReadSingle(), y = r.ReadSingle();
                        if (sender != null && ((id >> 32) != sender || author != sender)) return false;
                        if (!float.IsFinite(w) || !float.IsFinite(x) || !float.IsFinite(y)) return false;
                        if (_strokes.Count >= MaxStrokes || _strokes.Any(s => s.Id == id)) return false;
                        changed = new Stroke { Id = id, Author = author, Argb = argb, Width = Math.Clamp(w, 0.5f, 200f), Pts = new List<PointF> { Clamp(new PointF(x, y)) } };
                        _strokes.Add(changed);
                        break;
                    }
                    case MPoints:
                    {
                        ulong id = r.ReadUInt64(); int n = r.ReadUInt16();
                        var s = _strokes.LastOrDefault(x => x.Id == id);
                        if (s == null || s.Done || (sender != null && s.Author != sender) || s.Pts.Count + n > MaxPoints) return false;
                        for (int i = 0; i < n; i++)
                        {
                            float x = r.ReadSingle(), y = r.ReadSingle();
                            if (!float.IsFinite(x) || !float.IsFinite(y)) return false;
                            s.Pts.Add(Clamp(new PointF(x, y)));
                        }
                        changed = s;
                        break;
                    }
                    case MEnd:
                    {
                        ulong id = r.ReadUInt64();
                        var s = _strokes.LastOrDefault(x => x.Id == id);
                        if (s == null || (sender != null && s.Author != sender)) return false;
                        s.Done = true;
                        changed = s;
                        break;
                    }
                    case MRemove:
                    {
                        ulong id = r.ReadUInt64();
                        if (sender != null && _strokes.Any(x => x.Id == id && x.Author != sender)) return false;   // ognuno cancella solo i propri tratti
                        if (_strokes.RemoveAll(x => x.Id == id) == 0) return false;
                        reset = true;
                        break;
                    }
                    case MImgAdd:
                    {
                        ulong id = r.ReadUInt64(); uint author = r.ReadUInt32();
                        float x = r.ReadSingle(), y = r.ReadSingle(), w = r.ReadSingle(), h = r.ReadSingle(), rot = r.ReadSingle();
                        int len = r.ReadInt32();
                        if (sender != null && ((id >> 32) != sender || author != sender)) return false;
                        if (len <= 0 || len > MaxImageBytes || len > p.Length) return false;
                        if (_images.Count >= MaxImages || _images.Any(i => i.Id == id) || _images.Sum(i => (long)i.Data.Length) + len > MaxTotalImageBytes) return false;
                        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(rot)) return false;
                        _images.Add(new BoardImage { Id = id, Author = author, X = Math.Clamp(x, -500f, 2100f), Y = Math.Clamp(y, -500f, 1400f), W = ClampSize(w), H = ClampSize(h), Rot = rot, Data = r.ReadBytes(len) });
                        images = true;
                        break;
                    }
                    case MImgSet:
                    {
                        ulong id = r.ReadUInt64(); r.ReadUInt32();
                        float x = r.ReadSingle(), y = r.ReadSingle(), w = r.ReadSingle(), h = r.ReadSingle(), rot = r.ReadSingle();
                        var im = _images.FirstOrDefault(i => i.Id == id);
                        if (im == null || !float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(rot)) return false;
                        im.X = Math.Clamp(x, -500f, 2100f); im.Y = Math.Clamp(y, -500f, 1400f); im.W = ClampSize(w); im.H = ClampSize(h); im.Rot = rot;
                        images = true;
                        break;
                    }
                    case MImgDel:
                    {
                        ulong id = r.ReadUInt64();
                        if (sender != null && _images.Any(i => i.Id == id && i.Author != sender)) return false;
                        if (_images.RemoveAll(i => i.Id == id) == 0) return false;
                        images = true;
                        break;
                    }
                }
            }
            if (images) Ui(() => ImagesChanged?.Invoke());
            else if (reset) Ui(() => Reset?.Invoke());
            else if (changed != null) { var c = changed; Ui(() => StrokeChanged?.Invoke(c)); }
            return true;
        }
        catch { return false; }
    }

    static PointF Clamp(PointF p) => new(Math.Clamp(p.X, -50f, BoardW + 50f), Math.Clamp(p.Y, -50f, BoardH + 50f));

    // ================================================================ codifica

    static byte[] U64(ulong v) => BitConverter.GetBytes(v);

    static byte[] EncodeBegin(Stroke s)
    {
        var w = new MemoryStream();
        var bw = new BinaryWriter(w);
        bw.Write(s.Id); bw.Write(s.Author); bw.Write(s.Argb); bw.Write(s.Width);
        bw.Write(s.Pts[0].X); bw.Write(s.Pts[0].Y);
        return w.ToArray();
    }

    byte[] EncodeFull()   // da chiamare con _lock preso
    {
        var w = new MemoryStream();
        var bw = new BinaryWriter(w);
        bw.Write((byte)_bgKind); bw.Write(_bgArgb); bw.Write((byte)_bgAlpha);
        bw.Write(_strokes.Count);
        foreach (var s in _strokes)
        {
            bw.Write(s.Id); bw.Write(s.Author); bw.Write(s.Argb); bw.Write(s.Width); bw.Write(s.Done); bw.Write(s.Pts.Count);
            foreach (var p in s.Pts) { bw.Write(p.X); bw.Write(p.Y); }
        }
        bw.Write(_images.Count);
        foreach (var im in _images) bw.Write(EncodeImage(im, true));
        return w.ToArray();
    }

    void DecodeFull(byte[] p)
    {
        var r = new BinaryReader(new MemoryStream(p));
        var list = new List<Stroke>();
        int kind = r.ReadByte(), argb = r.ReadInt32(), alpha = r.ReadByte();
        int count = r.ReadInt32();
        if (count < 0 || count > MaxStrokes) throw new InvalidDataException();
        for (int i = 0; i < count; i++)
        {
            var s = new Stroke { Id = r.ReadUInt64(), Author = r.ReadUInt32(), Argb = r.ReadInt32(), Width = Math.Clamp(r.ReadSingle(), 0.5f, 200f), Done = r.ReadBoolean() };
            int n = r.ReadInt32();
            if (n < 0 || n > MaxPoints) throw new InvalidDataException();
            for (int k = 0; k < n; k++)
            {
                float x = r.ReadSingle(), y = r.ReadSingle();
                if (!float.IsFinite(x) || !float.IsFinite(y)) throw new InvalidDataException();
                s.Pts.Add(Clamp(new PointF(x, y)));
            }
            list.Add(s);
        }
        var imgs = new List<BoardImage>();
        long imgBytes = 0;
        if (r.BaseStream.Position < p.Length)
        {
            int ic = r.ReadInt32();
            if (ic < 0 || ic > MaxImages) throw new InvalidDataException();
            for (int i = 0; i < ic; i++)
            {
                var im = new BoardImage { Id = r.ReadUInt64(), Author = r.ReadUInt32(), X = r.ReadSingle(), Y = r.ReadSingle(), W = ClampSize(r.ReadSingle()), H = ClampSize(r.ReadSingle()), Rot = r.ReadSingle() };
                int len = r.ReadInt32();
                if (len <= 0 || len > MaxImageBytes) throw new InvalidDataException();
                im.Data = r.ReadBytes(len);
                imgBytes += len;
                if (imgBytes > MaxTotalImageBytes) throw new InvalidDataException();
                imgs.Add(im);
            }
        }
        lock (_lock)
        {
            _images.Clear(); _images.AddRange(imgs);
            _strokes.Clear(); _strokes.AddRange(list);
            _bgKind = Math.Clamp(kind, 0, 3); _bgArgb = argb; _bgAlpha = Math.Clamp(alpha, 0, 100);
        }
    }

    // ================================================================ rete

    static byte[] Frame(byte type, byte[] payload)
    {
        var f = new byte[5 + payload.Length];
        f[0] = type;
        BitConverter.TryWriteBytes(new Span<byte>(f, 1, 4), payload.Length);
        Buffer.BlockCopy(payload, 0, f, 5, payload.Length);
        return f;
    }

    void Enqueue(Conn c, byte[] frame)
    {
        if (c.Dead) return;
        if (Interlocked.Increment(ref c.Pending) > MaxQueue) { Kill(c); return; }   // chi non regge viene scollegato
        c.Q.Writer.TryWrite(frame);
    }

    /// <summary>Invia una modifica locale: l'host la inoltra a tutti, un client la manda all'host. _lock già preso.</summary>
    void SendEdit(byte[] frame)
    {
        if (IsHost) Broadcast(frame, null);
        else if (_upstream != null) Enqueue(_upstream, frame);
    }

    void Broadcast(byte[] frame, Conn? except)
    {
        foreach (var c in _conns.Values) if (c != except) Enqueue(c, frame);
    }

    async Task WriteLoop(Conn c)
    {
        try
        {
            await foreach (var f in c.Q.Reader.ReadAllAsync(_cts.Token))
            {
                Interlocked.Decrement(ref c.Pending);
                await c.S.WriteAsync(f, _cts.Token);
            }
        }
        catch { }
        Kill(c);
    }

    static async Task ReadExact(Stream s, byte[] buf, int n, CancellationToken ct)
    {
        int got = 0;
        while (got < n)
        {
            int r = await s.ReadAsync(buf.AsMemory(got, n - got), ct);
            if (r <= 0) throw new EndOfStreamException();
            got += r;
        }
    }

    static async Task<(byte Type, byte[] Payload)> ReadFrame(Stream s, CancellationToken ct)
    {
        var h = new byte[5];
        await ReadExact(s, h, 5, ct);
        int len = BitConverter.ToInt32(h, 1);
        if (len < 0 || len > MaxFrame) throw new InvalidDataException();
        var p = new byte[len];
        if (len > 0) await ReadExact(s, p, len, ct);
        return (h[0], p);
    }

    /// <summary>Per i test e per la finestra: gli eventi di rete arrivano da altri thread, la finestra li sposta sul proprio.</summary>
    void Ui(Action a) { if (!_disposed) a(); }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _cts.Cancel();
        try { _listener?.Stop(); } catch { }
        lock (_lock)
        {
            foreach (var c in _conns.Values) Kill(c);
            _conns.Clear();
        }
        if (_upstream != null) Kill(_upstream);
    }
}
