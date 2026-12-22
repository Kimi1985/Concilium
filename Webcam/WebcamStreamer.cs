// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Diagnostics;
using Concilium.Mf;

namespace Concilium;

public sealed record CamProfile(string Name, int Height, int Fps, int Kbps);

public sealed record CamStats(int Fps, int Kbps, int Viewers, int Dropped, string Level, int Width, int Height, int ProcessMs);

/// <summary>
/// La propria webcam: anteprima locale e, se si vuole, trasmissione a chi può vederla.
/// Senza spettatori non si codifica né si invia nulla. Il video viene adattato da solo se chi guarda non regge.
/// </summary>
public sealed class WebcamStreamer : IDisposable
{
    public static readonly CamProfile[] Profiles =
    {
        new("Minima", 240, 12, 180),
        new("Leggera", 360, 15, 450),
        new("Media", 540, 24, 1000),
        new("Alta", 720, 30, 2200)
    };

    /// <summary>Qualità scelta: 0 Leggera, 1 Media, 2 Alta, 3 Automatica.</summary>
    public static string[] QualityNames => new[] { L("Leggera · 360p, 15 fps"), L("Media · 540p, 24 fps"), L("Alta · 720p, 30 fps"), L("Automatica · il massimo possibile") };

    readonly RoomNet _net;
    readonly Dictionary<uint, bool> _decisions = new();

    CameraSource? _cam;
    StreamHost? _host;
    H264Encoder? _enc;
    int _encW, _encH, _encFps, _encKbps;
    byte[] _nv12 = Array.Empty<byte>();
    readonly BgraBuffer _target = new();
    StreamInfo? _info;
    uint _streamId;
    AutoQuality? _auto;
    System.Threading.Timer? _timer;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    volatile bool _needKey = true;
    double _nextSend;
    volatile bool _disposed;

    // anteprima locale
    readonly object _pvLock = new();
    byte[] _pv = Array.Empty<byte>();
    int _pvW, _pvH, _pvCounter;
    long _pvDemand;

    // statistiche
    int _frames;
    long _lastBytes, _lastStatTick;
    int _lastDropped;
    double _procMs;
    int _pressureTicks;
    CamStats _stats = new(0, 0, 0, 0, "", 0, 0, 0);

    // impostazioni (modificabili in corso d'uso)
    public string DeviceLink { get; set; } = "";
    public string? ModeKey { get; set; }
    public volatile bool Blur;
    int _quality;
    public int Quality
    {
        get => _quality;
        set
        {
            _quality = Math.Clamp(value, 0, 3);
            _auto = _quality == 3 ? new AutoQuality(Profiles.Length - 1) : null;
            if (_cam != null) _ = Task.Run(() => RestartIfBetterMode());
        }
    }
    public bool AllowNew { get; set; } = true;

    // ---- più webcam insieme (fino a 4): un solo video composto, nel riquadro di chi le possiede
    /// <summary>Numero di webcam in contemporanea (1-4). La prima è quella principale (DeviceLink).</summary>
    public int Count { get; set; } = 1;
    /// <summary>Webcam 2, 3 e 4, nell'ordine scelto ("" = nessuna).</summary>
    public string[] ExtraLinks { get; set; } = Array.Empty<string>();
    /// <summary>Se una delle altre webcam non si è aperta, il motivo.</summary>
    public string? ExtraError { get; private set; }
    readonly CameraSource?[] _extra = new CameraSource?[3];
    readonly BgraBuffer[] _slot = { new(), new(), new() };
    readonly long[] _slotTick = new long[3];   // quando è arrivato l'ultimo quadro di ogni webcam aggiuntiva
    readonly object _slotLock = new();
    int _layoutN = 1;
    volatile int _cvW, _cvH, _cols = 1, _rows = 1;

    static (int Cols, int Rows) Grid(int n) => n <= 1 ? (1, 1) : n == 2 ? (2, 1) : (2, 2);

    /// <summary>Dimensioni dell'immagine che sta in una cella (mantiene le proporzioni).</summary>
    static (int W, int H) Fit(int srcW, int srcH, int cellW, int cellH)
    {
        double k = Math.Min(cellW / (double)srcW, cellH / (double)srcH);
        return (Math.Max(2, (int)(srcW * k) & ~1), Math.Max(2, (int)(srcH * k) & ~1));
    }

