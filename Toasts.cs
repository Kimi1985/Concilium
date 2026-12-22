// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
namespace Concilium;

/// <summary>
/// Avvisi a comparsa dentro la home mentre la si usa: restano 15 secondi, si impilano in alto a destra (una coda che si aggiorna da sola),
/// un clic li apre sulla sezione che riguarda, la × li chiude prima. Col mouse sopra il conto alla rovescia si ferma.
/// </summary>
sealed class ToastStack : IDisposable
{
    public const int Seconds = 15;
    const int MaxShown = 5;

    readonly Form _form;
    readonly Func<int> _top;                      // da dove parte la pila (sotto le schede)
    readonly List<Toast> _items = new();
    readonly System.Windows.Forms.Timer _tick = new() { Interval = 100 };

    public ToastStack(Form form, Func<int> top)
    {
        _form = form; _top = top;
        _tick.Tick += (_, _) => Tick();
        form.Resize += (_, _) => Layout();
        form.VisibleChanged += (_, _) => { if (!form.Visible) Clear(); };
        Theme.Changed += OnTheme;
    }

    void OnTheme() { foreach (var t in _items) t.Invalidate(); }

    public void Add(string text, Action? open)
    {
        if (_form.IsDisposed) return;
        var t = new Toast(text, Math.Max(1f, _form.DeviceDpi / 96f), _form.Font);
        t.Opened += () => { Remove(t); try { open?.Invoke(); } catch { } };
        t.Closed += () => Remove(t);
        _items.Add(t);
        while (_items.Count > MaxShown) Remove(_items[0]);   // la più vecchia lascia posto
        _form.Controls.Add(t);
        t.BringToFront();
        Layout();
        _tick.Start();
    }

    void Remove(Toast t)
    {
        if (!_items.Remove(t)) return;
        _form.Controls.Remove(t);
        t.Dispose();
        Layout();
        if (_items.Count == 0) _tick.Stop();
    }

    public void Clear() { foreach (var t in _items.ToList()) Remove(t); }

    void Tick()
    {
        foreach (var t in _items.ToList())
            if (t.Step(_tick.Interval)) Remove(t);
    }

    void Layout()
    {
        int gap = (int)(8 * Math.Max(1f, _form.DeviceDpi / 96f));
        int y = _top() + gap;
        foreach (var t in _items)
        {
            t.Location = new Point(_form.ClientSize.Width - t.Width - gap, y);
            y += t.Height + gap;
        }
    }

    public void Dispose()
    {
        Theme.Changed -= OnTheme;
        _tick.Dispose();
        Clear();
    }

    sealed class Toast : Control
    {
        readonly string _text;
        readonly float _k;
        readonly Rectangle _textR, _closeR;
        int _left = Seconds * 1000;
        bool _hover, _hoverClose;
        public event Action? Opened, Closed;

