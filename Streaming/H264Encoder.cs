// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Runtime.InteropServices;

namespace Concilium.Mf;

/// <summary>Codificatore H.264 di Windows (Media Foundation), impostato per bassa latenza e bitrate costante.</summary>
public sealed class H264Encoder : IDisposable
{
    IMFTransform _mft = null!;
    ICodecAPI? _codec;
    readonly int _cw, _ch, _fps, _bitrate;
    readonly long _frameDur;
    // codificatore hardware (scheda video): MFT asincrono, guidato dai suoi eventi
    bool _hw;
    IMFActivate? _activate;
    IMFMediaEventGenerator? _events;
    int _need;                       // richieste di ingresso ricevute e non ancora servite
    int _hwIn, _hwOut, _hwKeys;      // quadri dati, pacchetti ricevuti, quadri chiave riconosciuti: serve a scoprire un encoder che non produce nulla di valido

    // si usa sempre la scheda video, quando c'è (meno CPU e batteria); se qualcosa non va si torna da soli al codificatore software
    static volatile bool _hwBroken;      // un codificatore hardware ha fallito durante l'uso: per questa sessione non si riprova
    static volatile bool _hwNone;        // nessun codificatore hardware sul PC
    IMFSample? _ownOut;
    bool _mftAllocates;
    byte[]? _paramSets;
    byte[]? _readBuf;
    volatile bool _forceKey;
    bool _disposed;

    public sealed record Packet(byte[] Data, int Length, bool Key);

    /// <summary>width/height = dimensioni visibili; internamente si codifica su lati multipli di 16.</summary>
    public H264Encoder(int width, int height, int fps, int bitrate)
    {
        _cw = Nv12.Coded(width);
        _ch = Nv12.Coded(height);
        _fps = fps;
        _frameDur = 10_000_000L / fps;

        _bitrate = bitrate;
        if (!_hwBroken && !_hwNone)
        {
            try
            {
                var cands = Mfx.HardwareH264Encoders();
                if (cands.Count == 0) _hwNone = true;
                foreach (var act in cands)
                {
                    try { Init(act); break; }
                    catch { ReleaseMft(); }
                }
                foreach (var act in cands) if (!ReferenceEquals(act, _activate)) { try { Marshal.ReleaseComObject(act); } catch { } }
            }
            catch { ReleaseMft(); }
        }
        if (_mft == null) Init(null);
    }

