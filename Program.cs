// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Text.Json.Serialization;
using System.Text.Json;

namespace Concilium;

static class Program
{
    /// <summary>Nome della stanza virtuale: è fisso e uguale per tutti. Cambialo qui se serve.</summary>
    public const string RoomName = "Ingresso";   // la stanza principale: c'è sempre, ci si torna uscendo da un'altra

    /// <summary>Versione dell'applicazione: si cambia in un solo posto, <Version> in Concilium.csproj.</summary>
    public static readonly string Version =
        (System.Reflection.Assembly.GetExecutingAssembly()
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "0.0.0")
        .Split('+')[0];

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Any(a => a.Equals("--riavvio", StringComparison.OrdinalIgnoreCase))) Thread.Sleep(1800);   // riavvio per cambio lingua: aspetta che la copia precedente chiuda
        Loc.Init(Settings.Load().Language);
        CrashLog.Start();
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { CrashLog.Managed("errore non gestito" + (e.IsTerminating ? " (il programma si chiude)" : ""), e.ExceptionObject as Exception); Report(e.ExceptionObject as Exception); };
        TaskScheduler.UnobservedTaskException += (_, e) => { CrashLog.Managed("errore in un'attività in background", e.Exception); e.SetObserved(); };
        try
        {
            ApplicationConfiguration.Initialize();
            Application.AddMessageFilter(new NoWheelFilter());   // la rotellina non cambia mai menu a tendina, barre o campi numerici
            ToolStripManager.Renderer = new KitRenderer();   // menu a tendina e menu del tray nei colori di Concilium
            Application.ThreadException += (_, e) =>
            {
                // cambiando tastiera (es. giapponese) Windows Forms chiede una cultura che la modalità invariante non conosce: è innocuo
                if (e.Exception is System.Globalization.CultureNotFoundException) return;
                CrashLog.Managed("errore nell'interfaccia", e.Exception);
                Report(e.Exception);
            };
            Application.Run(new MainForm());
            CrashLog.Clean();
        }
        catch (Exception ex)
        {
            CrashLog.Managed("errore fatale", ex);
            Report(ex);
        }
    }

    /// <summary>Piccolo diario della chiusura (%AppData%\Concilium\chiusura.txt, si azzera da solo oltre i 30 KB): serve a capire perché una chiusura non va a buon fine.</summary>
    public static void Log(string text)
    {
        if (!Diag.Enabled) return;
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Concilium");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "chiusura.txt");
            if (File.Exists(file) && new FileInfo(file).Length > 30000) File.Delete(file);
            File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + text + "\r\n");
        }
        catch { }
    }

    /// <summary>Se qualcosa va storto all'avvio lo si vede (e resta scritto in %AppData%\Concilium\errore.txt).</summary>
    static void Report(Exception? ex)
    {
        string text = DateTime.Now + "\r\n" + (ex?.ToString() ?? "errore sconosciuto") + "\r\n\r\n";
        string file = "";
        if (Diag.Enabled) try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Concilium");
            Directory.CreateDirectory(dir);
            file = Path.Combine(dir, "errore.txt");
            File.AppendAllText(file, text);
        }
        catch { }
        try { Msg.Show(L("Concilium ha avuto un problema:") + "\n\n" + ex?.Message + "\n\n" + (file.Length > 0 ? LF("Dettagli: {0}", file) : ""), "Concilium", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        catch { }
    }
}

public sealed class PersonalAudio { public int Vol { get; set; } = 100; public bool Mute { get; set; } }

