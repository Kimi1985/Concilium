// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Concilium;

/// <summary>Pulsante a icona della barra rossa: quadrato bianco con l'icona rossa. Se è un interruttore, acceso è bianco, spento è scuro con l'icona bianca.
/// Con una didascalia (il numero di spettatori) diventa una targhetta più larga.</summary>
sealed class HudIcon : Control
{
    int _kind;
    bool _slashed, _hover, _on = true;
    string _caption = "";
    public bool Toggle { get; init; }
    public Color Tint { get; set; } = Color.Firebrick;

    public int Kind { get => _kind; set { if (_kind == value) return; _kind = value; Invalidate(); } }
    public bool Slashed { get => _slashed; set { if (_slashed == value) return; _slashed = value; Invalidate(); } }
    public bool On { get => _on; set { if (_on == value) return; _on = value; Invalidate(); } }
    public string Caption { get => _caption; set { if (_caption == value) return; _caption = value; Invalidate(); } }

    public HudIcon(int kind)
    {
        _kind = kind;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        Cursor = Cursors.Hand;
        TabStop = false;
    }

    float K => Math.Max(1f, DeviceDpi / 96f);

    /// <summary>Larghezza naturale: quadrata, o più larga se c'è la didascalia.</summary>
    public int PreferredW(int height)
    {
        if (_caption.Length == 0) return height;
        int pad = (int)(8 * K);
        return pad + TextRenderer.MeasureText(_caption, Font).Width + (int)(5 * K) + (height - 2 * (int)(6 * K)) + pad;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Color.Firebrick);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        bool lit = !Toggle || _on;
        Color fill = lit ? (_hover ? Color.FromArgb(255, 236, 236) : Color.White) : Color.FromArgb(_hover ? 110 : 70, 0, 0, 0);
        Color fore = lit ? Tint : Color.White;
        int r = (int)(6 * K);
        var rc = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = new System.Drawing.Drawing2D.GraphicsPath();
        path.AddArc(rc.X, rc.Y, r * 2, r * 2, 180, 90);
        path.AddArc(rc.Right - r * 2, rc.Y, r * 2, r * 2, 270, 90);
        path.AddArc(rc.Right - r * 2, rc.Bottom - r * 2, r * 2, r * 2, 0, 90);
        path.AddArc(rc.X, rc.Bottom - r * 2, r * 2, r * 2, 90, 90);
        path.CloseFigure();
        using (var br = new SolidBrush(fill)) g.FillPath(br, path);
        if (!lit) using (var pen = new Pen(Color.FromArgb(150, 255, 255, 255))) g.DrawPath(pen, path);
        int pad = (int)(6 * K), gs = Height - 2 * pad;
        if (_caption.Length == 0)
            Glyphs.Draw(g, _kind, new Rectangle((Width - gs) / 2, pad, gs, gs), fore, _slashed);
        else
        {
            Glyphs.Draw(g, _kind, new Rectangle(Width - (int)(8 * K) - gs, pad, gs, gs), fore, _slashed);
            TextRenderer.DrawText(g, _caption, Font, new Rectangle((int)(8 * K), 0, Width - (int)(8 * K) - gs - (int)(13 * K), Height), fore,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}

/// <summary>HUD rosso sempre in primo piano: tutti i comandi della condivisione. Non appare nello streaming stesso (né i suoi menu e suggerimenti).
/// Si nasconde verso l'alto con la freccina in basso; resta visibile una linguetta per farlo ricomparire.</summary>
sealed class ShareBadge : Form
{
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint tid, EnumProc cb, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

    /// <summary>Toglie una finestra (un menu, un suggerimento) dalla cattura dello schermo.</summary>
    public static void Exclude(IntPtr h) { try { SetWindowDisplayAffinity(h, 0x11); } catch { } }   // WDA_EXCLUDEFROMCAPTURE

    /// <summary>Menu a tendina delle caselle combinate e suggerimenti: sono finestre a parte, le si cerca e si tolgono dalla cattura.</summary>
    public static void ExcludePopups()
    {
        try
        {
            EnumThreadWindows(GetCurrentThreadId(), (h, _) =>
            {
                var sb = new System.Text.StringBuilder(64);
                GetClassName(h, sb, 64);
                string c = sb.ToString();
                if (c.StartsWith("tooltips_class32", StringComparison.Ordinal) || c == "ComboLBox" || c == "#32768") Exclude(h);
                return true;
            }, IntPtr.Zero);
        }
        catch { }
    }

    sealed record Item(uint Key, string Name) { public override string ToString() => Name; }

    readonly HudIcon _eye = new(Glyphs.Eye), _pause = new(Glyphs.Pause), _stop = new(Glyphs.Stop), _src = new(Glyphs.Source),
        _cam = new(Glyphs.Cam) { Toggle = true, On = false }, _cursor = new(Glyphs.Cursor) { Toggle = true }, _statsBtn = new(Glyphs.Stats) { Toggle = true, On = false };
    readonly HudIcon _remote = new(Glyphs.Remote) { Toggle = true, On = false };
    readonly HudIcon _board = new(Glyphs.Board) { Toggle = true, On = false };
    readonly Button _arrow = new();
    readonly Label _stats = new();
    readonly ToolTip _tip = new() { InitialDelay = 400 };
    readonly System.Windows.Forms.Timer _slide = new() { Interval = 15 };
    public event Action? StopClicked, PauseClicked, WebcamClicked, ControlClicked, BoardClicked;
    public event Action<Control>? WhoClicked, SourceClicked;
    public event Action<bool>? ShowCursorChanged;
    readonly bool _camAvail;
    bool _paused, _hidden;
    int _viewers;
    const int StripH = 16;
    bool _snapping;

    public ShareBadge(bool cursor, bool camAvailable)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;   // le misure le scalo io (S): niente ridimensionamenti a finestra già mostrata
        DoubleBuffered = true;
        BackColor = Color.FromArgb(200, 40, 40);
        Font = Loc.UiFont(9f, FontStyle.Bold);

        _eye.Font = Loc.UiFont(10f, FontStyle.Bold);
        _eye.Click += (_, _) => WhoClicked?.Invoke(_eye);
        _pause.Click += (_, _) => PauseClicked?.Invoke();
        _stop.Click += (_, _) => StopClicked?.Invoke();
        _src.Click += (_, _) => SourceClicked?.Invoke(_src);
        _cam.Click += (_, _) => WebcamClicked?.Invoke();
        _cam.Visible = _camAvail = camAvailable;
        _cursor.On = cursor;
        _cursor.Click += (_, _) => { _cursor.On = !_cursor.On; ShowCursorChanged?.Invoke(_cursor.On); };
        _statsBtn.Click += (_, _) => { _statsBtn.On = !_statsBtn.On; DoLayout(); if (!_statsBtn.On) _stats.Text = ""; };

        _tip.SetToolTip(_eye, L("Chi vede…"));
        _tip.SetToolTip(_stop, L("Ferma la condivisione"));
        _tip.SetToolTip(_src, L("Cambia sorgente…"));
        _tip.SetToolTip(_cursor, L("Mostra il cursore del mouse"));
        _tip.SetToolTip(_statsBtn, L("Statistiche"));
        _tip.Popup += (_, _) => BeginInvoke(new Action(ExcludePopups));

        _remote.Click += (_, _) => ControlClicked?.Invoke();
        _board.Click += (_, _) => BoardClicked?.Invoke();
        _tip.SetToolTip(_board, L("Annota lo schermo con la lavagna"));
        _tip.SetToolTip(_remote, L("Controllo remoto…"));

        _stats.ForeColor = Color.White;
        _stats.Font = Loc.UiFont(8.5f);
        _stats.TextAlign = ContentAlignment.MiddleCenter;
        _stats.AutoEllipsis = true;
        _stats.Visible = false;

        _arrow.FlatStyle = FlatStyle.Flat;
        _arrow.FlatAppearance.BorderSize = 0;
        _arrow.BackColor = Color.FromArgb(160, 30, 30);
        _arrow.ForeColor = Color.White;
        _arrow.Font = new Font("Segoe UI Symbol", 7f);
        _arrow.Text = "▲";
        _arrow.Padding = new Padding(0);
        _arrow.TabStop = false;
        _arrow.Click += (_, _) => ToggleHidden();
        _slide.Tick += (_, _) => SlideStep();

        Controls.AddRange(new Control[] { _eye, _pause, _stop, _src, _cam, _board, _remote, _cursor, _statsBtn, _stats, _arrow });
        SetWebcam(false);
        DoLayout();
        Refresh2();
    }

    int S(int v) => (int)Math.Round(v * Math.Max(1f, DeviceDpi / 96f));
    int M(Font f, params string[] t) => t.Max(x => TextRenderer.MeasureText(x, f).Width);

    void DoLayout()
    {
        int pad = S(10), gap = S(6), ih = S(28), rg = S(5);
        int bp = S(22);     // spazio dentro un tasto
        _eye.Caption = _viewers > 0 ? _viewers.ToString() : "";
        int wEye = _eye.PreferredW(ih);
        int nIcons = 7 + (_camAvail ? 1 : 0);   // pausa, stop, sorgente, [webcam], lavagna, controllo, cursore, statistiche
        int W = Math.Max(pad + wEye + gap * 3 + nIcons * ih + (nIcons - 1) * gap + S(10) + pad, S(380));
        int y = rg;
        // spettatori a sinistra; poi a destra pausa/play, stop, sorgente, webcam, controllo remoto, cursore, statistiche
        _eye.SetBounds(pad, y, wEye, ih);
        int x = W - pad - ih;
        _statsBtn.SetBounds(x, y, ih, ih);
        x -= gap + ih; _cursor.SetBounds(x, y, ih, ih);
        x -= gap + ih; _remote.SetBounds(x, y, ih, ih);
        x -= gap + ih; _board.SetBounds(x, y, ih, ih);
        if (_camAvail) { x -= gap + ih; _cam.SetBounds(x, y, ih, ih); }
        x -= gap + ih; _src.SetBounds(x, y, ih, ih);
        x -= gap + S(10) + ih; _stop.SetBounds(x, y, ih, ih);
        x -= gap + ih; _pause.SetBounds(x, y, ih, ih);
        y += ih + rg;
        // statistiche, al centro in basso (solo se attive)
        _stats.Visible = _statsBtn.On;
        if (_statsBtn.On) { _stats.SetBounds(pad, y, W - 2 * pad, S(20)); y += S(20) + rg; }
        // linguetta
        int sh = S(StripH);
        _arrow.SetBounds((W - S(52)) / 2, y, S(52), sh);
        Size = new Size(W, y + sh);
        Snap();
    }

    void ToggleHidden() { _hidden = !_hidden; _arrow.Text = _hidden ? "▼" : "▲"; _slide.Start(); }

    (int Shown, int Hidden) Tops()
    {
        var sc = _screen ?? Screen.PrimaryScreen!;
        return (sc.WorkingArea.Top + 4, sc.Bounds.Top - Height + S(StripH));
    }

    Screen? _screen;

    /// <summary>Cambiando sorgente la barra segue la condivisione sul nuovo monitor.</summary>
    public void MoveToScreen(Rectangle sourceBounds)
    {
        try { _screen = Screen.FromRectangle(sourceBounds); } catch { return; }
        Snap();
        DoLayout();   // alla stessa scala del nuovo monitor
    }

    Point Home()
    {
        var wa = (_screen ?? Screen.PrimaryScreen!).WorkingArea;
        var t = Tops();
        return new Point(wa.Left + (wa.Width - Width) / 2, _hidden ? t.Hidden : t.Shown);
    }

    void Snap()
    {
        _snapping = true;
        try { Location = Home(); } finally { _snapping = false; }
    }

    // se Windows la sposta da sé (cambio di scala o di monitor: finiva in alto a sinistra) la barra torna al centro in alto
    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        if (_snapping || !IsHandleCreated) return;
        var h = Home();
        if (Left != h.X || (!_slide.Enabled && Top != h.Y)) BeginInvoke(new Action(() => { if (!IsDisposed && !_snapping) { DoLayout(); } }));
    }

