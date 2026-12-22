// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
namespace Concilium;

/// <summary>Utilità sul flusso H.264 in formato "Annex B" (unità separate da 00 00 01 / 00 00 00 01).</summary>
public static class H264Nal
{
    public const int NonIdr = 1, Idr = 5, Sps = 7, Pps = 8;

    public readonly record struct Unit(int Start, int End, int Type);   // Start = inizio del codice di avvio

    public static List<Unit> Parse(byte[] d, int len)
    {
        var list = new List<Unit>();
        int i = 0, cur = -1, curType = 0;
        while (i + 3 <= len)
        {
            if (d[i] == 0 && d[i + 1] == 0 && d[i + 2] == 1)
            {
                int start = i > 0 && d[i - 1] == 0 ? i - 1 : i;   // codice a 4 byte
                if (cur >= 0) list.Add(new Unit(cur, start, curType));
                cur = start;
                curType = i + 3 < len ? d[i + 3] & 0x1F : 0;
                i += 3;
            }
            else i++;
        }
        if (cur >= 0) list.Add(new Unit(cur, len, curType));
        return list;
    }

    public static bool HasType(byte[] d, int len, int type)
    {
        foreach (var u in Parse(d, len)) if (u.Type == type) return true;
        return false;
    }

    /// <summary>SPS + PPS presenti nel flusso (con i loro codici di avvio), oppure null.</summary>
    public static byte[]? ExtractParameterSets(byte[] d, int len)
    {
        using var ms = new MemoryStream();
        foreach (var u in Parse(d, len))
            if (u.Type == Sps || u.Type == Pps) ms.Write(d, u.Start, u.End - u.Start);
        return ms.Length > 0 ? ms.ToArray() : null;
    }

    /// <summary>Se il quadro contiene un IDR ma non SPS/PPS, li antepone (chi inizia a guardare ne ha bisogno).</summary>
    public static byte[] EnsureParameterSets(byte[] d, int len, byte[]? paramSets, out int newLen)
    {
        if (paramSets == null || paramSets.Length == 0) { newLen = len; return d; }
        bool idr = false, sps = false;
        foreach (var u in Parse(d, len)) { if (u.Type == Idr) idr = true; if (u.Type == Sps) sps = true; }
        if (!idr || sps) { newLen = len; return d; }

        var o = new byte[paramSets.Length + len];
        Buffer.BlockCopy(paramSets, 0, o, 0, paramSets.Length);
        Buffer.BlockCopy(d, 0, o, paramSets.Length, len);
        newLen = o.Length;
        return o;
    }
}