sealed class Settings
{
    public string Name { get; set; } = "";
    public string Ip { get; set; } = "";
    public string PassBlob { get; set; } = "";     // password dell'ultima stanza in cui eri, protetta con DPAPI (solo questo utente di Windows)
    public bool TrayPinned { get; set; }            // l'icona accanto all'orologio è già stata resa visibile (una volta sola)
    public bool LoggedOut { get; set; }            // chiuso mentre eri sloggato: alla riapertura resta la schermata di accesso
    public bool AutoLastRoom { get; set; } = true;  // al login rientra nell'ultima stanza in cui eri
    public string LastRoom { get; set; } = "";     // ultima stanza in cui sei entrato: al login successivo vi si rientra (la si ricrea se non c'è più)
    [JsonIgnore] public string Password
    {
        get => Dpapi.Unprotect(PassBlob);
        set => PassBlob = Dpapi.Protect(value);
    }
    public bool AllowRemoteGrant { get; set; }      // consentire di dare il controllo remoto ad altri (spento di default)
    public bool AllowWhispers { get; set; } = true; // ricevere i sussurri
    public bool ChatModern { get; set; } = true;      // chat a fumetti (false = classica con l'ora)
    public bool DiceEnabled { get; set; }           // icona dei dadi nella chat (spenta di default)
    public bool SelfieDecline { get; set; }         // rifiuta ogni selfie di gruppo: nessuna richiesta, e la tua webcam non compare nell'immagine (spento di default)
    public bool MinimizeOnClose { get; set; }       // la X riduce a icona invece di chiudere (spento di default)
    public bool ConfirmClose { get; set; } = true;  // chiede conferma prima di chiudere (solo se in stanza con altri)
    public bool MuteMicWithPhones { get; set; }       // silenziando le cuffie si silenzia anche il microfono
    public bool LastExitByUser { get; set; } = true;  // l'ultima chiusura l'ha voluta l'utente (false: crash, spegnimento di Windows, riavvio): allora microfono e cuffie tornano com'erano
    public bool LastMicMuted { get; set; }            // stato del microfono e delle cuffie nell'ultima sessione
    public bool LastOutMuted { get; set; }
    public bool MuteOnJoin { get; set; } = true;     // si entra nella stanza con il microfono silenziato
    public bool NotifyChat { get; set; } = true;    // suono per i nuovi messaggi in chat (se la scheda chat non è davanti)
    public Dictionary<string, PersonalAudio> Personal { get; set; } = new();   // volume/muto per utente (chiave = indirizzo), ricordati tra le sessioni
    public bool NotifyScreen { get; set; } = true;  // suono quando qualcuno condivide lo schermo
    public bool NotifyCam { get; set; } = true;     // suono quando qualcuno accende la webcam o propone un selfie di gruppo
    public bool NotifyBoard { get; set; } = true;   // suono quando qualcuno apre la lavagna
    public bool NotifyFile { get; set; } = true;    // suono quando arriva una proposta di file, un file o un errore di trasferimento
    public bool NotifyVote { get; set; } = true;    // suono quando qualcuno indice una votazione o un sondaggio
    public bool NotifyPopups { get; set; } = true;  // interruttore unico dei pop-up (spento: restano suono, pallino e icona arancione)
    public bool PopScreen { get; set; } = true;
    public bool PopCam { get; set; } = true;
    public bool PopBoard { get; set; } = true;
    public bool PopFile { get; set; } = true;
    public string Language { get; set; } = "auto";  // "auto" = lingua di Windows, oppure un codice (it, en, pt-BR…)
    public int AutoStart { get; set; }              // 0 no, altro = avvia con Windows (il vecchio valore 1, «senza entrare», vale come sì)
    public int HomeX { get; set; }                  // posizione e dimensioni ricordate della home (HomeW = 0: nessun dato)
    public int HomeY { get; set; }
    public int HomeW { get; set; }
    public int HomeH { get; set; }
    public bool HomeMax { get; set; }
    public int HomeDpi { get; set; }                // scala dello schermo (DPI) con cui sono state misurate le dimensioni
    public int SetW { get; set; }                   // dimensione ricordata della finestra Avanzate
    public int SetH { get; set; }
    public string Mic { get; set; } = "";
    public string Output { get; set; } = "";
    public int MicVol { get; set; } = 100;
    public int OutVol { get; set; } = 100;
    public bool NoiseCancel { get; set; }

    // impostazioni avanzate
    public int ThresholdDb { get; set; } = -42;   // soglia voce
    public int NoiseLevel { get; set; } = 1;      // 0 bassa, 1 media, 2 alta
    public int Kbps { get; set; } = 32;           // qualità audio inviato
    public int NotifyVol { get; set; } = 100;     // volume unico di tutti i segnali acustici (%)

    // push-to-talk, sussurro, aspetto
    public int PttKey { get; set; }               // codice tasto Windows, 0 = disattivato
    public int PttReleaseMs { get; set; } = 300;
    public int WhisperKey { get; set; }           // 0 = disattivato
    public int MuteMicKey { get; set; }           // tasto globale: muto microfono (modificatori<<16 | tasto), 0 = nessuno
    public int MuteOutKey { get; set; }           // tasto globale: muto cuffie
    public int Theme { get; set; }                // 0 automatico (come Windows), 1 chiaro, 2 scuro