    void SlideStep()
    {
        var t = Tops();
        int tgt = _hidden ? t.Hidden : t.Shown;
        int d = tgt - Top;
        if (d == 0) { _slide.Stop(); return; }
        int step = Math.Max(S(4), Math.Abs(d) / 4);
        Top = Math.Abs(d) <= step ? tgt : Top + Math.Sign(d) * step;
    }

    public void SetViewers(int n) { if (_viewers == n) return; _viewers = n; Refresh2(); DoLayout(); }

    public void SetPaused(bool p) { _paused = p; Refresh2(); }

    public void SetWebcam(bool on)
    {
        _cam.On = on;
        _tip.SetToolTip(_cam, on ? L("Togli la mia webcam") : L("Aggiungi la mia webcam"));
    }

    /// <summary>Icona della lavagna accesa mentre annoti lo schermo.</summary>
    public void SetBoard(bool on) { _board.On = on; }

    public bool ShowStats => _statsBtn.On;
    public void SetStats(string s) { if (_statsBtn.On && _stats.Text != s) _stats.Text = s; }

    /// <summary>Stato del controllo remoto: icona accesa mentre qualcuno ha il controllo.</summary>
    public void SetControl(bool allow, bool controlling)
    {
        _remote.On = controlling;
        _tip.SetToolTip(_remote, controlling ? L("Riprendi il controllo") : allow ? L("Controllo remoto…") : L("Controllo remoto: disattivato (vedi Settaggi)"));
    }