    unsafe void StoreSlot(int i, byte[] data, int w, int h)
    {
        int cw = _cvW, ch = _cvH, cols = _cols, rows = _rows;
        if (cw <= 0 || ch <= 0 || _disposed) return;
        var (dw, dh) = Fit(w, h, cw / cols, ch / rows);
        lock (_slotLock)
        {
            _slot[i].Resize(dw, dh);
            fixed (byte* s = data) Scaler.Scale(s, w * 4, w, h, (byte*)_slot[i].Ptr, dw * 4, dw, dh);
            _slotTick[i] = Environment.TickCount64;
        }
    }

    void StartExtras()
    {
        ExtraError = null;
        int n = Math.Clamp(Count, 1, 4);
        for (int i = 0; i < n - 1 && i < ExtraLinks.Length && i < 3; i++)
        {
            string link = ExtraLinks[i];
            if (string.IsNullOrEmpty(link) || link == DeviceLink || ExtraLinks.Take(i).Contains(link)) continue;   // la stessa webcam non si apre due volte
            var c = new CameraSource();
            int slot = i;
            c.Frame += (d, w, h) => StoreSlot(slot, d, w, h);
            c.WantFrame = FrameNeeded;
            c.Failed += m =>
            {
                Diag.Log("Webcam " + (slot + 2) + ": " + m);
                // la webcam si è chiusa o scollegata: esce dal video composto, che torna a occuparsi solo di quelle rimaste
                Task.Run(() =>
                {
                    var x = _extra[slot]; _extra[slot] = null;
                    try { x?.Dispose(); } catch { }
                    lock (_slotLock) _slotTick[slot] = 0;
                });
            };
            try { c.Start(link, Math.Min(WantedHeight, 480), WantedFps, null); _extra[i] = c; }
            catch (Exception e) { Diag.Log("Webcam " + (i + 2) + " non si apre: " + e.Message); ExtraError = LF("La webcam {0} non si apre: {1}", i + 2, e.Message); try { c.Dispose(); } catch { } }
        }
    }

    void StopExtras()
    {
        for (int i = 0; i < _extra.Length; i++)
        {
            var c = _extra[i]; _extra[i] = null;
            try { c?.Dispose(); } catch { }
        }
        lock (_slotLock) Array.Clear(_slotTick);
    }

    public event Action? StateChanged;
    public event Action<string>? Failed;

    public WebcamStreamer(RoomNet net) { _net = net; }

    public bool CameraOn => _cam != null;
    public bool IsLive => _host != null;
    public CamStats Stats => _stats;
    public CameraSource? Camera => _cam;
    public string? DeviceName => _cam?.DeviceName;

    // ---------------------------------------------------------------- permessi

    public bool Allow(uint key)
    {
        lock (_decisions)
        {
            if (_decisions.TryGetValue(key, out bool v)) return v;
            _decisions[key] = AllowNew;
            return AllowNew;
        }
    }

    public void SetAllowed(uint key, bool value)
    {
        lock (_decisions) _decisions[key] = value;
        RefreshPermissions();
    }

    public void RefreshPermissions()
    {
        var host = _host;
        if (host == null) return;
        _net.AnnounceStream();
        foreach (var v in host.Viewers())
            if (!Allow(v.Key)) host.Disconnect(v.Key);
    }

    // ---------------------------------------------------------------- profili

    int Level => _auto?.Level ?? _quality + 1;          // indice in Profiles
    CamProfile Profile => Profiles[Math.Clamp(Level, 0, Profiles.Length - 1)];

    static (int W, int H) TargetSize(int camW, int camH, CamProfile p)
    {
        int th = Math.Min(p.Height, camH) & ~1;
        if (th < 2) th = 2;
        int tw = (int)Math.Round(camW * (double)th / camH) & ~1;
        return (Math.Max(2, tw), th);
    }

    int WantedHeight => _quality == 3 ? Profiles[^1].Height : Profiles[_quality + 1].Height;
    int WantedFps => _quality == 3 ? Profiles[^1].Fps : Profiles[_quality + 1].Fps;

    // ---------------------------------------------------------------- camera