    // condivisione dello schermo
    // webcam
    public string CamDevice { get; set; } = "";     // collegamento simbolico del dispositivo
    public string CamMode { get; set; } = "";       // formato nativo scelto ("" = automatico)
    public int CamQuality { get; set; } = 0;        // 0 leggera, 1 media, 2 alta, 3 automatica
    public bool CamBlur { get; set; }
    public int CamCount { get; set; } = 1;          // webcam in contemporanea (1-4)
    public string[] CamExtra { get; set; } = new string[3];   // webcam 2, 3, 4 (nell'ordine scelto)
    public bool CamMirror { get; set; } = true;
    public bool CamTopMost { get; set; }
    public bool CamAllowNew { get; set; } = true;
    public string ReceiveFolder { get; set; } = "";   // ultima cartella scelta per i file ricevuti
    /// <summary>La cartella dei file ricevuti (e dei selfie di gruppo): quella scelta, altrimenti Download.</summary>
    [JsonIgnore] public string ReceiveDir => ReceiveFolder.Length > 0 ? ReceiveFolder : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    public string ShareMonitor { get; set; } = "";   // monitor predefinito (nome del dispositivo schermo; vuoto = principale)
    public int ShareKind { get; set; }            // 0 monitor, 1 finestra
    public int ShareRes { get; set; } = 2;        // 0 originale, 1 1440p, 2 1080p, 3 720p, 4 480p
    public int ShareFps { get; set; } = 30;
    public int ShareQuality { get; set; } = 1;    // 0 bassa, 1 media, 2 alta, 3 massima
    public int ShareAudioMode { get; set; } = 0;  // 0 nessuno, 1 sistema, 2 una app
    public bool ShareCursor { get; set; } = true;
    public bool ShareAllowNew { get; set; } = true;

    static string PathFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Concilium", "settings.json");

    public static Settings Load()
    {
        try
        {
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(PathFile)) ?? new Settings();
            return s;
        }
        catch { return new Settings(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PathFile)!);
            File.WriteAllText(PathFile, JsonSerializer.Serialize(this));
        }
        catch { }
    }
}


/// <summary>Protegge un testo con DPAPI (utente corrente): il file delle impostazioni non contiene la password in chiaro.</summary>
static class Dpapi
{
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct Blob { public int cb; public IntPtr pb; }
    [System.Runtime.InteropServices.DllImport("crypt32.dll", SetLastError = true)]
    static extern bool CryptProtectData(ref Blob i, string? d, IntPtr e, IntPtr r, IntPtr p, int f, out Blob o);
    [System.Runtime.InteropServices.DllImport("crypt32.dll", SetLastError = true)]
    static extern bool CryptUnprotectData(ref Blob i, IntPtr d, IntPtr e, IntPtr r, IntPtr p, int f, out Blob o);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr h);

    static byte[]? Run(byte[] data, bool protect)
    {
        var h = System.Runtime.InteropServices.GCHandle.Alloc(data, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            var i = new Blob { cb = data.Length, pb = h.AddrOfPinnedObject() };
            if (!(protect ? CryptProtectData(ref i, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out var o) : CryptUnprotectData(ref i, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out o))) return null;
            var r = new byte[o.cb];
            System.Runtime.InteropServices.Marshal.Copy(o.pb, r, 0, o.cb);
            LocalFree(o.pb);
            return r;
        }
        finally { h.Free(); }
    }

    public static string Protect(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        try { var r = Run(System.Text.Encoding.UTF8.GetBytes(text), true); return r == null ? "" : Convert.ToBase64String(r); }
        catch { return ""; }
    }

    public static string Unprotect(string? blob)
    {
        if (string.IsNullOrEmpty(blob)) return "";
        try { var r = Run(Convert.FromBase64String(blob), false); return r == null ? "" : System.Text.Encoding.UTF8.GetString(r); }
        catch { return ""; }
    }
}


/// <summary>Avvio con Windows: una voce in HKCU\...\Run (solo per questo utente, nessun permesso speciale).</summary>
static class AutoStart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static void Apply(int mode)
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true) ?? Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
            var exe = Environment.ProcessPath;
            if (mode == 0 || string.IsNullOrEmpty(exe)) k.DeleteValue("Concilium", false);
            else k.SetValue("Concilium", "\"" + exe + "\"");
        }
        catch { }
    }
}
