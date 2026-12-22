// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Diagnostics;
using Concentus;
using Concentus.Enums;
using Concilium.Mf;

namespace Concilium;

public enum ShareAudio { None = 0, SystemWithoutVoices = 1, OneApp = 2 }

public sealed class ShareOptions
{
    public Rectangle Source;          // area del monitor in pixel fisici
    public IntPtr Window;             // finestra da condividere (0 = un intero monitor)
    public int Width, Height;         // risoluzione trasmessa
    public int Fps = 30;
    public int Kbps = 4000;
    public ShareAudio Audio;
    public int AudioPid;              // per ShareAudio.OneApp
    public bool Cursor = true;
    public string Title = L("Schermo");
}

public sealed record ShareStats(int Fps, int Kbps, int Viewers, int Dropped, int EncodeMs, int GrabMs = 0, int ConvMs = 0);

/// <summary>Chi trasmette: cattura, codifica e invia solo se c'è almeno uno spettatore.</summary>
public sealed class ScreenStreamer : IDisposable
{
    readonly RoomNet _net;
    readonly ShareOptions _o;
    readonly Func<uint, bool> _allow;
    readonly StreamHost _host;
    IFrameSource _grab;
    int _failCount;
    H264Encoder _enc = null!;          // creato e usato solo dal thread di cattura (COM: stesso appartamento)
    Exception? _initError;
    readonly ManualResetEventSlim _ready = new(false);
    readonly Thread _thread;
    ProcessLoopback? _loop;
    IOpusEncoder? _opus;
    readonly byte[] _pcmBytes = new byte[3840];
    readonly short[] _pcm = new short[1920];
    readonly byte[] _opusOut = new byte[4000];
    int _pcmFill;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    volatile bool _run = true;
    volatile bool _needKey = true;
    readonly object _audioLock = new();
    // ---- la propria webcam dentro la condivisione (riquadro scelto da chi condivide, in frazioni del quadro)
    /// <summary>Anteprima di ciò che esce: riceve (pixel BGRA ridotti, larghezza, altezza) circa 10 volte al secondo, dal thread di cattura. Null = spenta.</summary>
    public volatile Action<uint[], int, int>? PreviewSink;
    uint[] _prev = Array.Empty<uint>();
    long _lastPrev;
    public WebcamStreamer? InsetCam;
    public RectangleF InsetRect;
    byte[] _insBuf = Array.Empty<byte>();
    int _insW, _insH, _insCounter;
    IntPtr _comp;
    int _compBytes;
    ulong _lastSum;
    bool _haveSum;
    long _lastSent;
    int _frames, _encMs, _lastEncMs;
    long _lastBytes, _statTick;
    ShareStats _stats = new(0, 0, 0, 0, 0);
    bool _disposed;
    double _grabMs, _convMs, _encAvg;

