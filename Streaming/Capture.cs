// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Runtime.InteropServices;

namespace Concilium;

public enum GrabResult { Frame, NoChange, Failed }

/// <summary>Sorgente di immagini: riempie un'immagine BGRA (Width x Height) leggibile da Bits.</summary>
public interface IFrameSource : IDisposable
{
    int Width { get; }
    int Height { get; }
    IntPtr Bits { get; }
    int Stride { get; }
    bool ShowCursor { get; set; }
    /// <summary>True se la sorgente sa dire da sola quando l'immagine non è cambiata (NoChange).</summary>
    bool KnowsChanges { get; }
    GrabResult Grab(int timeoutMs);
}

/// <summary>Immagine BGRA in memoria con un contesto GDI per disegnarci sopra.</summary>
public sealed class DibSurface : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight; public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);

    readonly IntPtr _bmp, _old;
    public IntPtr Dc { get; }
    public IntPtr Bits { get; }
    public int Width { get; }
    public int Height { get; }
    public int Stride => Width * 4;

    public DibSurface(int w, int h)
    {
        Width = w; Height = h;
        Dc = CreateCompatibleDC(IntPtr.Zero);
        var bi = new BITMAPINFOHEADER { biSize = Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        _bmp = CreateDIBSection(Dc, ref bi, 0, out var bits, IntPtr.Zero, 0);
        if (_bmp == IntPtr.Zero) { DeleteDC(Dc); throw new InvalidOperationException(L("Impossibile creare l'immagine di cattura.")); }
        Bits = bits;
        _old = SelectObject(Dc, _bmp);
    }

    public unsafe void Clear() => new Span<byte>((void*)Bits, Stride * Height).Clear();

    public void Dispose()
    {
        SelectObject(Dc, _old);
        DeleteObject(_bmp);
        DeleteDC(Dc);
    }
}

/// <summary>Disegna il cursore del mouse su un'immagine.</summary>
public static class CursorPainter
{
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int cbSize, flags; public IntPtr hCursor; public POINT pt; }
    [StructLayout(LayoutKind.Sequential)] struct ICONINFO { public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO ci);
    [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr icon, out ICONINFO info);
    [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);

    /// <summary>area = zona dello schermo (pixel fisici) che nell'immagine occupa il rettangolo (dx,dy,dw,dh).</summary>
    public static void Draw(IntPtr hdc, Rectangle area, int dx, int dy, int dw, int dh)
    {
        var ci = new CURSORINFO { cbSize = Marshal.SizeOf<CURSORINFO>() };
        if (!GetCursorInfo(ref ci) || (ci.flags & 1) == 0 || ci.hCursor == IntPtr.Zero) return;
        if (!area.Contains(ci.pt.X, ci.pt.Y)) return;
        if (!GetIconInfo(ci.hCursor, out var ii)) return;
        try
        {
            double sx = (double)dw / area.Width, sy = (double)dh / area.Height;
            int x = dx + (int)((ci.pt.X - ii.xHotspot - area.X) * sx);
            int y = dy + (int)((ci.pt.Y - ii.yHotspot - area.Y) * sy);
            DrawIconEx(hdc, x, y, ci.hCursor, 0, 0, 0, IntPtr.Zero, 3);
        }
        finally
        {
            if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask);
            if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor);
        }
    }
}

/// <summary>Ridimensionamento BGRA a media di area (nitido per testo e interfacce).</summary>
public static unsafe class Scaler
{
    public static void Scale(byte* src, int srcStride, int sw, int sh, byte* dst, int dstStride, int dw, int dh)
    {
        if (sw <= 0 || sh <= 0 || dw <= 0 || dh <= 0) return;
        if (sw == dw && sh == dh)
        {
            for (int y = 0; y < dh; y++) Buffer.MemoryCopy(src + (long)y * srcStride, dst + (long)y * dstStride, dw * 4, dw * 4);
            return;
        }
        var xs0 = new int[dw]; var xs1 = new int[dw];
        for (int i = 0; i < dw; i++)
        {
            int a = (int)((long)i * sw / dw), b = (int)((long)(i + 1) * sw / dw);
            a = Math.Min(a, sw - 1);
            b = Math.Min(Math.Max(b, a + 1), sw);
            xs0[i] = a; xs1[i] = b;
        }
        for (int dy = 0; dy < dh; dy++)
        {
            int y0 = Math.Min((int)((long)dy * sh / dh), sh - 1);
            int y1 = Math.Min(Math.Max((int)((long)(dy + 1) * sh / dh), y0 + 1), sh);
            uint* drow = (uint*)(dst + (long)dy * dstStride);
            for (int dx = 0; dx < dw; dx++)
            {
                int x0 = xs0[dx], x1 = xs1[dx];
                uint b = 0, g = 0, r = 0;
                for (int y = y0; y < y1; y++)
                {
                    uint* p = (uint*)(src + (long)y * srcStride) + x0;
                    for (int x = x0; x < x1; x++)
                    {
                        uint v = *p++;
                        b += v & 0xFF; g += (v >> 8) & 0xFF; r += (v >> 16) & 0xFF;
                    }
                }
                uint n = (uint)((y1 - y0) * (x1 - x0));
                drow[dx] = 0xFF000000u | ((r / n) << 16) | ((g / n) << 8) | (b / n);
            }
        }
    }
}
