// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
namespace Concilium;

/// <summary>Impostazioni della webcam: dispositivo, formato, qualità, sfondo e chi può vederti. Le modifiche valgono subito.</summary>
sealed class WebcamSettingsForm : Form
{
    sealed record DevItem(string Name, string Link) { public override string ToString() => Name; }
    sealed record ModeItem(string? Key, string Text) { public override string ToString() => Text; }

    readonly Settings _s;
    readonly WebcamStreamer _cam;
    readonly Func<RoomNet?> _net;
    readonly Action _save;

    readonly ComboBox _dev = new();
    readonly ComboBox _mode = new();
    readonly ComboBox _q = new();
    readonly Hint _qNote = new("");
    readonly KitCheck _blur = new();
    readonly ComboBox _cnt = new();
    readonly ComboBox[] _slots = { new(), new(), new() };
    readonly Label[] _slotCaps = { Cap(""), Cap(""), Cap("") };
    readonly CheckList _who = new();
    readonly KitCheck _allowNew = new() { AutoSize = false };
    readonly Hint _err = new("") { Tag = "danger" };
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    readonly List<uint> _whoKeys = new();
    string _whoSig = "";
    bool _loading;

    public WebcamSettingsForm(Settings s, WebcamStreamer cam, Func<RoomNet?> net, Action save)
    {
        _s = s; _cam = cam; _net = net; _save = save;

        Text = L("Impostazioni webcam");
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = Loc.UiFont(9f);
        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
        float k0 = Math.Max(1f, DeviceDpi / 96f);   // il form si riscala da solo: i limiti dello schermo vanno espressi a 96 dpi
        ClientSize = new Size(480, (int)Math.Min(640, (wa.Height - 100) / k0));
        MinimumSize = new Size(440, 400);
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        MinimizeBox = true;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterParent;

        // ---- stessa impaginazione delle impostazioni: riquadri con titolo, una riga sotto l'altra, pagina che scorre se la finestra è bassa
        _dev.DropDownStyle = ComboBoxStyle.DropDownList;
        FillDevices();
        _dev.SelectedIndexChanged += (_, _) => OnDevice();

        _mode.DropDownStyle = ComboBoxStyle.DropDownList;
        FillModes();
        _mode.SelectedIndexChanged += (_, _) => OnMode();

        _q.DropDownStyle = ComboBoxStyle.DropDownList;
        _q.Items.AddRange(WebcamStreamer.QualityNames);
        _q.SelectedIndex = Math.Clamp(_s.CamQuality, 0, 3);
        _q.SelectedIndexChanged += (_, _) => OnQuality();
        UpdateQualityNote();

        _blur.Text = L("Sfoca lo sfondo");
        _blur.Checked = _s.CamBlur;
        _blur.AutoSize = false;
        _blur.Height = 26;
        _blur.CheckedChanged += (_, _) => { _s.CamBlur = _blur.Checked; _cam.Blur = _blur.Checked; _save(); };

        var c1 = new Card(L("Dispositivo e qualità"));
        c1.Add(Cap(L("Dispositivo di acquisizione immagini")));
        c1.Add(_dev);
        c1.Add(Cap(L("Formato della webcam")));
        c1.Add(_mode);
        c1.Add(Cap(L("Qualità del video inviato")));
        c1.Add(_q);
        c1.Add(_qNote);
        c1.Add(_blur);
        c1.Add(new Hint(L("Semplice: tiene a fuoco il centro e sfuma i bordi, non riconosce la persona.")));

        _who.CheckOnClick = true;
        _who.IntegralHeight = false;
        _who.Height = 110;
        _who.ItemCheck += (_, e) =>
        {
            if (_loading || e.Index < 0 || e.Index >= _whoKeys.Count) return;
            uint key = _whoKeys[e.Index];
            bool v = e.NewValue == CheckState.Checked;
            BeginInvoke(() => _cam.SetAllowed(key, v));
        };
        var all = new ToolIcon(-1) { Caption = L("Tutti"), AutoSize = false, Dock = DockStyle.Fill, Height = 30, Margin = new Padding(0, 2, 8, 2) };
        all.Click += (_, _) => SetAll(true);
        var none = new ToolIcon(-1) { Caption = L("Nessuno", "persone"), AutoSize = false, Dock = DockStyle.Fill, Height = 30, Margin = new Padding(0, 2, 8, 2) };
        none.Click += (_, _) => SetAll(false);
        _allowNew.Text = L("Chi entra dopo può vedere");
        _allowNew.Checked = _s.CamAllowNew;
        _allowNew.Dock = DockStyle.Fill;
        _allowNew.Height = 30;
        _allowNew.Margin = new Padding(4, 2, 0, 2);
        _allowNew.CheckedChanged += (_, _) => { _cam.AllowNew = _allowNew.Checked; _s.CamAllowNew = _allowNew.Checked; _save(); };

        // ---- più webcam insieme
        _cnt.DropDownStyle = ComboBoxStyle.DropDownList;
        _cnt.Items.AddRange(new object[] { "1", "2", "3", "4" });
        _cnt.SelectedIndex = Math.Clamp(_s.CamCount, 1, 4) - 1;
        _cnt.SelectedIndexChanged += (_, _) => OnMulti();
        var cm = new Card(L("Più webcam insieme"));
        cm.Add(Cap(L("Numero di webcam in contemporanea")));
        cm.Add(_cnt);
        for (int i = 0; i < 3; i++)
        {
            int k = i;
            _slotCaps[i].Text = LF("Webcam {0}", i + 2);
            _slots[i].DropDownStyle = ComboBoxStyle.DropDownList;
            FillSlot(_slots[i], i);
            _slots[i].SelectedIndexChanged += (_, _) => OnMulti();
            cm.Add(_slotCaps[i]);
            cm.Add(_slots[i]);
        }
        cm.Add(new Hint(L("Le webcam compaiono nel tuo riquadro in questo ordine (la 1 è la principale, in alto a sinistra). La qualità scelta è il totale per tutte: più webcam, meno dettaglio ciascuna.")));
        UpdateSlots();

        var c2 = new Card(L("Chi può vedere la tua webcam"));
        c2.Add(_who);
        var wrow = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, AutoSize = true, Tag = "plain", Margin = new Padding(0) };
        wrow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
        wrow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
        wrow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        wrow.Controls.Add(all, 0, 0);
        wrow.Controls.Add(none, 1, 0);
        wrow.Controls.Add(_allowNew, 2, 0);
        c2.Add(wrow);
        c2.Add(new Hint(L("Chi non è spuntato non vede nemmeno che hai la webcam accesa.")));

