// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Runtime.InteropServices;

namespace Concilium;

/// <summary>Immagine BGRA in memoria non gestita, ridimensionabile.</summary>
public sealed class BgraBuffer : IDisposable
{
    public IntPtr Ptr { get; private set; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    public int Stride => Width * 4;

    public void Resize(int w, int h)
    {
        if (w == Width && h == Height && Ptr != IntPtr.Zero) return;
        if (Ptr != IntPtr.Zero) Marshal.FreeHGlobal(Ptr);
        Ptr = Marshal.AllocHGlobal(w * h * 4);
        Width = w; Height = h;
    }

    public void Dispose()
    {
        if (Ptr != IntPtr.Zero) Marshal.FreeHGlobal(Ptr);
        Ptr = IntPtr.Zero;
    }
}

/// <summary>
/// Sfocatura semplice dello sfondo: senza riconoscere la persona, tiene a fuoco una zona ovale al centro
/// (dove di solito sta il volto) e sfuma gradualmente verso i bordi.
/// </summary>
public static unsafe class BackgroundBlur
{
    static byte[]? _mask;
    static int _mw, _mh;
    static byte[] _small = Array.Empty<byte>(), _tmp = Array.Empty<byte>();

    static void BuildMask(int w, int h)
    {
        if (_mask != null && _mw == w && _mh == h) return;
        _mask = new byte[w * h];
        _mw = w; _mh = h;
        double cx = w * 0.5, cy = h * 0.52, rx = w * 0.34, ry = h * 0.52;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double dx = (x - cx) / rx, dy = (y - cy) / ry;
                double d = Math.Sqrt(dx * dx + dy * dy);
                double a = Math.Clamp((d - 0.9) / 0.5, 0, 1);
                a = a * a * (3 - 2 * a);   // transizione dolce
                _mask[y * w + x] = (byte)(a * 255);
            }
    }

    static void BoxBlur(byte[] src, byte[] dst, int w, int h, int r)
    {
        // orizzontale: src -> dst ; il risultato finale (verticale) torna in src
        for (int y = 0; y < h; y++)
            for (int c = 0; c < 4; c++)
            {
                int row = y * w * 4 + c;
                int sum = 0, n = 0;
                for (int x = 0; x <= Math.Min(r, w - 1); x++) { sum += src[row + x * 4]; n++; }
                for (int x = 0; x < w; x++)
                {
                    dst[row + x * 4] = (byte)(sum / n);
                    int add = x + r + 1, sub = x - r;
                    if (add < w) { sum += src[row + add * 4]; n++; }
                    if (sub >= 0) { sum -= src[row + sub * 4]; n--; }
                }
            }
        for (int x = 0; x < w; x++)
            for (int c = 0; c < 4; c++)
            {
                int col = x * 4 + c, stride = w * 4;
                int sum = 0, n = 0;
                for (int y = 0; y <= Math.Min(r, h - 1); y++) { sum += dst[col + y * stride]; n++; }
                for (int y = 0; y < h; y++)
                {
                    src[col + y * stride] = (byte)(sum / n);
                    int add = y + r + 1, sub = y - r;
                    if (add < h) { sum += dst[col + add * stride]; n++; }
                    if (sub >= 0) { sum -= dst[col + sub * stride]; n--; }
                }
            }
    }

    public static void Apply(IntPtr bgra, int w, int h)
    {
        if (w < 16 || h < 16) return;
        BuildMask(w, h);
        int sw = Math.Max(4, w / 4), sh = Math.Max(4, h / 4);
        if (_small.Length < sw * sh * 4) { _small = new byte[sw * sh * 4]; _tmp = new byte[sw * sh * 4]; }
        fixed (byte* sm = _small)
            Scaler.Scale((byte*)bgra, w * 4, w, h, sm, sw * 4, sw, sh);
        BoxBlur(_small, _tmp, sw, sh, 3);
        BoxBlur(_small, _tmp, sw, sh, 3);

        fixed (byte* sm = _small)
        fixed (byte* mk = _mask)
        {
            byte* px = (byte*)bgra;
            for (int y = 0; y < h; y++)
            {
                float fy = Math.Clamp((y + 0.5f) * sh / h - 0.5f, 0, sh - 1.001f);
                int y0 = (int)fy; float ty = fy - y0;
                for (int x = 0; x < w; x++)
                {
                    int a = mk[y * w + x];
                    if (a == 0) continue;
                    float fx = Math.Clamp((x + 0.5f) * sw / w - 0.5f, 0, sw - 1.001f);
                    int x0 = (int)fx; float tx = fx - x0;
                    byte* p00 = sm + (y0 * sw + x0) * 4, p10 = p00 + 4, p01 = p00 + sw * 4, p11 = p01 + 4;
                    byte* d = px + (y * w + x) * 4;
                    for (int c = 0; c < 3; c++)
                    {
                        float top = p00[c] + (p10[c] - p00[c]) * tx;
                        float bot = p01[c] + (p11[c] - p01[c]) * tx;
                        float blur = top + (bot - top) * ty;
                        d[c] = (byte)(d[c] + (blur - d[c]) * a / 255f);
                    }
                }
            }
        }
    }
}

/// <summary>Qualità automatica: parte dal massimo e scende se chi guarda non regge; ogni tanto prova a risalire.</summary>
public sealed class AutoQuality
{
    public int Level { get; private set; }
    readonly int _max;
    long _lastChange;
    long _hold = 40_000;
    bool _lastWasUp;

    public AutoQuality(int max) { _max = max; Level = max; }

    /// <summary>Da chiamare una volta al secondo. newDrops = scarti avvenuti, pressure = code o CPU al limite. True se il livello è cambiato.</summary>
    public bool Update(long nowMs, int newDrops, bool pressure)
    {
        if (_lastChange == 0) _lastChange = nowMs;
        if ((newDrops > 0 || pressure) && Level > 0)
        {
            // se si scende subito dopo una risalita, la prossima prova si fa più tardi
            if (_lastWasUp && nowMs - _lastChange < 30_000) _hold = Math.Min(_hold * 2, 300_000);
            else if (nowMs - _lastChange > 180_000) _hold = 40_000;
            Level--;
            _lastChange = nowMs; _lastWasUp = false;
            return true;
        }
        if (newDrops == 0 && !pressure && Level < _max && nowMs - _lastChange >= _hold)
        {
            Level++;
            _lastChange = nowMs; _lastWasUp = true;
            return true;
        }
        return false;
    }
}
