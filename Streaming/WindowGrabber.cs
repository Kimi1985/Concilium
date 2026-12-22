// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Runtime.InteropServices;

namespace Concilium;

/// <summary>Cattura di una singola finestra (anche se coperta da altre), adattata all'immagine di uscita con bordi neri.</summary>
public sealed unsafe class WindowGrabber : IFrameSource
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);

    readonly IntPtr _hwnd;
    readonly DibSurface _out;
    DibSurface? _src;
    bool _disposed;

    public int Width => _out.Width;
    public int Height => _out.Height;
    public IntPtr Bits => _out.Bits;
    public int Stride => _out.Stride;
    public bool ShowCursor { get; set; } = true;
    public bool KnowsChanges => false;

    /// <summary>Dimensioni visibili attuali della finestra (senza ombra/bordi invisibili), in pixel fisici.</summary>
    public static Rectangle VisibleBounds(IntPtr hwnd)
    {
        if (!GetWindowRect(hwnd, out var r)) return Rectangle.Empty;
        if (DwmGetWindowAttribute(hwnd, 9 /*EXTENDED_FRAME_BOUNDS*/, out var f, Marshal.SizeOf<RECT>()) == 0)
            return Rectangle.FromLTRB(f.Left, f.Top, f.Right, f.Bottom);
        return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
    }

    public WindowGrabber(IntPtr hwnd, int outW, int outH)
    {
        _hwnd = hwnd;
        _out = new DibSurface(outW, outH);
        _out.Clear();
    }

    public GrabResult Grab(int timeoutMs)
    {
        if (!IsWindow(_hwnd)) throw new InvalidOperationException(L("La finestra condivisa è stata chiusa."));
        if (IsIconic(_hwnd)) return GrabResult.NoChange;   // ridotta a icona: resta l'ultima immagine
        if (!GetWindowRect(_hwnd, out var wr)) return GrabResult.Failed;
        int sw = wr.Right - wr.Left, sh = wr.Bottom - wr.Top;
        if (sw <= 0 || sh <= 0) return GrabResult.NoChange;

        if (_src == null || _src.Width != sw || _src.Height != sh)
        {
            _src?.Dispose();
            _src = new DibSurface(sw, sh);
        }
        if (!PrintWindow(_hwnd, _src.Dc, 2 /*PW_RENDERFULLCONTENT*/)) return GrabResult.Failed;

        // parte visibile (senza i bordi trasparenti attorno alla finestra)
        var vb = VisibleBounds(_hwnd);
        int cx = Math.Clamp(vb.Left - wr.Left, 0, sw - 1), cy = Math.Clamp(vb.Top - wr.Top, 0, sh - 1);
        int cw = Math.Clamp(vb.Width, 1, sw - cx), ch = Math.Clamp(vb.Height, 1, sh - cy);

        double scale = Math.Min((double)_out.Width / cw, (double)_out.Height / ch);
        int dw = Math.Max(2, (int)(cw * scale) & ~1), dh = Math.Max(2, (int)(ch * scale) & ~1);
        dw = Math.Min(dw, _out.Width); dh = Math.Min(dh, _out.Height);
        int dx = (_out.Width - dw) / 2 & ~1, dy = (_out.Height - dh) / 2 & ~1;

        _out.Clear();
        Scaler.Scale((byte*)_src.Bits + (long)cy * _src.Stride + (long)cx * 4, _src.Stride, cw, ch,
                     (byte*)_out.Bits + (long)dy * _out.Stride + (long)dx * 4, _out.Stride, dw, dh);
        if (ShowCursor) CursorPainter.Draw(_out.Dc, new Rectangle(wr.Left + cx, wr.Top + cy, cw, ch), dx, dy, dw, dh);
        return GrabResult.Frame;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _src?.Dispose();
        _out.Dispose();
    }
}