    /// <summary>Crea e configura il codificatore: hardware se si passa un IMFActivate, altrimenti quello software di Windows.</summary>
    void Init(IMFActivate? act)
    {
        _hw = act != null;
        _need = 0; _hwIn = _hwOut = _hwKeys = 0;
        if (act != null)
        {
            act.ActivateObject(Mfx.IID_IMFTransform, out var o);
            _activate = act;
            _mft = (IMFTransform)o;
            try
            {
                // gli MFT hardware sono asincroni: vanno «sbloccati» e poi guidati dai loro eventi
                _mft.GetAttributes(out var attrs);
                attrs.SetUINT32(Mfx.MF_TRANSFORM_ASYNC_UNLOCK, 1);
                try { attrs.SetUINT32(Mfx.MF_LOW_LATENCY, 1); } catch { }
            }
            catch (Exception e) { throw new MfException("H.264 hardware: sblocco asincrono (" + e.Message + ")"); }
            _events = _mft as IMFMediaEventGenerator ?? throw new MfException("H.264 hardware: nessun generatore di eventi");
        }
        else _mft = Mfx.CreateTransform(Mfx.CLSID_CMSH264EncoderMFT, "enc");
        _codec = _mft as ICodecAPI;
        _paramSets = null;

        ApplyCodecSettings(_bitrate);

        var ot = Mfx.NewType();
        ot.SetGUID(Mfx.MF_MT_MAJOR_TYPE, Mfx.MFMediaType_Video);
        ot.SetGUID(Mfx.MF_MT_SUBTYPE, Mfx.MFVideoFormat_H264);
        ot.SetUINT32(Mfx.MF_MT_AVG_BITRATE, _bitrate);
        ot.SetUINT64(Mfx.MF_MT_FRAME_SIZE, Mfx.Pack(_cw, _ch));
        ot.SetUINT64(Mfx.MF_MT_FRAME_RATE, Mfx.Pack(_fps, 1));
        ot.SetUINT64(Mfx.MF_MT_PIXEL_ASPECT_RATIO, Mfx.Pack(1, 1));
        ot.SetUINT32(Mfx.MF_MT_INTERLACE_MODE, Mfx.InterlaceProgressive);
        ot.SetUINT32(Mfx.MF_MT_MPEG2_PROFILE, Mfx.ProfileMain);
        Step("SetOutputType", () => _mft.SetOutputType(0, ot, _MFT_SET_TYPE_FLAGS.None));

        var it = Mfx.NewType();
        it.SetGUID(Mfx.MF_MT_MAJOR_TYPE, Mfx.MFMediaType_Video);
        it.SetGUID(Mfx.MF_MT_SUBTYPE, Mfx.MFVideoFormat_NV12);
        it.SetUINT64(Mfx.MF_MT_FRAME_SIZE, Mfx.Pack(_cw, _ch));
        it.SetUINT64(Mfx.MF_MT_FRAME_RATE, Mfx.Pack(_fps, 1));
        it.SetUINT64(Mfx.MF_MT_PIXEL_ASPECT_RATIO, Mfx.Pack(1, 1));
        it.SetUINT32(Mfx.MF_MT_INTERLACE_MODE, Mfx.InterlaceProgressive);
        Step("SetInputType", () => _mft.SetInputType(0, it, _MFT_SET_TYPE_FLAGS.None));

        ApplyCodecSettings(_bitrate);

        // SPS/PPS dal tipo di uscita, se l'encoder li espone
        try
        {
            _mft.GetOutputCurrentType(0, out var cur);
            cur.GetBlobSize(Mfx.MF_MT_MPEG_SEQUENCE_HEADER, out int n);
            var blob = new byte[n];
            cur.GetBlob(Mfx.MF_MT_MPEG_SEQUENCE_HEADER, blob, n, out _);
            var ps = H264Nal.ExtractParameterSets(blob, blob.Length);
            if (ps != null) _paramSets = ps;
        }
        catch { }   // non tutti gli encoder espongono SPS/PPS nel tipo: arrivano comunque nel flusso

        _mft.GetOutputStreamInfo(0, out var osi);
        _mftAllocates = (osi.dwFlags & (_MFT_OUTPUT_STREAM_INFO_FLAGS.MFT_OUTPUT_STREAM_PROVIDES_SAMPLES |
                                         _MFT_OUTPUT_STREAM_INFO_FLAGS.MFT_OUTPUT_STREAM_CAN_PROVIDE_SAMPLES)) != 0;
        _ownOut = null;
        if (!_mftAllocates) _ownOut = Mfx.NewEmptySample(Math.Max(osi.cbSize, 1 << 20));

        Msg(MFT_MESSAGE_TYPE.MFT_MESSAGE_NOTIFY_BEGIN_STREAMING);
        Msg(MFT_MESSAGE_TYPE.MFT_MESSAGE_NOTIFY_START_OF_STREAM);

        if (_hw)
        {
            // un encoder hardware vivo, appena avviato, chiede subito dei quadri
            var dummy = new List<Packet>();
            if (!Pump(dummy, () => _need > 0, 1500)) throw new MfException("H.264 hardware: non chiede quadri");
        }
    }

    void ReleaseMft()
    {
        try { if (_mft != null) Marshal.ReleaseComObject(_mft); } catch { }
        try { if (_ownOut != null) Marshal.ReleaseComObject(_ownOut); } catch { }
        _ownOut = null;
        try { _activate?.ShutdownObject(); } catch { }
        try { if (_activate != null) Marshal.ReleaseComObject(_activate); } catch { }
        _mft = null!; _codec = null; _events = null; _activate = null; _hw = false;
    }

    // ---- codificatore hardware: eventi