    /// <summary>Riporta la barra sopra le altre finestre «sempre in primo piano»: dopo molto tempo Windows può metterla dietro.</summary>
    public void KeepOnTop()
    {
        if (FullscreenWatch.Cached()) return;   // un gioco o un video a schermo intero: non si contende l'ordine delle finestre (il gioco lampeggerebbe)
        try { SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); } catch { }   // HWND_TOPMOST, senza spostare, ridimensionare né attivare
    }

    void Refresh2()
    {
        // pausa e riprendi sono la stessa icona: in pausa mostra «play» (riprendi), in corso mostra «pausa»
        _pause.Kind = _paused ? Glyphs.Play : Glyphs.Pause;
        _tip.SetToolTip(_pause, _paused ? L("Riprendi la condivisione") : L("Pausa"));
        BackColor = _paused ? Color.FromArgb(150, 110, 20) : Color.FromArgb(200, 40, 40);
        var tint = _paused ? Color.FromArgb(150, 110, 20) : Color.Firebrick;
        foreach (var b in new[] { _eye, _pause, _stop, _src, _cam, _board, _remote, _cursor, _statsBtn }) { b.Tint = tint; b.Invalidate(); }
        _eye.Slashed = _viewers == 0;   // nessuno guarda: occhio barrato, senza numero
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        DoLayout();      // ora la finestra ha il suo DPI vero
        Invalidate(true);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 | 0x00000080;   // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Exclude(Handle);   // la barra non finisce nel video
    }

    /// <summary>Su un monitor con altra scala Windows ridimensiona la finestra da sé: le misure (che calcolo io) vanno rifatte, altrimenti la barra resta sproporzionata.</summary>
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        DoLayout();
        BeginInvoke(new Action(() => { if (!IsDisposed) { DoLayout(); } }));   // Windows applica la sua posizione dopo questo evento: si ricentra subito dopo
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _slide.Dispose(); _tip.Dispose(); }
        base.Dispose(disposing);
    }
}

/// <summary>Finestra di impostazione e controllo della condivisione dello schermo.</summary>
sealed class ShareForm : Form
{
    sealed record MonitorItem(Rectangle Bounds, string Text) { public override string ToString() => Text; }
    sealed record WinItem(IntPtr Hwnd, int Pid, string Text) { public override string ToString() => Text; }

    internal static readonly (string Text, int Height)[] Resolutions =
    {
        (L("Originale"), 0), ("1440p", 1440), ("1080p", 1080), ("720p", 720), ("480p", 480)
    };
    /// <summary>Monitor predefinito dei settaggi, altrimenti quello principale.</summary>
    int DefaultMonitorIndex()
    {
        var all = Screen.AllScreens;
        int i = _s.ShareMonitor.Length > 0 ? Array.FindIndex(all, x => x.DeviceName == _s.ShareMonitor) : -1;
        if (i < 0) i = Array.FindIndex(all, x => x.Primary);
        return i >= 0 ? i : 0;
    }

    internal static readonly int[] FpsValues = { 15, 30, 60 };
    internal static readonly (string Text, int Kbps)[] Qualities =
    {
        (L("Bassa · 1,5 Mbit/s"), 1500), (L("Media · 3 Mbit/s"), 3000), (L("Alta · 6 Mbit/s"), 6000), (L("Massima · 10 Mbit/s"), 10000)
    };

    readonly Settings _s;
    readonly Func<RoomNet?> _net;
    readonly Action _save;

