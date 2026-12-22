// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
namespace Concilium;

/// <summary>
/// Conversione tra BGRA (lo schermo) e NV12 (il formato che vuole l'H.264).
/// Matrice BT.709, gamma "limited" (16-235). Il frame codificato ha lati multipli di 16:
/// l'eccedenza è nera e chi guarda la ritaglia, così encoder e decoder non devono gestire il ritaglio.
/// </summary>
public static unsafe class Nv12
{
    public static int Coded(int v) => (v + 15) & ~15;

    public static int BufferSize(int w, int h) => Coded(w) * Coded(h) * 3 / 2;

    /// <summary>src = pixel BGRA (4 byte per pixel, stride in byte); dst = buffer NV12 di dimensione BufferSize(w,h).</summary>
    public static void FromBgra(IntPtr src, int srcStride, int w, int h, byte[] dst)
    {
        int cw = Coded(w), ch = Coded(h);
        if (dst.Length < cw * ch * 3 / 2) throw new ArgumentException("NV12 buffer too small");

        fixed (byte* pd = dst)
        {
            IntPtr dptr = (IntPtr)pd;
            int pairs = ch / 2;
            var opt = new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 4) };
            Parallel.For(0, pairs, opt, pair => ConvertPair(src, srcStride, w, h, dptr, cw, ch, pair));
        }
    }

    static void ConvertPair(IntPtr src, int stride, int w, int h, IntPtr dst, int cw, int ch, int pair)
    {
        byte* d = (byte*)dst;
        int y0 = pair * 2, y1 = y0 + 1;
        byte* yRow0 = d + y0 * cw;
        byte* yRow1 = d + y1 * cw;
        byte* uv = d + cw * ch + pair * cw;
        bool ok0 = y0 < h, ok1 = y1 < h;
        byte* s0 = (byte*)src + (long)y0 * stride;
        byte* s1 = (byte*)src + (long)y1 * stride;

        for (int x = 0; x < cw; x += 2)
        {
            int sumR = 0, sumG = 0, sumB = 0;
            for (int j = 0; j < 2; j++)
            {
                bool rowOk = j == 0 ? ok0 : ok1;
                byte* s = j == 0 ? s0 : s1;
                byte* yr = j == 0 ? yRow0 : yRow1;
                for (int i = 0; i < 2; i++)
                {
                    int px = x + i, b = 0, g = 0, r = 0;
                    if (rowOk && px < w)
                    {
                        byte* p = s + px * 4;
                        b = p[0]; g = p[1]; r = p[2];
                    }
                    yr[px] = (byte)(((47 * r + 157 * g + 16 * b + 128) >> 8) + 16);
                    sumR += r; sumG += g; sumB += b;
                }
            }
            int u = ((-26 * sumR - 87 * sumG + 113 * sumB + 512) >> 10) + 128;
            int v = ((112 * sumR - 102 * sumG - 10 * sumB + 512) >> 10) + 128;
            uv[x] = (byte)(u < 0 ? 0 : u > 255 ? 255 : u);
            uv[x + 1] = (byte)(v < 0 ? 0 : v > 255 ? 255 : v);
        }
    }

    /// <summary>
    /// nv12: piano Y (altezza codedH, stride yStride) seguito dal piano UV.
    /// dst: BGRA w*h*4, solo la parte visibile (ritaglio).
    /// </summary>
    public static void ToBgra(byte[] nv12, int yStride, int codedH, int w, int h, byte[] dst)
    {
        if (dst.Length < w * h * 4) throw new ArgumentException("BGRA buffer too small");
        int uvOffset = yStride * codedH;
        if (nv12.Length < uvOffset + yStride * (codedH / 2)) throw new ArgumentException("NV12 buffer too small");

        fixed (byte* pn = nv12)
        fixed (byte* pd = dst)
        {
            IntPtr nptr = (IntPtr)pn, dptr = (IntPtr)pd;
            var opt = new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 4) };
            Parallel.For(0, (h + 1) / 2, opt, pair =>
            {
                byte* n = (byte*)nptr;
                byte* o = (byte*)dptr;
                byte* uv = n + uvOffset + pair * yStride;
                for (int j = 0; j < 2; j++)
                {
                    int y = pair * 2 + j;
                    if (y >= h) break;
                    byte* yr = n + (long)y * yStride;
                    byte* dr = o + (long)y * w * 4;
                    for (int x = 0; x < w; x++)
                    {
                        int c = yr[x] - 16;
                        int ux = x & ~1;
                        int dU = uv[ux] - 128, eV = uv[ux + 1] - 128;
                        int r = (298 * c + 459 * eV + 128) >> 8;
                        int g = (298 * c - 55 * dU - 136 * eV + 128) >> 8;
                        int b = (298 * c + 541 * dU + 128) >> 8;
                        dr[x * 4 + 0] = (byte)(b < 0 ? 0 : b > 255 ? 255 : b);
                        dr[x * 4 + 1] = (byte)(g < 0 ? 0 : g > 255 ? 255 : g);
                        dr[x * 4 + 2] = (byte)(r < 0 ? 0 : r > 255 ? 255 : r);
                        dr[x * 4 + 3] = 255;
                    }
                }
            });
        }
    }

    /// <summary>Somma di controllo veloce di un'immagine: serve a capire se lo schermo è cambiato.</summary>
    public static ulong Checksum(IntPtr p, int bytes)
    {
        ulong h = 1469598103934665603UL;
        ulong* q = (ulong*)p;
        int n = bytes / 8;
        for (int i = 0; i < n; i++) h = (h ^ q[i]) * 1099511628211UL;
        return h;
    }
}
