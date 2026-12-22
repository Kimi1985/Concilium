// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
namespace Concilium;

/// <summary>Piccola icona (alta quanto il titolo di una sezione) che disegna un glifo e reagisce al mouse.</summary>
sealed class MiniGlyph : Control
{
    readonly int _kind;
    bool _hover;
    bool _static;
    /// <summary>Solo indicatore: non è cliccabile e resta sempre evidenziato.</summary>
    public bool Indicator { get => _static; set { _static = value; Cursor = value ? Cursors.Default : Cursors.Hand; Invalidate(); } }
    public MiniGlyph(int kind)
    {
        _kind = kind;
        Size = new Size(16, 16);
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        BackColor = Color.Transparent;
        TabStop = false;
    }
    protected override void OnMouseEnter(EventArgs e) { _hover = !_static; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Glyphs.Draw(e.Graphics, _kind, new Rectangle(1, 1, Width - 2, Height - 2), _hover || _static ? Theme.Accent : Theme.Muted);   // discreta: colore «spento» finché non ci passi sopra
    }
}

/// <summary>Creazione di una votazione o di un sondaggio: testo, (per il sondaggio) le scelte, e se chi lo indice partecipa al voto.</summary>
sealed class VoteCreateForm : KitDialog
{
    readonly bool _poll;
    readonly FieldBox _topic = new() { MaxLength = 120 };
    readonly List<FieldBox> _opts = new();
    readonly FlowLayoutPanel _optPanel = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0, 4, 0, 0), Padding = Padding.Empty };
    readonly KitCheck _me = new();
    readonly ToolIcon _go;
    const int MaxOptions = 8;

    public string Topic => _topic.Text.Trim();
    public bool OwnerVotes => _me.Checked;
    public List<string> Options => _opts.Select(o => o.Text.Trim()).Where(o => o.Length > 0).ToList();

    public VoteCreateForm(bool poll) : base(poll ? L("Indici un sondaggio") : L("Indici una votazione"))
    {
        _poll = poll;
        var cap = new Label { Text = poll ? L("Domanda del sondaggio") : L("Tema della votazione"), AutoSize = true, Tag = "muted", Margin = new Padding(0, 0, 0, 4) };
        _me.Text = L("Partecipo anch'io al voto");
        _me.Margin = new Padding(0, 12, 0, 0);
        var body = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(22, 20, 22, 18), Margin = Padding.Empty };
        body.Controls.Add(cap);
        body.Controls.Add(_topic);
        if (poll) body.Controls.Add(_optPanel);
        body.Controls.Add(_me);

        _go = new ToolIcon(-1) { Caption = L("Avvia"), Primary = true };
        _go.Click += (_, _) => Start();
        var cancel = new ToolIcon(-1) { Caption = L("Annulla"), Result = DialogResult.Cancel };
        AcceptItem = _go; CancelItem = cancel;
        if (poll) { AddOption(); AddOption(); }
        _topic.TextChanged += (_, _) => Validate2();
        Build(body, Band(cancel, _go));
        Validate2();
        Shown += (_, _) => _topic.FocusInput();
    }

    void AddOption()
    {
        var t = new FieldBox { MaxLength = 60, PlaceholderText = LF("Scelta {0}", _opts.Count + 1) };
        t.TextChanged += (_, _) =>
        {
            // quando tutte le scelte sono scritte ne compare una vuota sotto
            if (_opts.Count < MaxOptions && _opts.All(o => o.Text.Trim().Length > 0)) AddOption();
            Validate2();
        };
        _opts.Add(t);
        _optPanel.Controls.Add(t);
        if (IsHandleCreated) Theme.ApplyTo(t);
    }

    void Validate2() => _go.Enabled = Topic.Length > 0 && (!_poll || Options.Count >= 2);

    void Start()
    {
        if (!_go.Enabled) return;
        DialogResult = DialogResult.OK;
    }
}

/// <summary>Barra sottile che si accorcia col passare del tempo.</summary>
sealed class CountBar : Control
{
    double _f = 1;
    public double Fraction { get => _f; set { value = Math.Max(0, Math.Min(1, value)); if (Math.Abs(value - _f) < 0.002) return; _f = value; Invalidate(); } }
    public CountBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Height = 6;
        Margin = new Padding(0, 6, 0, 4);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Kit.Back(this));
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int h = Height - 1;
        using (var p = Kit.Round(new Rectangle(0, 0, Width - 1, h), h / 2)) using (var br = new SolidBrush(Theme.Border)) g.FillPath(br, p);
        int w = (int)((Width - 1) * _f);
        if (w > 0) using (var p = Kit.Round(new Rectangle(0, 0, Math.Max(w, h), h), h / 2)) using (var br = new SolidBrush(Theme.Accent)) g.FillPath(br, p);
    }
}

