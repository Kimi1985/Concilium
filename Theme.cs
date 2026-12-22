// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Runtime.InteropServices;

namespace Concilium;

/// <summary>
/// Aspetto dell'applicazione: tema chiaro / scuro / automatico (come Windows) e dimensione dell'interfaccia.
/// Ogni finestra chiama Theme.Apply(this) a fine costruzione e poi si aggiorna da sola quando l'aspetto cambia.
/// </summary>
static class Theme
{
    public static int Mode { get; private set; }      // 0 automatico, 1 chiaro, 2 scuro
    public static int Scale => 100;                   // dimensione dell'interfaccia fissa (opzione rimossa)
    public static float Factor => 1f;
    public static bool Dark { get; private set; }

    public static Color Bg, Surface, Hover, Border, Text, Muted, Accent, AccentText, Danger, Priv, Field;

    public static event Action? Changed;

    static readonly Dictionary<Form, float> _applied = new();   // fattore di scala già applicato a ogni finestra

    static Theme() { Resolve(); }

    public static string[] ModeNames => new[] { Loc.L("Automatico (come Windows)"), Loc.L("Chiaro"), Loc.L("Scuro") };
    

    public static void Set(int mode)
    {
        mode = Math.Clamp(mode, 0, 2);
        if (mode == Mode && Surface != default) return;
        Mode = mode;
        Resolve();
        Changed?.Invoke();
    }

