// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Drawing.Drawing2D;

namespace Concilium;

/// <summary>Piccoli aiuti comuni ai componenti grafici di Concilium (colori del tema, scala dello schermo, angoli arrotondati).</summary>
static class Kit
{
    public static float K(Control c) => Math.Max(1f, c.DeviceDpi / 96f);

    /// <summary>Colore pieno dello sfondo dietro il controllo (i contenitori trasparenti lasciano passare quello del contenitore sopra).</summary>
    public static Color Back(Control c)
    {
        for (Control? p = c.Parent; p != null; p = p.Parent)
            if (p.BackColor.A == 255) return p.BackColor;
        return Theme.Bg;
    }

    public static GraphicsPath Round(Rectangle rc, int r)
    {
        var path = new GraphicsPath();
        int d = Math.Max(1, Math.Min(r * 2, Math.Min(rc.Width, rc.Height)));
        path.AddArc(rc.X, rc.Y, d, d, 180, 90);
        path.AddArc(rc.Right - d, rc.Y, d, d, 270, 90);
        path.AddArc(rc.Right - d, rc.Bottom - d, d, d, 0, 90);
        path.AddArc(rc.X, rc.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

/// <summary>Pulsante a icona nello stile di Concilium: sfondo che si accende sotto il mouse, colore d'accento quando è attivo.
/// Può essere un semplice pulsante, un interruttore (Toggle) o far parte di un gruppo a scelta unica (Radio: le icone sorelle dello stesso contenitore).
/// Con una didascalia diventa una targhetta più larga; con Swatch è un campione di colore.</summary>
sealed class ToolIcon : Control
{
    int _kind;
    bool _hover, _down, _checked, _open, _slashed;
    string _caption = "";
    Color? _swatch, _underline;

    public bool Toggle { get; init; }
    public bool Radio { get; init; }
    public bool Danger { get; init; }
    public bool Primary { get; init; }
    /// <summary>Quando è acceso diventa rosso invece che nel colore d'accento (es. «in onda»).</summary>
    public bool OnDanger { get; init; }
    /// <summary>Sta sopra un video: sfondo pieno e angoli ritagliati, così non si vede il quadrato dietro.</summary>
    public bool Floating { get; init; }
    /// <summary>Per i pulsanti di una finestra di dialogo: il risultato con cui si chiude.</summary>
    public DialogResult Result { get; init; }
    public event EventHandler? CheckedChanged;

    public ToolIcon(int kind)
    {
        _kind = kind;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        Cursor = Cursors.Hand;
        AutoSize = true;
        Margin = new Padding(2);
    }

    public int Kind { get => _kind; set { if (_kind == value) return; _kind = value; Invalidate(); } }
    public bool Slashed { get => _slashed; set { if (_slashed == value) return; _slashed = value; Invalidate(); } }
    /// <summary>Se valorizzato, l'icona è un campione di questo colore (niente simbolo).</summary>
    public Color? Swatch { get => _swatch; set { if (_swatch == value) return; _swatch = value; Invalidate(); } }
    /// <summary>Striscia colorata sotto il simbolo (il colore corrente della penna).</summary>
    public Color? Underline { get => _underline; set { if (_underline == value) return; _underline = value; Invalidate(); } }
    public string Caption { get => _caption; set { if (_caption == value) return; _caption = value; RefitSize(); Invalidate(); } }
    /// <summary>Evidenziato perché il suo pannello a comparsa è aperto.</summary>
    public bool Open { get => _open; set { if (_open == value) return; _open = value; Invalidate(); } }

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            if (value && Radio && Parent != null)
                foreach (Control c in Parent.Controls)
                    if (c is ToolIcon t && t != this && t.Radio && t._checked) { t._checked = false; t.Invalidate(); }
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    void RefitSize() { if (IsHandleCreated || Parent != null) { try { Size = GetPreferredSize(Size.Empty); } catch { } } }

    public override Size GetPreferredSize(Size proposedSize)
    {
        float k = Kit.K(this);
        int h = (int)Math.Round(32 * k);
        if (_kind < 0)   // pulsante di solo testo (finestre di dialogo)
        {
            int w = TextRenderer.MeasureText(_caption, Font, new Size(int.MaxValue, h), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            return new Size(Math.Max((int)(88 * k), w + (int)(32 * k)), (int)Math.Round(34 * k));
        }
        if (_caption.Length == 0) return new Size(h, h);
        int pad = (int)(10 * k), gs = (int)(h * 0.5f);
        int tw = TextRenderer.MeasureText(_caption, Font, new Size(int.MaxValue, h), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
        return new Size(pad + gs + (int)(7 * k) + tw + pad, h);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { if (!Enabled) { _hover = false; _down = false; } Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); if (_caption.Length > 0) RefitSize(); }
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (Floating && Width > 4 && Height > 4)
        {
            using var path = Kit.Round(new Rectangle(0, 0, Width, Height), (int)(7 * Kit.K(this)));
            var old = Region;
            Region = new Region(path);
            old?.Dispose();
        }
    }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

    protected override void OnClick(EventArgs e)
    {
        if (Enabled)
        {
            if (Toggle) Checked = !Checked;
            else if (Radio) Checked = true;
        }
        base.OnClick(e);
        if (Enabled && Result != DialogResult.None && FindForm() is { Modal: true } fm) fm.DialogResult = Result;
    }

    public void PerformClick() { if (Enabled) OnClick(EventArgs.Empty); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        float k = Kit.K(this);
        g.Clear(Kit.Back(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool en = Enabled;
        bool lit = en && (_checked || Primary);
        Color fill = Color.Empty, fore = Theme.Text, border = Color.Empty;
        if (!en) fore = Color.FromArgb(110, Theme.Muted);
        else if (lit)
        {
            var ac = OnDanger && _checked ? Theme.Danger : Theme.Accent;
            fill = _hover ? Color.FromArgb(Math.Min(255, ac.R + 18), Math.Min(255, ac.G + 18), Math.Min(255, ac.B + 18)) : ac;
            fore = OnDanger && _checked ? Color.White : Theme.AccentText;
        }
        else if (Danger)
        {
            fore = Theme.Danger;
            if (_hover || _down) { fill = Theme.Danger; fore = Color.White; }
            else if (Floating) fill = Theme.Surface;
        }
        else if (_down) fill = Theme.Border;
        else if (_hover || _open) fill = Theme.Hover;
        else if (Floating) fill = Theme.Surface;
        if (_open && en && !lit) border = Theme.Accent;
        if ((_kind < 0 || Floating) && !lit && border == Color.Empty) border = Theme.Border;   // pulsante di testo: contorno sempre visibile

        var rc = new Rectangle(0, 0, Width - 1, Height - 1);
        int r = (int)(7 * k);
        if (fill != Color.Empty || border != Color.Empty)
        {
            using var path = Kit.Round(rc, r);
            if (fill != Color.Empty) { using var br = new SolidBrush(fill); g.FillPath(br, path); }
            if (border != Color.Empty) { using var pen = new Pen(border, 1.5f); g.DrawPath(pen, path); }
        }

        if (_kind < 0)
        {
            TextRenderer.DrawText(g, _caption, Font, new Rectangle(0, 0, Width, Height), fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            return;
        }
        if (_swatch is { } sw)
        {
            int m = (int)(7 * k);
            var chip = new Rectangle(m, m, Width - 1 - 2 * m, Height - 1 - 2 * m);
            using var cp = Kit.Round(chip, (int)(4 * k));
            using (var br = new SolidBrush(en ? sw : Color.FromArgb(90, sw))) g.FillPath(br, cp);
            using (var pen = new Pen(_checked && en ? Theme.Accent : Theme.Border, _checked ? 2f : 1f)) g.DrawPath(pen, cp);
            return;
        }

        int gs = (int)(Height * 0.5f);
        int top = (Height - gs) / 2;
        if (_underline != null) top -= (int)(2 * k);
        if (_caption.Length == 0)
            Glyphs.Draw(g, _kind, new Rectangle((Width - gs) / 2, top, gs, gs), fore, _slashed);
        else
        {
            int pad = (int)(10 * k);
            Glyphs.Draw(g, _kind, new Rectangle(pad, top, gs, gs), fore, _slashed);
            TextRenderer.DrawText(g, _caption, Font, new Rectangle(pad + gs + (int)(7 * k), 0, Width - pad * 2 - gs - (int)(7 * k), Height), fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        }
        if (_underline is { } ul)
        {
            int bh = Math.Max(3, (int)(4 * k)), bw = (int)(gs * 0.9f);
            var bar = new Rectangle((Width - bw) / 2, Height - (int)(6 * k) - bh + (int)(2 * k), bw, bh);
            using var bp = Kit.Round(bar, bh / 2);
            using (var br = new SolidBrush(ul)) g.FillPath(br, bp);
            using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, bp);
        }
    }
}

/// <summary>Sottile linea verticale tra gruppi di icone.</summary>
sealed class ToolSep : Control
{
    bool _horiz;
    /// <summary>Linea orizzontale (per le colonne di icone).</summary>
    public bool Horizontal { get => _horiz; set { if (_horiz == value) return; _horiz = value; Size = value ? new Size(32, 9) : new Size(9, 32); Invalidate(); } }

    public ToolSep()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        Size = new Size(9, 32);
        Margin = new Padding(2, 2, 2, 2);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Kit.Back(this));
        using var pen = new Pen(Theme.Border);
        int m = (int)(7 * Kit.K(this));
        if (_horiz) e.Graphics.DrawLine(pen, m, Height / 2, Width - m, Height / 2);
        else e.Graphics.DrawLine(pen, Width / 2, m, Width / 2, Height - m);
    }
}

/// <summary>Cursore orizzontale nello stile di Concilium (guida sottile, parte piena nel colore d'accento, maniglia rotonda). Stessa interfaccia essenziale di TrackBar.</summary>
sealed class SliderBar : Control
{
    int _min, _max = 100, _val;
    bool _drag, _hover;
    public int SmallChange { get; set; } = 1;
    public int LargeChange { get; set; } = 5;
    /// <summary>Cambiato dall'utente (trascinando o con la rotellina).</summary>
    public event EventHandler? Scroll;
    public event EventHandler? ValueChanged;

    public SliderBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        Cursor = Cursors.Hand;
        Size = new Size(110, 28);
        Margin = new Padding(2, 2, 2, 2);
    }

    public int Minimum { get => _min; set { _min = value; if (_val < _min) _val = _min; Invalidate(); } }
    public int Maximum { get => _max; set { _max = Math.Max(value, _min + 1); if (_val > _max) _val = _max; Invalidate(); } }
    public int Value
    {
        get => _val;
        set
        {
            int v = Math.Max(_min, Math.Min(_max, value));
            if (v == _val) return;
            _val = v; Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    RectangleF Track()
    {
        float k = Kit.K(this), pad = 9 * k;
        return new RectangleF(pad, 0, Math.Max(1, Width - 2 * pad), Height);
    }

    void SetFromX(int x)
    {
        var t = Track();
        double f = Math.Max(0, Math.Min(1, (x - t.X) / t.Width));
        int v = _min + (int)Math.Round(f * (_max - _min));
        if (v != _val) { Value = v; Scroll?.Invoke(this, EventArgs.Empty); }
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left && Enabled) { _drag = true; Capture = true; SetFromX(e.X); } base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (_drag) SetFromX(e.X); base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _drag = false; Capture = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        // la rotellina non cambia mai il valore: scorre la pagina che contiene la barra
        WheelForward.To(this, e.Delta);
        if (e is HandledMouseEventArgs h) h.Handled = true;
    }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        float k = Kit.K(this);
        g.Clear(Kit.Back(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var t = Track();
        float th = Math.Max(3f, 4f * k), cy = Height / 2f;
        double f = (_val - _min) / (double)Math.Max(1, _max - _min);
        float tx = t.X + (float)(f * t.Width);
        Color on = Enabled ? Theme.Accent : Color.FromArgb(110, Theme.Muted);
        using (var br = new SolidBrush(Theme.Border))
        using (var gp = Kit.Round(Rectangle.Round(new RectangleF(t.X, cy - th / 2, t.Width, th)), (int)(th / 2)))
            g.FillPath(br, gp);
        if (tx > t.X + 1)
            using (var br = new SolidBrush(on))
            using (var gp = Kit.Round(Rectangle.Round(new RectangleF(t.X, cy - th / 2, tx - t.X, th)), (int)(th / 2)))
                g.FillPath(br, gp);
        float rr = (_drag || _hover ? 7.5f : 6.5f) * k;
        using (var br = new SolidBrush(Theme.Surface)) g.FillEllipse(br, tx - rr, cy - rr, rr * 2, rr * 2);
        using (var pen = new Pen(on, 2f * k)) g.DrawEllipse(pen, tx - rr, cy - rr, rr * 2, rr * 2);
    }
}

/// <summary>Pannellino a comparsa sotto un'icona, dentro la finestra (non è una finestra a parte): si chiude cliccando altrove, con Esc o cambiando finestra.
/// Si riempie aggiungendo righe con AddRow.</summary>
/// <summary>Finestra che ospita dei menu a comparsa verso sinistra: li fa spazio allargandosi (ma solo dove serve il menu).</summary>
interface ILeftHost
{
    /// <summary>Fa spazio per un menu largo <paramref name="w"/>; restituisce l'ascissa (nel client) dove finisce lo spazio.</summary>
    int Reserve(int w);
    void Placed(Rectangle r);
    void Released();
}

sealed class Flyout : Panel, IMessageFilter
{
    static Flyout? _current;
    readonly Control _anchor;
    readonly Form _host;
    readonly ILeftHost? _left;
    readonly FlowLayoutPanel _body;
    readonly EventHandler _away;
    readonly Action _theme;

    /// <param name="left">Se la finestra è una colonna a destra, il menu si apre verso sinistra e la finestra gli fa spazio.</param>
    public Flyout(Control anchor, Form host, ILeftHost? left = null)
    {
        _anchor = anchor; _host = host; _left = left;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Visible = false;
        Padding = new Padding(10);
        BackColor = Theme.Surface;
        _body = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, FlowDirection = FlowDirection.TopDown,
            Tag = "plain", Margin = Padding.Empty, Padding = Padding.Empty
        };
        Controls.Add(_body);
        host.Controls.Add(this);
        _away = (_, _) => Dismiss();
        host.Deactivate += _away;
        if (left == null) host.SizeChanged += _away;   // chi si allarga da sé per i menu non deve chiuderli
        _theme = () => { if (!IsDisposed) { BackColor = Theme.Surface; Invalidate(true); } };
        Theme.Changed += _theme;
        Disposed += (_, _) => { Theme.Changed -= _theme; _host.Deactivate -= _away; _host.SizeChanged -= _away; Application.RemoveMessageFilter(this); };
    }

    /// <summary>Larghezza che avrà una volta aperto.</summary>
    public int PreferredWidth()
    {
        PerformLayout();
        return GetPreferredSize(Size.Empty).Width;
    }

    /// <summary>Chiude il menu aperto, se c'è.</summary>
    public static void CloseOpen() => _current?.Dismiss();

    /// <summary>Aggiunge una riga di comandi, una sotto l'altra.</summary>
    public FlowLayoutPanel AddRow(params Control[] items)
    {
        var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Tag = "plain", Margin = new Padding(0, 0, 0, 2), Padding = Padding.Empty };
        row.Controls.AddRange(items);
        _body.Controls.Add(row);
        return row;
    }

    public void Toggle() { if (Visible) Dismiss(); else Show(); }

    public new void Show()
    {
        if (Visible) return;
        if (_current != null && _current != this) _current.Dismiss();
        _current = this;
        BackColor = Theme.Surface;
        PerformLayout();
        Size = GetPreferredSize(Size.Empty);
        if (_left != null)
        {
            int edge = _left.Reserve(Width + 6);
            var q = _host.PointToClient(_anchor.PointToScreen(Point.Empty));
            Location = new Point(edge - Width - 2, Math.Max(4, Math.Min(q.Y, _host.ClientSize.Height - Height - 4)));
        }
        else
        {
            var p = _host.PointToClient(_anchor.PointToScreen(new Point(0, _anchor.Height + 2)));
            int x = Math.Max(4, Math.Min(p.X, _host.ClientSize.Width - Width - 4));
            Location = new Point(x, p.Y);
        }
        BringToFront();
        Visible = true;
        _left?.Placed(Bounds);
        Application.AddMessageFilter(this);
        if (_anchor is ToolIcon t) t.Open = true;
    }

    public void Dismiss()
    {
        if (!Visible) return;
        Visible = false;
        Application.RemoveMessageFilter(this);
        if (_current == this) _current = null;
        if (_anchor is ToolIcon t) t.Open = false;
        _left?.Released();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Theme.Border);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    public bool PreFilterMessage(ref Message m)
    {
        if (!Visible) return false;
        if (m.Msg == 0x100 && (Keys)(int)m.WParam == Keys.Escape) { Dismiss(); return true; }                 // WM_KEYDOWN, Esc
        if (m.Msg is 0x201 or 0x204 or 0x207 or 0xA1 or 0xA4)                                                  // clic (anche sul bordo della finestra)
        {
            var c = FromHandle(m.HWnd);
            if (c == null) return false;                                                                       // finestre non nostre (elenco a tendina): non è un clic «fuori»
            if (c == this || Contains(c) || c == _anchor) return false;
            Dismiss();
        }
        return false;
    }
}

/// <summary>Finestra di messaggio nello stile di Concilium, al posto di quella di Windows: stesso tema, stessa lingua dell'app.</summary>
sealed class MsgForm : KitDialog
{
    sealed class Badge : Control
    {
        readonly MessageBoxIcon _icon;
        public Badge(MessageBoxIcon icon)
        {
            _icon = icon;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Size = new Size(44, 44);
            Margin = new Padding(0, 2, 16, 0);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Kit.Back(this));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color c; string s;
            switch (_icon)
            {
                case MessageBoxIcon.Error: c = Theme.Danger; s = "×"; break;
                case MessageBoxIcon.Warning: c = Color.FromArgb(214, 140, 20); s = "!"; break;
                case MessageBoxIcon.Question: c = Theme.Accent; s = "?"; break;
                default: c = Theme.Accent; s = "i"; break;
            }
            var rc = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var br = new SolidBrush(Color.FromArgb(40, c))) g.FillEllipse(br, rc);
            using (var pen = new Pen(c, 2f)) g.DrawEllipse(pen, rc.X + 1, rc.Y + 1, rc.Width - 2, rc.Height - 2);
            using var f = new Font(Font.FontFamily, Height * 0.42f * 0.75f, FontStyle.Bold, GraphicsUnit.Point);
            TextRenderer.DrawText(g, s, f, rc, c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    MsgForm(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton def, bool owned, bool top) : base(caption)
    {
        ShowInTaskbar = !owned;
        StartPosition = owned ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
        TopMost = top;

        var list = new List<(string Text, DialogResult Result)>();
        switch (buttons)
        {
            case MessageBoxButtons.OKCancel: list.Add((L("OK"), DialogResult.OK)); list.Add((L("Annulla"), DialogResult.Cancel)); break;
            case MessageBoxButtons.YesNo: list.Add((L("Sì"), DialogResult.Yes)); list.Add((L("No"), DialogResult.No)); break;
            case MessageBoxButtons.YesNoCancel: list.Add((L("Sì"), DialogResult.Yes)); list.Add((L("No"), DialogResult.No)); list.Add((L("Annulla"), DialogResult.Cancel)); break;
            default: list.Add((L("OK"), DialogResult.OK)); break;
        }
        int defIdx = def == MessageBoxDefaultButton.Button2 ? 1 : def == MessageBoxDefaultButton.Button3 ? 2 : 0;
        if (defIdx >= list.Count) defIdx = 0;

        var body = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = icon == MessageBoxIcon.None ? 1 : 2, RowCount = 1, Padding = new Padding(22, 22, 22, 18), Margin = Padding.Empty };
        if (icon != MessageBoxIcon.None) { body.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); body.Controls.Add(new Badge(icon), 0, 0); }
        body.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var lbl = new Label { Text = text, AutoSize = true, MaximumSize = new Size(420, 0), UseMnemonic = false, Margin = new Padding(0, 4, 0, 0) };
        body.Controls.Add(lbl, icon == MessageBoxIcon.None ? 0 : 1, 0);

        var btns = new List<ToolIcon>();
        for (int i = 0; i < list.Count; i++)
            btns.Add(new ToolIcon(-1) { Caption = list[i].Text, Result = list[i].Result, Primary = i == defIdx });
        AcceptItem = btns[defIdx];
        // Esc: Annulla se c'è, altrimenti No, altrimenti OK
        CancelItem = btns.FirstOrDefault(x => x.Result == DialogResult.Cancel) ?? btns.FirstOrDefault(x => x.Result == DialogResult.No) ?? btns[0];
        Build(body, Band(btns.ToArray()));

        Shown += (_, _) =>
        {
            try
            {
                switch (icon)
                {
                    case MessageBoxIcon.Error: System.Media.SystemSounds.Hand.Play(); break;
                    case MessageBoxIcon.Warning: System.Media.SystemSounds.Exclamation.Play(); break;
                    case MessageBoxIcon.Question: System.Media.SystemSounds.Question.Play(); break;
                    case MessageBoxIcon.Information: System.Media.SystemSounds.Asterisk.Play(); break;
                }
            }
            catch { }
        };
    }

    /// <summary>Mostra il messaggio. Per i casi che non conosco (Riprova, Ignora…) o prima che il tema sia pronto, ricade su quella di Windows.</summary>
    public static DialogResult Run(IWin32Window? owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton def)
    {
        var opts = Loc.Rtl ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : 0;
        bool known = buttons is MessageBoxButtons.OK or MessageBoxButtons.OKCancel or MessageBoxButtons.YesNo or MessageBoxButtons.YesNoCancel;
        if (!known || text.Length > 1500 || Theme.Surface.IsEmpty)
            return owner == null ? MessageBox.Show(text, caption, buttons, icon, def, opts) : MessageBox.Show(owner, text, caption, buttons, icon, def, opts);
        try
        {
            bool top = owner == null || (owner as Form)?.TopMost == true;
            using var f = new MsgForm(text, caption, buttons, icon, def, owner != null, top);
            var r = owner == null ? f.ShowDialog() : f.ShowDialog(owner);
            if (r == DialogResult.Cancel && buttons == MessageBoxButtons.YesNo) r = DialogResult.No;
            if (r == DialogResult.None) r = buttons == MessageBoxButtons.OK ? DialogResult.OK : DialogResult.Cancel;
            return r;
        }
        catch (Exception)
        {
            return owner == null ? MessageBox.Show(text, caption, buttons, icon, def, opts) : MessageBox.Show(owner, text, caption, buttons, icon, def, opts);
        }
    }
}

/// <summary>Colori dei menu (tasto destro, tray): quelli del tema di Concilium, letti al momento del disegno così seguono chiaro/scuro.</summary>
sealed class KitColors : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => Theme.Surface;
    public override Color MenuBorder => Theme.Border;
    public override Color MenuItemBorder => Theme.Hover;
    public override Color MenuItemSelected => Theme.Hover;
    public override Color MenuItemSelectedGradientBegin => Theme.Hover;
    public override Color MenuItemSelectedGradientEnd => Theme.Hover;
    public override Color MenuItemPressedGradientBegin => Theme.Hover;
    public override Color MenuItemPressedGradientMiddle => Theme.Hover;
    public override Color MenuItemPressedGradientEnd => Theme.Hover;
    public override Color ImageMarginGradientBegin => Theme.Surface;
    public override Color ImageMarginGradientMiddle => Theme.Surface;
    public override Color ImageMarginGradientEnd => Theme.Surface;
    public override Color SeparatorDark => Theme.Border;
    public override Color SeparatorLight => Theme.Surface;
    public override Color CheckBackground => Theme.Accent;
    public override Color CheckSelectedBackground => Theme.Accent;
    public override Color CheckPressedBackground => Theme.Accent;
}

sealed class KitRenderer : ToolStripProfessionalRenderer
{
    public KitRenderer() : base(new KitColors()) { RoundedEdges = false; }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Muted;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = e.Item?.Enabled != false ? Theme.Text : Theme.Muted;
        base.OnRenderArrow(e);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        var it = e.Item;
        if (it.Owner is ToolStripDropDown && it.Enabled && (it.Selected || it.Pressed))
        {
            using var br = new SolidBrush(Theme.Hover);
            e.Graphics.FillRectangle(br, new Rectangle(3, 1, it.Width - 6, it.Height - 2));
            return;
        }
        if (it.Owner is ToolStripDropDown) return;
        base.OnRenderMenuItemBackground(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        var rc = e.ImageRectangle;
        var g = e.Graphics;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var br = new SolidBrush(Theme.Accent)) g.FillRectangle(br, rc);
        using (var pen = new Pen(Theme.AccentText, 1.8f))
            g.DrawLines(pen, new[]
            {
                new PointF(rc.X + rc.Width * 0.22f, rc.Y + rc.Height * 0.52f),
                new PointF(rc.X + rc.Width * 0.42f, rc.Y + rc.Height * 0.72f),
                new PointF(rc.X + rc.Width * 0.78f, rc.Y + rc.Height * 0.28f)
            });
        g.SmoothingMode = old;
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        if (e.ToolStrip is ToolStripDropDown)
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            return;
        }
        base.OnRenderToolStripBorder(e);
    }
}

