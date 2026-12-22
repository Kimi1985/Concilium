// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Runtime.InteropServices;
using System.Text;

namespace Concilium;

/// <summary>Capisce se in primo piano c'è un'applicazione a schermo intero (un gioco, un video): in quel caso Concilium non deve contendere
/// l'ordine delle finestre né usare la cattura che fa lampeggiare lo schermo.</summary>
static class FullscreenWatch
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    static long _at;
    static bool _last;

    /// <summary>Come <see cref="ForegroundIsFullscreen"/>, ma controlla al massimo due volte al secondo.</summary>
    public static bool Cached()
    {
        long now = Environment.TickCount64;
        if (now - _at < 500) return _last;
        _at = now;
        return _last = ForegroundIsFullscreen();
    }

    public static bool ForegroundIsFullscreen()
    {
        try
        {
            var h = GetForegroundWindow();
            if (h == IntPtr.Zero) return false;
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == (uint)Environment.ProcessId) return false;
            var sb = new StringBuilder(64);
            GetClassName(h, sb, sb.Capacity);
            string cls = sb.ToString();
            if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return false;   // desktop e barra delle applicazioni
            if (!GetWindowRect(h, out var r)) return false;
            foreach (var s in Screen.AllScreens)
            {
                var b = s.Bounds;
                if (r.Left <= b.Left && r.Top <= b.Top && r.Right >= b.Right && r.Bottom >= b.Bottom) return true;
            }
        }
        catch { }
        return false;
    }
}