    /// <summary>Per l'automatico: legge dal registro se Windows usa il tema scuro per le app.</summary>
    static bool WindowsDark()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return false; }
    }

    static void Resolve()
    {
        Dark = Mode == 2 || (Mode == 0 && WindowsDark());
        if (Dark)
        {
            Bg = Color.FromArgb(0x1B, 0x1D, 0x23);
            Surface = Color.FromArgb(0x27, 0x2A, 0x33);
            Field = Color.FromArgb(0x21, 0x24, 0x2B);
            Hover = Color.FromArgb(0x35, 0x39, 0x45);
            Border = Color.FromArgb(0x3C, 0x41, 0x4E);
            Text = Color.FromArgb(0xE9, 0xEA, 0xEE);
            Muted = Color.FromArgb(0x95, 0x9B, 0xA8);
            Accent = Color.FromArgb(0x4C, 0x8D, 0xF6);
            Danger = Color.FromArgb(0xD6, 0x45, 0x45);
            Priv = Color.FromArgb(0xC0, 0x8B, 0xEE);
        }
        else
        {
            Bg = Color.FromArgb(0xF3, 0xF4, 0xF7);
            Surface = Color.FromArgb(0xFF, 0xFF, 0xFF);
            Field = Color.FromArgb(0xFF, 0xFF, 0xFF);
            Hover = Color.FromArgb(0xE6, 0xEA, 0xF2);
            Border = Color.FromArgb(0xCF, 0xD4, 0xDE);
            Text = Color.FromArgb(0x1B, 0x1D, 0x23);
            Muted = Color.FromArgb(0x6B, 0x72, 0x80);
            Accent = Color.FromArgb(0x2B, 0x6C, 0xE6);
            Danger = Color.FromArgb(0xC6, 0x28, 0x28);
            Priv = Color.FromArgb(0x8E, 0x44, 0xC8);
        }
        AccentText = Color.White;
    }

    // ---------------------------------------------------------------- applicazione a una finestra

    /// <param name="scaleWindow">false per le finestre con video: si adattano il tema ma non la dimensione.</param>
    public static void Apply(Form f, bool scaleWindow = true)
    {
        if (!_applied.ContainsKey(f))
        {
            _applied[f] = 1f;
            Action h = () => { if (!f.IsDisposed) { FitText.Reset(); Refresh(f, scaleWindow); } };
            Changed += h;
            f.HandleCreated += (_, _) => DarkTitle(f);
            f.Load += (_, _) => RtlLayout.Apply(f);
            if (AppIcon.Window is { } appIcon) f.Icon = appIcon;
            FitText.Hook(f);
            f.Shown += (_, _) => FitText.Apply(f);   // a finestra già impaginata: prima le larghezze non sono quelle vere
            var away = new FocusAway(f);
            Application.AddMessageFilter(away);
            f.Disposed += (_, _) => { Changed -= h; _applied.Remove(f); Application.RemoveMessageFilter(away); };
            // a prima applicazione le etichette grigie/rosse del codice diventano ruoli del tema
            Tag(f);
        }
        Refresh(f, scaleWindow);
    }

    /// <summary>Tema e ruoli per un pezzo di finestra costruito dopo l'apertura (pagine create al primo uso).</summary>
    public static void ApplyTo(Control c)
    {
        Tag(c);
        Style(c);
    }

    static void Tag(Control c)
    {
        foreach (Control ch in c.Controls)
        {
            if (ch is Label l && l.Tag == null)
            {
                if (l.ForeColor == Color.Gray || l.ForeColor == Color.DimGray) l.Tag = "muted";
                else if (l.ForeColor == Color.Firebrick) l.Tag = "danger";
            }
            Tag(ch);
        }
    }

    static void Refresh(Form f, bool scaleWindow)
    {
        f.SuspendLayout();
        f.BackColor = Bg;
        f.ForeColor = Text;
        foreach (Control c in f.Controls) Style(c);
        f.ResumeLayout(true);
        DarkTitle(f);
        f.Invalidate(true);
    }

    static void Style(Control c)
    {
        switch (c)
        {
            case Card card:
                card.BackColor = Surface;
                card.ForeColor = Text;
                card.Invalidate();
                break;
            case NavItem nav:
                nav.Invalidate();
                break;
            case Panel pl when pl.Tag as string == "plain":     // righe dentro un riquadro: prendono il colore del riquadro
                pl.BackColor = Color.Transparent;
                pl.ForeColor = Text;
                break;
            case Button sw when sw.Tag as string == "swatch":   // campioni di colore: tengono il proprio colore
                sw.FlatStyle = FlatStyle.Flat;
                sw.UseVisualStyleBackColor = false;
                sw.FlatAppearance.BorderColor = Border;
                sw.Cursor = Cursors.Hand;
                break;
            case RadioButton rb when rb.Appearance == Appearance.Button:
                rb.FlatStyle = FlatStyle.Flat;
                rb.UseVisualStyleBackColor = false;
                rb.Cursor = Cursors.Hand;
                rb.FlatAppearance.BorderColor = rb.Checked ? Accent : Border;
                rb.FlatAppearance.MouseOverBackColor = rb.Checked ? Accent : Hover;
                rb.FlatAppearance.CheckedBackColor = Accent;
                rb.BackColor = rb.Checked ? Accent : Surface;
                rb.ForeColor = rb.Checked ? AccentText : Text;
                break;
            case Button b:
                b.FlatStyle = FlatStyle.Flat;
                b.UseVisualStyleBackColor = false;
                bool accent = b.Tag as string == "accent";
                b.BackColor = accent ? Accent : Surface;
                b.ForeColor = accent ? AccentText : Text;
                b.FlatAppearance.BorderColor = accent ? Accent : Border;
                b.FlatAppearance.MouseOverBackColor = accent ? Color.FromArgb(Math.Min(255, Accent.R + 18), Math.Min(255, Accent.G + 18), Math.Min(255, Accent.B + 18)) : Hover;
                b.FlatAppearance.MouseDownBackColor = Accent;
                b.Cursor = Cursors.Hand;
                break;
            case CheckBox cb when cb.Appearance == Appearance.Button && cb.Tag as string == "tool":
                StyleTool(cb);
                break;
            case CheckBox cb when cb.Appearance == Appearance.Button:
                StyleToggle(cb);
                break;
            case CheckBox cb:
                cb.ForeColor = Text;
                break;
            case RichTextBox rt:
                rt.BackColor = Field;
                rt.ForeColor = Text;
                break;
            case TextBox tb:
                tb.BackColor = Field;
                tb.ForeColor = Text;
                tb.BorderStyle = tb.Tag as string == "flat" ? BorderStyle.None : BorderStyle.FixedSingle;
                break;
            case ComboBox cm:
                cm.FlatStyle = FlatStyle.Flat;
                cm.BackColor = Field;
                cm.ForeColor = Text;
                ComboBorder.Attach(cm);
                break;
            case ListBox lb:
                lb.BackColor = Field;
                lb.ForeColor = Text;
                if (lb.Tag as string != "flat") lb.BorderStyle = BorderStyle.FixedSingle;
                break;
            case ListView lv:
                lv.BackColor = Field;
                lv.ForeColor = Text;
                if (lv.Tag as string != "flat") lv.BorderStyle = BorderStyle.FixedSingle;
                break;
            case TrackBar tr:
                tr.BackColor = tr.Parent is { } tp && tp.BackColor != Color.Transparent ? tp.BackColor : (tr.Parent?.Parent?.BackColor ?? Bg);
                break;
            case Label l:
                l.ForeColor = (l.Tag as string) switch { "muted" or "head" => Muted, "danger" => Danger, _ => Text };
                break;
            case GroupBox g:
                g.ForeColor = Text;
                break;
            case Panel p when p.GetType() == typeof(Panel) || p is FlowLayoutPanel || p is TableLayoutPanel:
                p.BackColor = p.Tag as string == "bar" ? Surface : Bg;
                p.ForeColor = Text;
                break;
        }
        foreach (Control ch in c.Controls) Style(ch);
    }

    /// <summary>Pulsante a due stati con l'aspetto dei bottoni degli strumenti (colore d'accento quando è acceso).</summary>
    public static void StyleTool(CheckBox c)
    {
        c.FlatStyle = FlatStyle.Flat;
        c.UseVisualStyleBackColor = false;
        c.Cursor = Cursors.Hand;
        c.TextAlign = ContentAlignment.MiddleCenter;
        c.FlatAppearance.BorderColor = c.Checked ? Accent : Border;
        c.FlatAppearance.MouseOverBackColor = c.Checked ? Accent : Hover;
        c.FlatAppearance.CheckedBackColor = Accent;
        c.BackColor = c.Checked ? Accent : Surface;
        c.ForeColor = c.Checked ? AccentText : Text;
    }

    /// <summary>Pulsante a due stati (Muta / MUTO, ecc.): rosso quando è attivo.</summary>
    public static void StyleToggle(CheckBox c)
    {
        c.FlatStyle = FlatStyle.Flat;
        c.UseVisualStyleBackColor = false;
        c.Cursor = Cursors.Hand;
        c.FlatAppearance.BorderColor = c.Checked ? Danger : Border;
        c.FlatAppearance.MouseOverBackColor = c.Checked ? Danger : Hover;
        c.FlatAppearance.CheckedBackColor = Danger;
        c.BackColor = c.Checked ? Danger : Surface;
        c.ForeColor = c.Checked ? Color.White : Text;
    }

    // ---------------------------------------------------------------- barra del titolo scura

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    static void DarkTitle(Form f)
    {
        if (!f.IsHandleCreated) return;
        try
        {
            int v = Dark ? 1 : 0;
            if (DwmSetWindowAttribute(f.Handle, 20, ref v, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref v, 4);
        }
        catch { }
    }
}

