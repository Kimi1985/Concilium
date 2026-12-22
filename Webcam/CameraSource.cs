// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Runtime.InteropServices;
using Concilium.Mf;

namespace Concilium;

public sealed record CameraDevice(string Name, string Link);

/// <summary>Un formato nativo della webcam.</summary>
public sealed record CameraMode(int Width, int Height, double Fps, string Format, int Index)
{
    public string Key => $"{Width}x{Height}@{Fps:0}/{Format}";
    public override string ToString() => $"{Width}×{Height} · {Fps:0} fps · {Format}";
}

/// <summary>Cattura da webcam con Media Foundation (Source Reader): consegna immagini BGRA dall'alto verso il basso.</summary>
public sealed unsafe class CameraSource : IDisposable
{
    [ComImport, Guid("279a808d-aec7-40c8-9c6b-a6b492c78a66"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaSourceX
    {
        [PreserveSig] int GetEvent(uint flags, out IntPtr e);
        [PreserveSig] int BeginGetEvent(IntPtr callback, IntPtr state);
        [PreserveSig] int EndGetEvent(IntPtr result, out IntPtr e);
        [PreserveSig] int QueueEvent(int type, ref Guid ext, int hr, IntPtr value);
        [PreserveSig] int GetCharacteristics(out int c);
        [PreserveSig] int CreatePresentationDescriptor(out IntPtr pd);
        [PreserveSig] int Start(IntPtr pd, IntPtr timeFormat, IntPtr startPos);
        [PreserveSig] int Stop();
        [PreserveSig] int Pause();
        [PreserveSig] int Shutdown();
    }

    [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSourceReaderX
    {
        [PreserveSig] int GetStreamSelection(uint stream, out int selected);
        [PreserveSig] int SetStreamSelection(uint stream, int selected);
        [PreserveSig] int GetNativeMediaType(uint stream, uint index, out IMFMediaType type);
        [PreserveSig] int GetCurrentMediaType(uint stream, out IMFMediaType type);
        [PreserveSig] int SetCurrentMediaType(uint stream, IntPtr reserved, IMFMediaType type);
        [PreserveSig] int SetCurrentPosition(ref Guid timeFormat, IntPtr position);
        [PreserveSig] int ReadSample(uint stream, uint flags, out uint actualStream, out int streamFlags, out long timestamp, out IMFSample? sample);
        [PreserveSig] int Flush(uint stream);
        [PreserveSig] int GetServiceForStream(uint stream, ref Guid service, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
        [PreserveSig] int GetPresentationAttribute(uint stream, ref Guid attr, IntPtr value);
    }

    [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = false)]
    static extern void MFCreateAttributes(out IMFAttributes attrs, int initialSize);
    [DllImport("mf.dll", ExactSpelling = true, PreserveSig = false)]
    static extern void MFEnumDeviceSources(IMFAttributes attrs, out IntPtr activates, out int count);
    [DllImport("mfreadwrite.dll", ExactSpelling = true, PreserveSig = false)]
    static extern void MFCreateSourceReaderFromMediaSource([MarshalAs(UnmanagedType.IUnknown)] object source, IMFAttributes? attrs, out IMFSourceReaderX reader);
    [DllImport("ole32.dll")] static extern void CoTaskMemFree(IntPtr p);

    static readonly Guid MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE = new("c60ac5fe-252a-478f-a0ef-bc8fa5f7cad3");
    static readonly Guid VIDCAP_GUID = new("8ac3587a-4ae7-42d8-99e0-0a6013eef90f");
    static readonly Guid FRIENDLY_NAME = new("60d0e559-52f8-4fa2-bbce-acdb34a8ec01");
    static readonly Guid SYMBOLIC_LINK = new("58f0aad8-22bf-4f8a-bb3d-d2c4978c6e2f");
    static readonly Guid ENABLE_VIDEO_PROCESSING = new("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d");
    static readonly Guid DEFAULT_STRIDE = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
    static Guid IID_MediaSource = new("279a808d-aec7-40c8-9c6b-a6b492c78a66");
    static readonly Guid SubRgb32 = new("00000016-0000-0010-8000-00aa00389b71");

    const uint FirstVideo = 0xFFFFFFFC;
    const int FlagError = 0x1, FlagEnd = 0x2, FlagTypeChanged = 0x20;

    static IntPtr Vt(IntPtr o, int slot) => ((IntPtr*)*(IntPtr*)o)[slot];

    // ---------------------------------------------------------------- elenco dispositivi

    sealed record Found(string Name, string Link, IntPtr Activate);

    static List<Found> EnumerateRaw()
    {
        Mfx.Startup();
        MFCreateAttributes(out var attrs, 1);
        try
        {
            attrs.SetGUID(MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE, VIDCAP_GUID);
            MFEnumDeviceSources(attrs, out var arr, out int count);
            var list = new List<Found>();
            try
            {
                for (int i = 0; i < count; i++)
                {
                    IntPtr p = Marshal.ReadIntPtr(arr, i * IntPtr.Size);
                    string name = LF("Webcam {0}", i + 1), link = "";
                    var a = (IMFAttributes)Marshal.GetObjectForIUnknown(p);
                    try { a.GetAllocatedString(FRIENDLY_NAME, out name, out _); } catch { }
                    try { a.GetAllocatedString(SYMBOLIC_LINK, out link, out _); } catch { }
                    Marshal.ReleaseComObject(a);
                    Marshal.AddRef(p);   // lo teniamo noi; l'array resta di Windows
                    list.Add(new Found(name, link, p));
                }
            }
            finally
            {
                for (int i = 0; i < count; i++) Marshal.Release(Marshal.ReadIntPtr(arr, i * IntPtr.Size));
                CoTaskMemFree(arr);
            }
            return list;
        }
        finally { Marshal.ReleaseComObject(attrs); }
    }

    /// <summary>Le webcam collegate.</summary>
    public static List<CameraDevice> Devices()
    {
        var raw = EnumerateRaw();
        foreach (var f in raw) Marshal.Release(f.Activate);
        return raw.Select(f => new CameraDevice(f.Name, f.Link)).ToList();
    }

    static string FormatName(Guid sub)
    {
        if (sub == SubRgb32) return "RGB32";
        var b = sub.ToByteArray();
        string s = new string(new[] { (char)b[0], (char)b[1], (char)b[2], (char)b[3] });
        return s.All(c => c >= 32 && c < 127) ? s.Trim() : "?";
    }

    /// <summary>Sceglie il formato nativo più adatto a un'altezza e a un frame rate desiderati.</summary>
    public static CameraMode? Pick(IReadOnlyList<CameraMode> modes, int wantH, double wantFps)
    {
        CameraMode? best = null; double bestScore = double.MaxValue;
        foreach (var m in modes)
        {
            if (m.Format == "H264" || m.Format == "HEVC" || m.Format == "?") continue;
            double h = m.Height >= wantH ? (m.Height - wantH) / (double)wantH : 2 + (wantH - m.Height) / (double)wantH;
            double f = m.Fps >= wantFps * 0.95 ? (m.Fps - wantFps) / wantFps * 0.2 : 1 + (wantFps - m.Fps) / wantFps;
            double fmt = m.Format switch { "NV12" => 0, "MJPG" => 0.02, "YUY2" => 0.05, _ => 0.3 };
            double score = h * 2 + f + fmt;
            if (score < bestScore) { bestScore = score; best = m; }
        }
        return best;
    }

    // ---------------------------------------------------------------- cattura

    IMFMediaSourceX? _source;
    IMFSourceReaderX? _reader;
    readonly List<IMFMediaType> _native = new();
    Thread? _thread;
    volatile bool _run;
    readonly ManualResetEventSlim _ready = new(false);
    Exception? _initError;
    bool _nv12Output = true;
    int _stride, _w, _h;
    byte[] _raw = Array.Empty<byte>();
    byte[] _bgra = Array.Empty<byte>();
    bool _disposed;

    /// <summary>Immagine BGRA, dall'alto in basso. Il buffer viene riutilizzato: va copiato prima di tornare.</summary>
    public event Action<byte[], int, int>? Frame;
    public event Action<string>? Failed;
    /// <summary>Se restituisce false il quadro viene scartato subito, senza convertirlo (nessuno lo guarda né lo trasmette).</summary>
    public Func<bool>? WantFrame;

    public CameraMode? Mode { get; private set; }
    public List<CameraMode> Modes { get; } = new();
    public string DeviceName { get; private set; } = "";

    /// <summary>Apre la webcam (link vuoto o sconosciuto = la prima) con il formato adatto; blocca finché è pronta o fallisce.</summary>
    public void Start(string link, int wantH, double wantFps, string? modeKey)
    {
        _run = true;
        _thread = new Thread(() => Run(link, wantH, wantFps, modeKey)) { IsBackground = true, Name = "Webcam", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
        _ready.Wait();
        if (_initError != null) { var e = _initError; Dispose(); throw e; }
    }

    void Run(string link, int wantH, double wantFps, string? modeKey)
    {
        try { Open(link, wantH, wantFps, modeKey); }
        catch (Exception e) { _initError = e; _ready.Set(); Cleanup(); return; }
        _ready.Set();
        try { Loop(); }
        catch (Exception e) { Diag.Log("Webcam: errore nella cattura: " + e.Message); if (_run) Failed?.Invoke(e.Message); }
        Cleanup();
    }

    void Open(string link, int wantH, double wantFps, string? modeKey)
    {
        var devs = EnumerateRaw();
        if (devs.Count == 0) throw new MfException(L("Nessuna webcam trovata."));
        var dev = devs.FirstOrDefault(d => d.Link == link) ?? devs[0];
        DeviceName = dev.Name;
        try
        {
            var iid = IID_MediaSource;
            IntPtr src;
            int hr = ((delegate* unmanaged<IntPtr, Guid*, IntPtr*, int>)Vt(dev.Activate, 33))(dev.Activate, &iid, &src);   // IMFActivate::ActivateObject
            if (hr < 0) throw new MfException(LF("La webcam «{0}» non si apre (è usata da un altro programma o l'accesso è bloccato nelle impostazioni di privacy di Windows)", dev.Name), hr);
            _source = (IMFMediaSourceX)Marshal.GetObjectForIUnknown(src);
            Marshal.Release(src);
        }
        finally { foreach (var d in devs) Marshal.Release(d.Activate); }

        MFCreateAttributes(out var attrs, 1);
        attrs.SetUINT32(ENABLE_VIDEO_PROCESSING, 1);
        MFCreateSourceReaderFromMediaSource(_source, attrs, out var reader);
        Marshal.ReleaseComObject(attrs);
        _reader = reader;

        for (uint i = 0; ; i++)
        {
            int hr = reader.GetNativeMediaType(FirstVideo, i, out var mt);
            if (hr < 0) break;
            _native.Add(mt);
            try
            {
                mt.GetUINT64(Mfx.MF_MT_FRAME_SIZE, out long fs);
                mt.GetUINT64(Mfx.MF_MT_FRAME_RATE, out long fr);
                mt.GetGUID(Mfx.MF_MT_SUBTYPE, out Guid sub);
                int num = (int)(fr >> 32), den = (int)(fr & 0xFFFFFFFF);
                Modes.Add(new CameraMode((int)(fs >> 32), (int)(fs & 0xFFFFFFFF), den == 0 ? 0 : (double)num / den, FormatName(sub), (int)i));
            }
            catch { Modes.Add(new CameraMode(0, 0, 0, "?", (int)i)); }
        }
        if (Modes.Count == 0) throw new MfException(L("La webcam non espone nessun formato video."));

        var mode = (modeKey != null ? Modes.FirstOrDefault(m => m.Key == modeKey) : null) ?? Pick(Modes, wantH, wantFps) ?? Modes[0];
        Mode = mode;
        Diag.Log($"Webcam: «{DeviceName}», formato {mode} ({Modes.Count} formati disponibili)");

        int h1 = reader.SetCurrentMediaType(FirstVideo, IntPtr.Zero, _native[mode.Index]);
        if (h1 < 0) Diag.Log($"Webcam: formato nativo non accettato (0x{h1:X8}), provo comunque");

        _w = mode.Width; _h = mode.Height;
        if (!TryOutput(Mfx.MFVideoFormat_NV12, true))
            if (!TryOutput(SubRgb32, false)) throw new MfException(L("Questa webcam non offre un formato che Windows sappia convertire."));
        Diag.Log($"Webcam: uscita {(_nv12Output ? "NV12" : "RGB32")}, stride {_stride}");
    }

    bool TryOutput(Guid subtype, bool nv12)
    {
        var ot = Mfx.NewType();
        ot.SetGUID(Mfx.MF_MT_MAJOR_TYPE, Mfx.MFMediaType_Video);
        ot.SetGUID(Mfx.MF_MT_SUBTYPE, subtype);
        ot.SetUINT64(Mfx.MF_MT_FRAME_SIZE, Mfx.Pack(_w, _h));
        int hr = _reader!.SetCurrentMediaType(FirstVideo, IntPtr.Zero, ot);
        Marshal.ReleaseComObject(ot);
        if (hr < 0) { Diag.Log($"Webcam: uscita {(nv12 ? "NV12" : "RGB32")} rifiutata (0x{hr:X8})"); return false; }
        _nv12Output = nv12;
        ReadStride();
        _bgra = new byte[_w * _h * 4];
        return true;
    }

    void ReadStride()
    {
        _stride = _nv12Output ? _w : -_w * 4;
        try
        {
            if (_reader!.GetCurrentMediaType(FirstVideo, out var cur) >= 0)
            {
                try { cur.GetUINT32(DEFAULT_STRIDE, out int st); if (st != 0) _stride = st; } catch { }
                try { cur.GetUINT64(Mfx.MF_MT_FRAME_SIZE, out long fs); int w = (int)(fs >> 32), h = (int)(fs & 0xFFFFFFFF); if (w > 0 && h > 0 && (w != _w || h != _h)) { _w = w; _h = h; _bgra = new byte[_w * _h * 4]; } } catch { }
                Marshal.ReleaseComObject(cur);
            }
        }
        catch { }
    }

    void Loop()
    {
        var reader = _reader!;
        while (_run)
        {
            int hr = reader.ReadSample(FirstVideo, 0, out _, out int flags, out _, out var sample);
            if (hr < 0) { if (_run) Failed?.Invoke(LF("La webcam non risponde (0x{0}).", hr.ToString("X8"))); return; }
            if ((flags & (FlagError | FlagEnd)) != 0)
            {
                if (_run) Failed?.Invoke(L("La webcam è stata scollegata o è occupata da un altro programma."));
                return;
            }
            if ((flags & FlagTypeChanged) != 0) ReadStride();
            if (sample == null) continue;
            if (WantFrame is { } want && !want()) { Marshal.ReleaseComObject(sample); continue; }
            try
            {
                sample.ConvertToContiguousBuffer(out var buf);
                try
                {
                    buf.Lock(out IntPtr p, out _, out int len);
                    try { Convert(p, len); }
                    finally { buf.Unlock(); }
                }
                finally { Marshal.ReleaseComObject(buf); }
                Frame?.Invoke(_bgra, _w, _h);
            }
            finally { Marshal.ReleaseComObject(sample); }
        }
    }

    void Convert(IntPtr p, int len)
    {
        if (_nv12Output)
        {
            int ys = Math.Max(_w, Math.Abs(_stride));
            if (_raw.Length < len) _raw = new byte[len];
            Marshal.Copy(p, _raw, 0, len);
            int codedH = Math.Max(_h, len / (ys * 3 / 2));
            Nv12.ToBgra(_raw, ys, codedH, _w, _h, _bgra);
        }
        else
        {
            int st = Math.Abs(_stride);
            bool bottomUp = _stride < 0;
            if (len < st * _h) return;
            for (int y = 0; y < _h; y++)
            {
                int srcRow = bottomUp ? _h - 1 - y : y;
                Marshal.Copy(p + srcRow * st, _bgra, y * _w * 4, _w * 4);
            }
        }
    }

    void Cleanup()
    {
        try { foreach (var m in _native) Marshal.ReleaseComObject(m); } catch { }
        _native.Clear();
        try { if (_reader != null) Marshal.ReleaseComObject(_reader); } catch { }
        _reader = null;
        try { _source?.Shutdown(); } catch { }
        try { if (_source != null) Marshal.ReleaseComObject(_source); } catch { }
        _source = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _run = false;
        try { if (_thread != null && Thread.CurrentThread != _thread) _thread.Join(3000); } catch { }
        Cleanup();
    }
}
