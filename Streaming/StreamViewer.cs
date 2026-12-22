// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Net;
using Concentus;
using Concilium.Mf;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Concilium;

/// <summary>Chi guarda: si collega a chi trasmette, decodifica video e audio, tiene l'ultima immagine e riproduce l'audio.</summary>
public sealed class StreamViewer : IDisposable
{
    readonly RoomNet _net;
    readonly uint _streamerKey;
    readonly string _myName;
    readonly int _outDevice;
    readonly CancellationTokenSource _cts = new();
    readonly object _frameLock = new();
    StreamClient? _client;
    H264Decoder? _dec;
    IOpusDecoder? _opus;
    BufferedWaveProvider? _buffer;
    VolumeSampleProvider? _vol;
    WaveOutEvent? _wave;
    readonly short[] _pcm = new short[960 * 2];
    byte[] _frameCopy = Array.Empty<byte>();
    int _frames, _framesCounter;
    long _lastBytes, _statTick;
    bool _everConnected;
    float _volume = 1f;
    bool _muted;
    float _mainGain = 1f;
    bool _disposed;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public bool HasAudio { get; private set; }
    public string Status { get; private set; } = L("Connessione…");
    public bool Denied { get; private set; }
    /// <summary>La condivisione è finita (o non è raggiungibile): non si riproverà più.</summary>
    public bool Ended { get; private set; }
    public int Fps { get; private set; }
    public int Kbps { get; private set; }
    /// <summary>Aumenta a ogni nuova immagine.</summary>
    public int FrameCounter => _framesCounter;

    public event Action? StatusChanged;
    /// <summary>Chi trasmette ti ha dato o tolto il controllo del suo PC.</summary>
    public event Action? ControlChanged;
    public event Action? PausedChanged;
    public bool Paused { get; private set; }
    public bool HasControl { get; private set; }

    public void SendInput(byte[] data) => _client?.SendInput(data);

    /// <summary>Testo copiato sul PC di chi condivide (arriva solo mentre hai il controllo).</summary>
    public event Action<string>? ClipReceived;
    public void SendClip(string text)
    {
        if (!HasControl || string.IsNullOrEmpty(text)) return;
        var b = System.Text.Encoding.UTF8.GetBytes(text);
        if (b.Length <= 65536) _client?.SendClip(b);
    }

    readonly int _kind;

    public StreamViewer(RoomNet net, uint streamerKey, string myName, int outDevice, int kind = StreamKind.Screen)
    {
        _kind = kind;
        _net = net;
        _streamerKey = streamerKey;
        _myName = myName;
        _outDevice = outDevice;
    }

    public void Start() => _ = Task.Run(async () =>
    {
        try { await Run(); }
        catch (Exception e) { Diag.Log("Visione: " + e.Message); }
        if (!_cts.IsCancellationRequested) { Ended = true; StatusChanged?.Invoke(); }
    });

    void SetStatus(string s) { Status = s; StatusChanged?.Invoke(); }

    async Task Run()
    {
        int failures = 0;
        while (!_cts.IsCancellationRequested)
        {
            var info = _net.GetStream(_streamerKey, _kind);
            var addr = _net.AddressOf(_streamerKey);
            if (info == null || addr == null)
            {
                if (_everConnected) { SetStatus(L("La condivisione è terminata")); return; }
                SetStatus(L("La condivisione non è più disponibile")); await Delay(1000); if (++failures > 4) return; continue;
            }
            try
            {
                SetStatus(failures == 0 ? L("Connessione…") : L("Riconnessione…"));
                var c = await StreamClient.ConnectAsync(addr, info.Port, _net.SelfIp, _net.RoomHash, info.Id, _myName, _cts.Token);
                failures = 0;
                _everConnected = true;
                var closed = new TaskCompletionSource();
                Attach(c, closed);
                SetStatus(L("In visione"));
                using (_cts.Token.Register(() => closed.TrySetResult()))
                    await closed.Task;
                Detach();
                if (_cts.IsCancellationRequested) return;
                SetStatus(L("Connessione persa, riprovo…"));
            }
            catch (StreamDeniedException e)
            {
                Denied = e.Status == Wire.StatusDenied;
                SetStatus(e.Message);
                Diag.Log("Visione rifiutata: " + e.Message);
                if (e.Status == Wire.StatusDenied) return;
                failures++;
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e)
            {
                failures++;
                Diag.Log("Visione: " + e.Message);
                SetStatus(LF("Connessione non riuscita: {0}", e.Message));
                if (failures > 6) { SetStatus(_everConnected ? L("La condivisione è terminata") : LF("Impossibile collegarsi (firewall? porta TCP {0})", info.Port)); return; }
            }
            await Delay(1500);
        }
    }

    Task Delay(int ms) { try { return Task.Delay(ms, _cts.Token); } catch { return Task.CompletedTask; } }

    void Attach(StreamClient c, TaskCompletionSource closed)
    {
        _client = c;
        HasAudio = c.HasAudio;
        try { _dec?.Dispose(); } catch { }
        _dec = new H264Decoder(c.Width, c.Height);
        lock (_frameLock) { _frameCopy = new byte[c.Width * c.Height * 4]; Width = c.Width; Height = c.Height; }
        if (c.HasAudio) StartAudio();
        _lastBytes = 0; _frames = 0; _statTick = Environment.TickCount64;
        c.Video += OnVideo;
        c.Format += OnFormat;
        c.Audio += OnAudio;
        c.Closed += () => closed.TrySetResult();
        c.ControlChanged += on => { HasControl = on; ControlChanged?.Invoke(); };
        c.PauseChanged += on => { Paused = on; PausedChanged?.Invoke(); };
        c.ClipReceived += d => { if (HasControl) ClipReceived?.Invoke(System.Text.Encoding.UTF8.GetString(d)); };
    }