    /// <summary>Legge gli eventi dell'encoder hardware (richiesta d'ingresso, uscita pronta) finché la condizione è vera o scade il tempo.</summary>
    bool Pump(List<Packet> result, Func<bool> until, int waitMs)
    {
        var ev = _events!;
        long end = Environment.TickCount64 + waitMs;
        while (true)
        {
            while (true)
            {
                int hr = ev.GetEvent(1 /*MF_EVENT_FLAG_NO_WAIT*/, out var e);
                if (hr == Mfx.MF_E_NO_EVENTS_AVAILABLE) break;
                if (hr < 0 || e == null) throw new MfException("H.264 hardware: lettura eventi", hr);
                try
                {
                    e.GetEventType(out int type);
                    if (type == Mfx.METransformNeedInput) _need++;
                    else if (type == Mfx.METransformHaveOutput) ReadOutput(result);
                    else if (type == Mfx.MEError) { e.GetStatus(out int st); throw new MfException("H.264 hardware: errore", st); }
                }
                finally { Marshal.ReleaseComObject(e); }
            }
            if (until()) return true;
            if (Environment.TickCount64 >= end) return false;
            Thread.Sleep(1);
        }
    }

    // i messaggi di avvio sono facoltativi: alcuni MFT rispondono E_FAIL ma funzionano lo stesso
    void Msg(MFT_MESSAGE_TYPE m)
    {
        try { _mft.ProcessMessage(m, IntPtr.Zero); }
        catch (COMException) { }
    }

    void Step(string name, Action a)
    {
        try { a(); }
        catch (COMException e) { throw new MfException($"H.264 encoder: {name} rejected", e.HResult); }
    }

    void ApplyCodecSettings(int bitrate)
    {
        if (_codec == null) return;
        // ogni impostazione può essere rifiutata a seconda del momento: si ignora l'errore (la funzione viene richiamata anche dopo i tipi)
        Mfx.SetBool(_codec, Mfx.CODECAPI_AVLowLatencyMode, true);
        Mfx.SetBool(_codec, Mfx.CODECAPI_AVEncCommonLowLatency, true);
        Mfx.SetUInt(_codec, Mfx.CODECAPI_AVEncCommonRateControlMode, Mfx.RateControlCbr);
        Mfx.SetUInt(_codec, Mfx.CODECAPI_AVEncCommonMeanBitRate, (uint)bitrate);
        Mfx.SetUInt(_codec, Mfx.CODECAPI_AVEncMPVDefaultBPictureCount, 0);
        Mfx.SetUInt(_codec, Mfx.CODECAPI_AVEncMPVGOPSize, (uint)(_fps * 2));
        Mfx.SetUInt(_codec, Mfx.CODECAPI_AVEncCommonQualityVsSpeed, 30);
    }

    /// <summary>Il prossimo quadro codificato sarà un quadro chiave.</summary>
    public void ForceKeyFrame() => _forceKey = true;

    /// <summary>nv12 = frame di dimensione Nv12.BufferSize. Restituisce zero o più pacchetti.</summary>
    public List<Packet> Encode(byte[] nv12, long timeHns)
    {
        if (_hw)
        {
            try { return EncodeHw(nv12, timeHns); }
            catch
            {
                // l'encoder hardware non va: da qui in poi si usa quello software (e per questa sessione non si riprova)
                _hwBroken = true;
                try { _mft.ProcessMessage(MFT_MESSAGE_TYPE.MFT_MESSAGE_NOTIFY_END_STREAMING, IntPtr.Zero); } catch { }
                ReleaseMft();
                Init(null);
                _forceKey = true;
            }
        }
        return EncodeSw(nv12, timeHns);
    }

    void ApplyForceKey()
    {
        if (!_forceKey) return;
        _forceKey = false;
        if (_codec != null) Mfx.SetUInt(_codec, Mfx.CODECAPI_AVEncVideoForceKeyFrame, 1);
    }