    /// <summary>Accende la webcam (solo anteprima locale, finché non si trasmette).</summary>
    public void StartCamera()
    {
        if (_cam != null || _disposed) return;
        var cam = new CameraSource();
        cam.Frame += OnFrame;
        cam.WantFrame = FrameNeeded;
        cam.Failed += msg => { Diag.Log("Webcam: " + msg); Task.Run(() => { StopAll(); Failed?.Invoke(msg); }); };
        try { cam.Start(DeviceLink, WantedHeight, WantedFps, ModeKey); }
        catch { cam.Dispose(); throw; }
        _cam = cam;
        StartExtras();
        _lastStatTick = Environment.TickCount64;
        _timer ??= new System.Threading.Timer(_ => Tick(), null, 1000, 1000);
        StateChanged?.Invoke();
    }

    public void StopCamera()
    {
        StopLive();
        var cam = _cam;
        _cam = null;
        try { cam?.Dispose(); } catch { }
        StopExtras();
        lock (_pvLock) { _pvW = _pvH = 0; _pvCounter++; }
        StateChanged?.Invoke();
    }

    void StopAll() { try { StopCamera(); } catch { } }

    /// <summary>Cambia webcam o formato: riapre la camera se serve.</summary>
    public void Restart()
    {
        if (_cam == null) return;
        bool live = IsLive;
        var cam = _cam; _cam = null;
        try { cam.Dispose(); } catch { }
        StopExtras();
        try { _enc?.Dispose(); } catch { }
        _enc = null; _encW = 0;
        StartCamera();
        _needKey = true;
        _ = live;
    }

    void RestartIfBetterMode()
    {
        var cam = _cam;
        if (cam == null || ModeKey != null) return;
        var best = CameraSource.Pick(cam.Modes, WantedHeight, WantedFps);
        if (best != null && cam.Mode != null && best.Key != cam.Mode.Key)
        {
            try { Restart(); } catch (Exception e) { Failed?.Invoke(e.Message); }
        }
    }

    // ---------------------------------------------------------------- trasmissione

    public void GoLive()
    {
        if (_host != null || _disposed) return;
        StartCamera();
        var cam = _cam!;
        var mode = cam.Mode!;
        var p = Profile;
        var (w, h) = TargetSize(mode.Width, mode.Height, p);

        var host = new StreamHost(_net.SelfIp, _net.RoomHash, Allow) { MaxQueue = 250_000 };
        host.KeyFrameRequested += () => _needKey = true;
        host.ViewersChanged += () => { _needKey = true; StateChanged?.Invoke(); };
        int port = host.Start(47804);
        _streamId = (uint)Random.Shared.Next(1, int.MaxValue);
        _info = new StreamInfo(_streamId, w, h, p.Fps, false, port, "Webcam", StreamKind.Cam);
        host.SetInfo(_info);
        _host = host;
        _lastDropped = 0;
        _needKey = true;
        _net.SetMyStream(StreamKind.Cam, _info, Allow);
        Diag.Log($"Webcam in diretta: {w}x{h} {p.Fps} fps, porta {port}");
        StateChanged?.Invoke();
    }

    public void StopLive()
    {
        var host = _host;
        if (host == null) return;
        _host = null;
        try { _net.SetMyStream(StreamKind.Cam, null, null); } catch { }
        try { host.Dispose(); } catch { }
        try { _enc?.Dispose(); } catch { }
        _enc = null; _encW = 0;
        StateChanged?.Invoke();
    }

    // ---------------------------------------------------------------- elaborazione dei quadri (thread della camera)

    /// <summary>Un quadro serve solo se qualcuno guarda l'anteprima o c'è chi riceve la trasmissione (e se non si supera il limite di fps).</summary>
    bool FrameNeeded()
    {
        if (_disposed) return false;
        if (Environment.TickCount64 - Interlocked.Read(ref _pvDemand) < 700) return true;
        var host = _host;
        if (host == null || host.ViewerCount == 0) { _needKey = true; return false; }
        return true;
    }