        var close = new ToolIcon(-1) { Caption = L("Chiudi"), Primary = true, Result = DialogResult.OK, AutoSize = false, Dock = DockStyle.Fill, Height = 32, Margin = new Padding(8, 2, 0, 2) };
        var foot = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, Tag = "plain", Margin = new Padding(0) };
        foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foot.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        _err.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        foot.Controls.Add(_err, 0, 0);
        foot.Controls.Add(close, 1, 0);

        var page = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Tag = "plain" };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (Control c in new Control[] { c1, cm, c2, foot })
        {
            c.Dock = DockStyle.Fill;
            page.Controls.Add(c);
        }
        var content = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(16, 14, 16, 8) };
        content.Controls.Add(page);
        Controls.Add(content);
        var wheel = new WheelScroll(this, content);
        Shown += (_, _) => Application.AddMessageFilter(wheel);
        Disposed += (_, _) => Application.RemoveMessageFilter(wheel);

        _timer.Tick += (_, _) => { SyncWho(); if (_cam.CameraOn && _mode.Items.Count <= 1) FillModes(); };
        _timer.Start();
        FormClosing += (_, _) => _timer.Stop();
        SyncWho();
    
        Theme.Apply(this);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData is Keys.Enter or Keys.Escape) { DialogResult = DialogResult.OK; return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    static Label Cap(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(0, 6, 0, 2) };

    void FillDevices()
    {
        _dev.Items.Clear();
        try
        {
            foreach (var d in CameraSource.Devices()) _dev.Items.Add(new DevItem(d.Name, d.Link));
        }
        catch (Exception e) { _err.Text = LF("Impossibile leggere l'elenco delle webcam: {0}", e.Message); }
        if (_dev.Items.Count == 0) { _dev.Items.Add(new DevItem(L("Nessuna webcam trovata"), "")); }
        int sel = 0;
        for (int i = 0; i < _dev.Items.Count; i++) if (((DevItem)_dev.Items[i]!).Link == _s.CamDevice && _s.CamDevice.Length > 0) sel = i;
        _loading = true;
        _dev.SelectedIndex = sel;
        _loading = false;
    }

    void FillSlot(ComboBox box, int i)
    {
        _loading = true;
        box.Items.Clear();
        box.Items.Add(new DevItem(L("(nessuna)"), ""));
        try { foreach (var d in CameraSource.Devices()) box.Items.Add(new DevItem(d.Name, d.Link)); } catch { }
        string cur = i < _s.CamExtra.Length ? _s.CamExtra[i] ?? "" : "";
        int sel = 0;
        for (int k = 0; k < box.Items.Count; k++) if (((DevItem)box.Items[k]!).Link == cur && cur.Length > 0) sel = k;
        box.SelectedIndex = sel;
        _loading = false;
    }

    void UpdateSlots()
    {
        int n = _cnt.SelectedIndex + 1;
        for (int i = 0; i < 3; i++) { bool on = i + 2 <= n; _slots[i].Visible = _slotCaps[i].Visible = on; }
    }

    void OnMulti()
    {
        if (_loading) return;
        _s.CamCount = _cnt.SelectedIndex + 1;
        var extra = new string[3];
        for (int i = 0; i < 3; i++) extra[i] = (_slots[i].SelectedItem as DevItem)?.Link ?? "";
        _s.CamExtra = extra;
        _cam.Count = _s.CamCount;
        _cam.ExtraLinks = extra;
        _save();
        UpdateSlots();
        _err.Text = "";
        if (_cam.CameraOn)
        {
            try { _cam.Restart(); }
            catch (Exception e) { _err.Text = e.Message; }
            if (_cam.ExtraError != null) _err.Text = _cam.ExtraError;
        }
    }

    void FillModes()
    {
        _loading = true;
        _mode.Items.Clear();
        _mode.Items.Add(new ModeItem(null, L("Automatico (il più adatto alla qualità scelta)")));
        var modes = _cam.Camera?.Modes;
        if (modes != null)
            foreach (var m in modes.Where(m => m.Format != "?").OrderByDescending(m => m.Height).ThenByDescending(m => m.Fps))
                _mode.Items.Add(new ModeItem(m.Key, m.ToString()));
        int sel = 0;
        for (int i = 0; i < _mode.Items.Count; i++) if (((ModeItem)_mode.Items[i]!).Key == (_s.CamMode.Length > 0 ? _s.CamMode : null)) sel = i;
        _mode.SelectedIndex = sel;
        _loading = false;
    }

    void OnDevice()
    {
        if (_loading || _dev.SelectedItem is not DevItem d) return;
        _s.CamDevice = d.Link;
        _s.CamMode = "";
        _cam.DeviceLink = d.Link;
        _cam.ModeKey = null;
        _save();
        Reopen();
        FillModes();
    }

    void OnMode()
    {
        if (_loading || _mode.SelectedItem is not ModeItem m) return;
        _s.CamMode = m.Key ?? "";
        _cam.ModeKey = m.Key;
        _save();
        Reopen();
    }

    void Reopen()
    {
        _err.Text = "";
        if (!_cam.CameraOn) return;
        try { _cam.Restart(); }
        catch (Exception e) { _err.Text = e.Message; }
    }

    void OnQuality()
    {
        if (_loading) return;
        _s.CamQuality = _q.SelectedIndex;
        _cam.Quality = _q.SelectedIndex;
        _save();
        UpdateQualityNote();
    }

    void UpdateQualityNote()
    {
        _qNote.Text = _q.SelectedIndex == 3
            ? L("Parte dal massimo (720p, 30 fps) e scende da sola se chi ti guarda o il tuo PC non regge; ogni tanto prova a risalire.")
            : L("Puoi cambiarla anche mentre trasmetti: chi ti guarda si adatta da solo. Più è alta, più banda in upload serve per ogni spettatore.");
    }

    void SetAll(bool v)
    {
        foreach (var k in _whoKeys) _cam.SetAllowed(k, v);
        _loading = true;
        for (int i = 0; i < _who.Items.Count; i++) _who.SetItemChecked(i, v);
        _loading = false;
    }

    void SyncWho()
    {
        var members = _net()?.GetMembers().Where(m => !m.IsSelf).ToList() ?? new();
        string sig = string.Join("|", members.Select(m => m.Key + ":" + m.Name));
        if (sig == _whoSig) return;
        _whoSig = sig;
        _loading = true;
        _who.BeginUpdate();
        _who.Items.Clear();
        _whoKeys.Clear();
        foreach (var m in members) { _whoKeys.Add(m.Key); _who.Items.Add(m.Name, _cam.Allow(m.Key)); }
        _who.EndUpdate();
        _loading = false;
    }
}
