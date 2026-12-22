// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Diagnostics;

namespace Concilium;

/// <summary>
/// Diario dei crash (%AppData%\Concilium\log.txt, lo stesso dello streaming).
/// Gli errori gestibili si scrivono con la traccia completa. I crash «nativi» (driver, codec di Windows) chiudono il programma
/// senza lasciargli scrivere nulla: per questi si lascia un segno all'avvio (sessione.flag) che si toglie solo con la chiusura regolare;
/// se alla partenza successiva c'è ancora, si scrive che la sessione precedente è finita male e si copia da Windows l'ultimo
/// «Application Error» di Concilium (modulo che ha fallito, codice di errore).
/// </summary>
static class CrashLog
{
    static string FlagPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Concilium", "sessione.flag");

    public static void Start()
    {
        if (!Diag.Enabled) { Clean(); return; }   // diari spenti: niente file, niente segno di sessione
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FlagPath)!);
            string? prev = File.Exists(FlagPath) ? File.ReadAllText(FlagPath) : null;
            if (prev != null)
            {
                Diag.Log("=== CRASH: la sessione precedente (" + prev.Trim().Replace("\r\n", ", ") + ") è terminata senza chiusura regolare ===");
                new Thread(ReadWindowsEvent) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
            }
            File.WriteAllText(FlagPath, "avviata " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\nversione " + Program.Version);
            AppDomain.CurrentDomain.ProcessExit += (_, _) => Clean();
            Diag.Log("Avvio Concilium " + Program.Version);
        }
        catch { }
    }

    /// <summary>Chiusura regolare: toglie il segno.</summary>
    public static void Clean()
    {
        try { if (File.Exists(FlagPath)) File.Delete(FlagPath); } catch { }
    }

    public static void Managed(string what, Exception? ex)
    {
        Diag.Log("=== ERRORE: " + what + " ===\r\n" + (ex?.ToString() ?? "sconosciuto"));
    }

    // l'ultimo «Application Error» (evento 1000) o «.NET Runtime» (1026) di Concilium: dice quale modulo è andato in crash
    static void ReadWindowsEvent()
    {
        try
        {
            var psi = new ProcessStartInfo("wevtutil.exe", "qe Application /q:\"*[System[(EventID=1000 or EventID=1026) and TimeCreated[timediff(@SystemTime) <= 172800000]]]\" /c:8 /rd:true /f:text")
            { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            using var p = Process.Start(psi);
            if (p == null) return;
            string txt = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(8000)) { try { p.Kill(); } catch { } return; }
            // gli eventi sono separati da una riga vuota prima di «Event[»
            foreach (var ev in txt.Split("Event[", StringSplitOptions.RemoveEmptyEntries))
                if (ev.Contains("Concilium", StringComparison.OrdinalIgnoreCase))
                {
                    Diag.Log("Evento di Windows sul crash:\r\n" + string.Join("\r\n", ev.Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0).Take(30)));
                    return;
                }
            Diag.Log("Nessun evento di crash di Concilium trovato in Windows (chiusura forzata o spegnimento?)");
        }
        catch (Exception e) { Diag.Log("Lettura eventi di Windows non riuscita: " + e.Message); }
    }
}