    unsafe void OnFrame(byte[] cam, int cw, int ch)
    {
        if (_disposed) return;
        // senza anteprima richiesta, i quadri oltre il limite di fps non si elaborano nemmeno
        if (Environment.TickCount64 - Interlocked.Read(ref _pvDemand) >= 700 && _clock.ElapsedMilliseconds + 8 < _nextSend) return;
        long t0 = Stopwatch.GetTimestamp();
        var prof = Profile;
        if (Count > 1)
        {
            // misure delle celle per le webcam aggiuntive (servono già prima che il video composto parta)
            int ph = Math.Max(2, Math.Min(prof.Height, 1080) & ~1);
            var (gc, gr) = Grid(Math.Clamp(Count, 1, 4));
            _cols = gc; _rows = gr; _cvW = (ph * 16 / 9) & ~1; _cvH = ph;
        }
        // webcam aggiuntive davvero attive (aperte e che mandano quadri): il video composto si adatta a quante sono
        var active = new List<int>();
        long nowTick = Environment.TickCount64;
        lock (_slotLock)
            for (int i = 0; i < 3; i++) if (_extra[i] != null && nowTick - _slotTick[i] < 1500) active.Add(i);
        int n = 1 + Math.Min(active.Count, Math.Clamp(Count, 1, 4) - 1);
        bool multi = n > 1;
        if (n != _layoutN)
        {
            // cambia il numero di webcam nel video: l'encoder riparte con un quadro intero (come quando si cambiano le impostazioni)
            _layoutN = n;
            if (_enc != null) { try { _enc.Dispose(); } catch { } _enc = null; _encW = 0; }
            _needKey = true;
        }
        int tw, th;
        if (!multi)
        {
            (tw, th) = TargetSize(cw, ch, prof);
            _target.Resize(tw, th);
            fixed (byte* s = cam) Scaler.Scale(s, cw * 4, cw, ch, (byte*)_target.Ptr, tw * 4, tw, th);
            if (Blur) BackgroundBlur.Apply(_target.Ptr, tw, th);
        }
        else
        {
            // più webcam: un'unica immagine 16:9 con le webcam nelle celle, nell'ordine scelto; la qualità è quella dell'insieme
            th = Math.Max(2, Math.Min(prof.Height, 1080) & ~1);
            tw = (th * 16 / 9) & ~1;
            var (cols, rows) = Grid(n);
            _cols = cols; _rows = rows; _cvW = tw; _cvH = th;
            _target.Resize(tw, th);
            new Span<byte>((void*)_target.Ptr, tw * th * 4).Clear();
            int cellW = tw / cols, cellH = th / rows;
            var (dw0, dh0) = Fit(cw, ch, cellW, cellH);
            fixed (byte* s = cam)
                Scaler.Scale(s, cw * 4, cw, ch, (byte*)_target.Ptr + (long)((cellH - dh0) / 2) * tw * 4 + (long)((cellW - dw0) / 2) * 4, tw * 4, dw0, dh0);
            lock (_slotLock)
                for (int a = 0; a < n - 1; a++)
                {
                    int i = active[a];
                    int idx = a + 1, ox = (idx % cols) * cellW, oy = (idx / cols) * cellH;
                    var b = _slot[i];
                    int w = Math.Min(b.Width, cellW), h = Math.Min(b.Height, cellH);
                    int px = ox + (cellW - w) / 2, py = oy + (cellH - h) / 2;
                    for (int y = 0; y < h; y++)
                        Buffer.MemoryCopy((byte*)b.Ptr + (long)y * b.Stride, (byte*)_target.Ptr + (long)(py + y) * tw * 4 + (long)px * 4, w * 4, w * 4);
                }
        }

        if (Environment.TickCount64 - Interlocked.Read(ref _pvDemand) < 700)
        {
            lock (_pvLock)
            {
                if (_pv.Length < tw * th * 4) _pv = new byte[tw * th * 4];
                System.Runtime.InteropServices.Marshal.Copy(_target.Ptr, _pv, 0, tw * th * 4);
                _pvW = tw; _pvH = th; _pvCounter++;
            }
        }

        var host = _host;
        if (host == null || host.ViewerCount == 0) { _needKey = true; return; }

        // rete al limite: la webcam è l'ultima per priorità (dopo voce, video e audio dello schermo), quindi cede per prima
        float bw = Bandwidth.Any;
        if (bw >= Bandwidth.WebcamStop) { _needKey = true; return; }
        long nowMs = _clock.ElapsedMilliseconds;
        double interval = 1000.0 / prof.Fps * (bw >= Bandwidth.WebcamHalf ? 2 : 1);
        if (nowMs + 8 < _nextSend) return;   // limite di fotogrammi al secondo (la camera può darne di più)
        _nextSend = nowMs - _nextSend > interval ? nowMs + interval : _nextSend + interval;

        try
        {
            if (_enc == null || _encW != tw || _encH != th || _encFps != prof.Fps || _encKbps != prof.Kbps)
            {
                bool resize = _info != null && (_info.Width != tw || _info.Height != th);   // anche dopo un Restart: chi guarda già deve saperlo
                try { _enc?.Dispose(); } catch { }
                _enc = new H264Encoder(tw, th, prof.Fps, prof.Kbps * 1000);
                _encW = tw; _encH = th; _encFps = prof.Fps; _encKbps = prof.Kbps;
                _nv12 = new byte[Nv12.BufferSize(tw, th)];
                _info = _info! with { Width = tw, Height = th, Fps = prof.Fps };
                host.SetInfo(_info);
                if (resize) host.SendFormat(tw, th);
                _net.SetMyStream(StreamKind.Cam, _info, Allow);
                _needKey = true;
            }
            if (_needKey) { _enc.ForceKeyFrame(); _needKey = false; }
            Nv12.FromBgra(_target.Ptr, tw * 4, tw, th, _nv12);
            var packets = _enc.Encode(_nv12, _clock.ElapsedTicks * 10_000_000L / Stopwatch.Frequency);
            foreach (var p in packets)
            {
                host.SendVideo(p.Data, p.Length, p.Key, (uint)_clock.ElapsedMilliseconds);
                Interlocked.Increment(ref _frames);
            }
        }
        catch (Exception e)
        {
            Task.Run(() => { StopLive(); Failed?.Invoke(LF("Trasmissione webcam interrotta: {0}", e.Message)); });
        }
        _procMs = _procMs * 0.9 + (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency * 0.1;
    }

    // ---------------------------------------------------------------- anteprima

    /// <summary>Usa l'ultima immagine (BGRA, dall'alto in basso, non specchiata) sotto blocco. Richiede anche i quadri nuovi.</summary>
    public bool WithPreview(Action<byte[], int, int> use, ref int lastCounter)
    {
        Interlocked.Exchange(ref _pvDemand, Environment.TickCount64);
        lock (_pvLock)
        {
            if (_pvW == 0 || _pvCounter == lastCounter) { lastCounter = _pvCounter; return false; }
            lastCounter = _pvCounter;
            use(_pv, _pvW, _pvH);
            return true;
        }
    }

    // ---------------------------------------------------------------- statistiche e qualità automatica

    void Tick()
    {
        if (_disposed) return;
        var host = _host;
        long now = Environment.TickCount64;
        double secs = Math.Max(0.5, (now - _lastStatTick) / 1000.0);
        _lastStatTick = now;
        int frames = Interlocked.Exchange(ref _frames, 0);
        long bytes = host?.BytesSent ?? 0;
        int kbps = host == null ? 0 : (int)((bytes - _lastBytes) * 8 / 1000 / secs);
        _lastBytes = bytes;

        int viewers = host?.ViewerCount ?? 0, dropped = 0;
        long maxQueue = 0;
        if (host != null)
        {
            var vs = host.Viewers();
            dropped = vs.Sum(v => v.Dropped);
            maxQueue = vs.Count == 0 ? 0 : vs.Max(v => v.QueuedBytes);
        }

        var auto = _auto;
        if (auto != null && host != null && viewers > 0)
        {
            int newDrops = Math.Max(0, dropped - _lastDropped);
            bool slowQueue = maxQueue > host.MaxQueue / 2;
            _pressureTicks = slowQueue ? _pressureTicks + 1 : 0;
            // anche la CPU conta: se elaborare un quadro dura quasi quanto il tempo disponibile si scende
            bool cpu = _procMs > 0.85 * 1000.0 / Profile.Fps;
            if (auto.Update(now, newDrops, _pressureTicks >= 2 || cpu))
            {
                Diag.Log($"Webcam: qualità automatica -> {Profile.Name} (scarti {newDrops}, coda {maxQueue / 1000} KB, elaborazione {_procMs:0} ms)");
                StateChanged?.Invoke();
            }
        }
        _lastDropped = dropped;

        var p = Profile;
        _stats = new CamStats(frames == 0 && host == null ? 0 : (int)Math.Round(frames / secs), kbps, viewers, dropped,
            _quality == 3 ? LF("Auto · {0}", L(p.Name, "livello")) : L(p.Name, "livello"), _encW, _encH, (int)Math.Round(_procMs));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _timer?.Dispose(); } catch { }
        try { StopLive(); } catch { }
        try { _cam?.Dispose(); } catch { }
        _cam = null;
        StopExtras();
        foreach (var b in _slot) b.Dispose();
        _target.Dispose();
    }
}
