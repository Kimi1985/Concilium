// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Runtime.InteropServices;

namespace Concilium;

/// <summary>
/// Cattura l'audio di un'applicazione (o di tutto il sistema tranne Concilium stesso) con l'API "process loopback" di Windows 10 (2004+).
/// Uscita: PCM 16 bit, stereo, 48 kHz.
/// </summary>
public sealed class ProcessLoopback : IDisposable
{
    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClientRaw
    {
        [PreserveSig] int Initialize(int shareMode, int streamFlags, long hnsBuffer, long hnsPeriod, IntPtr format, IntPtr sessionGuid);
        [PreserveSig] int GetBufferSize(out uint size);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint padding);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long def, out long min);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr h);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClientRaw
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out int frames, out int flags, out long devPos, out long qpc);
        [PreserveSig] int ReleaseBuffer(int frames);
        [PreserveSig] int GetNextPacketSize(out int frames);
    }

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivateAudioInterfaceAsyncOperation
    {
        [PreserveSig] int GetActivateResult(out int result, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    }

    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivateAudioInterfaceCompletionHandler
    {
        [PreserveSig] int ActivateCompleted(IActivateAudioInterfaceAsyncOperation op);
    }

    [ComImport, Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAgileObject { }

    [ClassInterface(ClassInterfaceType.None)]
    sealed class Handler : IActivateAudioInterfaceCompletionHandler, IAgileObject
    {
        public readonly ManualResetEventSlim Done = new(false);
        public IActivateAudioInterfaceAsyncOperation? Op;
        public int ActivateCompleted(IActivateAudioInterfaceAsyncOperation op) { Op = op; Done.Set(); return 0; }
    }

    [DllImport("Mmdevapi.dll", ExactSpelling = true, PreserveSig = true)]
    static extern int ActivateAudioInterfaceAsync([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid iid, IntPtr parameters,
        IActivateAudioInterfaceCompletionHandler handler, out IActivateAudioInterfaceAsyncOperation op);

    static readonly Guid IID_IAudioClient = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
    static readonly Guid IID_IAudioCaptureClient = new("C8ADBD64-E71E-48a0-A4DE-185C395CD317");

    const int AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000, AUTOCONVERTPCM = unchecked((int)0x80000000), SRC_DEFAULT_QUALITY = 0x08000000;
    const int AUDCLNT_BUFFERFLAGS_SILENT = 2;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateEvent(IntPtr attrs, bool manualReset, bool initialState, string? name);
    [DllImport("kernel32.dll")] static extern int WaitForSingleObject(IntPtr handle, int ms);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

    Thread? _thread;
    volatile bool _run;
    bool _evMode = true;   // lettura a eventi (alcune varianti di tentativo leggono a intervalli)

    /// <summary>PCM 16 bit stereo 48 kHz. Chiamato dal thread di cattura.</summary>
    public event Action<byte[], int>? Data;

    /// <summary>pid: processo da catturare. includeTarget=true: solo quel processo (e i suoi figli); false: tutto il sistema tranne quel processo.</summary>
    public static bool IsSupported => Environment.OSVersion.Version.Build >= 19041;

    /// <summary>Tutto il lavoro con Windows (attivazione, lettura, rilascio) avviene su un unico thread dedicato: niente passaggi tra thread di oggetti COM.</summary>
    public void Start(int pid, bool includeTarget)
    {
        if (!IsSupported) throw new NotSupportedException(L("La cattura dell'audio per applicazione richiede Windows 10 versione 2004 o successiva."));

        Exception? err = null;
        using var ready = new ManualResetEventSlim(false);
        _run = true;
        _thread = new Thread(() => Worker(pid, includeTarget, ready, e => err = e)) { IsBackground = true, Name = "ProcessLoopback" };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
        if (!ready.Wait(10000))
        {
            _run = false;
            throw new Mf.MfException("Audio capture: no response from Windows");
        }
        if (err != null)
        {
            _run = false;
            try { _thread.Join(3000); } catch { }
            throw err;
        }
    }

    /// <summary>Attiva il client audio del processo e lo inizializza (tentativo 0: parametri normali; 1-3: varianti).</summary>
    IAudioClientRaw OpenClient(int pid, bool includeTarget, int attempt)
    {
        IAudioClientRaw client;
        IntPtr prm = Marshal.AllocHGlobal(12);
        IntPtr pv = Marshal.AllocHGlobal(24);
        try
        {
            Marshal.WriteInt32(prm, 0, 1);                       // PROCESS_LOOPBACK
            Marshal.WriteInt32(prm, 4, pid);
            Marshal.WriteInt32(prm, 8, includeTarget ? 0 : 1);   // INCLUDE / EXCLUDE target tree
            for (int i = 0; i < 24; i += 8) Marshal.WriteInt64(pv, i, 0);
            Marshal.WriteInt16(pv, 0, 65);                       // VT_BLOB
            Marshal.WriteInt32(pv, 8, 12);                       // cbSize
            Marshal.WriteIntPtr(pv, 16, prm);                    // pBlobData

            var h = new Handler();
            var iid = IID_IAudioClient;
            int hr = ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref iid, pv, h, out var op);
            if (hr < 0) throw new Mf.MfException("Audio capture: activation", hr);
            if (!h.Done.Wait(5000)) throw new Mf.MfException("Audio capture: no response from Windows");
            h.Op!.GetActivateResult(out int ar, out object obj);
            if (ar < 0) throw new Mf.MfException("Audio capture: activation rejected", ar);
            client = (IAudioClientRaw)obj;
            try { Marshal.FinalReleaseComObject(h.Op!); } catch { }   // l'operazione di attivazione non deve restare viva: tiene occupato il dispositivo virtuale
        }
        finally { Marshal.FreeHGlobal(pv); Marshal.FreeHGlobal(prm); }

        // WAVEFORMATEX: PCM 16 bit stereo 48000
        IntPtr fmt = Marshal.AllocHGlobal(18);
        try
        {
            Marshal.WriteInt16(fmt, 0, 1);
            Marshal.WriteInt16(fmt, 2, 2);
            Marshal.WriteInt32(fmt, 4, 48000);
            Marshal.WriteInt32(fmt, 8, 48000 * 4);
            Marshal.WriteInt16(fmt, 12, 4);
            Marshal.WriteInt16(fmt, 14, 16);
            Marshal.WriteInt16(fmt, 16, 0);
            const int EVENTCALLBACK = 0x00040000, NOPERSIST = 0x00080000;
            int flags = AUDCLNT_STREAMFLAGS_LOOPBACK | EVENTCALLBACK | AUTOCONVERTPCM | SRC_DEFAULT_QUALITY;
            long buffer = 2_000_000;
            _evMode = true;
            if (attempt == 1) { flags = AUDCLNT_STREAMFLAGS_LOOPBACK | EVENTCALLBACK | NOPERSIST; buffer = 200_000; }   // come nell'esempio di Microsoft
            else if (attempt == 2) buffer = 0;
            else if (attempt == 3) { flags = AUDCLNT_STREAMFLAGS_LOOPBACK | AUTOCONVERTPCM | SRC_DEFAULT_QUALITY; buffer = 1_000_000; _evMode = false; }   // senza eventi: lettura a intervalli
            else if (attempt >= 4) { flags = AUDCLNT_STREAMFLAGS_LOOPBACK; buffer = 0; _evMode = false; }
            int hr = client.Initialize(0, flags, buffer, 0, fmt, IntPtr.Zero);
            if (hr < 0) { try { Marshal.FinalReleaseComObject(client); } catch { } throw new Mf.MfException("Audio capture: initialization", hr); }
        }
        finally { Marshal.FreeHGlobal(fmt); }
        return client;
    }

    void Worker(int pid, bool includeTarget, ManualResetEventSlim ready, Action<Exception> fail)
    {
        IAudioClientRaw? client = null;
        IAudioCaptureClientRaw? cap = null;
        IntPtr ev = IntPtr.Zero;
        bool started = false;
        try
        {
            ev = CreateEvent(IntPtr.Zero, false, false, null);

            // Windows a volte risponde «errore imprevisto» (0x8000FFFF) se la cattura riparte subito dopo un'altra: si riprova, ogni volta da zero e con parametri leggermente diversi
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    client = OpenClient(pid, includeTarget, attempt);
                    break;
                }
                catch (Exception e) when (attempt < 4 && _run)
                {
                    Diag.Log($"Audio: tentativo {attempt + 1} non riuscito ({e.Message}), riprovo");
                    try { if (client != null) Marshal.FinalReleaseComObject(client); } catch { }
                    client = null;
                    Thread.Sleep(500);
                }
            }

            if (_evMode)
            {
                int hrE = client.SetEventHandle(ev);
                if (hrE < 0) throw new Mf.MfException("Audio capture: SetEventHandle", hrE);
            }
            var cid = IID_IAudioCaptureClient;
            int hr2 = client.GetService(ref cid, out object cobj);
            if (hr2 < 0) throw new Mf.MfException("Audio capture: GetService", hr2);
            cap = (IAudioCaptureClientRaw)cobj;
            hr2 = client.Start();
            if (hr2 < 0) throw new Mf.MfException("Audio capture: start", hr2);
            started = true;
            ready.Set();

            byte[] buf = new byte[48000 * 4 / 10];
            while (_run)
            {
                WaitForSingleObject(ev, 100);
                while (_run)
                {
                    if (cap.GetNextPacketSize(out int n) < 0 || n == 0) break;
                    if (cap.GetBuffer(out IntPtr p, out int frames, out int flags, out _, out _) < 0) break;
                    int bytes = frames * 4;
                    if (bytes > buf.Length) buf = new byte[bytes];
                    bool silent = (flags & AUDCLNT_BUFFERFLAGS_SILENT) != 0 || p == IntPtr.Zero;
                    if (silent) Array.Clear(buf, 0, bytes);
                    else Marshal.Copy(p, buf, 0, bytes);
                    cap.ReleaseBuffer(frames);
                    try { Data?.Invoke(buf, bytes); } catch (Exception e) { Diag.Log("Audio: errore nell'invio: " + e.Message); }
                }
            }
        }
        catch (Exception e)
        {
            Diag.Log("Audio: errore nel thread di cattura: " + e.Message);
            if (!ready.IsSet) { fail(e); ready.Set(); }
        }
        finally
        {
            try { if (started) client?.Stop(); } catch { }
            try { if (cap != null) Marshal.FinalReleaseComObject(cap); } catch { }
            try { if (client != null) Marshal.FinalReleaseComObject(client); } catch { }
            if (ev != IntPtr.Zero) CloseHandle(ev);
            GC.Collect();
            GC.WaitForPendingFinalizers();   // rilascia davvero ogni riferimento COM prima che parta un'altra cattura
        }
    }

    public void Dispose()
    {
        _run = false;
        try { _thread?.Join(3000); } catch { }
        _thread = null;
    }
}
