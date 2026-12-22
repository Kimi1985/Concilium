// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
namespace Concilium;

/// <summary>Diario dello streaming: %AppData%\Concilium\log.txt. Serve a capire cosa è andato storto sui PC reali.</summary>
public static class Diag
{
    static readonly object L = new();
    static string? _path;

    /// <summary>I diari su file sono spenti (nessun file scritto). Per riattivarli: true.</summary>
    public static readonly bool Enabled = false;

    public static string? Path => _path;

    public static void Log(string message)
    {
        if (!Enabled) return;
        try
        {
            lock (L)
            {
                if (_path == null)
                {
                    string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Concilium");
                    Directory.CreateDirectory(dir);
                    _path = System.IO.Path.Combine(dir, "log.txt");
                    try { if (File.Exists(_path) && new FileInfo(_path).Length > 1_000_000) File.Delete(_path); } catch { }
                }
                File.AppendAllText(_path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + message + "\r\n");
            }
        }
        catch { }
    }
}
