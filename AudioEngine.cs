// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using Concentus;
using Concentus.Enums;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Concilium;

/// <summary>Cattura dal microfono, codifica Opus, invia; riceve, decodifica, mixa e riproduce.</summary>
public sealed class AudioEngine : IDisposable
{
    const int Rate = 48000;
    const int Frame = 960;          // 20 ms

    sealed class Voice
    {
        public required IOpusDecoder Decoder;
        public required BufferedWaveProvider Buffer;
        public required ISampleProvider Source;   // = Vol, è ciò che sta nel mixer
        public required VolumeSampleProvider Vol;
        public long LastAudio;
        public long LastWhisper;
        public readonly short[] Pcm = new short[Frame * 6];
        public readonly byte[] Bytes = new byte[Frame * 6 * 2];
    }

    readonly RoomNet _net;
    readonly object _devLock = new();
    readonly Dictionary<uint, Voice> _voices = new();
    readonly MixingSampleProvider _mixer;
    readonly VolumeSampleProvider _outVol;
    readonly MixingSampleProvider _final;   // volume + segnali che devono sentirsi anche con l'audio muto
    long _lastMute;
    readonly IOpusEncoder _enc;
    readonly NoiseSuppressor _ns = new();
    readonly float[] _acc = new float[Frame];
    readonly short[] _pcm = new short[Frame];
    readonly byte[] _packet = new byte[1275];
    readonly byte[] _cushion = new byte[Rate / 1000 * 40 * 2];   // 40 ms di silenzio come margine anti-jitter
    int _accCount, _hang;
    long _lastJoin, _lastLeave;
    // volume/muto per persona (solo per te): valgono per tutta la sessione, anche cambiando stanza (il motore audio si ricrea a ogni ingresso)
    static readonly Dictionary<uint, (float Vol, bool Mute)> _personal = new();
    static readonly object _personalLock = new();
    public static event Action? PersonalChanged;
    public static void LoadPersonal(Dictionary<string, PersonalAudio>? src)
    {
        if (src == null) return;
        lock (_personalLock)
            foreach (var kv in src)
                if (uint.TryParse(kv.Key, out var k)) _personal[k] = (Math.Clamp(kv.Value.Vol, 0, 200) / 100f, kv.Value.Mute);
    }
    public static Dictionary<string, PersonalAudio> SnapshotPersonal()
    {
        var d = new Dictionary<string, PersonalAudio>();
        lock (_personalLock)
            foreach (var kv in _personal)
                if (kv.Value.Mute || Math.Abs(kv.Value.Vol - 1f) > 0.004f)
                    d[kv.Key.ToString()] = new PersonalAudio { Vol = (int)Math.Round(kv.Value.Vol * 100), Mute = kv.Value.Mute };
        return d;
    }
    volatile float _threshold = 0.00794f;   // -42 dB
    volatile float _micLevelDb = -90f;
    int _kbps = 32, _curKbps = 32;
    readonly long _quietUntil = Environment.TickCount64 + 2500;   // all'ingresso non suono per ognuno dei presenti
    volatile bool _selfSpeaking;
    WaveInEvent? _in;
    WaveOutEvent? _out;
    volatile bool _micMuted, _noiseCancel;
    float _micGain = 1f;
    bool _outMuted;
    float _outGain = 1f;

    public AudioEngine(RoomNet net)
    {
        _net = net;
        _mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(Rate, 1)) { ReadFully = true };
        _outVol = new VolumeSampleProvider(_mixer);
        _final = new MixingSampleProvider(_mixer.WaveFormat) { ReadFully = true };
        _final.AddMixerInput(_outVol);
        _enc = OpusCodecFactory.CreateEncoder(Rate, 1, OpusApplication.OPUS_APPLICATION_VOIP);
        _enc.Bitrate = 32000;

