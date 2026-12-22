// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Runtime.InteropServices;

namespace Concilium.Mf;

/// <summary>Decodificatore H.264 di Windows (Media Foundation): da flusso H.264 a immagine BGRA.</summary>
public sealed class H264Decoder : IDisposable
{
    readonly IMFTransform _mft;
    readonly ICodecAPI? _codec;
    readonly int _w, _h, _cw, _ch;
    IMFSample? _ownOut;
    bool _mftAllocates;
    byte[]? _nv12;
    long _t;
    bool _disposed;
    readonly object _gate = new();   // decodifica, flush e chiusura non si sovrappongono mai: rilasciare l'MFT mentre lavora manda in crash il programma

    /// <summary>Ultima immagine decodificata: BGRA, Width x Height x 4.</summary>
    public byte[] Bgra { get; }
    public int Width => _w;
    public int Height => _h;

    public H264Decoder(int width, int height)
    {
        _w = width;
        _h = height;
        _cw = Nv12.Coded(width);
        _ch = Nv12.Coded(height);
        Bgra = new byte[width * height * 4];

        _mft = Mfx.CreateTransform(Mfx.CLSID_CMSH264DecoderMFT, "dec");
        _codec = _mft as ICodecAPI;
        Diag.Log($"Decoder: creato, {_cw}x{_ch}");

        try { _mft.GetAttributes(out var attrs); attrs.SetUINT32(Mfx.MF_LOW_LATENCY, 1); }
        catch (Exception e) { Diag.Log("Decoder: MF_LOW_LATENCY non impostato (" + e.Message + ")"); }
        if (_codec != null) Mfx.SetBool(_codec, Mfx.CODECAPI_AVLowLatencyMode, true);

        var it = Mfx.NewType();
        it.SetGUID(Mfx.MF_MT_MAJOR_TYPE, Mfx.MFMediaType_Video);
        it.SetGUID(Mfx.MF_MT_SUBTYPE, Mfx.MFVideoFormat_H264);
        it.SetUINT64(Mfx.MF_MT_FRAME_SIZE, Mfx.Pack(_cw, _ch));
        it.SetUINT32(Mfx.MF_MT_INTERLACE_MODE, Mfx.InterlaceProgressive);
        try { _mft.SetInputType(0, it, _MFT_SET_TYPE_FLAGS.None); }
        catch (COMException e) { throw new MfException("H.264 decoder: SetInputType rejected", e.HResult); }

        SelectOutputType();

        Msg(MFT_MESSAGE_TYPE.MFT_MESSAGE_NOTIFY_BEGIN_STREAMING);
        Msg(MFT_MESSAGE_TYPE.MFT_MESSAGE_NOTIFY_START_OF_STREAM);
    }

    // i messaggi di avvio sono facoltativi: alcuni MFT rispondono E_FAIL ma funzionano lo stesso
    void Msg(MFT_MESSAGE_TYPE m)
    {
        try { _mft.ProcessMessage(m, IntPtr.Zero); }
        catch (COMException e) { Diag.Log($"Decoder: messaggio {m} ignorato (0x{e.HResult:X8})"); }
    }

    void SelectOutputType()
    {
        for (int i = 0; ; i++)
        {
            IMFMediaType t;
            try { _mft.GetOutputAvailableType(0, i, out t); }
            catch (COMException) { break; }   // MF_E_NO_MORE_TYPES

            t.GetGUID(Mfx.MF_MT_SUBTYPE, out Guid sub);
            if (sub != Mfx.MFVideoFormat_NV12) continue;
            try { _mft.SetOutputType(0, t, _MFT_SET_TYPE_FLAGS.None); }
            catch (COMException e) { throw new MfException("H.264 decoder: SetOutputType rejected", e.HResult); }

            _mft.GetOutputStreamInfo(0, out var osi);
            _mftAllocates = (osi.dwFlags & (_MFT_OUTPUT_STREAM_INFO_FLAGS.MFT_OUTPUT_STREAM_PROVIDES_SAMPLES |
                                             _MFT_OUTPUT_STREAM_INFO_FLAGS.MFT_OUTPUT_STREAM_CAN_PROVIDE_SAMPLES)) != 0;
            if (_ownOut != null) { Marshal.ReleaseComObject(_ownOut); _ownOut = null; }
            if (!_mftAllocates) _ownOut = Mfx.NewEmptySample(Math.Max(osi.cbSize, _cw * _ch * 3 / 2));
            Diag.Log($"Decoder: uscita NV12 scelta, cbSize={osi.cbSize} alloca={_mftAllocates}");
            return;
        }
        throw new MfException("H.264 decoder: no NV12 output format available");
    }

