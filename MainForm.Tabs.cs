// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Runtime.InteropServices;

namespace Concilium;

/// <summary>Schede della home: chat (sempre), poi webcam, lavagna, trasferimenti, condivisione e settaggi, create solo quando si preme la loro icona.
/// Ogni scheda ospita la finestra vera (Form senza bordo): con doppio clic o trascinando fuori dalla barra torna finestra, e trascinata sulla barra torna scheda.</summary>
sealed partial class MainForm
{
    sealed class DockEntry
    {
        public string Key = "", Title = "";
        public Form Form = null!;
        public bool Docked;
        public Size FloatClient;                       // dimensione della finestra quando è fluttuante
        public FormBorderStyle Border = FormBorderStyle.Sizable;
        public Size Min;
    }

    readonly Dictionary<string, DockEntry> _docks = new();
    TabStrip _tabs = null!;
    Panel _tabBody = null!;
    Control _chatCard = null!;
    string _tabSel = "chat";
    int _inSwitch;

    [DllImport("user32.dll")] static extern bool ReleaseCapture();

    /// <summary>Crea la zona verde: barra delle schede sopra, contenuto sotto (la chat è il contenuto di partenza).</summary>
    Control BuildTabZone(Control chatCard)
    {
        _chatCard = chatCard;
        _tabs = new TabStrip();
        _tabs.Add("chat", L("Chat"), false);
        _tabs.Select("chat");
        _tabs.TabSelected += SelectTab;
        _tabs.TabCloseRequested += CloseTab;
        _tabs.TabDetachRequested += (key, drag) => UndockForm(key, drag);
        _tabBody = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = Padding.Empty };
        chatCard.Dock = DockStyle.Fill;
        _tabBody.Controls.Add(chatCard);
        var zone = new Panel { Dock = DockStyle.Fill, Margin = new Padding(12, 0, 0, 0), Tag = "plain" };
        zone.Controls.Add(_tabBody);
        zone.Controls.Add(_tabs);
        return zone;
    }

    bool IsOpen(string key) => _docks.TryGetValue(key, out var d) && !d.Form.IsDisposed && (d.Docked || d.Form.Visible);

    /// <summary>La scheda (o la finestra) è davanti a tutto e Concilium è la finestra attiva: lì l'utente vede già tutto.</summary>
    bool TabInFront(string key) =>
        _docks.TryGetValue(key, out var d) && !d.Form.IsDisposed &&
        (d.Docked ? _tabSel == key && ActiveForm == this && WindowState != FormWindowState.Minimized : d.Form.Visible && ActiveForm == d.Form);

    void Register(string key, string title, Form f)
    {
        if (_docks.TryGetValue(key, out var old))
        {
            if (old.Form == f) { old.Title = title; return; }
            if (old.Docked) RemoveTab(old);
            _docks.Remove(key);
        }
        var d = new DockEntry { Key = key, Title = title, Form = f, Border = f.FormBorderStyle, Min = f.MinimumSize, FloatClient = f.ClientSize };
        _docks[key] = d;
        f.VisibleChanged += (_, _) =>
        {
            // chiusa dalla finestra stessa (X, o si nasconde da sola): la scheda sparisce. Gli altri cambi sono i nostri.
            if (_inSwitch > 0 || !d.Docked || f.Visible || !_tabBody.Visible || IsDisposed) return;
            RemoveTab(d);
        };
        f.Disposed += (_, _) => { if (d.Docked) RemoveTab(d); if (_docks.TryGetValue(key, out var cur) && cur == d) _docks.Remove(key); };
        f.ResizeBegin += (_, _) => { if (!d.Docked && f.TopLevel) StartDragWatch(d); };
        f.ResizeEnd += (_, _) =>
        {
            StopDragWatch();
            // finestra trascinata sulla barra delle schede: torna scheda
            if (d.Docked || !f.Visible || !f.TopLevel || IsDisposed) return;
            if (StripScreenRect().Contains(Cursor.Position)) BeginInvoke(new Action(() => { if (!d.Docked && !f.IsDisposed) DockForm(d); }));
        };
    }

    /// <summary>L'icona della home: se la finestra non c'è si apre come nuova scheda, se è già una scheda la porta davanti, se è fluttuante la riporta davanti.</summary>
    void OpenTab(string key, string title, Form f)
    {
        Register(key, title, f);
        var d = _docks[key];
        if (d.Docked) { SelectTab(key); return; }
        if (f.Visible && f.TopLevel)
        {
            if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal;
            Raise(f);
            return;
        }
        DockForm(d);
    }

    /// <summary>Mette la finestra come scheda. Con select=false la scheda compare in secondo piano (resta davanti quello che stai guardando).</summary>
    void DockForm(DockEntry d, bool select = true)
    {
        var f = d.Form;
        if (f.IsDisposed) return;
        _inSwitch++;
        try
        {
            if (f.TopLevel)
            {
                if (f.WindowState != FormWindowState.Normal) f.WindowState = FormWindowState.Normal;
                d.FloatClient = f.ClientSize;
                d.Border = f.FormBorderStyle;
                d.Min = f.MinimumSize;
            }
            if (f.Visible) f.Hide();
            f.TopLevel = false;
            f.FormBorderStyle = FormBorderStyle.None;
            f.MinimumSize = Size.Empty;
            f.ShowInTaskbar = false;
            f.Dock = DockStyle.Fill;
            f.Parent = _tabBody;
            if (!select && f.Visible) f.Hide();
            d.Docked = true;
            _tabs.Add(d.Key, d.Title, true);
        }
        catch (Exception e)
        {
            Diag.Log("Schede: non riesco a ospitare «" + d.Key + "»: " + e.Message);
            d.Docked = false;
            try { f.Parent = null; f.TopLevel = true; f.FormBorderStyle = d.Border; f.Show(); } catch { }
            return;
        }
        finally { _inSwitch--; }
        if (select) SelectTab(d.Key);
    }

    /// <summary>Apre la scheda senza portarla davanti: serve per un messaggio privato che arriva mentre stai guardando altro.</summary>
    void OpenTabInBackground(string key, string title, Form f)
    {
        Register(key, title, f);
        var d = _docks[key];
        if (d.Docked || f.Visible) return;
        DockForm(d, false);
    }

    void SelectTab(string key)
    {
        if (key != "chat" && !(_docks.TryGetValue(key, out var dd) && dd.Docked)) key = "chat";
        _tabSel = key;
        _tabs.Select(key);
        _tabs.SetBadge(key, false);
        _inSwitch++;
        try
        {
            foreach (var d in _docks.Values)
            {
                if (!d.Docked || d.Form.IsDisposed) continue;
                bool on = d.Key == key;
                if (on) { if (!d.Form.Visible) d.Form.Show(); d.Form.BringToFront(); }
                else if (d.Form.Visible) d.Form.Hide();
            }
            _chatCard.Visible = key == "chat";
        }
        finally { _inSwitch--; }
        if (key == "chat") { if (_loggedIn) _msg.Focus(); }
        else if (_docks[key].Form is { IsDisposed: false } f) f.Select();
        UpdateActive();
    }

    void CloseTab(string key)
    {
        if (key == "chat") return;
        if (!_docks.TryGetValue(key, out var d) || !d.Docked || d.Form.IsDisposed) { _tabs.Remove(key); SelectTab("chat"); return; }
        SelectTab(key);   // le domande della finestra (es. chiudere la lavagna) escono davanti
        d.Form.Close();   // si chiude (o si nasconde) da sola: la scheda sparisce con VisibleChanged / Disposed
    }

    void RemoveTab(DockEntry d)
    {
        if (!d.Docked) return;
        d.Docked = false;
        string next = _tabs.Remove(d.Key);
        if (_tabSel == d.Key) SelectTab(next);
        ReleaseMouseGrab();
        SanitizeSizeLimits();
    }

    /// <summary>La scheda diventa finestra. drag: l'utente la sta trascinando, quindi la finestra si attacca al mouse e continua a muoversi.</summary>
    /// <summary>Porta una finestra staccata davanti a tutto (anche davanti alla home) senza renderla «figlia» della home: così non sparisce se la home si riduce a icona.</summary>
    static void Raise(Form f)
    {
        try { bool top = f.TopMost; f.TopMost = true; f.TopMost = top; f.Activate(); } catch { }
    }

    void UndockForm(string key, bool drag)
    {
        if (!_docks.TryGetValue(key, out var d) || !d.Docked || d.Form.IsDisposed) return;
        var f = d.Form;
        var cur = Cursor.Position;
        _inSwitch++;
        try
        {
            f.Hide();
            f.Parent = null;
            f.Dock = DockStyle.None;
            f.TopLevel = true;
            f.FormBorderStyle = d.Border;
            f.MinimumSize = d.Min;
            f.ShowInTaskbar = true;
            f.StartPosition = FormStartPosition.Manual;
            var cs = d.FloatClient;
            if (cs.Width < 300 || cs.Height < 200) cs = new Size(Math.Max(500, _tabBody.Width), Math.Max(360, _tabBody.Height));
            f.ClientSize = cs;
            var wa = Screen.FromPoint(cur).WorkingArea;
            Point loc = drag ? new Point(cur.X - f.Width / 2, cur.Y - (int)(14 * Kit.K(this)))
                             : new Point(Left + (Width - f.Width) / 2 + 30, Top + (Height - f.Height) / 2 + 30);
            f.Location = new Point(Math.Clamp(loc.X, wa.Left, Math.Max(wa.Left, wa.Right - f.Width)), Math.Clamp(loc.Y, wa.Top, Math.Max(wa.Top, wa.Bottom - 80)));
            d.Docked = false;
            string next = _tabs.Remove(key);
            if (_tabSel == key) { _tabSel = next; _tabs.Select(next); _chatCard.Visible = next == "chat"; }
            f.Show();
            Raise(f);
        }
        catch (Exception e) { Diag.Log("Schede: non riesco a staccare «" + key + "»: " + e.Message); }
        finally { _inSwitch--; }
        if (_tabSel != "chat" && _docks.TryGetValue(_tabSel, out var n) && n.Docked) SelectTab(_tabSel); else SelectTab("chat");
        if (drag)
            BeginInvoke(new Action(() =>
            {
                try { if (!f.IsDisposed && f.IsHandleCreated) { ReleaseCapture(); SendMessage(f.Handle, 0x00A1, (IntPtr)2, IntPtr.Zero); } } catch { }   // WM_NCLBUTTONDOWN su HTCAPTION: il trascinamento prosegue
            }));
    }

    // ---------------------------------------------------------------- anteprima del rilascio come scheda

    DockPreview? _preview;
    System.Windows.Forms.Timer? _dragTimer;

    Rectangle StripScreenRect()
    {
        var r = _tabs.RectangleToScreen(_tabs.ClientRectangle);
        r.Inflate(0, (int)(8 * Kit.K(this)));
        return r;
    }

    /// <summary>Mentre una finestra viene trascinata sopra la barra delle schede compare un'anteprima dell'area che occuperà, come nei browser.</summary>
    void StartDragWatch(DockEntry d)
    {
        StopDragWatch();
        _dragTimer = new System.Windows.Forms.Timer { Interval = 25 };
        _dragTimer.Tick += (_, _) =>
        {
            if (d.Form.IsDisposed || d.Docked || (Control.MouseButtons & MouseButtons.Left) == 0) { StopDragWatch(); return; }
            bool over = StripScreenRect().Contains(Cursor.Position) && WindowState != FormWindowState.Minimized;
            if (over)
            {
                _preview ??= new DockPreview();
                var target = _tabBody.RectangleToScreen(_tabBody.ClientRectangle);
                _preview.ShowOver(d.Form.Bounds, target);
            }
            else _preview?.Dismiss();
        };
        _dragTimer.Start();
    }

    void StopDragWatch()
    {
        _dragTimer?.Stop();
        _dragTimer?.Dispose();
        _dragTimer = null;
        _preview?.Dismiss();
    }
}