/// <summary>Il riquadro che arriva a chi deve votare: tema, tempo rimasto e le scelte (Sì/No, oppure quelle del sondaggio).</summary>
sealed class VoteForm : Form
{
    readonly Label _left = new();
    readonly CountBar _bar = new();
    readonly DateTime _ends;
    readonly double _total;
    readonly System.Windows.Forms.Timer _t = new() { Interval = 500 };
    public event Action<int>? Voted;

    public VoteForm(string from, string topic, List<string> options, DateTime ends, bool poll)
    {
        _ends = ends;
        _total = Math.Max(1, (ends - DateTime.UtcNow).TotalSeconds);
        Text = poll ? L("Sondaggio") : L("Votazione");
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Font = Loc.UiFont(9f);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(1);

        var root = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, MinimumSize = new Size(340, 0), Padding = new Padding(18, 14, 18, 16), Margin = Padding.Empty, Location = new Point(1, 1) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var head = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty, Padding = Padding.Empty, Tag = "plain" };
        head.Controls.Add(new MiniGlyph(poll ? Glyphs.Poll : Glyphs.Vote) { Indicator = true, Margin = new Padding(0, 1, 6, 0) });
        head.Controls.Add(new Label { Text = poll ? LF("{0} ha indetto un sondaggio", from) : LF("{0} ha indetto una votazione", from), AutoSize = true, Tag = "muted", Margin = Padding.Empty });
        root.Controls.Add(head);

        root.Controls.Add(new Label { Text = topic, AutoSize = true, MaximumSize = new Size(320, 0), UseMnemonic = false, Font = Loc.UiFont(11f, FontStyle.Bold), Margin = new Padding(0, 10, 0, 6) });
        _bar.Dock = DockStyle.Fill;
        root.Controls.Add(_bar);
        _left.AutoSize = true; _left.Tag = "muted"; _left.Margin = new Padding(0, 0, 0, 10);
        root.Controls.Add(_left);

        ToolIcon Btn(string text, int index, bool primary)
        {
            var b = new ToolIcon(-1) { Caption = text, Primary = primary, AutoSize = false, Height = 34, Margin = new Padding(0, 0, 0, 6), Dock = DockStyle.Fill };
            b.Click += (_, _) => Cast(index);
            return b;
        }
        if (!poll && options.Count == 2)
        {
            var pair = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = Padding.Empty };
            pair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            pair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            var yes = Btn(options[0], 0, true); yes.Margin = new Padding(0, 0, 4, 0);
            var no = Btn(options[1], 1, false); no.Margin = new Padding(4, 0, 0, 0);
            pair.Controls.Add(yes, 0, 0);
            pair.Controls.Add(no, 1, 0);
            root.Controls.Add(pair);
        }
        else
            for (int i = 0; i < options.Count; i++) root.Controls.Add(Btn(options[i], i, false));

        Controls.Add(root);
        Theme.Apply(this, false);
        Load += (_, _) => Place();
        Shown += (_, _) => Place();
        _t.Tick += (_, _) => Tick();
        Tick();
        _t.Start();
    }

    void Place()
    {
        var wa = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(wa.Right - Width - 20, wa.Bottom - Height - 20);
    }

    protected override bool ShowWithoutActivation => true;   // compare senza rubare la tastiera a chi sta scrivendo

    // il riquadro non diventa mai la finestra attiva, nemmeno cliccandolo: chi sta scrivendo in chat continua a scrivere
    protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x00000080; return cp; } }   // NOACTIVATE | TOOLWINDOW

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0021) { m.Result = (IntPtr)3; return; }   // WM_MOUSEACTIVATE -> MA_NOACTIVATE
        base.WndProc(ref m);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Theme.Border);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    void Tick()
    {
        double sec = Math.Max(0, (_ends - DateTime.UtcNow).TotalSeconds);
        int s = (int)Math.Ceiling(sec);
        _left.Text = LF("Tempo rimasto: {0} s", s);
        _bar.Fraction = sec / _total;
        if (s == 0) { _t.Stop(); Close(); }   // tempo scaduto: non ha votato
    }

    void Cast(int index)
    {
        _t.Stop();
        Voted?.Invoke(index);
        Close();
    }

    protected override void Dispose(bool disposing) { if (disposing) _t.Dispose(); base.Dispose(disposing); }
}
