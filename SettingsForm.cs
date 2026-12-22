// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
namespace Concilium;

/// <summary>Nomi leggibili dei tasti (codici tasto Windows).</summary>
static class KeyNames
{
    /// <summary>Tasto globale con modificatori: byte alto = Alt 1, Ctrl 2, Maiusc 4 (come RegisterHotKey), basso = tasto.</summary>
    public static string Hot(int packed)
    {
        if (packed == 0) return L("Nessuno");
        int mods = packed >> 16, vk = packed & 0xFFFF;
        return (((mods & 2) != 0 ? "Ctrl+" : "") + ((mods & 1) != 0 ? "Alt+" : "") + ((mods & 4) != 0 ? L("Maiusc") + "+" : "")) + Name(vk);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint MapVirtualKeyW(uint code, uint type);

    static string OemChar(int vk)
    {
        uint c = MapVirtualKeyW((uint)vk, 2) & 0x7FFF;   // carattere associato al tasto (con la tastiera attuale)
        return c > 32 ? char.ToUpperInvariant((char)c).ToString() : ((Keys)vk).ToString();
    }

    public static string Name(int vk)
    {
        if (vk == 0) return L("Nessuno");
        return (Keys)vk switch
        {
            Keys.ControlKey or Keys.LControlKey => "Ctrl",
            Keys.RControlKey => L("Ctrl destro"),
            Keys.ShiftKey or Keys.LShiftKey => L("Maiusc"),
            Keys.RShiftKey => L("Maiusc destro"),
            Keys.Menu or Keys.LMenu => "Alt",
            Keys.RMenu => L("Alt Gr"),
            Keys.Space => L("Spazio"),
            Keys.Capital => L("Bloc Maiusc"),
            Keys.Back => L("Backspace"),
            Keys.Return => L("Invio"),
            Keys.Tab => "Tab",
            Keys.Oemtilde or Keys.Oem1 or Keys.Oem2 or Keys.Oem4 or Keys.Oem5 or Keys.Oem6 or Keys.Oem7 or Keys.Oem8 or Keys.OemBackslash => OemChar(vk),   // il carattere del tasto sulla tastiera di chi la usa
            Keys.Oemplus => "+",
            Keys.Oemcomma => ",",
            Keys.OemPeriod => ".",
            Keys.OemMinus => "-",
            Keys.Next => L("Pag giù"),
            Keys.Prior => L("Pag su"),
            Keys.Insert => L("Ins"),
            Keys.Delete => L("Canc"),
            Keys.Scroll => L("Bloc Scorr"),
            Keys.Pause => L("Pausa"),
            var k when k >= Keys.D0 && k <= Keys.D9 => ((char)('0' + (k - Keys.D0))).ToString(),
            var k when k >= Keys.NumPad0 && k <= Keys.NumPad9 => LF("Tastierino {0}", k - Keys.NumPad0),
            var k => k.ToString()
        };
    }
}

/// <summary>Pulsante che, al clic, aspetta la pressione di un tasto e lo memorizza.</summary>
sealed class KeyPicker : Button
{
    bool _capturing;
    int _vk;
    /// <summary>Se vero accetta anche Ctrl/Alt/Maiusc insieme al tasto (per i tasti globali).</summary>
    public bool AllowMods { get; set; }
    public event Action? KeyChanged;

    public int Vk
    {
        get => _vk;
        set { _vk = value; ShowName(); }
    }

    void ShowName() => Text = _capturing ? (AllowMods ? L("Premi la combinazione… (Esc annulla, Backspace cancella)") : L("Premi un tasto… (Esc annulla)")) : (AllowMods ? KeyNames.Hot(_vk) : KeyNames.Name(_vk));

    protected override void OnClick(EventArgs e)
    {
        _capturing = true; _regular = false; _lastMod = 0;
        if (AllowMods) _poll.Start();
        ShowName();
        Focus();
        base.OnClick(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        _capturing = false; _poll.Stop();
        ShowName();
        base.OnLostFocus(e);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);

    readonly System.Windows.Forms.Timer _poll = new() { Interval = 25 };
    int _lastMod;          // ultimo modificatore (sinistro/destro) visto premuto durante la cattura
    bool _regular;         // è stato premuto un tasto "normale"

    public KeyPicker()
    {
        _poll.Tick += (_, _) => PollModifiers();
    }

    /// <summary>Un solo modificatore premuto e rilasciato (Ctrl destro, Alt Gr...): lo accetta come tasto.</summary>
    void PollModifiers()
    {
        if (!_capturing || !AllowMods) { _poll.Stop(); return; }
        int down = 0;
        bool rAlt = false;
        for (int v = 0xA0; v <= 0xA5; v++)
            if ((GetAsyncKeyState(v) & 0x8000) != 0) { down++; _lastMod = v; if (v == 0xA5) rAlt = true; }
        if (rAlt) _lastMod = 0xA5;   // Alt Gr invia anche Ctrl sinistro: vale Alt Gr
        if (down == 0 && _lastMod != 0 && !_regular)
        {
            _capturing = false;
            _poll.Stop();
            _vk = _lastMod;
            _lastMod = 0;
            ShowName();
            KeyChanged?.Invoke();
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (!_capturing) return base.ProcessCmdKey(ref msg, keyData);
        var key = keyData & Keys.KeyCode;
        if (AllowMods && (key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu))
        {
            if (!_poll.Enabled) { _lastMod = 0; _regular = false; _poll.Start(); }
            return true;   // solo il modificatore: aspetta il tasto vero o il rilascio
        }
        _capturing = false;
        _poll.Stop();
        if (AllowMods && key == Keys.Back && (keyData & (Keys.Control | Keys.Alt | Keys.Shift)) == 0)
        {
            _vk = 0; ShowName(); KeyChanged?.Invoke();   // Backspace: cancella il tasto
            return true;
        }
        if (key != Keys.Escape)
        {
            _regular = true;
            int mods = AllowMods ? (((keyData & Keys.Alt) != 0 ? 1 : 0) | ((keyData & Keys.Control) != 0 ? 2 : 0) | ((keyData & Keys.Shift) != 0 ? 4 : 0)) : 0;
            _vk = (int)key | (mods << 16);
            KeyChanged?.Invoke();
        }
        ShowName();
        return true;
    }

    public void Clear()
    {
        _capturing = false;
        _vk = 0;
        ShowName();
        KeyChanged?.Invoke();
    }
}

/// <summary>Barra del livello del microfono, con l'indicazione della soglia voce.</summary>
sealed class LevelMeter : Control
{
    const float MinDb = -70f, MaxDb = -10f;
    public float Level = -90f;
    public float Threshold = -42f;
    public bool Active;

    public LevelMeter()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Height = 22;
    }

    static float X(float db, int w) => Math.Clamp((db - MinDb) / (MaxDb - MinDb), 0f, 1f) * w;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Field);
        using (var bp = new Pen(Theme.Border)) g.DrawRectangle(bp, 0, 0, Width - 1, Height - 1);