    [System.Runtime.InteropServices.DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [System.Runtime.InteropServices.DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr CreateWaitableTimerExW(IntPtr attrs, string? name, uint flags, uint access);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool SetWaitableTimer(IntPtr h, ref long due, int period, IntPtr cb, IntPtr arg, bool resume);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr p, int cls, ref PowerThrottling info, int size);
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct PowerThrottling { public uint Version, ControlMask, StateMask; }
    IntPtr _timer;

    /// <summary>Attesa precisa (timer ad alta risoluzione): su Windows 11, con la finestra coperta, Sleep scende a 15 ms di precisione.</summary>
    void SleepPrecise(double ms)
    {
        if (ms <= 0) return;
        if (_timer != IntPtr.Zero)
        {
            long due = -(long)(ms * 10000);
            if (SetWaitableTimer(_timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false)) { WaitForSingleObject(_timer, 100); return; }
        }
        Thread.Sleep((int)Math.Max(1, ms));
    }

    bool _perfOn;
    /// <summary>Prestazioni piene solo mentre qualcuno guarda: Windows non deve rallentare Concilium con la finestra coperta, ma a riposo
    /// si torna alla gestione normale (e senza il timer a 1 ms, che tiene sveglia la CPU di tutto il sistema; il timer ad alta risoluzione dell'attesa non ne ha bisogno).</summary>
    void SetPerf(bool on)
    {
        if (_perfOn == on) return;
        _perfOn = on;
        try { if (_timer == IntPtr.Zero) { if (on) timeBeginPeriod(1); else timeEndPeriod(1); } } catch { }
        try
        {
            var pt = new PowerThrottling { Version = 1, ControlMask = on ? 1u : 0u, StateMask = 0 };
            SetProcessInformation(GetCurrentProcess(), 4, ref pt, 12);
        }
        catch { }
    }

    static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    /// <summary>In pausa: niente cattura, codifica né audio; chi guarda resta sull'ultimo quadro. Alla ripresa parte un quadro intero.</summary>
    volatile bool _paused;
    long _pauseSent;
    public bool Paused
    {
        get => _paused;
        set { _paused = value; _needKey = true; _pauseSent = 0; try { _host.SendPause(value); } catch { } }
    }
    public ShareStats Stats => _stats;
    public StreamHost Host => _host;
    public ShareOptions Options => _o;
    public bool ShowCursor { get => _grab.ShowCursor; set { _o.Cursor = value; _grab.ShowCursor = value; } }
    public event Action<string>? Failed;
    public event Action? ViewersChanged;

    public ScreenStreamer(RoomNet net, ShareOptions o, Func<uint, bool> allow)
    {
        _net = net;
        _o = o;
        _allow = allow;
        Mfx.Startup();
        _grab = CreateSource(o);
        _grab.ShowCursor = o.Cursor;
        _host = new StreamHost(net.SelfIp, net.RoomHash, allow) { IsScreen = true };
        _host.KeyFrameRequested += () => { _needKey = true; };
        _host.ViewersChanged += () => { _needKey = true; ViewersChanged?.Invoke(); };
        _thread = new Thread(Loop) { IsBackground = true, Name = "ScreenStreamer", Priority = ThreadPriority.AboveNormal };
    }

    static IFrameSource CreateSource(ShareOptions o)
    {
        if (o.Window != IntPtr.Zero) return new WindowGrabber(o.Window, o.Width, o.Height);
        try
        {
            var d = new DxgiGrabber(o.Source, o.Width, o.Height);
            Diag.Log("Cattura: Desktop Duplication (DXGI)");
            return d;
        }
        catch (Exception e)
        {
            Diag.Log("Cattura: DXGI non disponibile (" + e.Message + "), uso GDI");
            return new ScreenGrabber(o.Source, o.Width, o.Height);
        }
    }

    public void Start()
    {
        bool audio = false;
        if (_o.Audio != ShareAudio.None)
        {
            try
            {
                _opus = OpusCodecFactory.CreateEncoder(48000, 2, OpusApplication.OPUS_APPLICATION_AUDIO);
                _opus.Bitrate = 96000;
                _loop = new ProcessLoopback();
                _loop.Data += OnAudio;
                if (_o.Audio == ShareAudio.OneApp) _loop.Start(_o.AudioPid, true);
                else _loop.Start(Environment.ProcessId, false);
                audio = true;
            }
            catch (Exception e)
            {
                Diag.Log("Audio condivisione non disponibile: " + e.Message);
                try { _loop?.Dispose(); } catch { }
                _loop = null;
                AudioError = e.Message;
            }
        }

        int port = _host.Start(47802);
        var info = new StreamInfo((uint)Random.Shared.Next(1, int.MaxValue), _o.Width, _o.Height, _o.Fps, audio, port, _o.Title);
        _info = info;
        _host.SetInfo(info);
        _net.SetMyStream(info, _allow);
        Diag.Log($"Condivisione avviata: {_o.Width}x{_o.Height} {_o.Fps} fps {_o.Kbps} kbit/s porta {port} audio={audio}");
        _thread.Start();
        _ready.Wait();
        if (_initError != null)
        {
            var e = _initError;
            Dispose();
            throw e;
        }
    }

    /// <summary>Se l'audio richiesto non è partito, il motivo (la condivisione continua senza audio).</summary>
    public string? AudioError { get; private set; }

    sealed record Swap(IFrameSource Grab, int W, int H);
    volatile Swap? _pendingGrab;
    StreamInfo? _info;

    /// <summary>Cambia ciò che si condivide (un altro schermo o un'altra finestra) senza fermare il flusso, con la nuova risoluzione (w × h):
    /// chi guarda riceve il nuovo formato e si adatta. La sorgente viene creata qui e il thread di cattura la scambia tra un quadro e l'altro.</summary>
    public bool ChangeSource(Rectangle source, IntPtr window, string title, int w, int h)
    {
        if (_disposed || !_run) return false;
        IFrameSource ng;
        try
        {
            var o = new ShareOptions { Source = source, Window = window, Width = w, Height = h, Cursor = _o.Cursor };
            ng = CreateSource(o);
            ng.ShowCursor = _o.Cursor;
        }
        catch (Exception e) { Diag.Log("Cambio sorgente non riuscito: " + e.Message); return false; }
        _o.Source = source; _o.Window = window; _o.Title = title;
        var old = Interlocked.Exchange(ref _pendingGrab, new Swap(ng, w, h));
        try { old?.Grab.Dispose(); } catch { }   // un cambio precedente non ancora applicato
        return true;
    }

    /// <summary>Da chiamare quando cambia chi può vedere: riannuncia e chiude chi non è più autorizzato.</summary>
    public void RefreshPermissions()
    {
        _net.AnnounceStream();
        foreach (var v in _host.Viewers())
            if (!_allow(v.Key)) _host.Disconnect(v.Key);
    }

    void OnAudio(byte[] data, int len)
    {
        if (_host.ViewerCount == 0 || _opus == null || Paused) { _pcmFill = 0; return; }
        lock (_audioLock)
        {
            int off = 0;
            while (off < len)
            {
                int n = Math.Min(len - off, _pcmBytes.Length - _pcmFill);
                Buffer.BlockCopy(data, off, _pcmBytes, _pcmFill, n);
                _pcmFill += n; off += n;
                if (_pcmFill == _pcmBytes.Length)
                {
                    _pcmFill = 0;
                    Buffer.BlockCopy(_pcmBytes, 0, _pcm, 0, _pcmBytes.Length);
                    try
                    {
                        int w = _opus.Encode(_pcm, 960, _opusOut, _opusOut.Length);
                        if (w > 0 && Bandwidth.Screen < Bandwidth.ScreenAudioStop) _host.SendAudio(_opusOut, w, (uint)_clock.ElapsedMilliseconds);   // rete al limite: prima salta questo, il video resta
                    }
                    catch (Exception e) { Diag.Log("Audio: errore Opus: " + e.Message); }
                }
            }
        }
    }

    void Loop()
    {
        long interval = Stopwatch.Frequency / _o.Fps;
        long next = Stopwatch.GetTimestamp();
        byte[] nv12 = new byte[Nv12.BufferSize(_o.Width, _o.Height)];
        int stride = _grab.Stride;
        _statTick = Environment.TickCount64;
        try
        {
            try { _timer = CreateWaitableTimerExW(IntPtr.Zero, null, 0x2 /*HIGH_RESOLUTION*/, 0x1F0003); } catch { }
            try { _enc = new H264Encoder(_o.Width, _o.Height, _o.Fps, _o.Kbps * 1000); }
            catch (Exception e) { _initError = e; _run = false; return; }
            finally { _ready.Set(); }

            while (_run)
            {
                if (Paused && Environment.TickCount64 - _pauseSent > 1000)
                {
                    _pauseSent = Environment.TickCount64;   // si ripete ogni secondo: lo ricevono anche i nuovi arrivati
                    try { _host.SendPause(true); } catch { }
                }
                if (Paused)
                {
                    // in pausa: niente cattura né codifica. Senza spettatori invece la condivisione prosegue (anteprima, lavagna e chi entra dopo)
                    SetPerf(false);
                    _needKey = true; _haveSum = false;
                    UpdateStats(0);
                    Thread.Sleep(100);
                    next = Stopwatch.GetTimestamp();
                    continue;
                }

                SetPerf(true);
                if (Interlocked.Exchange(ref _pendingGrab, null) is { } swap)
                {
                    try
                    {
                        if (swap.W != _o.Width || swap.H != _o.Height)
                        {
                            var ne = new H264Encoder(swap.W, swap.H, _o.Fps, _o.Kbps * 1000);   // se non riesce, resta tutto com'era
                            try { _enc.Dispose(); } catch { }
                            _enc = ne;
                            _o.Width = swap.W; _o.Height = swap.H;
                            nv12 = new byte[Nv12.BufferSize(swap.W, swap.H)];
                            _info = _info! with { Width = swap.W, Height = swap.H, Title = _o.Title };
                            _host.SetInfo(_info);
                            _host.SendFormat(swap.W, swap.H);
                            _net.SetMyStream(_info, _allow);
                        }
                        var oldGrab = _grab;
                        _grab = swap.Grab;
                        try { oldGrab.Dispose(); } catch { }
                        stride = _grab.Stride; _failCount = 0; _needKey = true; _haveSum = false;
                    }
                    catch (Exception e) { Diag.Log("Cambio sorgente: " + e.Message); try { swap.Grab.Dispose(); } catch { } }
                }

                long now = Stopwatch.GetTimestamp();
                if (now < next) { SleepPrecise((next - now) * 1000.0 / Stopwatch.Frequency); continue; }
                next += interval;
                if (next < now - interval * 3) next = now;

                long g0 = Stopwatch.GetTimestamp();
                var gr = _grab.Grab(0);
                if (gr == GrabResult.Failed)
                {
                    if (++_failCount == 100 && _grab is DxgiGrabber)
                    {
                        // DXGI non si riprende: si passa alla cattura di riserva
                        Diag.Log("Cattura: DXGI non risponde, passo a GDI");
                        _grab.Dispose();
                        _grab = new ScreenGrabber(_o.Source, _o.Width, _o.Height) { ShowCursor = _o.Cursor };
                    }
                    Thread.Sleep(50);
                    continue;
                }
                _failCount = 0;
                _grabMs = _grabMs * 0.8 + Ms(Stopwatch.GetTimestamp() - g0) * 0.2;

                bool forced = _needKey;
                var ic = InsetCam; var ir = InsetRect;
                bool insetOn = ic != null && ir.Width > 0.02f && ir.Height > 0.02f;
                bool insetNew = false;
                if (insetOn)
                    insetNew = ic!.WithPreview((buf, w, h) =>
                    {
                        if (_insBuf.Length < w * h * 4) _insBuf = new byte[w * h * 4];
                        Buffer.BlockCopy(buf, 0, _insBuf, 0, w * h * 4);
                        _insW = w; _insH = h;
                    }, ref _insCounter);
                bool idle;
                if (gr == GrabResult.NoChange) idle = !forced && !insetNew;
                else if (_grab.KnowsChanges) idle = false;
                else
                {
                    ulong sum = Nv12.Checksum(_grab.Bits, stride * _o.Height);
                    idle = _haveSum && sum == _lastSum && !forced && !insetNew;
                    _lastSum = sum; _haveSum = true;
                }
                // l'anteprima si aggiorna anche con lo schermo fermo (altrimenti resterebbe nera finché non cambia qualcosa)
                if (idle) PreviewIfDue(_grab.Bits, stride);
                // immagine ferma: si manda comunque un quadro ogni secondo per mantenere vivo il flusso
                if (idle && Environment.TickCount64 - _lastSent < 1000) { UpdateStats(_host.ViewerCount); continue; }

                if (forced) { _enc.ForceKeyFrame(); _needKey = false; }
                long c0 = Stopwatch.GetTimestamp();
                IntPtr srcBits = _grab.Bits;
                if (insetOn && _insW > 0) srcBits = ComposeInset(stride, ir);
                if (!idle || insetOn) PreviewIfDue(srcBits, stride);
                Nv12.FromBgra(srcBits, stride, _o.Width, _o.Height, nv12);
                _convMs = _convMs * 0.8 + Ms(Stopwatch.GetTimestamp() - c0) * 0.2;

                long t0 = Stopwatch.GetTimestamp();
                var packets = _enc.Encode(nv12, _clock.ElapsedTicks * 10_000_000L / Stopwatch.Frequency);
                _encMs = (int)((Stopwatch.GetTimestamp() - t0) * 1000 / Stopwatch.Frequency);
                _encAvg = _encAvg * 0.8 + _encMs * 0.2;
                _lastEncMs = (int)Math.Round(_encAvg);

                foreach (var p in packets)
                {
                    _host.SendVideo(p.Data, p.Length, p.Key, (uint)_clock.ElapsedMilliseconds);
                    _frames++;
                    _lastSent = Environment.TickCount64;
                }
                UpdateStats(_host.ViewerCount);
            }
        }
        catch (Exception e)
        {
            Diag.Log("Condivisione interrotta: " + e);
            if (_run) Failed?.Invoke(e.Message);
        }
        finally { try { _enc?.Dispose(); } catch { } SetPerf(false); if (_timer != IntPtr.Zero) CloseHandle(_timer); }
    }

    /// <summary>Riduce il quadro che sta per essere codificato (al massimo ~480 px di larghezza) e lo passa all'anteprima.</summary>
    void PreviewIfDue(IntPtr bits, int stride)
    {
        var ps = PreviewSink;
        if (ps == null || Environment.TickCount64 - _lastPrev < 100) return;
        _lastPrev = Environment.TickCount64;
        try { PushPreview(bits, stride, ps); } catch { }
    }

    unsafe void PushPreview(IntPtr bits, int stride, Action<uint[], int, int> sink)
    {
        int step = Math.Max(1, (_o.Width + 479) / 480);
        int pw = _o.Width / step, ph = _o.Height / step;
        if (pw < 1 || ph < 1) return;
        if (_prev.Length < pw * ph) _prev = new uint[pw * ph];
        byte* src = (byte*)bits;
        uint any = 0;
        for (int y = 0; y < ph; y++)
        {
            uint* row = (uint*)(src + (long)y * step * stride);
            int o = y * pw;
            for (int x = 0; x < pw; x++) { uint px = row[x * step]; _prev[o + x] = px | 0xFF000000u; any |= px; }
        }
        if (any == 0) return;   // buffer ancora vuoto (nessun quadro catturato): si tiene l'ultima immagine invece di mostrare il nero
        sink(_prev, pw, ph);
    }

    /// <summary>Copia il quadro catturato e ci disegna sopra la webcam nel riquadro scelto (il quadro originale resta intatto).</summary>
    unsafe IntPtr ComposeInset(int stride, RectangleF r)
    {
        int bytes = stride * _o.Height;
        if (_comp == IntPtr.Zero || _compBytes < bytes)
        {
            if (_comp != IntPtr.Zero) System.Runtime.InteropServices.Marshal.FreeHGlobal(_comp);
            _comp = System.Runtime.InteropServices.Marshal.AllocHGlobal(bytes);
            _compBytes = bytes;
        }
        Buffer.MemoryCopy((void*)_grab.Bits, (void*)_comp, bytes, bytes);
        int x = Math.Clamp((int)Math.Round(r.X * _o.Width), 0, _o.Width - 2);
        int y = Math.Clamp((int)Math.Round(r.Y * _o.Height), 0, _o.Height - 2);
        int w = Math.Clamp((int)Math.Round(r.Width * _o.Width), 2, _o.Width - x);
        int h = Math.Clamp((int)Math.Round(r.Height * _o.Height), 2, _o.Height - y);
        fixed (byte* s = _insBuf)
            Scaler.Scale(s, _insW * 4, _insW, _insH, (byte*)_comp + (long)y * stride + (long)x * 4, stride, w, h);
        return _comp;
    }

    void UpdateStats(int viewers)
    {
        long t = Environment.TickCount64;
        if (t - _statTick < 1000) return;
        double secs = (t - _statTick) / 1000.0;
        long bytes = _host.BytesSent;
        int dropped = _host.Viewers().Sum(v => v.Dropped);
        _stats = new ShareStats((int)Math.Round(_frames / secs), (int)((bytes - _lastBytes) * 8 / 1000 / secs), viewers, dropped, _lastEncMs, (int)Math.Round(_grabMs), (int)Math.Round(_convMs));
        _frames = 0; _lastBytes = bytes; _statTick = t;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _run = false;
        try { _net.SetMyStream(null, null); } catch { }
        try { _loop?.Dispose(); } catch { }
        try { _thread.Join(1000); } catch { }
        try { _host.Dispose(); } catch { }
        try { _grab.Dispose(); } catch { }
        if (_comp != IntPtr.Zero) { System.Runtime.InteropServices.Marshal.FreeHGlobal(_comp); _comp = IntPtr.Zero; }
        Diag.Log("Condivisione fermata");
    }
}