    List<Packet> EncodeHw(byte[] nv12, long timeHns)
    {
        ApplyForceKey();
        var result = new List<Packet>(2);
        Pump(result, () => true, 0);                                   // uscite arrivate in ritardo
        if (_need == 0 && !Pump(result, () => _need > 0, 500)) throw new MfException("H.264 hardware: nessuna richiesta di ingresso");
        var sample = Mfx.NewSample(nv12, _cw * _ch * 3 / 2, timeHns, _frameDur);
        try { _mft.ProcessInput(0, sample, 0); }
        catch (COMException e) { throw new MfException("H.264 hardware: ProcessInput", e.HResult); }
        finally { Marshal.ReleaseComObject(sample); }
        _need--;
        _hwIn++;
        int before = result.Count;
        Pump(result, () => result.Count > before, 40);                // a bassa latenza l'uscita arriva in pochi ms; se tarda, esce al giro dopo
        foreach (var p in result) { _hwOut++; if (p.Key) _hwKeys++; }
        if (_hwIn >= 45 && (_hwOut == 0 || _hwKeys == 0)) throw new MfException("H.264 hardware: nessun quadro valido prodotto");
        return result;
    }

    List<Packet> EncodeSw(byte[] nv12, long timeHns)
    {
        ApplyForceKey();

        int size = _cw * _ch * 3 / 2;
        var sample = Mfx.NewSample(nv12, size, timeHns, _frameDur);
        var result = new List<Packet>(2);
        try
        {
            try { _mft.ProcessInput(0, sample, 0); }
            catch (COMException e) when (e.HResult == Mfx.MF_E_NOTACCEPTING)
            {
                Drain(result);
                _mft.ProcessInput(0, sample, 0);
            }
            catch (COMException e) { throw new MfException("H.264 encoder: ProcessInput", e.HResult); }
        }
        finally { Marshal.ReleaseComObject(sample); }

        Drain(result);
        return result;
    }

    void Drain(List<Packet> result)
    {
        while (ReadOutput(result)) { }
    }

    /// <summary>Una lettura di uscita. false = non c'è altro da leggere (serve altro ingresso).</summary>
    bool ReadOutput(List<Packet> result)
    {
        var ob = new MFT_OUTPUT_DATA_BUFFER[1];
        ob[0].dwStreamID = 0;
        ob[0].pSample = _mftAllocates ? null! : _ownOut!;
        ob[0].dwStatus = _MFT_OUTPUT_DATA_BUFFER_FLAGS.None;
        ob[0].pEvents = null!;

        int hr = _mft.ProcessOutput(_MFT_PROCESS_OUTPUT_FLAGS.None, 1, ob, out _);
        if (hr == Mfx.MF_E_TRANSFORM_NEED_MORE_INPUT) return false;
        if (hr == Mfx.MF_E_TRANSFORM_STREAM_CHANGE) { if (_hw) throw new MfException("H.264 hardware: cambio di formato in uscita", hr); return false; }
        if (hr < 0) throw new MfException("H.264 encoder: ProcessOutput", hr);

        var smp = ob[0].pSample;
        if (smp == null) return false;
        try
        {
            var raw = Mfx.ReadSample(smp, ref _readBuf, out int len);
            if (len > 0)
            {
                var data = new byte[len];
                Buffer.BlockCopy(raw, 0, data, 0, len);

                var ps = H264Nal.ExtractParameterSets(data, len);
                if (ps != null) _paramSets = ps;
                bool key = H264Nal.HasType(data, len, H264Nal.Idr);
                if (key) data = H264Nal.EnsureParameterSets(data, len, _paramSets, out len);
                result.Add(new Packet(data, len, key));
            }
        }
        finally
        {
            if (_mftAllocates) Marshal.ReleaseComObject(smp);
            else Mfx.ResetSample(smp);
            if (ob[0].pEvents != null) Marshal.ReleaseComObject(ob[0].pEvents);
        }
        return true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _mft.ProcessMessage(MFT_MESSAGE_TYPE.MFT_MESSAGE_NOTIFY_END_STREAMING, IntPtr.Zero); } catch { }
        ReleaseMft();
    }
}