    void Detach()
    {
        if (HasControl) { HasControl = false; ControlChanged?.Invoke(); }
        if (Paused) { Paused = false; PausedChanged?.Invoke(); }
        try { _client?.Dispose(); } catch { }
        _client = null;
        try { _dec?.Dispose(); } catch { }
        _dec = null;
        StopAudio();
    }

    void OnFormat(int w, int h)
    {
        try
        {
            var old = _dec;
            _dec = new H264Decoder(w, h);
            lock (_frameLock) { _frameCopy = new byte[w * h * 4]; Width = w; Height = h; }
            old?.Dispose();
            Interlocked.Increment(ref _framesCounter);
        }
        catch (Exception e) { Diag.Log("Visione: cambio risoluzione: " + e.Message); }
    }

    volatile bool _suspended;
    bool _waitKey;
    /// <summary>Scheda nascosta o finestra ridotta a icona: non si decodifica né si disegna. Alla ripresa si chiede un quadro chiave.</summary>
    public bool Suspended
    {
        get => _suspended;
        set
        {
            if (_suspended == value) return;
            _suspended = value;
            if (!value) { _waitKey = true; _client?.RequestKeyFrame(); }
        }
    }

    void OnVideo(byte[] data, int len, bool key, uint ts)
    {
        var dec = _dec;
        if (dec == null || _suspended) return;
        if (_waitKey) { if (!key) return; _waitKey = false; }
        try
        {
            if (dec.Decode(data, len))
            {
                lock (_frameLock) Buffer.BlockCopy(dec.Bgra, 0, _frameCopy, 0, Math.Min(dec.Bgra.Length, _frameCopy.Length));
                Interlocked.Increment(ref _framesCounter);
                _frames++;
            }
        }
        catch (Exception e)
        {
            Diag.Log("Decodifica: " + e.Message);
            dec.Flush();
            _client?.RequestKeyFrame();
        }
        UpdateStats();
    }

    void UpdateStats()
    {
        long t = Environment.TickCount64;
        if (t - _statTick < 1000) return;
        double secs = (t - _statTick) / 1000.0;
        long bytes = _client?.BytesReceived ?? 0;
        Fps = (int)Math.Round(_frames / secs);
        Kbps = (int)((bytes - _lastBytes) * 8 / 1000 / secs);
        _frames = 0; _lastBytes = bytes; _statTick = t;
    }

    /// <summary>Copia sotto blocco l'ultima immagine (BGRA, Width x Height).</summary>
    public void WithFrame(Action<byte[], int, int> use)
    {
        lock (_frameLock) use(_frameCopy, Width, Height);
    }

    // ---------------------------------------------------------------- audio

    void StartAudio()
    {
        try
        {
            _opus = OpusCodecFactory.CreateDecoder(48000, 2);
            _buffer = new BufferedWaveProvider(new WaveFormat(48000, 16, 2))
            {
                BufferDuration = TimeSpan.FromMilliseconds(400),
                DiscardOnBufferOverflow = true
            };
            _vol = new VolumeSampleProvider(_buffer.ToSampleProvider());
            ApplyVolume();
            _wave = new WaveOutEvent { DeviceNumber = _outDevice, DesiredLatency = 120 };
            _wave.Init(new SampleToWaveProvider16(_vol));
            _wave.Play();
        }
        catch (Exception e)
        {
            Diag.Log("Audio visione: " + e.Message);
            StopAudio();
        }
    }

    void StopAudio()
    {
        try { _wave?.Stop(); } catch { }
        try { _wave?.Dispose(); } catch { }
        _wave = null; _buffer = null; _vol = null; _opus = null;
    }

    void OnAudio(byte[] data, int len, uint ts)
    {
        var op = _opus; var buf = _buffer;
        if (op == null || buf == null) return;
        try
        {
            int n = op.Decode(new ReadOnlySpan<byte>(data, 0, len), _pcm, 960, false);
            if (n <= 0) return;
            var bytes = new byte[n * 4];
            Buffer.BlockCopy(_pcm, 0, bytes, 0, bytes.Length);
            buf.AddSamples(bytes, 0, bytes.Length);
        }
        catch (Exception e) { Diag.Log("Audio visione: decodifica: " + e.Message); }
    }

    /// <summary>L'audio condiviso arriva a livello pieno ed è molto più forte delle voci: il 100% del cursore corrisponde a questo fattore.</summary>
    const float ShareLevel = 0.3f;

    void ApplyVolume() { var v = _vol; if (v != null) v.Volume = _muted ? 0f : _volume * _mainGain * ShareLevel; }

    /// <summary>Volume di questa visione, 0..2.</summary>
    public float Volume { get => _volume; set { _volume = value; ApplyVolume(); } }
    public bool Muted { get => _muted; set { _muted = value; ApplyVolume(); } }
    /// <summary>Volume generale delle cuffie, combinato con quello della visione.</summary>
    public float MainGain { get => _mainGain; set { _mainGain = value; ApplyVolume(); } }

    public void RequestKeyFrame() => _client?.RequestKeyFrame();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _cts.Cancel(); } catch { }
        Detach();
    }
}
