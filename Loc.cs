// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Concilium;

/// <summary>Una lingua disponibile (letta dal blocco "meta" del suo file Lang/xx.json).</summary>
public sealed record LangInfo(string Code, string Name, string Plural, bool Rtl, string Font, int Order);

/// <summary>
/// Traduzioni. Il testo originale (italiano) fa da chiave: L("Condividi schermo…"). Ogni lingua è un file Lang/&lt;codice&gt;.json
/// incorporato nel programma; per aggiungerne una basta aggiungere il file (vedi Lang/LEGGIMI.md): nessun altro punto del codice cambia.
/// Se una voce manca in una lingua si usa l'inglese e, in ultima istanza, il testo originale italiano.
/// </summary>
public static class Loc
{
    sealed class Table
    {
        public required LangInfo Info;
        public required Dictionary<string, string> Single;
        public required Dictionary<string, Dictionary<string, string>> Forms;
    }

    static readonly Dictionary<string, Table> _all = new(StringComparer.OrdinalIgnoreCase);
    static Table? _cur, _en;
    static string[] _fontChoices = { "Segoe UI" };
    static string _family = "Segoe UI";

    /// <summary>Codice della lingua in uso (es. "it", "pt-BR").</summary>
    public static string Code { get; private set; } = "it";
    /// <summary>Lingua con scrittura da destra a sinistra (arabo).</summary>
    public static bool Rtl { get; private set; }
    public static string FontFamily => _family;

    /// <summary>Le lingue disponibili, nell'ordine in cui compaiono nell'elenco dei Settaggi.</summary>
    public static IReadOnlyList<LangInfo> Languages => _all.Values.Select(t => t.Info).OrderBy(i => i.Order).ThenBy(i => i.Code).ToList();

    static Loc()
    {
        var asm = Assembly.GetExecutingAssembly();
        foreach (var res in asm.GetManifestResourceNames())
        {
            if (!res.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || !res.Contains(".Lang.", StringComparison.Ordinal)) continue;
            try
            {
                using var s = asm.GetManifestResourceStream(res)!;
                var t = Parse(s);
                if (t != null) _all[t.Info.Code] = t;
            }
            catch { /* un file di lingua rovinato non deve impedire l'avvio: quella lingua semplicemente non compare */ }
        }
        _all.TryGetValue("en", out _en);
    }

    static Table? Parse(Stream s)
    {
        using var doc = JsonDocument.Parse(s, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        var root = doc.RootElement;
        var m = root.GetProperty("meta");
        string code = m.GetProperty("code").GetString()!;
        var info = new LangInfo(code, m.GetProperty("name").GetString()!,
            m.TryGetProperty("plural", out var pl) ? pl.GetString()! : "one-other",
            m.TryGetProperty("rtl", out var r) && r.GetBoolean(),
            m.TryGetProperty("font", out var f) ? f.GetString()! : "Segoe UI",
            m.TryGetProperty("order", out var o) ? o.GetInt32() : 100);
        var single = new Dictionary<string, string>();
        var forms = new Dictionary<string, Dictionary<string, string>>();
        if (root.TryGetProperty("strings", out var strings))
            foreach (var p in strings.EnumerateObject())
            {
                if (p.Value.ValueKind == JsonValueKind.String) single[p.Name] = p.Value.GetString()!;
                else if (p.Value.ValueKind == JsonValueKind.Object)
                {
                    var d = new Dictionary<string, string>();
                    foreach (var q in p.Value.EnumerateObject()) d[q.Name] = q.Value.GetString()!;
                    forms[p.Name] = d;
                }
            }
        return new Table { Info = info, Single = single, Forms = forms };
    }

    // ---------------------------------------------------------------- scelta della lingua

    /// <summary>"auto" = lingua di Windows (se disponibile, altrimenti inglese); oppure un codice di lingua.</summary>
    public static void Init(string? setting)
    {
        string code = setting is null or "" or "auto" ? Detect() : setting;
        if (!_all.TryGetValue(code, out var t)) { _all.TryGetValue("en", out t); }
        _cur = t;
        Code = t?.Info.Code ?? "it";
        Rtl = t?.Info.Rtl ?? false;
        _family = PickFont(t?.Info.Font ?? "Segoe UI");
    }

    /// <summary>Lingua dell'interfaccia di Windows (non si usa CultureInfo: il programma è in modalità globalizzazione invariante).</summary>
    public static string Detect()
    {
        int id;
        try { id = GetUserDefaultUILanguage(); } catch { return "en"; }
        int primary = id & 0x3FF;
        string code = primary switch
        {
            0x10 => "it",
            0x09 => "en",
            0x04 => id is 0x0404 or 0x0C04 or 0x1404 || id == 0x7C04 ? "zh-TW" : "zh-CN",   // scrittura tradizionale: nessun file disponibile → ripiega sull'inglese
            0x0A => "es",
            0x39 => "hi",
            0x01 => "ar",
            0x16 => id == 0x0816 ? "pt-PT" : "pt-BR",
            0x0C => "fr",
            0x11 => "ja",
            0x21 => "id",
            0x19 => "ru",
            _ => "en",
        };
        return _all.ContainsKey(code) ? code : "en";
    }

    [DllImport("kernel32.dll")] static extern ushort GetUserDefaultUILanguage();

    static string PickFont(string wanted)
    {
        // il font indicato dalla lingua (può essere un elenco "A|B|C"); se non è installato ripiega su Segoe UI
        _fontChoices = wanted.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        try
        {
            var installed = new System.Drawing.Text.InstalledFontCollection().Families.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var c in _fontChoices) if (installed.Contains(c)) return c;
        }
        catch { }
        return "Segoe UI";
    }