    /// <summary>Decodifica un quadro. Restituisce true se è disponibile una nuova immagine in Bgra.</summary>
    public bool Decode(byte[] data, int len)
    {
        lock (_gate)
        {
            if (_disposed) return false;
            return DecodeLocked(data, len);
        }
    }

    bool DecodeLocked(byte[] data, int len)
    {
        var sample = Mfx.NewSample(data, len, _t, 333_333);
        _t += 333_333;
        bool got = false;
        int outLen = 0;
        try
        {
            try { _mft.ProcessInput(0, sample, 0); }
            catch (COMException e) when (e.HResult == Mfx.MF_E_NOTACCEPTING)
            {
                got |= Drain(ref outLen);
                _mft.ProcessInput(0, sample, 0);
            }
            catch (COMException e) { throw new MfException("H.264 decoder: ProcessInput", e.HResult); }
        }
        finally { Marshal.ReleaseComObject(sample); }

        got |= Drain(ref outLen);
        if (got && _nv12 != null)
        {
            int stride = outLen / (_ch * 3 / 2);
            if (stride < _w) throw new MfException($"H.264 decoder: unexpected output of {outLen} bytes");
            Nv12.ToBgra(_nv12, stride, _ch, _w, _h, Bgra);
        }
        return got;
    }

    bool Drain(ref int outLen)
    {
        bool got = false;
        while (true)
        {
            var ob = new MFT_OUTPUT_DATA_BUFFER[1];
            ob[0].dwStreamID = 0;
            ob[0].pSample = _mftAllocates ? null! : _ownOut!;
            ob[0].dwStatus = _MFT_OUTPUT_DATA_BUFFER_FLAGS.None;
            ob[0].pEvents = null!;

            int hr = _mft.ProcessOutput(_MFT_PROCESS_OUTPUT_FLAGS.None, 1, ob, out _);
            if (hr == Mfx.MF_E_TRANSFORM_NEED_MORE_INPUT) return got;
            if (hr == Mfx.MF_E_TRANSFORM_STREAM_CHANGE) { SelectOutputType(); continue; }
            if (hr < 0) throw new MfException("H.264 decoder: ProcessOutput", hr);

            var smp = ob[0].pSample;
            if (smp == null) return got;
            try
            {
                var raw = Mfx.ReadSample(smp, ref _nv12, out int len);
                outLen = len;
                got = true;
            }
            finally
            {
                if (_mftAllocates) Marshal.ReleaseComObject(smp);
                else Mfx.ResetSample(smp);
                if (ob[0].pEvents != null) Marshal.ReleaseComObject(ob[0].pEvents);
            }
        }
    }

    /// <summary>Dopo un errore: butta via lo stato interno e riparte dal prossimo quadro chiave.</summary>
    public void Flush()
    {
        lock (_gate)
        {
            if (_disposed) return;
            try { _mft.ProcessMessage(MFT_MESSAGE_TYPE.MFT_MESSAGE_COMMAND_FLUSH, IntPtr.Zero); } catch { }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            try { _mft.ProcessMessage(MFT_MESSAGE_TYPE.MFT_MESSAGE_NOTIFY_END_STREAMING, IntPtr.Zero); } catch { }
            try { if (_ownOut != null) Marshal.ReleaseComObject(_ownOut); } catch { }
            try { Marshal.ReleaseComObject(_mft); } catch { }
        }
    }
}