        if (!Active)
        {
            TextRenderer.DrawText(g, L("Entra nella stanza per vedere il livello"), Font, ClientRectangle, Theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        float w = X(Level, Width - 2);
        using (var br = new SolidBrush(Level >= Threshold ? Color.LimeGreen : Theme.Accent))
            g.FillRectangle(br, 1, 1, w, Height - 2);

        float tx = 1 + X(Threshold, Width - 2);
        using var pen = new Pen(Color.Firebrick, 2);
        g.DrawLine(pen, tx, 1, tx, Height - 2);
    }
}

/// <summary>Impostazioni avanzate di microfono e cuffie. Le modifiche valgono subito e restano salvate.</summary>
/// <summary>Dispositivi audio, volumi e cancellazione del rumore: li possiede la finestra principale, questa pagina li legge e li cambia.</summary>
sealed class AudioBridge
{
    public List<string> Inputs = new(), Outputs = new();
    public Func<int> GetIn = () => 0, GetOut = () => 0, GetMicVol = () => 100, GetSpkVol = () => 100;
    public Func<bool> GetNc = () => true;
    public Action<int> SetIn = _ => { }, SetOut = _ => { }, SetMicVol = _ => { }, SetSpkVol = _ => { };
    public Action<bool> SetNc = _ => { };
}

sealed class SettingsForm : Form
{
    static readonly int[] KbpsValues = { 16, 24, 32, 48 };

    readonly Settings _s;
    readonly Func<AudioEngine?> _engine;
    readonly Func<(int Device, float Gain)> _outInfo;
    readonly Action _save;

    readonly SliderBar _thr = new();
    readonly Label _thrVal = new();
    readonly LevelMeter _meter = new();
    readonly ComboBox _nc = new NoWheelCombo();
    readonly ComboBox _q = new NoWheelCombo();
    readonly SliderBar _notif = new();
    readonly Label _notifVal = new();
    readonly Label _err = new();
    readonly KeyPicker _ptt = new();
    readonly KeyPicker _whisper = new();
    readonly KeyPicker _muteMic = new() { AllowMods = true };
    readonly KeyPicker _muteOut = new() { AllowMods = true };
    readonly SliderBar _rel = new();
    readonly Label _relVal = new();
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 50 };
    // lo spazio della barra di scorrimento è sempre riservato a destra: se comparisse e sparisse, i testi andrebbero a capo e tornerebbero indietro a ogni passaggio (lento e instabile)
    readonly Panel _content = new BufferedPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(22, 16, 22 + SystemInformation.VerticalScrollBarWidth, 10) };
    sealed class PageSlot { public NavItem Nav = null!; public Func<TableLayoutPanel> Build = null!; public TableLayoutPanel? Page; public int Fitted = -1; }
    readonly List<PageSlot> _pages = new();
    float _shown = -90f;
    int _syncTick;
    bool _building = true;
    bool _restartRequested;
    /// <summary>Vero se l'utente ha cambiato lingua e vuole riavviare subito.</summary>
    public bool RestartRequested => _restartRequested;

    readonly AudioBridge _ab;
    readonly SliderBar _micV = new(), _spkV = new();
    readonly Label _micVVal = new(), _spkVVal = new();

    public SettingsForm(Settings s, Func<AudioEngine?> engine, Func<(int Device, float Gain)> outInfo, Action save, AudioBridge ab)
    {
        _ab = ab;
        _s = s;
        _engine = engine;
        _outInfo = outInfo;
        _save = save;

        Text = L("Settaggi");
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = Loc.UiFont(9f);
        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
        int cw = _s.SetW >= 560 ? _s.SetW : 800, ch = _s.SetH >= 352 ? _s.SetH : 600;
        float k0 = Math.Max(1f, DeviceDpi / 96f);   // il form si riscala da solo: i limiti dello schermo vanno espressi a 96 dpi
        ClientSize = new Size((int)Math.Min(cw, (wa.Width - 40) / k0), (int)Math.Min(ch, (wa.Height - 120) / k0));
        MinimumSize = new Size(700, 440);
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = true;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterParent;
        SuspendLayout();   // niente impaginazione a ogni controllo aggiunto: una sola alla fine
        _content.SuspendLayout();

        // ---------------- struttura: elenco delle sezioni a sinistra, pagina a destra, barra in basso
        var side = new Panel { Dock = DockStyle.Left, Width = 180, Tag = "bar", Padding = new Padding(0, 14, 0, 8) };
        var foot = new Panel { Dock = DockStyle.Bottom, Height = 54, Tag = "bar", Padding = new Padding(16, 10, 16, 10) };
        var close = new ToolIcon(-1) { Caption = L("Chiudi"), Primary = true, AutoSize = false, Dock = DockStyle.Right, Width = 110 };
        close.Click += (_, _) => Close();
        var ver = new Label { Text = "Concilium " + Program.Version + " · " + L("Licenza: AGPL-3.0-or-later"), AutoSize = true, TextAlign = ContentAlignment.MiddleLeft, Tag = "muted" };
        var flag = new EuFlag();   // bandiera dell'Unione europea, a destra del testo
        var verBox = new Panel { Dock = DockStyle.Left, Width = 480, Tag = "bar" };
        verBox.Controls.Add(ver);
        verBox.Controls.Add(flag);
        verBox.Layout += (_, _) =>
        {
            ver.Location = new Point(0, (verBox.Height - ver.Height) / 2);
            flag.Location = new Point(ver.Right + 10, (verBox.Height - flag.Height) / 2);
        };
        foot.Controls.Add(verBox);
        foot.Controls.Add(close);
        Controls.Add(_content);   // il riempimento va aggiunto per primo, poi i bordi
        Controls.Add(side);
        Controls.Add(foot);

        Page(L("Generale"), BuildGeneral);
        Page(L("Audio"), BuildAudio);
        Page(L("Tasti"), BuildKeys);
        Page(L("Notifiche"), BuildNotifications);
        Page(L("Chat"), BuildChat);
        Page(L("Webcam"), BuildWebcam);
        Page(L("Condivisione schermo"), BuildShare);
        Page(L("Informazioni"), BuildInfo);
        for (int i = _pages.Count - 1; i >= 0; i--) side.Controls.Add(_pages[i].Nav);   // Dock=Top: l'ultimo aggiunto sta in alto
        Select(0);

        ApplyThreshold(false);
        ApplyNotif(false);
        ApplyRelease(false);
        UpdateReleaseEnabled();
        _building = false;
        _content.ResumeLayout(false);
        ResumeLayout(false);
        Theme.Apply(this);

        _timer.Tick += (_, _) => { UpdateMeter(); if (++_syncTick % 10 == 0) SyncVolumes(); };
        _timer.Start();
        var wheel = new WheelScroll(this, _content);
        HandleCreated += (_, _) => { Application.RemoveMessageFilter(wheel); Application.AddMessageFilter(wheel); };
        Shown += (_, _) => BeginInvoke(new Action(PrebuildPages));   // non «Shown»: come scheda della home non arriva
        FormClosing += (_, _) =>
        {
            _timer.Stop();
            Application.RemoveMessageFilter(wheel);
            if (TopLevel && WindowState == FormWindowState.Normal)
            {
                // la dimensione si salva a 96 dpi: Windows la riscala da solo all'apertura (altrimenti a 125 % crescerebbe ogni volta)
                float k = Math.Max(1f, DeviceDpi / 96f);
                _s.SetW = (int)Math.Round(ClientSize.Width / k); _s.SetH = (int)Math.Round(ClientSize.Height / k);
                _save();
            }
        };
    }