/// <summary>Campo di testo nello stile di Concilium: angoli arrotondati, bordo nel colore d'accento quando è attivo.</summary>
sealed class FieldBox : Control
{
    readonly TextBox _tb = new() { BorderStyle = BorderStyle.None, Tag = "flat" };
    bool _focus;

    public FieldBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        AutoSize = true;
        Margin = new Padding(0, 2, 0, 2);
        Cursor = Cursors.IBeam;
        Controls.Add(_tb);
        _tb.Enter += (_, _) => { _focus = true; Invalidate(); };
        _tb.Leave += (_, _) => { _focus = false; Invalidate(); };
        _tb.TextChanged += (_, e) => OnTextChanged(e);
        _tb.KeyDown += (_, e) => OnKeyDown(e);
    }

    public TextBox Inner => _tb;
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string Text { get => _tb.Text; set => _tb.Text = value ?? ""; }
    public int MaxLength { get => _tb.MaxLength; set => _tb.MaxLength = value; }
    public string PlaceholderText { get => _tb.PlaceholderText; set => _tb.PlaceholderText = value; }
    public bool Password { get => _tb.UseSystemPasswordChar; set => _tb.UseSystemPasswordChar = value; }
    public void FocusInput() => _tb.Focus();

    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); _tb.Font = Font; PerformLayout(); }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int p = (int)(9 * Kit.K(this));
        _tb.SetBounds(p, Math.Max(0, (Height - _tb.Height) / 2), Math.Max(10, Width - 2 * p), _tb.Height);
    }
    public override Size GetPreferredSize(Size proposedSize) => new((int)(320 * Kit.K(this)), _tb.PreferredHeight + (int)(14 * Kit.K(this)));
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _tb.Focus(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        float k = Kit.K(this);
        g.Clear(Kit.Back(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rc = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Kit.Round(rc, (int)(7 * k));
        using (var br = new SolidBrush(Theme.Field)) g.FillPath(br, path);
        using var pen = new Pen(_focus ? Theme.Accent : Theme.Border, _focus ? 1.6f : 1f);
        g.DrawPath(pen, path);
    }
}

/// <summary>Casella di spunta nello stile di Concilium.</summary>
sealed class KitCheck : Control
{
    bool _checked, _hover;
    public event EventHandler? CheckedChanged;

    public KitCheck()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        AutoSize = true;
        Cursor = Cursors.Hand;
        Margin = new Padding(0, 4, 0, 4);
    }

    public bool Checked { get => _checked; set { if (_checked == value) return; _checked = value; Invalidate(); CheckedChanged?.Invoke(this, EventArgs.Empty); } }

    public override Size GetPreferredSize(Size proposedSize)
    {
        float k = Kit.K(this);
        var t = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, 100), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        return new Size((int)(18 * k) + (int)(9 * k) + t.Width + (int)(2 * k), Math.Max((int)(18 * k), t.Height) + (int)(6 * k));
    }

    bool _fitting;

    /// <summary>Con AutoSize spento il testo va a capo: l'altezza segue il numero di righe, così la seconda riga non viene tagliata.</summary>
    void FitHeight()
    {
        if (AutoSize || _fitting || Width < 40 || string.IsNullOrEmpty(Text)) return;
        float k = Kit.K(this);
        int tw = Math.Max(10, Width - (int)(18 * k) - (int)(9 * k));
        int th = TextRenderer.MeasureText(Text, Font, new Size(tw, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Height;
        int h = Math.Max((int)(18 * k), th) + (int)(8 * k);
        if (h == Height) return;
        _fitting = true;
        try { Height = h; } finally { _fitting = false; }
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); FitHeight(); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); FitHeight(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); FitHeight(); }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnClick(EventArgs e) { if (Enabled) Checked = !Checked; base.OnClick(e); }
    protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        float k = Kit.K(this);
        g.Clear(Kit.Back(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int s = (int)(18 * k);
        // con AutoSize spento (righe delle impostazioni) il testo va a capo; se occupa più righe la casella sta in alto
        bool wrap = !AutoSize;
        int tw = Math.Max(10, Width - s - (int)(9 * k));
        int th = wrap ? TextRenderer.MeasureText(g, Text, Font, new Size(tw, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Height : 0;
        bool multi = wrap && th > Font.Height * 1.5;
        var box = new Rectangle(0, multi ? (int)(1 * k) : (Height - s) / 2, s, s);
        using (var path = Kit.Round(box, (int)(5 * k)))
        {
            if (_checked) { using var br = new SolidBrush(Enabled ? Theme.Accent : Theme.Muted); g.FillPath(br, path); }
            else { using var pen = new Pen(_hover && Enabled ? Theme.Accent : Theme.Muted, 1.5f); g.DrawPath(pen, path); }
        }
        if (_checked)
        {
            using var pen = new Pen(Theme.AccentText, Math.Max(1.8f, 1.9f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, new[] { new PointF(box.X + s * 0.24f, box.Y + s * 0.54f), new PointF(box.X + s * 0.43f, box.Y + s * 0.72f), new PointF(box.X + s * 0.78f, box.Y + s * 0.3f) });
        }
        TextRenderer.DrawText(g, Text, Font, new Rectangle(s + (int)(9 * k), multi ? 0 : 0, tw, Height), Enabled ? Theme.Text : Theme.Muted,
            TextFormatFlags.Left | (multi ? TextFormatFlags.Top : TextFormatFlags.VerticalCenter) | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | (wrap ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine));
    }
}

/// <summary>Base delle finestre di dialogo di Concilium: corpo + fascia dei pulsanti in basso, dimensione che segue il contenuto, Invio e Esc già collegati.</summary>
abstract class KitDialog : Form
{
    protected ToolIcon? AcceptItem, CancelItem;

    protected KitDialog(string title)
    {
        Text = title;
        Font = Loc.UiFont(9f);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
    }

    /// <summary>Fascia dei pulsanti: si danno da sinistra a destra, restano allineati a destra.</summary>
    protected static FlowLayoutPanel Band(params ToolIcon[] leftToRight)
    {
        var band = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Padding = new Padding(14, 12, 14, 12), Tag = "bar", Margin = Padding.Empty };
        for (int i = leftToRight.Length - 1; i >= 0; i--) { leftToRight[i].Margin = new Padding(4, 0, 4, 0); band.Controls.Add(leftToRight[i]); }
        return band;
    }

    protected void Build(Control body, FlowLayoutPanel? band, int minWidth = 340)
    {
        var root = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, RowCount = 2, Location = Point.Empty, MinimumSize = new Size(minWidth, 0), Margin = Padding.Empty };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.Dock = DockStyle.Fill;
        root.Controls.Add(body, 0, 0);
        if (band != null) root.Controls.Add(band, 0, 1);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Controls.Add(root);
        Theme.Apply(this, false);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Enter && AcceptItem is { Enabled: true } a) { a.PerformClick(); return true; }
        if (keyData == Keys.Escape && CancelItem is { } c) { c.PerformClick(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

/// <summary>Elenco con caselle nello stile di Concilium (le persone di una stanza, ecc.).</summary>
sealed class CheckList : CheckedListBox
{
    public CheckList()
    {
        CheckOnClick = true;
        IntegralHeight = false;
        DrawMode = DrawMode.OwnerDrawFixed;
        DoubleBuffered = true;
    }

    protected override void OnHandleCreated(EventArgs e) { ItemHeight = (int)(24 * Kit.K(this)); base.OnHandleCreated(e); }
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Invalidate(); }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var g = e.Graphics;
        float k = Kit.K(this);
        using (var bg = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? Theme.Hover : Theme.Field)) g.FillRectangle(bg, e.Bounds);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool on = GetItemChecked(e.Index);
        int s = (int)(16 * k);
        var box = new Rectangle(e.Bounds.X + (int)(8 * k), e.Bounds.Y + (e.Bounds.Height - s) / 2, s, s);
        using (var path = Kit.Round(box, (int)(4 * k)))
        {
            if (on) { using var br = new SolidBrush(Theme.Accent); g.FillPath(br, path); }
            else { using var pen = new Pen(Theme.Muted, 1.4f); g.DrawPath(pen, path); }
        }
        if (on)
        {
            using var pen = new Pen(Theme.AccentText, Math.Max(1.8f, 1.8f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, new[] { new PointF(box.X + s * 0.24f, box.Y + s * 0.54f), new PointF(box.X + s * 0.43f, box.Y + s * 0.72f), new PointF(box.X + s * 0.78f, box.Y + s * 0.3f) });
        }
        TextRenderer.DrawText(g, Items[e.Index]?.ToString() ?? "", e.Font ?? Font, new Rectangle(box.Right + (int)(8 * k), e.Bounds.Y, e.Bounds.Width - box.Right - (int)(12 * k), e.Bounds.Height),
            Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }
}


/// <summary>La rotellina sopra un controllo che non deve cambiare valore con essa: scorre invece la pagina che lo contiene.</summary>
static class WheelForward
{
    public static void To(Control c, int delta)
    {
        for (var p = c.Parent; p != null; p = p.Parent)
            if (p is ScrollableControl sc && sc.AutoScroll)
            {
                var cur = sc.AutoScrollPosition;
                sc.AutoScrollPosition = new Point(-cur.X, -cur.Y - delta / 2);   // una tacca (120) = 60 punti
                return;
            }
    }
}

/// <summary>Menu a tendina che ignora la rotellina quando è chiuso (non cambia la voce): la rotellina scorre la pagina. Aperto, scorre la sua lista.</summary>
sealed class NoWheelCombo : ComboBox
{
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x020A && !DroppedDown)   // WM_MOUSEWHEEL
        {
            WheelForward.To(this, (short)((m.WParam.ToInt64() >> 16) & 0xFFFF));
            return;
        }
        base.WndProc(ref m);
    }
}


/// <summary>In tutta l'applicazione: la rotellina sopra un menu a tendina chiuso, una barra (volume, percentuale…) o un campo numerico non cambia mai il valore.
/// Il movimento scorre invece la pagina che li contiene (se c'è) e il messaggio non arriva al controllo.</summary>
sealed class NoWheelFilter : IMessageFilter
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);

    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg != 0x020A) return false;   // WM_MOUSEWHEEL
        try
        {
            var h = WindowFromPoint(Cursor.Position);
            var c = h == IntPtr.Zero ? null : Control.FromChildHandle(h);
            for (var p = c; p != null; p = p.Parent)
            {
                if (p is ComboBox cb) { if (cb.DroppedDown) return false; }
                else if (p is not (TrackBar or NumericUpDown or DomainUpDown or SliderBar)) continue;
                int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
                WheelForward.To(p, delta);
                return true;
            }
        }
        catch { }
        return false;
    }
}


