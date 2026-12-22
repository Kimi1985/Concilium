// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Concilium;

/// <summary>Lancio dei dadi dai comandi della chat: /2d6, /1d8+1, /4d6 max 3, /2d20 min 1 …</summary>
static class Dice
{
    public const string Mark = "🎲";      // i messaggi di lancio iniziano così: la chat mette in grassetto ciò che sta tra ** **

    static readonly Regex Looks = new(@"^/\s*\d+\s*d\s*\d", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex Term = new(@"\G\s*(?<sign>[+-])?\s*(?:(?<x>\d{1,3})\s*d\s*(?<y>\d{1,3})(?:\s*(?<kind>max|min)\s*(?<z>\d{1,3}))?|(?<k>\d{1,6}))\s*",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Il testo ha l'aspetto di un lancio (inizia con /, un numero e una d): se poi non è valido lo si segnala, non lo si manda come chat.</summary>
    public static bool LooksLikeRoll(string text) => Looks.IsMatch(text);

    /// <summary>Esegue il lancio. result = testo da scrivere in chat; false se la formula non è valida.</summary>
    public static bool TryRoll(string input, out string result)
    {
        result = "";
        string s = input.Trim();
        if (s.Length < 2 || s[0] != '/') return false;
        s = s[1..];

        var parts = new List<string>();          // dadi in ordine, già formattati
        long total = 0;
        int dice = 0, pos = 0, terms = 0;
        var detail = new List<string>();

        while (pos < s.Length)
        {
            var m = Term.Match(s, pos);
            if (!m.Success || m.Length == 0 || m.Index != pos) return false;
            pos += m.Length;
            if (++terms > 20) return false;
            bool hasSign = m.Groups["sign"].Success;
            if (terms > 1 && !hasSign) return false;   // dopo il primo ci vuole + o -
            int sign = hasSign && m.Groups["sign"].Value == "-" ? -1 : 1;

            if (m.Groups["k"].Success)
            {
                total += sign * long.Parse(m.Groups["k"].Value);
                continue;
            }
            int x = int.Parse(m.Groups["x"].Value), y = int.Parse(m.Groups["y"].Value);
            if (x < 1 || x > 100 || y < 1 || y > 100) return false;
            var rolls = new int[x];
            for (int i = 0; i < x; i++) rolls[i] = RandomNumberGenerator.GetInt32(1, y + 1);
            dice += x;

            if (m.Groups["kind"].Success)
            {
                int z = int.Parse(m.Groups["z"].Value);
                if (z < 1 || z > x) return false;
                bool max = m.Groups["kind"].Value.Equals("max", StringComparison.OrdinalIgnoreCase);
                var sorted = max ? rolls.OrderByDescending(v => v).ToArray() : rolls.OrderBy(v => v).ToArray();
                long keep = 0;
                for (int i = 0; i < x; i++)
                {
                    if (i < z) keep += sorted[i];
                    detail.Add(i < z ? "**" + sorted[i] + "**" : sorted[i].ToString());
                }
                total += sign * keep;
            }
            else
            {
                long sum = 0;
                foreach (int v in rolls) { sum += v; detail.Add(v.ToString()); }
                total += sign * sum;
            }
        }
        if (dice == 0 || terms == 0) return false;

        var sb = new StringBuilder(Mark).Append(' ');
        sb.Append(Regex.Replace(input.Trim(), @"\s+", " ")).Append(" → **").Append(total).Append("**");
        if (dice < 11) sb.Append(" (").Append(string.Join(", ", detail)).Append(')');
        result = sb.ToString();
        return true;
    }
}