        public Toast(string text, float k, Font font)
        {
            _text = text; _k = k; Font = font;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            int w = (int)(340 * k), pad = (int)(12 * k), stripe = (int)(5 * k), close = (int)(22 * k);
            int tw = w - stripe - pad - close - (int)(4 * k);
            var sz = TextRenderer.MeasureText(text, font, new Size(tw, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            int th = Math.Min(sz.Height, font.Height * 4);
            Size = new Size(w, th + pad * 2 + (int)(3 * k));
            _textR = new Rectangle(stripe + pad, pad, tw, th);
            _closeR = new Rectangle(w - close - (int)(4 * k), (int)(4 * k), close, close);
            Cursor = Cursors.Hand;
        }

        /// <summary>Passa il tempo; true = scaduta.</summary>
        public bool Step(int ms)
        {
            if (_hover) return false;
            _left -= ms;
            Invalidate(new Rectangle(0, Height - (int)(4 * _k), Width, (int)(4 * _k)));
            return _left <= 0;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _hoverClose = false; base.OnMouseLeave(e); Invalidate(); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool c = _closeR.Contains(e.Location);
            if (c != _hoverClose) { _hoverClose = c; Invalidate(_closeR); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (_closeR.Contains(e.Location)) Closed?.Invoke(); else Opened?.Invoke();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(_hover ? Theme.Hover : Theme.Surface);
            using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, 0, 0, (int)(5 * _k), Height);
            using (var p = new Pen(Theme.Border)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            TextRenderer.DrawText(g, _text, Font, _textR, Theme.Text, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            // ×
            int cx = _closeR.X + _closeR.Width / 2, cy = _closeR.Y + _closeR.Height / 2, d = (int)(4 * _k);
            using (var p = new Pen(_hoverClose ? Theme.Text : Theme.Muted, Math.Max(1.5f, _k * 1.5f)))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.DrawLine(p, cx - d, cy - d, cx + d, cy + d);
                g.DrawLine(p, cx - d, cy + d, cx + d, cy - d);
            }
            // tempo che resta
            int bw = (int)((Width - 2) * Math.Clamp(_left / (Seconds * 1000f), 0f, 1f));
            using (var b = new SolidBrush(Color.FromArgb(150, Theme.Accent))) g.FillRectangle(b, 1, Height - (int)(3 * _k) - 1, bw, (int)(3 * _k));
        }
    }
}

/// <summary>
/// Pop-up fuori dalla home (Concilium ridotto a icona o coperto): riquadro in basso a destra, come quello di votazioni e sondaggi, che non ruba la tastiera.
/// Dura 5 secondi (col mouse sopra si ferma), un clic apre la sezione, la × lo chiude. Più pop-up si impilano verso l'alto.
/// </summary>
sealed class NoticePopup : Form
{
    public const int Seconds = 5;
    static readonly List<NoticePopup> Open = new();

    readonly string _text;
    readonly Action? _open;
    readonly System.Windows.Forms.Timer _t = new() { Interval = 100 };
    readonly Rectangle _textR, _closeR;
    readonly float _k;
    int _left = Seconds * 1000;
    bool _hover, _hoverClose;

    public static void Popup(string text, Action? open)
    {
        while (Open.Count >= 4) Open[0].Close();   // la più vecchia lascia posto
        var p = new NoticePopup(text, open);
        Open.Add(p);
        p.Place();
        p.Show();
    }

    NoticePopup(string text, Action? open)
    {
        _text = text; _open = open;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Font = Loc.UiFont(9f);
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        _k = Math.Max(1f, DeviceDpi / 96f);
        int w = (int)(340 * _k), pad = (int)(12 * _k), stripe = (int)(5 * _k), close = (int)(22 * _k);
        int tw = w - stripe - pad - close - (int)(4 * _k);
        var sz = TextRenderer.MeasureText(text, Font, new Size(tw, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        int th = Math.Min(sz.Height, Font.Height * 4);
        ClientSize = new Size(w, th + pad * 2 + (int)(3 * _k));
        _textR = new Rectangle(stripe + pad, pad, tw, th);
        _closeR = new Rectangle(w - close - (int)(4 * _k), (int)(4 * _k), close, close);
        _t.Tick += (_, _) => { if (!_hover && (_left -= _t.Interval) <= 0) Close(); else Invalidate(new Rectangle(0, Height - (int)(4 * _k), Width, (int)(4 * _k))); };
        _t.Start();
        FormClosed += (_, _) => { _t.Dispose(); Open.Remove(this); Restack(); };
    }

    static void Restack() { foreach (var p in Open.ToList()) p.Place(); }

    void Place()
    {
        var wa = Screen.PrimaryScreen!.WorkingArea;
        int gap = (int)(8 * _k), y = wa.Bottom - (int)(20 * _k);
        foreach (var p in Open)
        {
            y -= p.Height;
            if (p == this) break;
            y -= gap;
        }
        Location = new Point(wa.Right - Width - (int)(20 * _k), y);
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x00000080; return cp; } }   // NOACTIVATE | TOOLWINDOW

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0021) { m.Result = (IntPtr)3; return; }   // WM_MOUSEACTIVATE -> MA_NOACTIVATE
        base.WndProc(ref m);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _hoverClose = false; base.OnMouseLeave(e); Invalidate(); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool c = _closeR.Contains(e.Location);
        if (c != _hoverClose) { _hoverClose = c; Invalidate(_closeR); }
        base.OnMouseMove(e);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        bool open = !_closeR.Contains(e.Location);
        Close();
        if (open) try { _open?.Invoke(); } catch { }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(_hover ? Theme.Hover : Theme.Surface);
        using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, 0, 0, (int)(5 * _k), Height);
        using (var p = new Pen(Theme.Border)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        TextRenderer.DrawText(g, _text, Font, _textR, Theme.Text, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        int cx = _closeR.X + _closeR.Width / 2, cy = _closeR.Y + _closeR.Height / 2, d = (int)(4 * _k);
        using (var p = new Pen(_hoverClose ? Theme.Text : Theme.Muted, Math.Max(1.5f, _k * 1.5f)))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.DrawLine(p, cx - d, cy - d, cx + d, cy + d);
            g.DrawLine(p, cx - d, cy + d, cx + d, cy - d);
        }
        int bw = (int)((Width - 2) * Math.Clamp(_left / (Seconds * 1000f), 0f, 1f));
        using (var b = new SolidBrush(Color.FromArgb(150, Theme.Accent))) g.FillRectangle(b, 1, Height - (int)(3 * _k) - 1, bw, (int)(3 * _k));
    }
}
