// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Runtime.InteropServices;

namespace Concilium.Mf;

public sealed class MfException : Exception
{
    public int Hr { get; }
    public MfException(string what, int hr) : base($"{what} (Windows 0x{hr:X8})") => Hr = hr;
    public MfException(string message) : base(message) { }
}

/// <summary>Interfaccia ICodecAPI: impostazioni avanzate dei codec (bitrate, bassa latenza, quadro chiave...). Ordine dei metodi da strmif.h.</summary>
[ComImport, Guid("901db4c7-31ce-41a2-85dc-8fa0bf41b8da"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ICodecAPI
{
    [PreserveSig] int IsSupported(ref Guid api);
    [PreserveSig] int IsModifiable(ref Guid api);
    [PreserveSig] int GetParameterRange(ref Guid api, IntPtr valueMin, IntPtr valueMax, IntPtr steppingDelta);
    [PreserveSig] int GetParameterValues(ref Guid api, out IntPtr values, out uint valuesCount);
    [PreserveSig] int GetDefaultValue(ref Guid api, IntPtr value);
    [PreserveSig] int GetValue(ref Guid api, IntPtr value);
    [PreserveSig] int SetValue(ref Guid api, IntPtr value);   // VARIANT*
}

/// <summary>Costanti e funzioni di Media Foundation. Tutti i GUID sono stati confrontati con le intestazioni ufficiali di Windows.</summary>
public static class Mfx
{
    public static readonly Guid MF_MT_MAJOR_TYPE = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    public static readonly Guid MF_MT_SUBTYPE = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    public static readonly Guid MFMediaType_Video = new("73646976-0000-0010-8000-00aa00389b71");
    public static readonly Guid MFVideoFormat_H264 = new("34363248-0000-0010-8000-00aa00389b71");
    public static readonly Guid MFVideoFormat_NV12 = new("3231564e-0000-0010-8000-00aa00389b71");
    public static readonly Guid MF_MT_FRAME_SIZE = new("1652c33d-d6b2-4012-b834-72030849a37d");
    public static readonly Guid MF_MT_FRAME_RATE = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
    public static readonly Guid MF_MT_PIXEL_ASPECT_RATIO = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
    public static readonly Guid MF_MT_INTERLACE_MODE = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
    public static readonly Guid MF_MT_AVG_BITRATE = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
    public static readonly Guid MF_MT_MPEG2_PROFILE = new("ad76a80b-2d5c-4e0b-b375-64e520137036");
    public static readonly Guid MF_MT_MPEG_SEQUENCE_HEADER = new("3c036de7-3ad0-4c9e-9216-ee6d6ac21cb3");
    public static readonly Guid MF_LOW_LATENCY = new("9c27891a-ed7a-40e1-88e8-b22727a024ee");

    public static readonly Guid CLSID_CMSH264EncoderMFT = new("6ca50344-051a-4ded-9779-a43305165e35");
    public static readonly Guid CLSID_CMSH264DecoderMFT = new("62ce7e72-4c71-4d20-b15d-452831a87d9d");

    public static readonly Guid CODECAPI_AVEncCommonRateControlMode = new("1c0608e9-370c-4710-8a58-cb6181c42423");
    public static readonly Guid CODECAPI_AVEncCommonMeanBitRate = new("f7222374-2144-4815-b550-a37f8e12ee52");
    public static readonly Guid CODECAPI_AVEncCommonLowLatency = new("9d3ecd55-89e8-490a-970a-0c9548d5a56e");
    public static readonly Guid CODECAPI_AVEncCommonQualityVsSpeed = new("98332df8-03cd-476b-89fa-3f9e442dec9f");
    public static readonly Guid CODECAPI_AVLowLatencyMode = new("9c27891a-ed7a-40e1-88e8-b22727a024ee");
    public static readonly Guid CODECAPI_AVEncMPVGOPSize = new("95f31b26-95a4-41aa-9303-246a7fc6eef1");
    public static readonly Guid CODECAPI_AVEncMPVDefaultBPictureCount = new("8d390aac-dc5c-4200-b57f-814d04babab2");
    public static readonly Guid CODECAPI_AVEncVideoForceKeyFrame = new("398c1b98-8353-475a-9ef2-8f265d260345");

    public const int MF_VERSION = (0x2 << 16) | 0x70;
    public const int InterlaceProgressive = 2;
    public const int ProfileMain = 77;
    public const int RateControlCbr = 0;

    public const int MF_E_TRANSFORM_NEED_MORE_INPUT = unchecked((int)0xC00D6D72);
    public const int MF_E_TRANSFORM_STREAM_CHANGE = unchecked((int)0xC00D6D61);
    public const int MF_E_NOTACCEPTING = unchecked((int)0xC00D36B5);
    public const int REGDB_E_CLASSNOTREG = unchecked((int)0x80040154);

    [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = false)]
    static extern void MFStartup(int version, int flags);

    [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = false)]
    static extern void MFCreateMediaType(out IMFMediaType type);

    [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = false)]
    static extern void MFCreateSample(out IMFSample sample);

    [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = false)]
    static extern void MFCreateMemoryBuffer(int maxLength, out IMFMediaBuffer buffer);

    static readonly object StartLock = new();
    static bool _started;

    public static void Startup()
    {
        lock (StartLock)
        {
            if (_started) return;
            try { MFStartup(MF_VERSION, 0); }
            catch (DllNotFoundException) { throw new MfException(L("Media Foundation non è presente su questo Windows (edizione 'N'? serve il Media Feature Pack).")); }
            _started = true;
        }
    }

    public static long Pack(int hi, int lo) => ((long)(uint)hi << 32) | (uint)lo;

    public static IMFMediaType NewType() { MFCreateMediaType(out var t); return t; }

    public static IMFSample NewSample(byte[]? data, int length, long timeHns, long durationHns)
    {
        MFCreateSample(out var s);
        MFCreateMemoryBuffer(Math.Max(length, 16), out var b);
        if (data != null)
        {
            b.Lock(out IntPtr p, out _, out _);
            Marshal.Copy(data, 0, p, length);
            b.Unlock();
            b.SetCurrentLength(length);
        }
        s.AddBuffer(b);
        Marshal.ReleaseComObject(b);
        if (timeHns >= 0) s.SetSampleTime(timeHns);
        if (durationHns > 0) s.SetSampleDuration(durationHns);
        return s;
    }

    /// <summary>Un campione vuoto con un buffer di capienza data (per le uscite che le alloca chi chiama).</summary>
    public static IMFSample NewEmptySample(int capacity)
    {
        MFCreateSample(out var s);
        MFCreateMemoryBuffer(Math.Max(capacity, 1 << 16), out var b);
        s.AddBuffer(b);
        Marshal.ReleaseComObject(b);
        return s;
    }

    /// <summary>Copia in un array il contenuto di un campione.</summary>
    public static byte[] ReadSample(IMFSample s, ref byte[]? reuse, out int length)
    {
        s.ConvertToContiguousBuffer(out var cb);
        try
        {
            cb.Lock(out IntPtr p, out _, out int len);
            try
            {
                if (reuse == null || reuse.Length < len) reuse = new byte[len];
                Marshal.Copy(p, reuse, 0, len);
                length = len;
                return reuse;
            }
            finally { cb.Unlock(); }
        }
        finally { Marshal.ReleaseComObject(cb); }
    }

    /// <summary>Svuota il campione di uscita (per riusarlo).</summary>
    public static void ResetSample(IMFSample s)
    {
        s.GetBufferByIndex(0, out var b);
        try { b.SetCurrentLength(0); } finally { Marshal.ReleaseComObject(b); }
    }

    // ---- ICodecAPI: valori VARIANT scritti a mano (24 byte su x64: tipo a offset 0, valore a offset 8)

    public static int SetUInt(ICodecAPI codec, Guid api, uint value) => SetVariant(codec, api, 19 /*VT_UI4*/, unchecked((int)value));

    public static int SetBool(ICodecAPI codec, Guid api, bool value) => SetVariant(codec, api, 11 /*VT_BOOL*/, value ? 0xFFFF : 0);

    static int SetVariant(ICodecAPI codec, Guid api, short vt, int value)
    {
        IntPtr p = Marshal.AllocHGlobal(32);
        try
        {
            for (int i = 0; i < 32; i += 8) Marshal.WriteInt64(p, i, 0);
            Marshal.WriteInt16(p, 0, vt);
            Marshal.WriteInt32(p, 8, value);
            return codec.SetValue(ref api, p);
        }
        finally { Marshal.FreeHGlobal(p); }
    }

    // ---- codificatori hardware (scheda video): si elencano con MFTEnumEx e si usano come MFT asincroni
    public static readonly Guid MFT_CATEGORY_VIDEO_ENCODER = new("f79eac7d-e545-4387-bdee-d647d7bde42a");
    public static readonly Guid IID_IMFTransform = new("bf94c121-5b05-4e6f-8000-ba598961414d");
    public static readonly Guid MF_TRANSFORM_ASYNC_UNLOCK = new("e5666d6b-3422-4eb6-a421-da7db1f8e207");
    public const int METransformNeedInput = 601, METransformHaveOutput = 602, MEError = 1;
    public const int MF_E_NO_EVENTS_AVAILABLE = unchecked((int)0xC00D3E80);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    static extern int MFTEnumEx(Guid category, uint flags, IntPtr inputType, ref MFT_REGISTER_TYPE_INFO outputType, out IntPtr activates, out uint count);

    /// <summary>I codificatori H.264 hardware presenti (Quick Sync, NVENC, AMD...), dal migliore. Vuoto se non ce ne sono.</summary>
    public static List<IMFActivate> HardwareH264Encoders()
    {
        Startup();
        var list = new List<IMFActivate>();
        var outType = new MFT_REGISTER_TYPE_INFO { guidMajorType = MFMediaType_Video, guidSubtype = MFVideoFormat_H264 };
        int hr = MFTEnumEx(MFT_CATEGORY_VIDEO_ENCODER, 0x4 /*HARDWARE*/ | 0x40 /*SORTANDFILTER*/, IntPtr.Zero, ref outType, out IntPtr arr, out uint n);
        if (hr < 0 || arr == IntPtr.Zero) return list;
        try
        {
            for (int i = 0; i < n; i++)
            {
                IntPtr p = Marshal.ReadIntPtr(arr, i * IntPtr.Size);
                if (p == IntPtr.Zero) continue;
                try { list.Add((IMFActivate)Marshal.GetObjectForIUnknown(p)); } catch { }
                Marshal.Release(p);
            }
        }
        finally { Marshal.FreeCoTaskMem(arr); }
        return list;
    }

    public static IMFTransform CreateTransform(Guid clsid, string name)
    {
        Startup();
        try
        {
            var t = Type.GetTypeFromCLSID(clsid, true)!;
            return (IMFTransform)Activator.CreateInstance(t)!;
        }
        catch (COMException e) when (e.HResult == REGDB_E_CLASSNOTREG)
        {
            throw new MfException(name == "dec" ? L("Il decodificatore H.264 di Windows non è installato (edizione 'N' di Windows? serve il Media Feature Pack).") : L("Il codificatore H.264 di Windows non è installato (edizione 'N' di Windows? serve il Media Feature Pack)."));
        }
    }
}
