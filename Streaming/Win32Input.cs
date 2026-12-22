// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Drawing;
using System.Runtime.InteropServices;

namespace Concilium;

/// <summary>Inietta mouse e tastiera nel PC con SendInput. Non può agire su finestre di programmi avviati come amministratore (Windows lo vieta).</summary>
public sealed class Win32Input : IInputSink
{
    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public UIntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public UIntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit)] struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public InputUnion u; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int x, y; }

    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern uint MapVirtualKeyW(uint code, uint type);

    [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr h);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern bool EmptyClipboard();
    [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(uint f);
    [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint f);
    [DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint f, IntPtr h);
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr size);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr h);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr h);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr h);
    const uint CF_UNICODETEXT = 13;

    public uint ClipboardSeq => GetClipboardSequenceNumber();

    static bool OpenClip()
    {
        for (int i = 0; i < 10; i++) { if (OpenClipboard(IntPtr.Zero)) return true; Thread.Sleep(20); }
        return false;
    }

    public string? GetClipboardText()
    {
        if (!IsClipboardFormatAvailable(CF_UNICODETEXT) || !OpenClip()) return null;
        try
        {
            var h = GetClipboardData(CF_UNICODETEXT);
            if (h == IntPtr.Zero) return null;
            var p = GlobalLock(h);
            if (p == IntPtr.Zero) return null;
            try { return Marshal.PtrToStringUni(p); } finally { GlobalUnlock(h); }
        }
        finally { CloseClipboard(); }
    }

    public bool SetClipboardText(string text)
    {
        if (!OpenClip()) return false;
        try
        {
            EmptyClipboard();
            var bytes = (text.Length + 1) * 2;
            var h = GlobalAlloc(0x0002, (UIntPtr)bytes);   // GMEM_MOVEABLE
            if (h == IntPtr.Zero) return false;
            var p = GlobalLock(h);
            if (p == IntPtr.Zero) { GlobalFree(h); return false; }
            Marshal.Copy(text.ToCharArray(), 0, p, text.Length);
            Marshal.WriteInt16(p, text.Length * 2, 0);
            GlobalUnlock(h);
            if (SetClipboardData(CF_UNICODETEXT, h) == IntPtr.Zero) { GlobalFree(h); return false; }
            return true;
        }
        finally { CloseClipboard(); }
    }

    const uint MOUSE = 0, KEYBOARD = 1;
    const uint MOVE = 0x0001, ABSOLUTE = 0x8000, VIRTUALDESK = 0x4000, WHEEL = 0x0800, HWHEEL = 0x1000;
    static readonly uint[] Down = { 0x0002, 0x0008, 0x0020 }, Up = { 0x0004, 0x0010, 0x0040 };

    static void Send(INPUT i) => SendInput(1, new[] { i }, Marshal.SizeOf<INPUT>());

    static INPUT Mouse(uint flags, int dx = 0, int dy = 0, uint data = 0) =>
        new() { type = MOUSE, u = new InputUnion { mi = new MOUSEINPUT { dx = dx, dy = dy, dwFlags = flags, mouseData = data } } };

    public void MoveTo(int x, int y)
    {
        int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77), vw = Math.Max(2, GetSystemMetrics(78)), vh = Math.Max(2, GetSystemMetrics(79));
        int nx = (int)Math.Round((x - vx) * 65535.0 / (vw - 1)), ny = (int)Math.Round((y - vy) * 65535.0 / (vh - 1));
        Send(Mouse(MOVE | ABSOLUTE | VIRTUALDESK, Math.Clamp(nx, 0, 65535), Math.Clamp(ny, 0, 65535)));
    }

    public void Button(int button, bool down) => Send(Mouse((down ? Down : Up)[Math.Clamp(button, 0, 2)]));

    public void Wheel(int delta, bool horizontal) => Send(Mouse(horizontal ? HWHEEL : WHEEL, 0, 0, unchecked((uint)delta)));

    public void Key(int vk, bool down, bool extended)
    {
        if (vk is 0xA3 or 0xA5) extended = true;     // Ctrl destro e Alt Gr sono tasti «estesi»
        else if (vk is 0xA0 or 0xA1 or 0xA2 or 0xA4) extended = false;
        uint flags = (down ? 0u : 0x0002u) | (extended ? 0x0001u : 0u);
        Send(new INPUT { type = KEYBOARD, u = new InputUnion { ki = new KEYBDINPUT { wVk = (ushort)vk, wScan = (ushort)MapVirtualKeyW((uint)vk, 0), dwFlags = flags } } });
    }

    public Point CursorPos => GetCursorPos(out var p) ? new Point(p.x, p.y) : Point.Empty;

    public bool IsOverWindow(int x, int y, IntPtr hwnd)
    {
        var h = WindowFromPoint(new POINT { x = x, y = y });
        if (h == IntPtr.Zero) return false;
        return GetAncestor(h, 3) == GetAncestor(hwnd, 3);   // GA_ROOTOWNER: la finestra, i suoi menu e le sue finestre di dialogo
    }
}