/// <summary>Le caselle a tendina «piatte» non hanno bordo finché non ci si passa sopra: lo disegniamo noi, sempre,
/// sopra quello che disegna Windows (accento quando la casella è attiva, bordo normale altrimenti).</summary>
sealed class ComboBorder : NativeWindow
{
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ComboBox, ComboBorder> _t = new();
    readonly ComboBox _c;

    ComboBorder(ComboBox c)
    {
        _c = c;
        c.HandleCreated += (_, _) => Assign();
        // niente rilascio manuale: NativeWindow si libera da solo quando Windows distrugge la finestra
        Assign();
    }

    void Assign() { if (_c.IsHandleCreated && Handle != _c.Handle) { if (Handle != IntPtr.Zero) { try { ReleaseHandle(); } catch { } } AssignHandle(_c.Handle); } }

    public static void Attach(ComboBox c) { if (!_t.TryGetValue(c, out _)) _t.Add(c, new ComboBorder(c)); }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == 0x0005) { try { _c.Invalidate(true); } catch { } }   // WM_SIZE: niente resti del disegno alla larghezza precedente
        if (m.Msg == 0x000F) Draw();   // WM_PAINT
    }

    void Draw()
    {
        try
        {
            if (_c.Width < 4 || _c.Height < 4) return;
            using var g = Graphics.FromHwnd(_c.Handle);
            using var p = new Pen(_c.Focused || _c.DroppedDown ? Theme.Accent : Theme.Border);
            g.DrawRectangle(p, 0, 0, _c.Width - 1, _c.Height - 1);
        }
        catch { }
    }
}

/// <summary>Un clic su una zona vuota della finestra (sfondo, riquadri, etichette) toglie il focus alla casella a tendina
/// che lo aveva, così non resta evidenziata la voce selezionata.</summary>
sealed class FocusAway : IMessageFilter
{
    readonly Form _f;
    public FocusAway(Form f) => _f = f;

    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg != 0x0201 || _f.IsDisposed || !_f.IsHandleCreated) return false;   // WM_LBUTTONDOWN
        var c = Control.FromHandle(m.HWnd);
        if (c == null || c.FindForm() != _f) return false;
        if (c is not (Form or Panel or TableLayoutPanel or FlowLayoutPanel or Label or GroupBox)) return false;
        Control? a = _f;
        while (a is ContainerControl cc && cc.ActiveControl != null) a = cc.ActiveControl;
        if ((a is ComboBox cb && !cb.DroppedDown) || a is KeyPicker)
        {
            _f.ActiveControl = null;
            a.Invalidate();
        }
        return false;
    }
}