static class MenuDismiss
{
    /// <summary>Menu aperto da una finestra che non si attiva (la barra della condivisione): Windows non lo chiude da solo cliccando fuori.
    /// Finché è aperto si controlla il mouse: un clic (anche in un'altra applicazione) fuori dal menu lo chiude.</summary>
    public static void Attach(ContextMenuStrip menu)
    {
        var t = new System.Windows.Forms.Timer { Interval = 30 };
        bool wasDown = true;
        t.Tick += (_, _) =>
        {
            bool down = Control.MouseButtons != MouseButtons.None;
            if (down && !wasDown && menu.Visible && !menu.Bounds.Contains(Cursor.Position) && !SubMenuHas(menu, Cursor.Position)) menu.Close();
            wasDown = down;
            if (!menu.Visible && !menu.IsDisposed) { /* ancora in apertura */ }
        };
        menu.Opened += (_, _) => { wasDown = true; t.Start(); };
        menu.Closed += (_, _) => { t.Stop(); t.Dispose(); };
    }

    static bool SubMenuHas(ToolStripDropDown menu, Point p)
    {
        foreach (ToolStripItem it in menu.Items)
            if (it is ToolStripMenuItem { HasDropDownItems: true, DropDown.Visible: true } mi && (mi.DropDown.Bounds.Contains(p) || SubMenuHas(mi.DropDown, p))) return true;
        return false;
    }
}


/// <summary>Pannello con doppio buffer: scorrere e cambiare pagina senza sfarfallii.</summary>
sealed class BufferedPanel : Panel
{
    public BufferedPanel() { DoubleBuffered = true; ResizeRedraw = false; }
}
