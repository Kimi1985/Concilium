// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Runtime.InteropServices;

namespace Concilium;

/// <summary>Cattura di riserva con GDI (più lenta ma funziona ovunque): un monitor, ridimensionato alla risoluzione scelta.</summary>
public sealed class ScreenGrabber : IFrameSource
{
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int sw, int sh, int rop);

    const int SRCCOPY = 0x00CC0020, CAPTUREBLT = 0x40000000, HALFTONE = 4;

    readonly Rectangle _src;
    readonly DibSurface _dib;
    readonly IntPtr _screenDc;
    bool _disposed;

    public int Width => _dib.Width;
    public int Height => _dib.Height;
    public IntPtr Bits => _dib.Bits;
    public int Stride => _dib.Stride;
    public bool ShowCursor { get; set; } = true;
    public bool KnowsChanges => false;

    public ScreenGrabber(Rectangle source, int outW, int outH)
    {
        _src = source;
        _screenDc = GetDC(IntPtr.Zero);
        _dib = new DibSurface(outW, outH);
        if (outW != source.Width || outH != source.Height) SetStretchBltMode(_dib.Dc, HALFTONE);
    }

    public GrabResult Grab(int timeoutMs)
    {
        if (!StretchBlt(_dib.Dc, 0, 0, _dib.Width, _dib.Height, _screenDc, _src.X, _src.Y, _src.Width, _src.Height, SRCCOPY | (FullscreenWatch.Cached() ? 0 : CAPTUREBLT)))   // CAPTUREBLT con un gioco a schermo intero fa lampeggiare lo schermo
            return GrabResult.Failed;
        if (ShowCursor) CursorPainter.Draw(_dib.Dc, _src, 0, 0, _dib.Width, _dib.Height);
        return GrabResult.Frame;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _dib.Dispose();
        ReleaseDC(IntPtr.Zero, _screenDc);
    }
}