        _net.PeerJoined += AddVoice;
        _net.PeerLeft += RemoveVoice;
        _net.AudioReceived += OnAudio;
        _net.WhisperReceived += OnWhisper;
    }

    // ---------------------------------------------------------------- controlli

    public bool MicMuted { get => _micMuted; set => _micMuted = value; }
    public bool SelfSpeaking => _selfSpeaking;

    /// <summary>Livello del microfono in dB (dopo l'eventuale cancellazione rumore, prima del volume): è ciò che si confronta con la soglia.</summary>
    public float MicLevelDb => _micLevelDb;

    /// <summary>Soglia voce in dB, da -70 a -20.</summary>
    public float ThresholdDb { set => _threshold = (float)Math.Pow(10.0, value / 20.0); }

    /// <summary>0 bassa, 1 media, 2 alta.</summary>
    public int NoiseStrength { set => _ns.Strength = value; }

    /// <summary>Qualità audio inviato, in kbit/s.</summary>
    public int Kbps { set => _kbps = Math.Clamp(value, 8, 64); }

    volatile float _notifyGain = 1f;
    /// <summary>Volume unico di tutti i segnali (avvisi, ingresso/uscita, muto): 0 = nessun suono.</summary>
    public float NotifyGain { set => _notifyGain = Math.Clamp(value, 0f, 2f); }
    /// <summary>Segnale breve che accompagna gli avvisi sullo schermo (volume proprio, 0 = nessun suono).</summary>
    public void PlayNotify()
    {
        float gain = _notifyGain;
        if (gain <= 0.001f) return;
        _mixer.AddMixerInput(new ToneSource(_mixer.WaveFormat, new (float, int)[] { (784f, 80), (1047f, 120) }, 0.22f * gain / Boost));
    }

    public void SetPersonal(uint key, float vol, bool mute)
    {
        lock (_voices)
        {
            lock (_personalLock) _personal[key] = (vol, mute);
            if (_voices.TryGetValue(key, out var v)) v.Vol.Volume = mute ? 0f : vol;
        }
        PersonalChanged?.Invoke();
    }

    public (float Vol, bool Mute) GetPersonal(uint key)
    {
        lock (_personalLock) return _personal.TryGetValue(key, out var p) ? p : (1f, false);
    }

    public bool IsSpeaking(uint key)
    {
        Voice? v;
        lock (_voices) _voices.TryGetValue(key, out v);
        return v != null && Environment.TickCount64 - v.LastAudio < 400;
    }

    void OnWhisper(uint key)
    {
        Voice? v;
        lock (_voices) _voices.TryGetValue(key, out v);
        if (v != null) v.LastWhisper = Environment.TickCount64;
    }

    /// <summary>Qualcuno ti sta sussurrando (solo a te).</summary>
    public bool IsWhisperingToMe(uint key)
    {
        Voice? v;
        lock (_voices) _voices.TryGetValue(key, out v);
        return v != null && Environment.TickCount64 - v.LastWhisper < 500;
    }

    // ---- push-to-talk e sussurro (tasti letti a ogni blocco da 20 ms: funzionano anche a finestra in background)
    volatile int _pttKey, _whisperKey, _pttReleaseFrames = 15;
    long _whisperTo = -1;
    volatile bool _whispering;

    /// <summary>Codice tasto Windows del push-to-talk (0 = disattivato).</summary>
    public int PttKey { set => _pttKey = value; }
    public int PttReleaseMs { set => _pttReleaseFrames = Math.Clamp(value / 20, 0, 50); }
    /// <summary>Codice tasto del sussurro (0 = disattivato).</summary>
    public int WhisperKey { set => _whisperKey = value; }
    /// <summary>Persona a cui sussurrare (null = nessuna).</summary>
    public uint? WhisperTo { set => Interlocked.Exchange(ref _whisperTo, value is uint v ? v : -1L); }
    /// <summary>Stai sussurrando in questo momento.</summary>
    public bool Whispering => _whispering;

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);
    static bool Down(int vk) => vk != 0 && (GetAsyncKeyState(vk) & 0x8000) != 0;

    public bool NoiseCancel { get => _noiseCancel; set => _noiseCancel = value; }

    /// <summary>0..2 (100% = 1.0)</summary>
    public float MicGain { get => _micGain; set => _micGain = value; }

    public float OutGain { get => _outGain; set { _outGain = value; ApplyOutVolume(); } }
    public bool OutMuted { get => _outMuted; set { _outMuted = value; ApplyOutVolume(); } }
    const float Boost = 1.6f;   // le voci arrivano a livello di parlato normale: un guadagno di base le porta a un ascolto confortevole (100 % = 1,6×)
    void ApplyOutVolume() => _outVol.Volume = _outMuted ? 0f : _outGain * Boost;

    // ---------------------------------------------------------------- dispositivi

    public static List<(int Id, string Name)> InputDevices()
    {
        var full = FullNames(DataFlow.Capture);
        var list = new List<(int, string)> { (-1, L("Predefinito di Windows")) };
        for (int i = 0; i < WaveInEvent.DeviceCount; i++)
            list.Add((i, Expand(WaveInEvent.GetCapabilities(i).ProductName, full)));
        return list;
    }

    public static List<(int Id, string Name)> OutputDevices()
    {
        var full = FullNames(DataFlow.Render);
        var list = new List<(int, string)> { (-1, L("Predefinito di Windows")) };
        for (int i = 0; i < WaveOut.DeviceCount; i++)
            list.Add((i, Expand(WaveOut.GetCapabilities(i).ProductName, full)));
        return list;
    }

    // I nomi dei driver MME sono troncati a 31 caratteri: recupero quelli completi.
    static List<string> FullNames(DataFlow flow)
    {
        try
        {
            using var en = new MMDeviceEnumerator();
            return en.EnumerateAudioEndPoints(flow, DeviceState.Active).Select(d => d.FriendlyName).ToList();
        }
        catch { return new List<string>(); }
    }

    static string Expand(string name, List<string> full) =>
        full.FirstOrDefault(f => f.StartsWith(name, StringComparison.OrdinalIgnoreCase)) ?? name;

    /// <summary>Restituisce null se tutto ok, altrimenti il messaggio d'errore.</summary>
    public string? SetInput(int deviceId)
    {
        lock (_devLock)
        {
            StopInput();
            try
            {
                _accCount = 0;
                _in = new WaveInEvent
                {
                    DeviceNumber = deviceId,
                    WaveFormat = new WaveFormat(Rate, 16, 1),
                    BufferMilliseconds = 20
                };
                _in.DataAvailable += OnData;
                _in.StartRecording();
                return null;
            }
            catch (Exception ex)
            {
                StopInput();
                return LF("Microfono non disponibile: {0}", ex.Message);
            }
        }
    }

    public string? SetOutput(int deviceId)
    {
        lock (_devLock)
        {
            StopOutput();
            try
            {
                _out = new WaveOutEvent { DeviceNumber = deviceId, DesiredLatency = 100 };
                _out.Init(new SampleToWaveProvider16(_final));
                _out.Play();
                return null;
            }
            catch (Exception ex)
            {
                StopOutput();
                return LF("Riproduzione non disponibile: {0}", ex.Message);
            }
        }
    }

    void StopInput()
    {
        var w = _in; _in = null;
        if (w == null) return;
        w.DataAvailable -= OnData;
        try { w.Dispose(); } catch { }
    }

    void StopOutput()
    {
        var w = _out; _out = null;
        if (w == null) return;
        try { w.Dispose(); } catch { }
    }

    // ---------------------------------------------------------------- suoni

    /// <summary>Riproduce delle note sul dispositivo indicato (anche senza essere nella stanza). Restituisce null se ok.</summary>
    public static string? PlayTest(int deviceId, float gain, (float Freq, int Ms)[] notes)
    {
        try
        {
            var src = new ToneSource(WaveFormat.CreateIeeeFloatWaveFormat(Rate, 1), notes, Math.Clamp(0.3f * gain, 0f, 0.9f));
            var wo = new WaveOutEvent { DeviceNumber = deviceId, DesiredLatency = 100 };
            wo.Init(new SampleToWaveProvider16(src));
            wo.Play();
            int ms = notes.Sum(n => n.Ms) + 400;
            _ = Task.Delay(ms).ContinueWith(_ => { try { wo.Dispose(); } catch { } });
            return null;
        }
        catch (Exception ex) { return LF("Riproduzione non disponibile: {0}", ex.Message); }
    }

    /// <summary>Ingresso (tre note che salgono) o uscita (tre note che scendono) di qualcuno: brevi, basse e piano, diverse dagli avvisi.</summary>
    public void PlayCue(Cue cue)
    {
        long now = Environment.TickCount64;
        if (cue == Cue.Join) { if (now - _lastJoin < 250) return; _lastJoin = now; }
        else { if (now - _lastLeave < 250) return; _lastLeave = now; }

        float gain = _notifyGain;
        if (gain <= 0.001f) return;

        var notes = cue == Cue.Join
            ? new (float, int)[] { (523f, 60), (659f, 60), (784f, 90) }    // do-mi-sol: entra
            : new (float, int)[] { (784f, 60), (659f, 60), (523f, 90) };   // sol-mi-do: esce
        _mixer.AddMixerInput(new ToneSource(_mixer.WaveFormat, notes, 0.14f * gain / Boost));
    }

    /// <summary>Un bip = riattivato, due bip = silenziato. Microfono su un tono medio, audio in uscita (cuffie) su un tono più basso.</summary>
    public void PlayMuteCue(bool muted, bool mic)
    {
        long now = Environment.TickCount64;
        if (now - _lastMute < 200) return; _lastMute = now;
        float gain = _notifyGain;
        if (gain <= 0.001f) return;
        float f = mic ? 440f : 294f;
        var notes = muted ? new (float, int)[] { (f, 55), (0f, 70), (f, 55) } : new (float, int)[] { (f, 70) };
        _final.AddMixerInput(new ToneSource(_final.WaveFormat, notes, 0.10f * gain));
    }

    // ---------------------------------------------------------------- invio

    void OnData(object? sender, WaveInEventArgs e)
    {
        int samples = e.BytesRecorded / 2;
        for (int i = 0; i < samples; i++)
        {
            _acc[_accCount++] = BitConverter.ToInt16(e.Buffer, i * 2) / 32768f;
            if (_accCount == Frame)
            {
                _accCount = 0;
                EncodeAndSend();
            }
        }
    }

    void EncodeAndSend()
    {
        if (!_micMuted && _noiseCancel) _ns.Process(_acc, Frame);

        // Livello del microfono (per l'indicatore nelle impostazioni avanzate)
        double e = 0;
        for (int i = 0; i < Frame; i++) e += _acc[i] * (double)_acc[i];
        double rms = Math.Sqrt(e / Frame);
        _micLevelDb = (float)(20.0 * Math.Log10(rms + 1e-9));

        if (_micMuted) { _selfSpeaking = false; _whispering = false; _hang = 0; return; }

        // Sussurro: finché tieni premuto il tasto parli solo alla persona scelta (ha la precedenza su tutto)
        long wt = Interlocked.Read(ref _whisperTo);
        bool whisper = wt >= 0 && Down(_whisperKey);
        _whispering = whisper;
        if (whisper)
        {
            _hang = 0;
            _selfSpeaking = true;
        }
        else if (_pttKey != 0)
        {
            // Push-to-talk: si trasmette solo con il tasto premuto (+ piccola coda al rilascio); la soglia voce non conta
            if (Down(_pttKey)) _hang = _pttReleaseFrames + 1; else if (_hang > 0) _hang--;
            _selfSpeaking = _hang > 0;
        }
        else
        {
            // Rilevamento voce: si trasmette solo mentre si parla (+300 ms di coda). Risparmia banda e alimenta l'indicatore.
            if (rms > _threshold) _hang = 15; else if (_hang > 0) _hang--;
            _selfSpeaking = _hang > 0;
        }
        if (!_selfSpeaking || !_net.HasPeers) return;

        if (_kbps != _curKbps) { _curKbps = _kbps; _enc.Bitrate = _curKbps * 1000; }

        float g = _micGain * 32768f;
        for (int i = 0; i < Frame; i++)
        {
            float v = _acc[i] * g;
            _pcm[i] = (short)(v > 32767f ? 32767 : v < -32768f ? -32768 : v);
        }

        int n = _enc.Encode(_pcm, Frame, _packet, _packet.Length);
        if (n > 0) _net.SendAudio(_packet, n, whisper ? (uint)wt : null);
    }

    // ---------------------------------------------------------------- ricezione

    void AddVoice(uint key)
    {
        var buf = new BufferedWaveProvider(new WaveFormat(Rate, 16, 1))
        {
            BufferDuration = TimeSpan.FromMilliseconds(500),
            DiscardOnBufferOverflow = true
        };
        var vol = new VolumeSampleProvider(buf.ToSampleProvider());
        var v = new Voice { Decoder = OpusCodecFactory.CreateDecoder(Rate, 1), Buffer = buf, Source = vol, Vol = vol };
        lock (_voices)
        {
            _voices[key] = v;
            lock (_personalLock) { if (_personal.TryGetValue(key, out var pv)) vol.Volume = pv.Mute ? 0f : pv.Vol; }
        }
        _mixer.AddMixerInput(vol);
        if (Environment.TickCount64 >= _quietUntil) PlayCue(Cue.Join);
    }

    void RemoveVoice(uint key)
    {
        Voice? v;
        lock (_voices)
        {
            if (!_voices.Remove(key, out v)) return;
        }
        _mixer.RemoveMixerInput(v.Source);
        PlayCue(Cue.Leave);
    }

    void OnAudio(uint key, byte[] data, int offset, int length)
    {
        Voice? v;
        lock (_voices) _voices.TryGetValue(key, out v);
        if (v == null || length <= 0) return;
        v.LastAudio = Environment.TickCount64;

        int n;
        try { n = v.Decoder.Decode(new ReadOnlySpan<byte>(data, offset, length), v.Pcm, Frame, false); }
        catch { return; }
        if (n <= 0) return;

        Buffer.BlockCopy(v.Pcm, 0, v.Bytes, 0, n * 2);

        var b = v.Buffer;
        if (b.BufferedBytes == 0) b.AddSamples(_cushion, 0, _cushion.Length);                   // riparto con un piccolo margine
        else if (b.BufferedDuration.TotalMilliseconds > 200) b.ClearBuffer();                    // troppo ritardo accumulato: riallineo
        b.AddSamples(v.Bytes, 0, n * 2);
    }

    // ---------------------------------------------------------------- chiusura

    public void Dispose()
    {
        _net.PeerJoined -= AddVoice;
        _net.PeerLeft -= RemoveVoice;
        _net.AudioReceived -= OnAudio;
        _net.WhisperReceived -= OnWhisper;
        lock (_devLock)
        {
            StopInput();
            StopOutput();
        }
    }
}

public enum Cue { Join, Leave }

/// <summary>Sequenza di note sinusoidali con dissolvenza di 10 ms (niente "click").</summary>
public sealed class ToneSource : ISampleProvider
{
    const int Rate = 48000;
    readonly (float Freq, int Ms)[] _notes;
    int _note, _pos;
    double _phase;

    public WaveFormat WaveFormat { get; }

    readonly float _amp;

    public ToneSource(WaveFormat format, (float Freq, int Ms)[] notes, float amplitude = 0.22f)
    {
        WaveFormat = format;
        _notes = notes;
        _amp = amplitude;
    }

    public int Read(float[] buffer, int offset, int count)
    {
        int n = 0;
        while (n < count && _note < _notes.Length)
        {
            int len = _notes[_note].Ms * Rate / 1000;
            double step = 2 * Math.PI * _notes[_note].Freq / Rate;
            while (n < count && _pos < len)
            {
                float env = Math.Min(1f, Math.Min(_pos, len - _pos) / (0.01f * Rate));
                buffer[offset + n++] = (float)Math.Sin(_phase) * _amp * env;
                _phase += step;
                _pos++;
            }
            if (_pos >= len) { _note++; _pos = 0; }
        }
        return n;
    }
}