    // ---------------------------------------------------------------- font

    /// <summary>Font dell'interfaccia nella lingua scelta (i caratteri cinesi, giapponesi, hindi… hanno il loro font di Windows).</summary>
    public static Font UiFont(float size, FontStyle style = FontStyle.Regular) => new(_family, size, style);

    /// <summary>Titoli: «Segoe UI Semibold» per le lingue con alfabeto latino/cirillico/arabo, grassetto per le altre.</summary>
    public static Font TitleFont(float size)
    {
        if (_family == "Segoe UI")
        {
            try { return new Font("Segoe UI Semibold", size); } catch { }
        }
        return new Font(_family, size, FontStyle.Bold);
    }

    // ---------------------------------------------------------------- traduzione

    const string CtxSep = "::";

    static string Key(string text, string? ctx) => ctx == null ? text : ctx + CtxSep + text;

    /// <summary>Traduce un testo. Con ctx si distinguono voci uguali in italiano ma diverse altrove (es. «Annulla»: annulla l'azione / annulla l'ultimo tratto).</summary>
    public static string L(string text, string? ctx = null)
    {
        string k = Key(text, ctx);
        if (_cur != null && _cur.Single.TryGetValue(k, out var s)) return s;
        if (_cur != null && _cur.Forms.TryGetValue(k, out var f) && f.TryGetValue("other", out var o)) return o;
        if (_cur?.Info.Code != "it" && _en != null && _cur != _en && _en.Single.TryGetValue(k, out var e)) return e;
        return text;
    }

    /// <summary>Traduce e inserisce i valori ({0}, {1}…).</summary>
    public static string LF(string text, params object?[] args) => Fmt(L(text), text, args);

    /// <summary>Come LF ma con un contesto.</summary>
    public static string LFc(string ctx, string text, params object?[] args) => Fmt(L(text, ctx), text, args);

    // un segnaposto sbagliato in una traduzione non deve mai far cadere il programma: in quel caso si usa il testo originale
    static string Fmt(string pattern, string original, object?[] args)
    {
        try { return string.Format(CultureInfo.InvariantCulture, pattern, args); }
        catch (FormatException) { return string.Format(CultureInfo.InvariantCulture, original, args); }
    }

    /// <summary>Testo con singolare/plurale secondo le regole della lingua; {0} è il numero. one = forma italiana al singolare, other = plurale.</summary>
    public static string LN(string one, string other, long n)
    {
        // lingua scelta → inglese → italiano; le forme di plurale seguono le regole della lingua che ha fornito la voce
        foreach (var t in new[] { _cur, _cur == _en ? null : _en })
        {
            if (t == null || t.Info.Code == "it") continue;
            if (t.Forms.TryGetValue(one, out var f))
            {
                string cat = PluralCategory(t.Info.Plural, n);
                if (f.TryGetValue(cat, out var p) || f.TryGetValue("other", out p)) return Fmt(p, n == 1 ? one : other, new object[] { n });
            }
            else if (t.Single.TryGetValue(one, out var sp)) return Fmt(sp, n == 1 ? one : other, new object[] { n });
        }
        return Fmt(n == 1 ? one : other, other, new object[] { n });
    }

    /// <summary>Categoria di plurale (zero, one, two, few, many, other) secondo le regole CLDR delle lingue supportate.</summary>
    public static string PluralCategory(string rule, long n)
    {
        long a = Math.Abs(n);
        switch (rule)
        {
            case "none": return "other";                                   // giapponese, cinese, indonesiano
            case "one-other": return a == 1 ? "one" : "other";             // italiano, inglese, spagnolo
            case "zero-one": return a is 0 or 1 ? "one" : "other";         // francese, portoghese brasiliano, hindi
            case "ru":                                                     // russo
            {
                long m10 = a % 10, m100 = a % 100;
                if (m10 == 1 && m100 != 11) return "one";
                if (m10 is >= 2 and <= 4 && m100 is not (>= 12 and <= 14)) return "few";
                return "many";
            }
            case "ar":                                                     // arabo
            {
                if (a == 0) return "zero";
                if (a == 1) return "one";
                if (a == 2) return "two";
                long m100 = a % 100;
                if (m100 is >= 3 and <= 10) return "few";
                if (m100 is >= 11 and <= 99) return "many";
                return "other";
            }
            default: return a == 1 ? "one" : "other";
        }
    }

}


/// <summary>Scorciatoie per scrivere le traduzioni nel codice: L("testo"), LF("testo {0}", valore), LN("una persona", "{0} persone", n).</summary>
public static class Tr
{
    public static string L(string text, string? ctx = null) => Loc.L(text, ctx);
    public static string LF(string text, params object?[] args) => Loc.LF(text, args);
    public static string LFc(string ctx, string text, params object?[] args) => Loc.LFc(ctx, text, args);
    public static string LN(string one, string other, long n) => Loc.LN(one, other, n);
}