    // ---------------------------------------------------------------- pagine

    void Page(string name, Func<TableLayoutPanel> build)
    {
        var nav = new NavItem(name);
        int idx = _pages.Count;
        nav.Chosen += () => Select(idx);
        _pages.Add(new PageSlot { Nav = nav, Build = build });
    }

    /// <summary>Costruisce una pagina (la prima volta che serve) e le dà tema e valori iniziali.</summary>
    void BuildSlot(PageSlot slot)
    {
        bool was = _building;
        _building = true;   // i valori iniziali non devono salvare nulla
        var page = slot.Build();
        page.Dock = DockStyle.Top;
        page.Name = "lazyfit";
        page.Visible = false;
        page.ResumeLayout(false);
        _content.Controls.Add(page);
        slot.Page = page;
        if (IsHandleCreated) { Theme.ApplyTo(page); RtlLayout.MirrorTree(page); }
        ApplyThreshold(false);
        ApplyNotif(false);
        ApplyRelease(false);
        UpdateReleaseEnabled();
        _building = was;
    }

    void Select(int i)
    {
        _content.SuspendLayout();   // un solo calcolo dell'impaginazione per tutto il cambio di pagina
        try
        {
            if (_pages[i].Page == null) BuildSlot(_pages[i]);
            for (int k = 0; k < _pages.Count; k++)
            {
                _pages[k].Nav.Selected = k == i;
                if (k != i && _pages[k].Page != null) _pages[k].Page!.Visible = false;
            }
            _pages[i].Page!.Visible = true;
            _content.AutoScrollPosition = new Point(0, 0);
        }
        finally { _content.ResumeLayout(true); }
        var pg = _pages[i].Page!;
        if (_pages[i].Fitted != _content.ClientSize.Width && IsHandleCreated && Visible)
        {
            _pages[i].Fitted = _content.ClientSize.Width;
            BeginInvoke(() => { if (!IsDisposed) FitText.Apply(pg); });   // solo la prima volta (o se la larghezza è cambiata)
        }
    }

    /// <summary>Crea in anticipo anche le finestre di sistema dei controlli (la parte più lenta del mostrare una pagina nuova).</summary>
    static void ForceHandles(Control c)
    {
        try
        {
            if (!c.IsHandleCreated) _ = c.Handle;
            foreach (Control ch in c.Controls) ForceHandles(ch);
        }
        catch { }
    }

    /// <summary>Costruisce in background, a finestra già aperta, le pagine non ancora viste: poi cambiare pagina è solo mostrarne una già pronta.</summary>
    void PrebuildPages()
    {
        int next = _pages.FindIndex(p => p.Page == null);
        if (next < 0 || IsDisposed) return;
        BeginInvoke(new Action(() =>
        {
            if (IsDisposed) return;
            var slot = _pages[next];
            if (slot.Page == null)
            {
                _content.SuspendLayout();
                try { BuildSlot(slot); ForceHandles(slot.Page!); } finally { _content.ResumeLayout(false); }
            }
            PrebuildPages();
        }), null);
    }

