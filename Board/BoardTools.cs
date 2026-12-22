// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Runtime.InteropServices;

namespace Concilium;

/// <summary>
/// Gli strumenti della lavagna sopra lo schermo condiviso: una colonna verticale, a destra e centrata, con i colori di Concilium.
/// Sempre in primo piano, non prende il fuoco e non compare nello streaming. I menu (colore, spessore) si aprono verso sinistra.
/// La freccina la nasconde verso destra lasciando una linguetta per farla ricomparire.
/// </summary>
sealed class BoardTools : Form, ILeftHost
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, int mods, int vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

    readonly Panel _outer = new();            // cornice nel colore d'accento: freccina + colonna
    readonly Panel _col = new();              // la colonna con le icone
    readonly FlowLayoutPanel _flow = new();
    readonly Button _arrow = new();
    Screen _screen = Screen.PrimaryScreen!;
    bool _hidden;
    int _room;                                // spazio a sinistra per il menu aperto
    Rectangle? _fly;
    const int StripW = 16, ToggleId = 0x4244, EscId = 0x4245, UndoId = 0x4246;
    /// <summary>Ctrl+Alt+D: alterna «Disegna» e «Usa il PC». Esc: torna a usare il PC (valido solo mentre si disegna).</summary>
    public event Action? ToggleKey, EscKey, UndoKey;   // UndoKey: Ctrl+Z (annulla il tuo ultimo tratto), valido solo mentre si disegna
    readonly Action _themeH;

    public BoardTools(Rectangle sourceBounds)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Font = Loc.UiFont(9f);
        try { _screen = Screen.FromRectangle(sourceBounds); } catch { }

        _flow.FlowDirection = FlowDirection.TopDown;
        _flow.WrapContents = false;
        _flow.AutoSize = true;
        _flow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _flow.Margin = Padding.Empty;
        _flow.Padding = new Padding(3);
        _col.Controls.Add(_flow);
        _outer.Controls.Add(_col);

        _arrow.FlatStyle = FlatStyle.Flat;
        _arrow.FlatAppearance.BorderSize = 0;
        _arrow.Font = new Font("Segoe UI Symbol", 7f);
        _arrow.Text = "▶";
        _arrow.Padding = Padding.Empty;
        _arrow.TabStop = false;
        _arrow.Click += (_, _) => { Flyout.CloseOpen(); _hidden = !_hidden; _arrow.Text = _hidden ? "◀" : "▶"; DoLayout(); };
        _outer.Controls.Add(_arrow);
        Controls.Add(_outer);

        Colors();
        _themeH = () => { if (!IsDisposed) { Colors(); Invalidate(true); } };
        Theme.Changed += _themeH;
    }

    void Colors()
    {
        BackColor = Theme.Accent;
        _outer.BackColor = Theme.Accent;
        _col.BackColor = Theme.Surface;
        _flow.BackColor = Theme.Surface;
        _arrow.BackColor = Theme.Accent;
        _arrow.ForeColor = Theme.AccentText;
    }

    int S(int v) => (int)Math.Round(v * Math.Max(1f, DeviceDpi / 96f));

    /// <summary>Mette in colonna i comandi (i gruppi passano in verticale, i separatori in orizzontale).</summary>
    public void Add(IEnumerable<Control> items)
    {
        foreach (var c in items)
        {
            if (c is FlowLayoutPanel f) f.FlowDirection = FlowDirection.TopDown;
            if (c is ToolSep sp) sp.Horizontal = true;
            _flow.Controls.Add(c);
        }
        DoLayout();
    }

    void DoLayout()
    {
        _flow.PerformLayout();
        int maxW = 0;
        foreach (Control c in _flow.Controls) if (c is not ToolSep) maxW = Math.Max(maxW, c.Width);
        foreach (Control c in _flow.Controls) if (c is ToolSep sp) sp.Width = Math.Max(1, maxW);
        _flow.PerformLayout();
        var fs = _flow.GetPreferredSize(Size.Empty);
        int fp = S(3), sw = S(StripW);
        int outerW = sw + fp + fs.Width + fp, outerH = fs.Height + 2 * fp;
        var wa = _screen.WorkingArea;
        if (outerH > wa.Height - 8) outerH = wa.Height - 8;
        // nascosta: resta solo la linguetta con la freccina, attaccata al bordo (la finestra non esce mai dallo schermo)
        _col.Visible = !_hidden;
        if (_hidden) { outerW = sw; outerH = Math.Min(outerH, S(90)); }
        _col.SetBounds(sw + fp, fp, fs.Width, Math.Max(1, outerH - 2 * fp));
        _flow.SetBounds(0, 0, fs.Width, fs.Height);
        _arrow.SetBounds(0, 0, sw, outerH);
        _outer.SetBounds(_room, 0, outerW, outerH);
        Size = new Size(_room + outerW, outerH);
        Snap();
        UpdateRegion();
    }

    int OuterW => Width - _room;

    void Snap()
    {
        var wa = _screen.WorkingArea;
        Location = new Point(wa.Right - OuterW - (_hidden ? 0 : S(6)) - _room, wa.Top + Math.Max(0, (wa.Height - Height) / 2));
    }

    /// <summary>Larghezza minima dello spazio per i menu (misurata dai menu stessi).</summary>
    public void SetRoom(int w)
    {
        if (w <= _room) return;
        _room = w;
        DoLayout();
    }

    void UpdateRegion()
    {
        if (!IsHandleCreated) return;
        var r = new Region(new Rectangle(_room, 0, Math.Max(1, Width - _room), Height));
        if (_fly is Rectangle f) r.Union(f);
        var old = Region;
        Region = r;
        old?.Dispose();
    }

    // ---- menu verso sinistra
    public int Reserve(int w)
    {
        if (w > _room) SetRoom(w);   // normalmente lo spazio c'è già: la barra non cambia dimensione quando si apre un menu
        return _room;
    }

    public void Placed(Rectangle r) { _fly = r; UpdateRegion(); }

    public void Released()
    {
        if (_fly == null) return;
        _fly = null;
        UpdateRegion();
    }

    /// <summary>Le zone dello schermo che appartengono alla colonna (e al menu aperto): lo strato di disegno le lascia passare.</summary>
    public Rectangle[] HitRects()
    {
        if (!IsHandleCreated) return Array.Empty<Rectangle>();
        var o = new Rectangle(PointToScreen(new Point(_outer.Left, 0)), _outer.Size);
        return _fly is Rectangle f ? new[] { o, new Rectangle(PointToScreen(f.Location), f.Size) } : new[] { o };
    }

    /// <summary>Esc e Ctrl+Z come tasti globali: attivi solo mentre si disegna, così non tolgono questi tasti agli altri programmi.</summary>
    public void SetEsc(bool on)
    {
        if (!IsHandleCreated) return;
        if (on) { RegisterHotKey(Handle, EscId, 0, (int)Keys.Escape); RegisterHotKey(Handle, UndoId, 0x0002, (int)Keys.Z); }
        else { UnregisterHotKey(Handle, EscId); UnregisterHotKey(Handle, UndoId); }
    }

    /// <summary>Segue la condivisione su un altro monitor.</summary>
    public void MoveToScreen(Rectangle sourceBounds)
    {
        try { _screen = Screen.FromRectangle(sourceBounds); } catch { return; }
        DoLayout();
    }

    /// <summary>Riporta la barra sopra le altre finestre «sempre in primo piano».</summary>
    public void KeepOnTop()
    {
        if (!IsHandleCreated) return;
        try { SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); } catch { }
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
        ShareBadge.Exclude(Handle);   // gli strumenti non finiscono nel video
        RegisterHotKey(Handle, ToggleId, 0x0001 | 0x0002 | 0x4000, (int)Keys.D);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        UnregisterHotKey(Handle, ToggleId);
        UnregisterHotKey(Handle, EscId);
        UnregisterHotKey(Handle, UndoId);
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312)   // WM_HOTKEY
        {
            int id = m.WParam.ToInt32();
            if (id == ToggleId) { ToggleKey?.Invoke(); return; }
            if (id == EscId) { EscKey?.Invoke(); return; }
            if (id == UndoId) { UndoKey?.Invoke(); return; }
        }
        base.WndProc(ref m);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        DoLayout();   // ora la finestra ha il suo DPI vero
        Invalidate(true);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        DoLayout();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Theme.Changed -= _themeH;
        base.Dispose(disposing);
    }
}