/// <summary>Rettangolo semitrasparente che dalla finestra trascinata si allarga fino all'area della scheda (senza prendere il focus né i clic).</summary>
sealed class DockPreview : Form
{
    readonly System.Windows.Forms.Timer _t = new() { Interval = 15 };
    Rectangle _to;
    double _targetOpacity;
    bool _shown;

    public DockPreview()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        Opacity = 0;
        BackColor = Theme.Accent;
        _t.Tick += (_, _) => Step();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000020;   // NOACTIVATE | TOOLWINDOW | TRANSPARENT (i clic passano attraverso)
            return cp;
        }
    }

    public void ShowOver(Rectangle from, Rectangle to)
    {
        _to = to;
        _targetOpacity = 0.28;
        if (!_shown)
        {
            _shown = true;
            BackColor = Theme.Accent;
            Bounds = from;
            Opacity = 0;
            Show();
        }
        if (!_t.Enabled) _t.Start();
    }

    public void Dismiss()
    {
        if (!_shown) return;
        _targetOpacity = 0;
        if (!_t.Enabled) _t.Start();
    }

    void Step()
    {
        var b = Bounds;
        int Lerp(int a, int z) => Math.Abs(z - a) <= 2 ? z : a + (int)Math.Round((z - a) * 0.3);
        if (_targetOpacity > 0) Bounds = new Rectangle(Lerp(b.X, _to.X), Lerp(b.Y, _to.Y), Lerp(b.Width, _to.Width), Lerp(b.Height, _to.Height));
        double o = Opacity, d = _targetOpacity - o;
        Opacity = Math.Abs(d) < 0.02 ? _targetOpacity : o + d * 0.35;
        if (_targetOpacity == 0 && Opacity <= 0.01) { _t.Stop(); _shown = false; Hide(); }
        else if (_targetOpacity > 0 && Bounds == _to && Math.Abs(Opacity - _targetOpacity) < 0.02) _t.Stop();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(ControlPaint.Dark(Theme.Accent), 3f);
        e.Graphics.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
    }

    protected override void Dispose(bool disposing) { if (disposing) _t.Dispose(); base.Dispose(disposing); }
}