    /// <summary>Una pagina: titolo grande e, sotto, i riquadri.</summary>
    static TableLayoutPanel NewPage(string title, string subtitle)
    {
        var p = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Tag = "plain" };
        p.SuspendLayout();   // si riattiva in Page(), a pagina completa
        p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var h = new Label { Text = title, AutoSize = true, Margin = new Padding(0, 0, 0, 2) };
        h.Font = Loc.TitleFont(15f);
        p.Controls.Add(h);
        p.Controls.Add(new Hint(subtitle) { Margin = new Padding(0, 0, 0, 14) });
        return p;
    }

    static void AddCard(TableLayoutPanel page, Card c)
    {
        c.Dock = DockStyle.Fill;
        page.Controls.Add(c);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData is Keys.Enter or Keys.Escape) { if (ActiveControl is KeyPicker) return base.ProcessCmdKey(ref msg, keyData); Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    static Label Cap(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(0, 6, 0, 2) };

    /// <summary>Cursore con il valore a destra.</summary>
    static Control SliderRow(SliderBar t, Label val)
    {
        var r = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, Tag = "plain", Margin = new Padding(0) };
        r.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        r.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
        t.Dock = DockStyle.Fill;
        t.AutoSize = false;
        t.Height = 34;
        val.AutoSize = false;
        val.Dock = DockStyle.Fill;
        val.TextAlign = ContentAlignment.MiddleRight;
        r.Controls.Add(t, 0, 0);
        r.Controls.Add(val, 1, 0);
        return r;
    }

    /// <summary>Tasto scelto + pulsante «Nessuno».</summary>
    static Control KeyRow(KeyPicker p, Action clear)
    {
        var r = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, Tag = "plain", Margin = new Padding(0) };
        r.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        r.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        p.Dock = DockStyle.Fill;
        p.Height = 32;
        p.Margin = new Padding(0, 2, 8, 2);
        var none = new ToolIcon(-1) { Caption = L("Nessuno"), Margin = new Padding(0, 2, 0, 2) };
        none.Click += (_, _) => clear();
        r.Controls.Add(p, 0, 0);
        r.Controls.Add(none, 1, 0);
        return r;
    }

    static void MuteRow(Card c, KeyPicker p)
    {
        p.Dock = DockStyle.Top;
        p.Height = 32;
        p.Margin = new Padding(0, 2, 0, 2);
        c.Add(p);
    }

    KitCheck Chk(string text, bool on, Action<bool> set)
    {
        var c = new KitCheck { Text = text, Checked = on, Height = 26, AutoSize = false };
        c.CheckedChanged += (_, _) => { if (_building) return; set(c.Checked); _save(); };
        return c;
    }

    static ComboBox Combo(params object[] items)
    {
        var c = new NoWheelCombo { DropDownStyle = ComboBoxStyle.DropDownList };
        c.Items.AddRange(items);
        return c;
    }

    // ---------------------------------------------------------------- Audio

    TableLayoutPanel BuildAudio()
    {
        var page = NewPage(L("Audio"), L("Come ti sentono gli altri e come senti tu."));

        var dev = new Card(L("Dispositivi e volume"));
        dev.Add(Cap(L("Microfono")));
        var cmic = Combo(_ab.Inputs.Cast<object>().ToArray());
        if (cmic.Items.Count > 0) cmic.SelectedIndex = Math.Clamp(_ab.GetIn(), 0, cmic.Items.Count - 1);
        cmic.SelectedIndexChanged += (_, _) => { if (_building || cmic.SelectedIndex < 0) return; _ab.SetIn(cmic.SelectedIndex); _save(); };
        dev.Add(cmic);
        dev.Add(Cap(L("Volume del microfono")));
        _micV.Minimum = 0; _micV.Maximum = 200; _micV.SmallChange = 5; _micV.LargeChange = 20;
        _micV.Value = Math.Clamp(_ab.GetMicVol(), 0, 200);
        _micVVal.Text = _micV.Value + " %";
        _micV.Scroll += (_, _) => { _micVVal.Text = _micV.Value + " %"; _ab.SetMicVol(_micV.Value); _save(); };
        dev.Add(SliderRow(_micV, _micVVal));
        dev.Add(Cap(L("Riproduzione")));
        var cspk = Combo(_ab.Outputs.Cast<object>().ToArray());
        if (cspk.Items.Count > 0) cspk.SelectedIndex = Math.Clamp(_ab.GetOut(), 0, cspk.Items.Count - 1);
        cspk.SelectedIndexChanged += (_, _) => { if (_building || cspk.SelectedIndex < 0) return; _ab.SetOut(cspk.SelectedIndex); _save(); };
        dev.Add(cspk);
        dev.Add(Cap(L("Volume di riproduzione")));
        _spkV.Minimum = 0; _spkV.Maximum = 200; _spkV.SmallChange = 5; _spkV.LargeChange = 20;
        _spkV.Value = Math.Clamp(_ab.GetSpkVol(), 0, 200);
        _spkVVal.Text = _spkV.Value + " %";
        _spkV.Scroll += (_, _) => { _spkVVal.Text = _spkV.Value + " %"; _ab.SetSpkVol(_spkV.Value); _save(); };
        dev.Add(SliderRow(_spkV, _spkVVal));
        dev.Add(Chk(L("Cancellazione del rumore"), _ab.GetNc(), v => _ab.SetNc(v)));
        dev.Add(Chk(L("Entra sempre con il microfono silenziato"), _s.MuteOnJoin, v => _s.MuteOnJoin = v));
        dev.Add(new Hint(L("Se Concilium si chiude da solo (crash, riavvio), microfono e cuffie tornano com'erano.")));
        dev.Add(Chk(L("Silenziando le cuffie, silenzia anche il microfono"), _s.MuteMicWithPhones, v => _s.MuteMicWithPhones = v));
        AddCard(page, dev);

        var mic = new Card(L("Rilevamento della voce"));
        mic.Add(Cap(L("Soglia voce (più alta = meno sensibile)")));
        _thr.Minimum = -70; _thr.Maximum = -20; _thr.SmallChange = 1; _thr.LargeChange = 5;
        _thr.Value = Math.Clamp(_s.ThresholdDb, -70, -20);
        _thr.Scroll += (_, _) => ApplyThreshold();
        mic.Add(SliderRow(_thr, _thrVal));
        mic.Add(Cap(L("Livello del microfono (la linea rossa è la soglia)")));
        _meter.Dock = DockStyle.Fill;
        _meter.Margin = new Padding(0, 2, 0, 4);
        mic.Add(_meter);
        mic.Add(new Hint(L("Con il push-to-talk (pagina Tasti) la soglia non serve.")));
        AddCard(page, mic);

        var q = new Card(L("Qualità"));
        q.Add(Cap(L("Intensità della cancellazione del rumore")));
        _nc.DropDownStyle = ComboBoxStyle.DropDownList;
        _nc.Items.AddRange(new object[] { L("Bassa"), L("Media"), L("Alta") });
        _nc.SelectedIndex = Math.Clamp(_s.NoiseLevel, 0, 2);
        _nc.SelectedIndexChanged += (_, _) =>
        {
            _s.NoiseLevel = _nc.SelectedIndex;
            var en = _engine();
            if (en != null) en.NoiseStrength = _s.NoiseLevel;
            _save();
        };
        q.Add(_nc);
        q.Add(new Hint(L("Vale quando la cancellazione del rumore è attiva.")));
        q.Add(Cap(L("Qualità dell'audio inviato")));
        _q.DropDownStyle = ComboBoxStyle.DropDownList;
        _q.Items.AddRange(new object[] { L("16 kbit/s · minima, poca banda"), L("24 kbit/s"), L("32 kbit/s · normale"), L("48 kbit/s · alta") });
        int qi = Array.IndexOf(KbpsValues, _s.Kbps);
        _q.SelectedIndex = qi >= 0 ? qi : 2;
        _q.SelectedIndexChanged += (_, _) =>
        {
            _s.Kbps = KbpsValues[_q.SelectedIndex];
            var en = _engine();
            if (en != null) en.Kbps = _s.Kbps;
            _save();
        };
        q.Add(_q);
        q.Add(new Hint(L("Più alta = voce migliore, ma più banda.")));
        AddCard(page, q);

        var hp = new Card(L("Cuffie"));
        hp.Add(new Hint(L("Riproduce un breve suono dal dispositivo di riproduzione scelto nella finestra principale.")));
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Tag = "plain", Margin = new Padding(0) };
        var test = new ToolIcon(-1) { Caption = L("Suono di prova"), Margin = new Padding(0, 2, 12, 2) };
        test.Click += (_, _) => PlayTest();
        _err.AutoSize = true;
        _err.Tag = "danger";
        _err.Margin = new Padding(0, 9, 0, 0);
        row.Controls.Add(test);
        row.Controls.Add(_err);
        hp.Add(row);
        AddCard(page, hp);
        return page;
    }

    // ---------------------------------------------------------------- Tasti

    TableLayoutPanel BuildKeys()
    {
        var page = NewPage(L("Tasti"), L("Scorciatoie da tastiera. Quelle «globali» funzionano anche quando Concilium è in background."));

        var mute = new Card(L("Muto con tasto globale"));
        mute.Add(Cap(L("Muto del microfono")));
        _muteMic.Vk = _s.MuteMicKey;
        _muteMic.KeyChanged += () => { if (!KeyFree(_muteMic, _s.MuteMicKey)) return; _s.MuteMicKey = _muteMic.Vk; _save(); };
        MuteRow(mute, _muteMic);
        mute.Add(Cap(L("Muto delle cuffie (l'audio che ricevi)")));
        _muteOut.Vk = _s.MuteOutKey;
        _muteOut.KeyChanged += () => { if (!KeyFree(_muteOut, _s.MuteOutKey)) return; _s.MuteOutKey = _muteOut.Vk; _save(); };
        MuteRow(mute, _muteOut);
        mute.Add(new Hint(L("Puoi usare anche una combinazione (per esempio Ctrl+Alt+M) o un solo tasto come Alt Gr o Ctrl destro.")));
        AddCard(page, mute);

        var ptt = new Card(L("Push-to-talk"));
        ptt.Add(new Hint(L("Parli solo tenendo premuto il tasto scelto.")));
        _ptt.Vk = _s.PttKey;
        _ptt.KeyChanged += () => { if (!KeyFree(_ptt, _s.PttKey)) return; _s.PttKey = _ptt.Vk; var en = _engine(); if (en != null) en.PttKey = _s.PttKey; _save(); UpdateReleaseEnabled(); };
        ptt.Add(KeyRow(_ptt, () => _ptt.Clear()));
        ptt.Add(Cap(L("Coda dopo il rilascio del tasto")));
        _rel.Minimum = 0; _rel.Maximum = 800; _rel.SmallChange = 50; _rel.LargeChange = 100;
        _rel.Value = Math.Clamp(_s.PttReleaseMs / 20 * 20, 0, 800);
        _rel.Scroll += (_, _) => ApplyRelease();
        ptt.Add(SliderRow(_rel, _relVal));
        ptt.Add(new Hint(L("Tiene il microfono aperto ancora un attimo, per non tagliare la fine della frase.")));
        AddCard(page, ptt);

        var wh = new Card(L("Sussurro"));
        wh.Add(new Hint(L("Tieni premuto il tasto per parlare solo alla persona selezionata nell'elenco.")));
        _whisper.Vk = _s.WhisperKey;
        _whisper.KeyChanged += () => { if (!KeyFree(_whisper, _s.WhisperKey)) return; _s.WhisperKey = _whisper.Vk; var en = _engine(); if (en != null) en.WhisperKey = _s.WhisperKey; _save(); };
        wh.Add(KeyRow(_whisper, () => _whisper.Clear()));
        AddCard(page, wh);

        return page;
    }

    /// <summary>Un tasto per una sola funzione: se è già usato da un'altra, si torna al precedente.</summary>
    bool KeyFree(KeyPicker p, int previous)
    {
        if (_building || p.Vk == 0) return true;
        foreach (var o in new[] { _ptt, _whisper, _muteMic, _muteOut })
        {
            if (o == p || o.Vk != p.Vk) continue;
            p.Vk = previous;
            Msg.Show(this, L("Questo tasto è già usato per un'altra funzione."), "Concilium", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }
        return true;
    }

    // ---------------------------------------------------------------- Notifiche

    TableLayoutPanel BuildNotifications()
    {
        var page = NewPage(L("Notifiche"), L("Come vuoi essere avvisato."));

        var vol = new Card(L("Volume"));
        vol.Add(Cap(L("Volume di tutti i suoni (0 = nessun suono)")));
        _notif.Minimum = 0; _notif.Maximum = 200; _notif.SmallChange = 5; _notif.LargeChange = 20;
        _notif.Value = Math.Clamp(_s.NotifyVol, 0, 200);
        _notif.Scroll += (_, _) => ApplyNotif();
        _notif.MouseUp += (_, _) => PlayNotifPreview();
        vol.Add(SliderRow(_notif, _notifVal));
        AddCard(page, vol);

        var av = new Card(L("Avvisi"));
        av.Add(Chk(L("Mostra i pop-up"), _s.NotifyPopups, v => _s.NotifyPopups = v));
        av.Add(new Hint(L("Se li spegni restano il suono, il pallino sulla scheda e l'icona arancione.")));

        // ogni attività: nome su una riga, sotto le spunte; con poco spazio le spunte vanno a capo da sole
        KitCheck Box(string text, bool on, Action<bool> set) { var c = Chk(text, on, set); c.AutoSize = true; c.Margin = new Padding(0, 2, 18, 2); return c; }
        void Row(string name, bool snd, Action<bool> setSnd, bool? pop, Action<bool>? setPop, string? note = null)
        {
            av.Add(new Label { Text = name, AutoSize = true, Margin = new Padding(0, 10, 0, 0), Font = Loc.UiFont(9f, FontStyle.Bold) });
            var line = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Dock = DockStyle.Top, Margin = Padding.Empty, Padding = Padding.Empty, Tag = "plain" };
            line.Controls.Add(Box(L("Suono"), snd, setSnd));
            if (pop != null && setPop != null) line.Controls.Add(Box(L("Pop-up"), pop.Value, setPop));
            if (note != null) line.Controls.Add(new Label { Text = note, AutoSize = true, Tag = "muted", Margin = new Padding(0, 6, 0, 2) });
            av.Add(line);
        }
        Row(L("Chat"), _s.NotifyChat, v => _s.NotifyChat = v, null, null);
        Row(L("Webcam"), _s.NotifyCam, v => _s.NotifyCam = v, _s.PopCam, v => _s.PopCam = v);
        Row(L("Sondaggi e votazioni"), _s.NotifyVote, v => _s.NotifyVote = v, null, null, L("pop-up sempre attivo"));
        Row(L("Condivisione schermo"), _s.NotifyScreen, v => _s.NotifyScreen = v, _s.PopScreen, v => _s.PopScreen = v);
        Row(L("Trasferimento file"), _s.NotifyFile, v => _s.NotifyFile = v, _s.PopFile, v => _s.PopFile = v);
        Row(L("Lavagna"), _s.NotifyBoard, v => _s.NotifyBoard = v, _s.PopBoard, v => _s.PopBoard = v);
        av.Add(new Hint(L("Chat, webcam e file suonano solo se non hai davanti la loro scheda. Il suono di ingresso e uscita dalla stanza c'è sempre (si regola col volume).")));
        AddCard(page, av);
        return page;
    }

    // ---------------------------------------------------------------- Webcam e condivisione (valori di sistema: le finestre dedicate li rileggono e li modificano)

    ComboBox ComboRow(Card card, string caption, object[] items, int selected, Action<int> set)
    {
        card.Add(Cap(caption));
        var c = Combo(items);
        c.SelectedIndex = Math.Clamp(selected, 0, items.Length - 1);
        c.SelectedIndexChanged += (_, _) => { if (_building) return; set(c.SelectedIndex); _save(); };
        card.Add(c);
        return c;
    }

    TableLayoutPanel BuildWebcam()
    {
        var page = NewPage(L("Webcam"), L("Valori di partenza della webcam. La finestra Webcam li usa e può cambiarli."));
        var dv = new Card(L("Webcam primaria"));
        dv.Add(new Hint(L("È la webcam che parte per prima quando accendi la webcam.")));
        var cams = new List<(string Name, string Link)> { (L("Automatica (la prima trovata)"), "") };
        try { foreach (var d in CameraSource.Devices()) cams.Add((d.Name, d.Link)); } catch { }
        int ci = Math.Max(0, cams.FindIndex(c => c.Link == _s.CamDevice));
        ComboRow(dv, L("Webcam predefinita"), cams.Select(c => (object)c.Name).ToArray(), ci, i => { if (_s.CamDevice != cams[i].Link) _s.CamMode = ""; _s.CamDevice = cams[i].Link; });   // il formato scelto era di un'altra webcam
        AddCard(page, dv);

        var q = new Card(L("Qualità"));
        ComboRow(q, L("Qualità del video inviato"), WebcamStreamer.QualityNames, _s.CamQuality, i => _s.CamQuality = i);
        q.Add(new Hint(L("Più alta = immagine migliore, ma più banda.")));
        q.Add(Chk(L("Sfoca lo sfondo"), _s.CamBlur, v => _s.CamBlur = v));
        q.Add(new Hint(L("Semplice: tiene a fuoco il centro e sfuma i bordi, non riconosce la persona.")));
        AddCard(page, q);

        var v = new Card(L("Visualizzazione"));
        v.Add(new Hint(L("Come vedi tu la finestra Webcam: gli altri non ne sono toccati.")));
        v.Add(Chk(L("Specchio (solo per te)"), _s.CamMirror, x => _s.CamMirror = x));
        v.Add(new Hint(L("Inverte destra e sinistra nel tuo riquadro, come davanti a uno specchio.")));
        v.Add(Chk(L("Sempre in primo piano"), _s.CamTopMost, x => _s.CamTopMost = x));
        v.Add(new Hint(L("La finestra Webcam resta sopra le altre.")));
        AddCard(page, v);

        var a = new Card(L("Permessi"));
        a.Add(new Hint(L("Quando accendi la webcam scegli chi può vederla; qui decidi se chi entra dopo in stanza la vede subito.")));
        a.Add(Chk(L("Chi entra dopo può vedere"), _s.CamAllowNew, x => _s.CamAllowNew = x));
        AddCard(page, a);

        var sf = new Card(L("Selfie di gruppo"));
        sf.Add(Chk(L("Rifiuta i selfie di gruppo delle webcam"), _s.SelfieDecline, v => _s.SelfieDecline = v));
        sf.Add(new Hint(L("Acceso: non ricevi le richieste di selfie di gruppo e la tua webcam non compare nell'immagine.")));
        sf.Add(new Hint(L("I selfie di gruppo vengono salvati nella cartella dei file ricevuti (impostazioni «File»).")));
        AddCard(page, sf);
        return page;
    }

    TableLayoutPanel BuildShare()
    {
        var page = NewPage(L("Condivisione schermo"), L("Valori di partenza della condivisione. La finestra Condivisione li usa e può cambiarli."));
        var mo = new Card(L("Monitor primario"));
        mo.Add(new Hint(L("È il monitor proposto per primo quando condividi uno schermo intero.")));
        var scr = Screen.AllScreens;
        var names = scr.Select((x, i) => (object)(LF("Schermo {0} · {1}×{2}", i + 1, x.Bounds.Width, x.Bounds.Height) + (x.Primary ? L(" · principale") : ""))).ToArray();
        int mi = _s.ShareMonitor.Length > 0 ? Array.FindIndex(scr, x => x.DeviceName == _s.ShareMonitor) : -1;
        if (mi < 0) mi = Math.Max(0, Array.FindIndex(scr, x => x.Primary));
        ComboRow(mo, L("Monitor predefinito"), names, mi, i => _s.ShareMonitor = scr[i].DeviceName);
        AddCard(page, mo);

        var q = new Card(L("Qualità"));
        ComboRow(q, L("Risoluzione"), ShareForm.Resolutions.Select(r => (object)r.Text).ToArray(), _s.ShareRes, i => _s.ShareRes = i);
        ComboRow(q, L("Fotogrammi al secondo"), ShareForm.FpsValues.Select(f => (object)f.ToString()).ToArray(), Array.IndexOf(ShareForm.FpsValues, _s.ShareFps) is var fx and >= 0 ? fx : 1, i => _s.ShareFps = ShareForm.FpsValues[i]);
        ComboRow(q, L("Qualità del video inviato"), ShareForm.Qualities.Select(x => (object)x.Text).ToArray(), _s.ShareQuality, i => _s.ShareQuality = i);
        q.Add(new Hint(L("Più alta = immagine migliore, ma più banda.")));
        AddCard(page, q);

        var a = new Card(L("Audio e puntatore"));
        ComboRow(a, L("Audio"), new object[] { L("Nessuno"), L("Tutto il sistema, senza le voci di Concilium") }, Math.Min(1, _s.ShareAudioMode), i => _s.ShareAudioMode = i);
        a.Add(new Hint(L("«Tutto il sistema» manda a chi guarda anche i suoni del PC, senza le voci di Concilium.")));
        a.Add(Chk(L("Mostra il puntatore del mouse"), _s.ShareCursor, x => _s.ShareCursor = x));
        AddCard(page, a);

        var w = new Card(L("Permessi"));
        w.Add(new Hint(L("Quando condividi scegli chi può vedere; qui decidi se chi entra dopo in stanza vede subito.")));
        w.Add(Chk(L("Chi entra dopo può vedere"), _s.ShareAllowNew, x => _s.ShareAllowNew = x));
        AddCard(page, w);
        return page;
    }

    // ---------------------------------------------------------------- Informazioni

    TableLayoutPanel BuildInfo()
    {
        var page = NewPage(L("Informazioni"), L("Sicurezza, intelligenza artificiale, responsabilità e licenza."));

        var sec = new Card(L("Sicurezza in breve"));
        foreach (var t in new[]
        {
            L("Usa Concilium solo in reti fidate (LAN o VPN). Non aprire le sue porte su Internet."),
            L("Stanza con password: voce, chat e file sono cifrati. Stanza senza password: tutto viaggia in chiaro."),
            L("Chi conosce la password può leggere la stanza e farsi passare per un altro."),
            L("I nomi non sono verificati. Una persona può usare il nome di un'altra."),
            L("Gli annunci di stanze e persone sono in chiaro. Tutta la rete locale vede i nomi."),
            L("Una password debole può essere indovinata da chi ascolta la rete."),
            L("Chi vede il tuo schermo o la tua webcam può registrarli. Concilium non registra video."),
            L("Dai il controllo remoto solo a persone fidate. Chi controlla può fare ciò che fai tu."),
            L("Non aprire i file ricevuti se non ti fidi di chi li manda. Concilium non analizza i file."),
            L("Troppo traffico da un'altra persona può rallentare o bloccare la tua sessione."),
            L("Il codice non è firmato e non c'è l'aggiornamento automatico. Scarica Concilium solo da fonti fidate."),
            L("L'elenco completo e le spiegazioni sono nel file SECURITY.md.")
        })
            sec.Add(new Hint("• " + t));
        AddCard(page, sec);

        var ai = new Card(L("Intelligenza artificiale"));
        ai.Add(new Hint(L("Sviluppato con l'ausilio dell'IA")));
        ai.Add(new Hint(L("Questo software è stato scritto con l'aiuto di strumenti di intelligenza artificiale. Persone hanno guidato il lavoro, ma il codice e i testi possono contenere errori.")));
        ai.Add(new Hint(L("Concilium non contiene un sistema di intelligenza artificiale e non ne usa uno per funzionare. Questa è una dichiarazione volontaria di trasparenza, in linea con lo spirito del Regolamento (UE) 2024/1689 (AI Act). Non è una dichiarazione di conformità legale.")));
        AddCard(page, ai);

        var dis = new Card(L("Esclusione di responsabilità"));
        dis.Add(new Hint(L("Concilium è offerto «così com'è», senza garanzie di alcun tipo, nella misura massima consentita dalla legge.")));
        dis.Add(new Hint(L("Chi lo sviluppa non risponde dell'uso improprio, delle modifiche fatte da altri, né di ciò che viene detto, scritto, fatto, mostrato, condiviso o trasferito in Concilium o con Concilium. Ognuno è responsabile di ciò che fa e dei contenuti che condivide.")));
        AddCard(page, dis);

        var lic = new Card(L("Licenza e componenti"));
        lic.Add(new Hint("© 2026 Danilo De Simone, Dino Apicella"));
        lic.Add(new Hint(L("Concilium è software libero, con licenza GNU Affero General Public License versione 3 o successiva (AGPL-3.0-or-later).")));
        lic.Add(new Hint(L("Usa NAudio (licenza MIT), Concentus (licenza BSD) e .NET (licenza MIT). Gli avvisi completi sono nel file THIRD-PARTY-NOTICES.md.")));
        lic.Add(new Hint(LF("Versione {0}", Program.Version)));
        var notices = new ToolIcon(-1) { Caption = L("Avvisi di terze parti…"), Margin = new Padding(0, 6, 0, 2) };
        notices.Click += (_, _) => { using var f = new LegalForm(1); f.ShowDialog(this); };
        var licBtn = new ToolIcon(-1) { Caption = L("Licenza…"), Margin = new Padding(0, 6, 0, 2) };
        licBtn.Click += (_, _) => { using var f = new LegalForm(0); f.ShowDialog(this); };
        lic.Add(licBtn);
        lic.Add(notices);
        AddCard(page, lic);
        return page;
    }

    // ---------------------------------------------------------------- Chat

    TableLayoutPanel BuildChat()
    {
        var page = NewPage(L("Chat"), L("Aspetto dei messaggi e dadi."));

        var ch = new Card(L("Aspetto"));
        ch.Add(new Hint(L("Come si vedono i messaggi, sia nella chat della stanza sia nelle chat private.")));
        ComboRow(ch, L("Aspetto della chat"), new object[] { L("Moderna (fumetti)"), L("Classica (con l'ora)") }, _s.ChatModern ? 0 : 1, i => _s.ChatModern = i == 0);
        AddCard(page, ch);

        var on = new Card(L("Dadi"));
        on.Add(Chk(L("Abilita dadi nella chat"), _s.DiceEnabled, v => _s.DiceEnabled = v));
        on.Add(new Hint(L("Spento: l'icona dei dadi non compare e i comandi che iniziano con / sono messaggi normali. I lanci degli altri li vedi comunque.")));
        on.Add(new Hint(L("L'icona dei dadi nella chat apre i dadi da gioco di ruolo: un clic lancia, le frecce cambiano quanti dadi.")));
        AddCard(page, on);

        var how = new Card(L("Come si scrive un lancio"));
        how.Add(new Hint(L("Scrivi /xdy: x dadi da y facce (entrambi da 1 a 100). Esempio: /2d6 lancia due dadi a sei facce.")));
        how.Add(new Hint(L("Puoi sommare dadi e numeri (/1d4 + 1d6, /1d8+1, /2d10 - 2) e tenere solo i più alti o i più bassi con max o min (/4d6 max 3, /2d20 min 1).")));
        AddCard(page, how);

        var rules = new Card(L("Come li gestisce Concilium"));
        rules.Add(new Hint(L("Il risultato compare in chat a tutta la stanza o, da una chat privata, solo a quella persona. La somma è in grassetto; con meno di 11 dadi si vedono anche i singoli valori.")));
        rules.Add(new Hint(L("Se la formula non è valida non parte nulla e il testo resta da correggere. Chi ha una versione più vecchia di Concilium non vede i lanci.")));
        AddCard(page, rules);
        return page;
    }

    /// <summary>Cartella dei file ricevuti: una card della pagina Generale.</summary>
    Card FilesCard()
    {
        var c = new Card(L("File"));
        c.Add(new Hint(L("Qui vengono salvati i file ricevuti e i selfie di gruppo.")));
        var row = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, Tag = "plain", Margin = new Padding(0) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var box = new FieldBox { Dock = DockStyle.Fill, Margin = new Padding(0, 3, 8, 3), Text = _s.ReceiveDir };
        box.Inner.ReadOnly = true;
        var btn = new ToolIcon(-1) { Caption = L("Sfoglia…"), Margin = new Padding(0, 2, 0, 2) };
        btn.Click += (_, _) =>
        {
            using var fb = new FolderBrowserDialog { Description = L("Dove salvare i file ricevuti?"), SelectedPath = box.Text, UseDescriptionForTitle = true };
            if (fb.ShowDialog(this) != DialogResult.OK) return;
            _s.ReceiveFolder = fb.SelectedPath;
            box.Text = fb.SelectedPath;
            _save();
        };
        row.Controls.Add(box, 0, 0);
        row.Controls.Add(btn, 1, 0);
        c.Add(row);
        return c;
    }

    // ---------------------------------------------------------------- Generale

    TableLayoutPanel BuildGeneral()
    {
        var page = NewPage(L("Generale"), L("Lingua, tema, avvio, chiusura e file."));

        var lang = new Card(L("Lingua"));
        lang.Add(new Hint(L("La lingua di tutto il programma. Il cambio si applica al riavvio.")));
        var langBox = new NoWheelCombo { DropDownStyle = ComboBoxStyle.DropDownList };
        langBox.Items.Add(L("Automatica (come Windows)"));
        foreach (var li in Loc.Languages) langBox.Items.Add(li.Code == "it" ? li.Name : li.Name + " *");   // * = traduzione fatta dall'IA
        int cur = _s.Language is null or "" or "auto" ? 0 : Loc.Languages.ToList().FindIndex(x => x.Code == _s.Language) + 1;
        langBox.SelectedIndex = Math.Max(0, cur);
        langBox.SelectedIndexChanged += (_, _) =>
        {
            if (_building) return;
            string code = langBox.SelectedIndex <= 0 ? "auto" : Loc.Languages[langBox.SelectedIndex - 1].Code;
            if (code == _s.Language) return;
            string? prev = _s.Language;
            _s.Language = code;
            _save();
            // il testo del programma si costruisce all'apertura: serve un riavvio (Concilium si riapre da solo)
            Loc.Init(code);   // la domanda compare già nella nuova lingua
            if (Msg.Show(this, L("Per cambiare lingua Concilium deve riavviarsi. Riavviare adesso?"), "Concilium", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                _restartRequested = true;
                Close();
            }
            else Loc.Init(prev);   // finché non si riavvia resta la lingua di prima, senza mescolare
        };
        lang.Add(langBox);
        lang.Add(new Hint(L("* Traduzione eseguita da un'intelligenza artificiale, non da persone: può contenere errori commessi in buona fede.")));
        AddCard(page, lang);

        var th = new Card(L("Tema"));
        th.Add(new Hint(L("I colori del programma. «Automatico» segue Windows.")));
        var theme = new NoWheelCombo { DropDownStyle = ComboBoxStyle.DropDownList };
        theme.Items.AddRange(Theme.ModeNames);
        theme.SelectedIndex = Math.Clamp(_s.Theme, 0, 2);
        theme.SelectedIndexChanged += (_, _) =>
        {
            if (_building) return;
            _s.Theme = theme.SelectedIndex;
            _save();
            Theme.Set(_s.Theme);
        };
        theme.Resize += (_, _) => theme.Invalidate();
        th.Add(theme);
        AddCard(page, th);

        var st = new Card(L("Avvio"));
        st.Add(Chk(L("Avvia con Windows"), _s.AutoStart != 0, v => { if (_building) return; _s.AutoStart = v ? 2 : 0; AutoStart.Apply(_s.AutoStart); _save(); }));
        st.Add(Chk(L("Al login entra nell'ultima stanza in cui eri"), _s.AutoLastRoom, v => _s.AutoLastRoom = v));
        st.Add(new Hint(L("Aprendo il programma a mano entra nella stanza da solo, se nome e IP sono già salvati.")));
        AddCard(page, st);

        var cl = new Card(L("Chiusura della finestra"));
        cl.Add(Chk(L("Riduci a icona invece di chiudere"), _s.MinimizeOnClose, v => _s.MinimizeOnClose = v));
        cl.Add(Chk(L("Chiedi conferma prima di chiudere il programma"), _s.ConfirmClose, v => _s.ConfirmClose = v));
        cl.Add(new Hint(L("La conferma compare solo se in stanza ci sono altre persone.")));
        AddCard(page, cl);

        AddCard(page, FilesCard());

        var pr = new Card(L("Controllo e sussurri"));
        pr.Add(Chk(L("Consenti di dare il controllo remoto ad altri"), _s.AllowRemoteGrant, v => _s.AllowRemoteGrant = v));
        pr.Add(new Hint(L("Spento: nella condivisione dello schermo non puoi dare mouse e tastiera a nessuno.")));
        pr.Add(Chk(L("Ricevi i sussurri degli altri"), _s.AllowWhispers, v => _s.AllowWhispers = v));
        pr.Add(new Hint(L("Spento: nessuno può parlarti in sussurro.")));
        AddCard(page, pr);

        return page;
    }

    // ---------------------------------------------------------------- comportamento

    void ApplyThreshold(bool store = true)
    {
        _thrVal.Text = _thr.Value + " dB";
        _meter.Threshold = _thr.Value;
        if (!store) return;
        _s.ThresholdDb = _thr.Value;
        var en = _engine();
        if (en != null) en.ThresholdDb = _s.ThresholdDb;
        _save();
    }

    void ApplyRelease(bool store = true)
    {
        _relVal.Text = _rel.Value + " ms";
        if (!store) return;
        _s.PttReleaseMs = _rel.Value;
        var en = _engine();
        if (en != null) en.PttReleaseMs = _s.PttReleaseMs;
        _save();
    }

    void UpdateReleaseEnabled()
    {
        _rel.Enabled = _s.PttKey != 0;
        _thr.Enabled = _s.PttKey == 0;   // con il push-to-talk la soglia voce non serve
    }

    /// <summary>I volumi si possono cambiare anche dalla finestra principale mentre i settaggi sono aperti: i cursori li seguono.</summary>
    void SyncVolumes()
    {
        if (_building) return;
        foreach (var (bar, lbl, get) in new (SliderBar, Label, Func<int>)[] { (_micV, _micVVal, _ab.GetMicVol), (_spkV, _spkVVal, _ab.GetSpkVol) })
        {
            if (!bar.IsHandleCreated || bar.Capture) continue;
            int v = Math.Clamp(get(), bar.Minimum, bar.Maximum);
            if (bar.Value != v) { bar.Value = v; lbl.Text = v + " %"; }
        }
    }

    void UpdateMeter()
    {
        var en = _engine();
        _meter.Active = en != null;
        if (en != null)
        {
            float db = en.MicLevelDb;
            _shown = db > _shown ? db : Math.Max(db, _shown - 2.5f);   // sale subito, scende piano
            _meter.Level = _shown;
        }
        _meter.Invalidate();
    }

    void ApplyNotif(bool store = true)
    {
        _notifVal.Text = _notif.Value + " %";
        if (!store) return;
        _s.NotifyVol = _notif.Value;
        var en = _engine();
        if (en != null) en.NotifyGain = _s.NotifyVol / 100f;
        _save();
    }

    void PlayNotifPreview()
    {
        if (_notif.Value == 0) return;
        var (device, gain) = _outInfo();
        _err.Text = AudioEngine.PlayTest(device, gain * (_notif.Value / 100f) * 0.73f, new (float, int)[] { (784f, 80), (1047f, 120) }) ?? "";
    }

    void PlayTest()
    {
        var (device, gain) = _outInfo();
        _err.Text = AudioEngine.PlayTest(device, gain, new (float, int)[] { (523f, 120), (659f, 120), (784f, 220) }) ?? "";
    }
}


/// <summary>Con il mouse sopra la finestra la rotellina la fa scorrere (anche sopra cursori e menu chiusi, dove altrimenti cambierebbe un valore per sbaglio).</summary>
sealed class WheelScroll : IMessageFilter
{
    readonly Form _f;
    readonly ScrollableControl _target;
    public WheelScroll(Form f, ScrollableControl target) { _f = f; _target = target; }

    static bool AnyDropped(Control c)
    {
        if (c is ComboBox cb && cb.DroppedDown) return true;
        foreach (Control ch in c.Controls) if (AnyDropped(ch)) return true;
        return false;
    }

    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg != 0x020A || _f.IsDisposed || !_f.Visible) return false;
        var top = _f.FindForm() ?? _f;   // la finestra può essere una scheda della home: la finestra attiva è quella principale
        if (Form.ActiveForm != top || !_f.RectangleToScreen(_f.ClientRectangle).Contains(Cursor.Position) || AnyDropped(_f)) return false;
        int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
        var cur = _target.AutoScrollPosition;
        _target.AutoScrollPosition = new Point(-cur.X, -cur.Y - delta / 2);   // una tacca (120) = 60 punti
        return true;
    }
}