    readonly ComboBox _kind = new();
    readonly ComboBox _mon = new();
    readonly ComboBox _win = new();
    readonly ComboBox _res = new();
    readonly ComboBox _fps = new();
    readonly ComboBox _q = new();
    readonly Hint _est = new("");
    readonly ComboBox _audio = new();
    readonly Button _go = new();        // condividi a tutti
    readonly Button _goInvite = new();  // condividi con invito
    readonly TableLayoutPanel _goRow = new();
    readonly ToolTip _tip = new();
    readonly Func<WebcamStreamer?>? _getCam;
    WebcamInsetForm? _inset;
    bool _insetStartedCam;
    bool _cursorValue, _clipValue = true;
    RemoteControl? _remote;
    ControlBanner? _banner;
    readonly Hint _err = new("") { Tag = "danger" };
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };

    readonly Dictionary<uint, bool> _decisions = new();
    bool _allowNewValue;

    ScreenStreamer? _streamer;
    readonly Panel _previewHost = new();
    readonly PreviewBox _preview = new();

    /// <summary>Durante la condivisione la scheda mostra l'anteprima al posto dei settaggi; finita, tornano i settaggi.</summary>
    void ShowPreviewMode(bool on)
    {
        _previewHost.Visible = on;
        foreach (Control c in Controls) if (c is Panel { AutoScroll: true } sc) sc.Visible = !on;
        if (!on) _preview.Clear();
        UpdatePreviewFeed();
    }

    /// <summary>L'anteprima si calcola solo se la scheda (o finestra) si vede davvero.</summary>
    void UpdatePreviewFeed()
    {
        var st = _streamer;
        if (st == null) return;
        st.PreviewSink = _preview.Visible && WindowState != FormWindowState.Minimized ? _preview.SetFrame : null;
    }
    ShareBadge? _badge;
    readonly NotePerms _notePerms = new();   // chi, tra chi guarda, può annotare lo schermo (vale per tutta la condivisione)
    ScreenAnnotator? _notes;   // le annotazioni sullo schermo condiviso (icona della lavagna sulla barra)

    /// <summary>Dove sta adesso l'area condivisa (una finestra può spostarsi).</summary>
    Rectangle? SourceRect()
    {
        var st = _streamer;
        if (st == null) return null;
        var o = st.Options;
        return o.Window != IntPtr.Zero ? WindowGrabber.VisibleBounds(o.Window) : o.Source;
    }

    /// <summary>L'icona della lavagna sulla barra: apre o chiude le annotazioni sullo schermo. Chiuse, resta la sola condivisione.</summary>
    void ToggleNotes()
    {
        if (_notes != null) { EndNotes(); return; }
        if (SourceRect() is not { } r) return;
        _notes = new ScreenAnnotator(r, SourceRect, () => _badge?.Bounds, _net(), Allow, _notePerms);
        _notes.Ended += () => { if (IsHandleCreated) BeginInvoke(new Action(EndNotes)); else EndNotes(); };   // «Fine annotazione» preme dentro la finestra che si chiude: si chiude dopo
        _badge?.SetBoard(true);
    }

    void EndNotes()
    {
        var n = _notes;
        _notes = null;
        n?.Dispose();
        _badge?.SetBoard(false);
    }
    bool _reallyClose;

    public bool Sharing => _streamer != null;

    /// <summary>Le impostazioni di sistema sono cambiate dalla finestra dei settaggi: la finestra le rilegge (non mentre condivide).</summary>
    public void SyncFromSettings()
    {
        _cursorValue = _s.ShareCursor;
        _allowNewValue = _s.ShareAllowNew;
        if (_streamer != null) _streamer.ShowCursor = _cursorValue;   // anche mentre condividi
        if (Sharing) return;
        _mon.SelectedIndex = DefaultMonitorIndex();
        _res.SelectedIndex = Math.Clamp(_s.ShareRes, 0, Resolutions.Length - 1);
        int fi = Array.IndexOf(FpsValues, _s.ShareFps);
        _fps.SelectedIndex = fi >= 0 ? fi : 1;
        _q.SelectedIndex = Math.Clamp(_s.ShareQuality, 0, Qualities.Length - 1);
        _audio.SelectedIndex = Math.Clamp(_s.ShareAudioMode, 0, 1);
        _cursorValue = _s.ShareCursor;
        _allowNewValue = _s.ShareAllowNew;
    }
    public event Action? SharingChanged;

    public ShareForm(Settings s, Func<RoomNet?> net, Action save, Func<WebcamStreamer?>? getCam = null)
    {
        _getCam = getCam;
        _s = s;
        _net = net;
        _save = save;

        Text = L("Condividi schermo");
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = Loc.UiFont(9f);
        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
        float k0 = Math.Max(1f, DeviceDpi / 96f);   // il form si riscala da solo: i limiti dello schermo vanno espressi a 96 dpi
        ClientSize = new Size(480, (int)Math.Min(800, (wa.Height - 100) / k0));
        MinimumSize = new Size(440, 200);
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        MinimizeBox = true;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterParent;

        // ---- stessa impaginazione delle impostazioni: riquadri con titolo, una riga sotto l'altra, pagina che scorre se la finestra è bassa
        _kind.DropDownStyle = ComboBoxStyle.DropDownList;
        _kind.Items.AddRange(new object[] { L("Un monitor intero"), L("Una finestra o applicazione") });
        _kind.SelectedIndex = Math.Clamp(_s.ShareKind, 0, 1);

        _mon.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var sc in Screen.AllScreens)
        {
            int i = _mon.Items.Count + 1;
            _mon.Items.Add(new MonitorItem(sc.Bounds, LF("Schermo {0} · {1}×{2}", i, sc.Bounds.Width, sc.Bounds.Height) + (sc.Primary ? L(" · principale") : "")));
        }
        _mon.SelectedIndex = DefaultMonitorIndex();
        _mon.SelectedIndexChanged += (_, _) => UpdateEstimate();

        _win.DropDownStyle = ComboBoxStyle.DropDownList;
        _win.DropDown += (_, _) => FillWindows();
        _win.SelectedIndexChanged += (_, _) => UpdateEstimate();

        _res.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var r in Resolutions) _res.Items.Add(r.Text);
        _res.SelectedIndex = Math.Clamp(_s.ShareRes, 0, Resolutions.Length - 1);

        _fps.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var f in FpsValues) _fps.Items.Add(f.ToString());
        int fi = Array.IndexOf(FpsValues, _s.ShareFps);
        _fps.SelectedIndex = fi >= 0 ? fi : 1;

        _q.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var q in Qualities) _q.Items.Add(q.Text);
        _q.SelectedIndex = Math.Clamp(_s.ShareQuality, 0, Qualities.Length - 1);

        _res.SelectedIndexChanged += (_, _) => UpdateEstimate();
        _q.SelectedIndexChanged += (_, _) => UpdateEstimate();

        _audio.DropDownStyle = ComboBoxStyle.DropDownList;
        _audio.Items.AddRange(new object[] { L("Nessuno"), L("Tutto il sistema, senza le voci di Concilium") });
        _audio.SelectedIndex = Math.Clamp(_s.ShareAudioMode, 0, 1);
        _audio.SelectedIndexChanged += (_, _) => UpdateKindUi();
        _kind.SelectedIndexChanged += (_, _) => { UpdateKindUi(); UpdateEstimate(); };

        _cursorValue = _s.ShareCursor;

        var c1 = new Card(L("Cosa condividere"));
        c1.Add(_kind);
        c1.Add(_mon);
        c1.Add(_win);
        c1.Add(Cols((L("Risoluzione"), _res, 38), (L("Fotogrammi/s"), _fps, 24), (L("Qualità"), _q, 38)));
        c1.Add(_est);
        c1.Add(Cap(L("Audio")));
        c1.Add(_audio);
        UpdateKindUi();

        _allowNewValue = _s.ShareAllowNew;

        // ---- avvio
        _go.Text = L("Condividi a tutti");
        _goInvite.Text = L("Condividi con invito");
        foreach (var b in new[] { _go, _goInvite })
        {
            b.Font = new Font(Font, FontStyle.Bold);
            b.Dock = DockStyle.Fill;
            b.Height = 38;
        }
        _go.Margin = new Padding(0, 0, 4, 6);
        _goInvite.Margin = new Padding(4, 0, 0, 6);
        _go.Click += (_, _) => { if (_streamer == null) Begin(false); };
        _goInvite.Click += (_, _) => { if (_streamer == null) Begin(true); };
        _goRow.ColumnCount = 2; _goRow.RowCount = 1; _goRow.AutoSize = true; _goRow.Tag = "plain"; _goRow.Margin = new Padding(0);
        _goRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        _goRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        _goRow.Controls.Add(_go, 0, 0);
        _goRow.Controls.Add(_goInvite, 1, 0);
        _tip.SetToolTip(_go, L("Vede chiunque sia in stanza, anche chi entra dopo."));
        _tip.SetToolTip(_goInvite, L("Non vede nessuno finché non lo spunti in «Chi vede…» sulla barra rossa."));

        var page = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Tag = "plain" };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (Control c in new Control[] { c1, _goRow, _err })
        {
            c.Dock = DockStyle.Fill;
            page.Controls.Add(c);
        }
        var content = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(16, 14, 16, 8) };
        content.Controls.Add(page);
        Controls.Add(content);
        // ---- mentre condividi: l'anteprima di ciò che esce (i comandi restano sulla barra rossa)
        _previewHost.Dock = DockStyle.Fill;
        _previewHost.Padding = new Padding(16, 14, 16, 8);
        _previewHost.Visible = false;
        _previewHost.Tag = "plain";
        _preview.Dock = DockStyle.Fill;
        var prevNote = new Label { Dock = DockStyle.Bottom, Height = (int)(34 * Kit.K(this)), TextAlign = ContentAlignment.MiddleCenter, Text = L("Anteprima di ciò che stai trasmettendo. I comandi sono sulla barra rossa."), ForeColor = Theme.Muted };
        _previewHost.Controls.Add(_preview);
        _previewHost.Controls.Add(prevNote);
        Controls.Add(_previewHost);
        VisibleChanged += (_, _) => UpdatePreviewFeed();
        var wheel = new WheelScroll(this, content);
        Shown += (_, _) =>
        {
            Application.AddMessageFilter(wheel);
            int want = page.PreferredSize.Height + content.Padding.Vertical + 4;   // solo quanto serve
            if (want < ClientSize.Height) ClientSize = new Size(ClientSize.Width, want);
        };
        Disposed += (_, _) => Application.RemoveMessageFilter(wheel);

        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        UpdateEstimate();

        FormClosing += (_, e) =>
        {
            if (_reallyClose) return;
            e.Cancel = true;   // si nasconde soltanto: la condivisione continua
            var own = Application.OpenForms.OfType<MainForm>().FirstOrDefault();
            Hide();
            if (own != null) BeginInvoke(() => { if (own.IsDisposed) return; if (own.WindowState == FormWindowState.Minimized) own.WindowState = FormWindowState.Normal; own.Activate(); });
        };
    
        Theme.Apply(this);
    }

    static Label Cap(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(0, 6, 0, 2) };

    /// <summary>Più caselle affiancate, ciascuna con la sua etichetta sopra; le larghezze sono proporzioni.</summary>
    static Control Cols(params (string Caption, Control C, float Weight)[] cols)
    {
        var t = new TableLayoutPanel { ColumnCount = cols.Length, RowCount = 2, AutoSize = true, Tag = "plain", Margin = new Padding(0) };
        for (int i = 0; i < cols.Length; i++)
        {
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, cols[i].Weight));
            int left = i == 0 ? 0 : 8;
            t.Controls.Add(new Label { Text = cols[i].Caption, AutoSize = true, Margin = new Padding(left, 6, 0, 2) }, i, 0);
            cols[i].C.Dock = DockStyle.Fill;
            cols[i].C.Margin = new Padding(left, 0, 0, 0);
            t.Controls.Add(cols[i].C, i, 1);
        }
        return t;
    }

    // ---------------------------------------------------------------- impostazioni

    (int W, int H) OutputSize()
        => SizeFor(_kind.SelectedIndex == 1 && _win.SelectedItem is WinItem wi ? WindowGrabber.VisibleBounds(wi.Hwnd) : ((MonitorItem)_mon.SelectedItem!).Bounds);

    /// <summary>Risoluzione trasmessa per una sorgente, secondo il limite scelto nelle impostazioni.</summary>
    (int W, int H) SizeFor(Rectangle src)
    {
        if (src.Width < 2 || src.Height < 2) src = new Rectangle(0, 0, 1280, 720);
        int target = Resolutions[_res.SelectedIndex].Height;
        if (target == 0 || target >= src.Height) return (src.Width & ~1, src.Height & ~1);
        int h = target;
        int w = (int)Math.Round(src.Width * (double)h / src.Height);
        return (w & ~1, h & ~1);
    }

    void UpdateEstimate()
    {
        if (_mon.SelectedItem == null || (_kind.SelectedIndex == 1 && _win.SelectedItem == null)) { _est.Text = _kind.SelectedIndex == 1 ? L("Scegli la finestra da condividere.") : ""; return; }
        var (w, h) = OutputSize();
        double mbit = Qualities[_q.SelectedIndex].Kbps / 1000.0;
        _est.Text = LF("Invio {0}×{1} · circa {2} Mbit/s di upload per ogni spettatore", w, h, mbit.ToString("0.#", System.Globalization.CultureInfo.CurrentCulture));
    }

    void UpdateKindUi()
    {
        bool win = _kind.SelectedIndex == 1;
        _mon.Visible = !win;
        _win.Visible = win;
        if (win && _win.Items.Count == 0) FillWindows();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int GetWindowText(IntPtr h, System.Text.StringBuilder sb, int max);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr h, int idx);
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, EnumProc p, IntPtr l);

    void FillWindows()
    {
        IntPtr keep = (_win.SelectedItem as WinItem)?.Hwnd ?? IntPtr.Zero;
        var list = new List<WinItem>();
        int self = Environment.ProcessId;
        EnumWindows((h, _) =>
        {
            try
            {
                if (!IsWindow(h) || !IsWindowVisible(h)) return true;
                bool min = IsIconic(h);
                int ex = GetWindowLong(h, -20);
                bool app = (ex & 0x40000) != 0;                                                        // WS_EX_APPWINDOW
                if ((ex & 0x80) != 0 && !app) return true;                                             // finestre strumento
                if (GetWindow(h, 4) != IntPtr.Zero && !app) return true;                               // finestre di dialogo/figlie di altre
                if (!min && DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0) return true;   // nascoste da Windows (altro desktop, app chiuse)
                var sb = new System.Text.StringBuilder(256);
                if (GetWindowText(h, sb, 256) == 0) return true;
                GetWindowThreadProcessId(h, out uint pid);
                if (pid == (uint)self) return true;
                if (!min)
                {
                    var r = WindowGrabber.VisibleBounds(h);
                    if (r.Width < 50 || r.Height < 50) return true;
                }
                string proc = "";
                try { using var p = Process.GetProcessById((int)pid); proc = p.ProcessName; } catch { }
                if (proc == "ApplicationFrameHost")   // app di Windows Store: il nome vero è quello della finestra interna
                {
                    uint real = 0;
                    EnumChildWindows(h, (c, _) => { GetWindowThreadProcessId(c, out uint cp); if (cp != pid) { real = cp; return false; } return true; }, IntPtr.Zero);
                    if (real == 0 && !min) return true;
                    if (real != 0) try { using var p = Process.GetProcessById((int)real); proc = p.ProcessName; } catch { }
                }
                list.Add(new WinItem(h, (int)pid, (min ? "▁ " : "") + Shorten(sb.ToString()) + (proc.Length > 0 ? " — " + proc : "")));
            }
            catch { }
            return true;
        }, IntPtr.Zero);
        _win.BeginUpdate();
        _win.Items.Clear();
        foreach (var w in list) _win.Items.Add(w);
        int sel = list.FindIndex(w => w.Hwnd == keep);
        if (sel < 0 && list.Count > 0) sel = 0;
        _win.SelectedIndex = sel;
        _win.EndUpdate();
        UpdateEstimate();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);

    /// <summary>Una finestra ridotta a icona non ha dimensioni utili: la si ripristina prima di condividerla.</summary>
    static void Unminimize(IntPtr h)
    {
        if (!IsIconic(h)) return;
        ShowWindow(h, 9);
        for (int i = 0; i < 15 && IsIconic(h); i++) Thread.Sleep(30);
        Thread.Sleep(120);
    }

    static string Shorten(string s) => s.Length > 50 ? s[..50] + "…" : s;

    // ---------------------------------------------------------------- chi può vedere

    bool Allow(uint key)
    {
        lock (_decisions)
        {
            if (_decisions.TryGetValue(key, out bool v)) return v;
            _decisions[key] = _allowNewValue;
            return _allowNewValue;
        }
    }

    /// <summary>Menu «Chi vede…» della barra rossa: spunta per ogni persona in stanza, resta aperto mentre si spunta.</summary>
    void ShowWhoMenu(Control anchor)
    {
        var net = _net();
        var members = net?.GetMembers().Where(m => !m.IsSelf).ToList() ?? new();
        var menu = new ContextMenuStrip { Font = Loc.UiFont(9f), ShowCheckMargin = true, ShowImageMargin = false };
        menu.Opened += (_, _) => ShareBadge.Exclude(menu.Handle);   // il menu non finisce nello streaming
        menu.Closing += (_, e) => { if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked) e.Cancel = true; };
        menu.Disposed += (_, _) => { };
        if (members.Count == 0) menu.Items.Add(new ToolStripMenuItem(L("Non c'è nessun altro in stanza.")) { Enabled = false });
        var items = new List<(uint Key, ToolStripMenuItem Item)>();
        foreach (var m in members)
        {
            var key = m.Key;
            var it = new ToolStripMenuItem(m.Name) { CheckOnClick = true, Checked = Allow(key) };
            it.CheckedChanged += (_, _) => { lock (_decisions) _decisions[key] = it.Checked; _streamer?.RefreshPermissions(); _notes?.RefreshPermissions(); };
            items.Add((key, it));
            menu.Items.Add(it);
        }
        if (members.Count > 0)
        {
            menu.Items.Add(new ToolStripSeparator());
            var all = new ToolStripMenuItem(L("Tutti"));
            all.Click += (_, _) => { foreach (var x in items) x.Item.Checked = true; };
            var none = new ToolStripMenuItem(L("Nessuno", "persone"));
            none.Click += (_, _) => { foreach (var x in items) x.Item.Checked = false; };
            menu.Items.Add(all);
            menu.Items.Add(none);
        }
        menu.Items.Add(new ToolStripSeparator());
        var later = new ToolStripMenuItem(L("Chi entra dopo può vedere")) { CheckOnClick = true, Checked = _allowNewValue };
        later.CheckedChanged += (_, _) => { _allowNewValue = later.Checked; _s.ShareAllowNew = later.Checked; _save(); };
        menu.Items.Add(later);
        MenuDismiss.Attach(menu);
        menu.Show(anchor, new Point(0, anchor.Height));
    }

    // ---------------------------------------------------------------- cambio sorgente a condivisione attiva

    IntPtr _curWin;
    Rectangle _curSrc;

    /// <summary>Menu «Cambia sorgente…» della barra rossa: schermi e finestre, senza fermare la condivisione.</summary>
    void ShowSourceMenu(Control anchor)
    {
        if (_streamer == null) return;
        FillWindows();   // aggiorna l'elenco delle finestre aperte
        var menu = new ContextMenuStrip { Font = Loc.UiFont(9f), ShowCheckMargin = true, ShowImageMargin = false };
        menu.Opened += (_, _) => ShareBadge.Exclude(menu.Handle);   // il menu non finisce nello streaming
        menu.Items.Add(new ToolStripMenuItem(L("Schermi")) { Enabled = false });
        foreach (MonitorItem m in _mon.Items)
        {
            var mi = m;
            var it = new ToolStripMenuItem(mi.Text) { Checked = _curWin == IntPtr.Zero && _curSrc == mi.Bounds };
            it.Click += (_, _) => ChangeSource(mi.Bounds, IntPtr.Zero, mi.Text);
            menu.Items.Add(it);
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem(L("Finestre")) { Enabled = false });
        foreach (WinItem w in _win.Items)
        {
            var wi = w;
            var it = new ToolStripMenuItem(wi.Text) { Checked = _curWin == wi.Hwnd };
            it.Click += (_, _) => { Unminimize(wi.Hwnd); ChangeSource(WindowGrabber.VisibleBounds(wi.Hwnd), wi.Hwnd, wi.Text); };
            menu.Items.Add(it);
        }
        MenuDismiss.Attach(menu);
        menu.Show(anchor, new Point(0, anchor.Height));
    }

    void ChangeSource(Rectangle bounds, IntPtr hwnd, string text)
    {
        if (_streamer == null || (hwnd == _curWin && (hwnd != IntPtr.Zero || bounds == _curSrc))) return;
        var (w, h) = SizeFor(bounds);   // la risoluzione si adatta da sola alla nuova sorgente
        if (!_streamer.ChangeSource(bounds, hwnd, text, w, h)) return;
        _curWin = hwnd; _curSrc = bounds;
        if (_remote != null) _remote.Window = hwnd;
        if (_badge != null) { _badge.MoveToScreen(bounds); _banner?.PlaceNear(_badge.Bounds); }
        _notes?.MoveToScreen(bounds);   // anche la colonna degli strumenti va sul nuovo monitor
    }

    // ---------------------------------------------------------------- avvio / stop

    void Begin(bool invite)
    {
        _err.Text = "";
        var net = _net();
        if (net == null) { _err.Text = L("Entra prima nella stanza."); return; }
        bool winMode = _kind.SelectedIndex == 1;
        var mon = _mon.SelectedItem as MonitorItem;
        var wsel = _win.SelectedItem as WinItem;
        if (winMode ? wsel == null : mon == null) { _err.Text = winMode ? L("Scegli la finestra da condividere.") : L("Nessun monitor disponibile."); return; }

        if (winMode) Unminimize(wsel!.Hwnd);
        var (w, h) = OutputSize();
        var audio = (ShareAudio)_audio.SelectedIndex;

        var o = new ShareOptions
        {
            Source = winMode ? WindowGrabber.VisibleBounds(wsel!.Hwnd) : mon!.Bounds,
            Window = winMode ? wsel!.Hwnd : IntPtr.Zero,
            Width = w,
            Height = h,
            Fps = FpsValues[_fps.SelectedIndex],
            Kbps = Qualities[_q.SelectedIndex].Kbps,
            Audio = audio,
            Cursor = _cursorValue,
            Title = winMode ? wsel!.Text : mon!.Text
        };

        try
        {
            _allowNewValue = !invite;
            lock (_decisions) { _decisions.Clear(); foreach (var m in net.GetMembers()) if (!m.IsSelf) _decisions[m.Key] = !invite; }   // a tutti: vedono tutti, anche chi entra dopo; con invito: nessuno finché non lo spunti
            _curWin = o.Window; _curSrc = o.Source;
            var st = new ScreenStreamer(net, o, Allow);
            st.Failed += msg => BeginInvoke(() => { Stop(); _err.Text = LF("Condivisione interrotta: {0}", msg); if (!Visible) Show(); });
            st.Start();
            _streamer = st;
            _remote = new RemoteControl(st.Host, new Win32Input(),
                () => _curWin != IntPtr.Zero ? WindowGrabber.VisibleBounds(_curWin) : _curSrc,
                _curWin, k => net.NameOf(k));
            _remote.ShareClipboard = _clipValue;
            _remote.Changed += () => { if (IsHandleCreated && !IsDisposed) BeginInvoke(OnControlChanged); };
        }
        catch (Exception ex)
        {
            Diag.Log("Avvio condivisione fallito: " + ex);
            _err.Text = LF("Non riesco a condividere: {0}", ex.Message) + (Diag.Path != null ? "\n" + LF("Dettagli in {0}", Diag.Path) : "");
            return;
        }

        _s.ShareKind = _kind.SelectedIndex;
        if (_mon.SelectedIndex >= 0 && _mon.SelectedIndex < Screen.AllScreens.Length && _mon.Items.Count == Screen.AllScreens.Length) _s.ShareMonitor = Screen.AllScreens[_mon.SelectedIndex].DeviceName;
        _s.ShareRes = _res.SelectedIndex;
        _s.ShareFps = o.Fps;
        _s.ShareQuality = _q.SelectedIndex;
        _s.ShareAudioMode = _audio.SelectedIndex;
        _s.ShareCursor = _cursorValue;
        _s.ShareAllowNew = _allowNewValue;
        _save();

        _badge = new ShareBadge(_cursorValue, _getCam != null);
        _badge.MoveToScreen(o.Source);   // la barra compare sul monitor condiviso, non sempre sul principale
        _badge.StopClicked += Stop;
        _badge.PauseClicked += TogglePause;
        _badge.WebcamClicked += ToggleInset;
        _badge.WhoClicked += ShowWhoMenu;
        _badge.SourceClicked += ShowSourceMenu;
        _badge.ControlClicked += ControlClick;
        _badge.BoardClicked += ToggleNotes;
        _badge.ShowCursorChanged += v => { _cursorValue = v; _s.ShareCursor = v; if (_streamer != null) _streamer.ShowCursor = v; _save(); };
        _badge.Show();

        SetControlsEnabled(false);
        _go.Enabled = _goInvite.Enabled = false;
        ShowPreviewMode(true);   // la scheda resta, con l'anteprima; i comandi sono sulla barra rossa
        SharingChanged?.Invoke();
        Tick();
        if (_streamer?.AudioError != null) Msg.Show(_badge, LF("L'audio non è partito ({0}): condivido solo il video.", _streamer.AudioError), "Concilium", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    /// <summary>Pausa/ripresa: la condivisione resta attiva, ma non esce nulla finché sei in pausa.</summary>
    public void TogglePause()
    {
        var st = _streamer;
        if (st == null) return;
        st.Paused = !st.Paused;
        _badge?.SetPaused(st.Paused);
    }

    /// <summary>Mette (o toglie) la propria webcam in un riquadro dentro la condivisione.</summary>
    void ToggleInset()
    {
        if (_inset != null) { RemoveInset(); return; }
        var st = _streamer;
        var cam = _getCam?.Invoke();
        if (st == null || cam == null) return;
        try
        {
            if (!cam.CameraOn) { cam.StartCamera(); _insetStartedCam = true; }
        }
        catch (Exception ex) { Msg.Show(_badge, LF("Non riesco ad accendere la webcam: {0}", ex.Message), "Concilium", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        st.InsetCam = cam;
        var o = st.Options;
        Func<Rectangle?> src = () => o.Window != IntPtr.Zero ? WindowGrabber.VisibleBounds(o.Window) : o.Source;
        _inset = new WebcamInsetForm(cam, st, src);
        _inset.RemoveRequested += RemoveInset;
        _inset.Show();
        _badge?.SetWebcam(true);
    }

    void RemoveInset()
    {
        var st = _streamer;
        if (st != null) st.InsetCam = null;
        if (_inset != null) { try { _inset.Close(); _inset.Dispose(); } catch { } _inset = null; }
        if (_insetStartedCam)
        {
            _insetStartedCam = false;
            try { var cam = _getCam?.Invoke(); if (cam != null && !cam.IsLive) cam.StopCamera(); } catch { }
        }
        _badge?.SetWebcam(false);
    }

    public void Stop()
    {
        var st = _streamer;
        _streamer = null;
        if (st != null) st.PreviewSink = null;
        ShowPreviewMode(false);
        EndNotes();
        if (_badge != null) { _badge.Close(); _badge.Dispose(); _badge = null; }
        try { _remote?.Dispose(); } catch { }
        _remote = null;
        CloseBanner();
        RemoveInset();
        if (st == null) return;
        st.Dispose();
        SetControlsEnabled(true);
        _go.Enabled = _goInvite.Enabled = true;
        SharingChanged?.Invoke();
    }

    void SetControlsEnabled(bool on)
    {
        _kind.Enabled = _win.Enabled = _mon.Enabled = _res.Enabled = _fps.Enabled = _q.Enabled = _audio.Enabled = on;
    }

    void Tick()
    {
        var st = _streamer;
        if (st == null) return;
        UpdatePreviewFeed();
        var s = st.Stats;
        var v = st.Host.Viewers();
        if (_badge != null && _badge.ShowStats)
            _badge.SetStats(LF("{0} fps · {1} Mbit/s inviati · cattura {2} + conv. {3} + codifica {4} ms", s.Fps, (s.Kbps / 1000.0).ToString("0.0", System.Globalization.CultureInfo.CurrentCulture), s.GrabMs, s.ConvMs, s.EncodeMs) + (s.Dropped > 0 ? LF(" · {0} salti", s.Dropped) : ""));
        _badge?.SetViewers(v.Count);
        _badge?.KeepOnTop();
        if (_badge != null) _banner?.PlaceNear(_badge.Bounds);
        SyncControlUi(v);
    }

    void SyncControlUi(List<StreamHost.ViewerStat> v)
    {
        uint? ctl = _remote?.Controller;
        bool allow = _s.AllowRemoteGrant;
        if (!allow && ctl != null) { _remote?.Revoke(); ctl = null; }     // spento nelle impostazioni mentre era attivo
        _badge?.SetControl(allow, ctl != null);
    }

    void ControlClick()
    {
        var rc = _remote;
        if (rc == null || _streamer == null) return;
        if (rc.Controller != null) { rc.Revoke(); return; }
        if (!_s.AllowRemoteGrant)
        {
            Msg.Show(_badge, L("Il controllo remoto è disattivato: puoi attivarlo nei Settaggi."), "Concilium", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var viewers = _streamer.Host.Viewers().Select(x => (x.Key, x.Name)).ToList();
        using var dlg = new RemoteGrantForm(viewers, _clipValue);
        if (dlg.ShowDialog(_badge) != DialogResult.OK) return;
        _clipValue = dlg.ShareClipboard;
        rc.ShareClipboard = _clipValue;
        if (!rc.Grant(dlg.ViewerKey)) Msg.Show(_badge, LF("Non riesco: {0} non sta più guardando.", dlg.ViewerName), "Concilium", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    void OnControlChanged()
    {
        var rc = _remote;
        if (rc?.Controller == null) { CloseBanner(); }
        else
        {
            if (_banner == null)
            {
                _banner = new ControlBanner();
                _banner.RevokeClicked += () => _remote?.Revoke();
                _banner.Show();
                if (_badge != null) _banner.PlaceNear(_badge.Bounds);
            }
            _banner.SetState(rc.ControllerName ?? L("Qualcuno"), rc.Paused);
        }
        SyncControlUi(_streamer?.Host.Viewers() ?? new());
    }

    void CloseBanner()
    {
        if (_banner == null) return;
        try { _banner.Close(); _banner.Dispose(); } catch { }
        _banner = null;
    }

    /// <summary>Scorciatoia di emergenza (Ctrl+Alt+R): toglie subito il controllo.</summary>
    public void RevokeControl() => _remote?.Revoke();


    /// <summary>Chiusura vera, all'uscita dal programma.</summary>
    public void Shutdown()
    {
        _timer.Stop();
        Stop();
        _reallyClose = true;
        Close();
    }
}


/// <summary>Finestra per dare il controllo del proprio PC a uno spettatore: scelta della persona, copia e incolla, e tutto ciò che c'è da sapere sulla sicurezza.
/// Non finisce nello streaming.</summary>
sealed class RemoteGrantForm : Form
{
    sealed record V(uint Key, string Name) { public override string ToString() => Name; }

    readonly ComboBox _who = new();
    readonly CheckBox _clip = new();
    readonly Label _clipNote = new();
    readonly Button _ok = new();

    public uint ViewerKey => (_who.SelectedItem as V)?.Key ?? 0;
    public string ViewerName => (_who.SelectedItem as V)?.Name ?? "";
    public bool ShareClipboard => _clip.Checked;

    public RemoteGrantForm(IReadOnlyList<(uint Key, string Name)> viewers, bool clip)
    {
        Text = L("Concilium · controllo remoto");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.CenterScreen;
        Font = Loc.UiFont(9f);
        const int W = 460, pad = 14, iw = W - 2 * pad;
        int y = 12;

        var l1 = new Label { Text = L("A chi dare il controllo"), AutoSize = true, Location = new Point(pad, y), Tag = "muted" };
        y += 20;
        _who.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var v in viewers) _who.Items.Add(new V(v.Key, v.Name));
        if (_who.Items.Count > 0) _who.SelectedIndex = 0;
        _who.SetBounds(pad, y, iw, 26);
        _who.DropDown += (_, _) => BeginInvoke(new Action(ShareBadge.ExcludePopups));
        y += 32;
        var none = new Label { Text = L("Nessuno sta guardando la tua condivisione."), AutoSize = false, Tag = "danger", Visible = viewers.Count == 0 };
        none.SetBounds(pad, y - 4, iw, 18);
        if (viewers.Count == 0) y += 18;

        _clip.Text = L("Consenti copia e incolla di testo tra i due PC");
        _clip.Checked = clip;
        _clip.SetBounds(pad, y, iw, 24);
        _clip.CheckedChanged += (_, _) => _clipNote.Visible = _clip.Checked;
        y += 34;

        var warn = new Label { Text = L("Dallo a persone di cui ti fidi: potrà fare sul tuo PC tutto ciò che puoi fare tu in quell'area."), AutoSize = false, Tag = "danger" };
        int hw = Measure(warn.Text, iw);
        warn.SetBounds(pad, y, iw, hw);
        y += hw + 10;

        var head = new Label { Text = L("Cosa comporta"), AutoSize = true, Location = new Point(pad, y), Font = Loc.UiFont(9f, FontStyle.Bold) };
        y += 22;
        string bullets = "• " + L("Potrà muovere il mouse e usare la tastiera, ma solo dentro l'area che stai condividendo.") + "\n" +
                         "• " + L("Tasto Windows, Alt+Tab, Alt+F4 e simili sono bloccati.") + "\n" +
                         "• " + L("Vedrai sempre una barra rossa; per riprendere il controllo premi Ctrl+Alt+R o «Revoca».") + "\n" +
                         "• " + L("Se muovi il mouse tu, il controllo si ferma per qualche secondo.");
        var info = new Label { Text = bullets, AutoSize = false };
        int hi = Measure(bullets, iw);
        info.SetBounds(pad, y, iw, hi);
        y += hi + 4;
        _clipNote.Text = "• " + L("Potrà copiare e incollare testo tra il suo PC e il tuo (gli appunti di testo viaggiano in entrambi i sensi).");
        _clipNote.AutoSize = false;
        int hc = Measure(_clipNote.Text, iw);
        _clipNote.SetBounds(pad, y, iw, hc);
        _clipNote.Visible = clip;
        y += hc + 14;

        _ok.Text = L("Dai il controllo");
        _ok.Tag = "accent";
        _ok.SetBounds(W - pad - 150, y, 150, 32);
        _ok.Enabled = viewers.Count > 0;
        _ok.DialogResult = DialogResult.OK;
        var cancel = new Button { Text = L("Annulla"), DialogResult = DialogResult.Cancel };
        cancel.SetBounds(W - pad - 150 - 8 - 100, y, 100, 32);
        y += 32 + 14;

        ClientSize = new Size(W, y);
        Controls.AddRange(new Control[] { l1, _who, none, _clip, warn, head, info, _clipNote, _ok, cancel });
        AcceptButton = _ok;
        CancelButton = cancel;
        Theme.Apply(this);
        HandleCreated += (_, _) => ShareBadge.Exclude(Handle);   // la finestra non finisce nello streaming
    }

    int Measure(string text, int width) => TextRenderer.MeasureText(text, Font, new Size(width, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height + 4;
}


/// <summary>Anteprima di ciò che si trasmette: l'immagine ridotta, centrata e senza deformarla.</summary>
sealed class PreviewBox : Control
{
    Bitmap? _bmp;
    readonly object _lock = new();

    public PreviewBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Color.Black;
    }

    /// <summary>Chiamata dal thread di cattura: copia i pixel e chiede il ridisegno.</summary>
    public unsafe void SetFrame(uint[] px, int w, int h)
    {
        if (w <= 0 || h <= 0 || px.Length < w * h) return;
        lock (_lock)
        {
            if (_bmp == null || _bmp.Width != w || _bmp.Height != h) { _bmp?.Dispose(); _bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb); }
            var d = _bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            try { fixed (uint* sp = px) Buffer.MemoryCopy(sp, (void*)d.Scan0, (long)d.Stride * h, (long)w * h * 4); } finally { _bmp.UnlockBits(d); }
        }
        if (IsHandleCreated && !IsDisposed) try { BeginInvoke(new Action(Invalidate)); } catch { }
    }

    public void Clear() { lock (_lock) { _bmp?.Dispose(); _bmp = null; } Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Color.Black);
        lock (_lock)
        {
            if (_bmp == null) return;
            float k = Math.Min(Width / (float)_bmp.Width, Height / (float)_bmp.Height);
            float w = _bmp.Width * k, h = _bmp.Height * k;
            e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
            e.Graphics.DrawImage(_bmp, (Width - w) / 2, (Height - h) / 2, w, h);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) lock (_lock) { _bmp?.Dispose(); _bmp = null; }
        base.Dispose(disposing);
    }
}
