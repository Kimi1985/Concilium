// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Drawing.Drawing2D;

namespace Concilium;

/// <summary>Barra delle schede della home, come in un browser: la scheda «Chat» c'è sempre, le altre compaiono quando si apre la loro finestra.
/// Si chiudono con la x (compare al passaggio del mouse), si riordinano trascinandole, e trascinate fuori dalla barra (o con doppio clic) diventano finestre.</summary>
sealed class TabStrip : Control
{
    sealed class Tab
    {
        public string Key = "", Title = "";
        public bool Closable;
        public bool Badge;       // pallino arancione: c'è qualcosa di nuovo
        public float W;          // 0..1: apertura animata (come le schede di un browser)
        public float Target = 1;
    }

    readonly List<Tab> _tabs = new();
    string _sel = "";
    Tab? _hot;
    bool _hotClose;
    Tab? _press;
    Point _pressPt;
    bool _pressClose;
    readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };

    public event Action<string>? TabSelected;
    public event Action<string>? TabCloseRequested;
    /// <summary>La scheda va resa finestra: drag = true se è stata trascinata fuori (il trascinamento continua con la finestra).</summary>
    public event Action<string, bool>? TabDetachRequested;

    public TabStrip()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        Height = 34;
        Dock = DockStyle.Top;
        _anim.Tick += (_, _) => Step();
        Theme.Changed += OnTheme;
    }

    void OnTheme() { if (!IsDisposed) Invalidate(); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { Theme.Changed -= OnTheme; _anim.Dispose(); }
        base.Dispose(disposing);
    }

    public bool Has(string key) => _tabs.Any(t => t.Key == key && t.Target > 0);
    public string Selected => _sel;
    public IEnumerable<string> Keys => _tabs.Where(t => t.Target > 0).Select(t => t.Key);

    public void Add(string key, string title, bool closable)
    {
        if (Has(key)) { SetTitle(key, title); return; }
        _tabs.RemoveAll(t => t.Key == key);   // eventuale scheda ancora in chiusura
        _tabs.Add(new Tab { Key = key, Title = title, Closable = closable, W = closable ? 0f : 1f });
        _anim.Start();
        Invalidate();
    }

    public void SetTitle(string key, string title) { var t = _tabs.FirstOrDefault(x => x.Key == key); if (t != null) { t.Title = title; Invalidate(); } }

    public void Select(string key) { _sel = key; Invalidate(); }

    /// <summary>Pallino arancione in alto a destra sull'etichetta.</summary>
    public void SetBadge(string key, bool on) { var t = _tabs.FirstOrDefault(x => x.Key == key); if (t != null && t.Badge != on) { t.Badge = on; Invalidate(); } }

    /// <summary>Toglie la scheda (con la chiusura animata) e restituisce quella da mostrare al suo posto.</summary>
    public string Remove(string key)
    {
        var live = _tabs.Where(t => t.Target > 0).ToList();
        int i = live.FindIndex(t => t.Key == key);
        if (i < 0) return "chat";
        live[i].Target = 0;
        _anim.Start();
        Invalidate();
        var rest = live.Where(t => t != live[i]).ToList();
        if (rest.Count == 0) return "chat";
        return rest[Math.Min(Math.Max(0, i - 1), rest.Count - 1)].Key;
    }

    void Step()
    {
        bool busy = false;
        foreach (var t in _tabs.ToList())
        {
            float d = t.Target - t.W;
            if (Math.Abs(d) < 0.02f) t.W = t.Target;
            else { t.W += d * 0.32f; busy = true; }
            if (t.Target == 0 && t.W <= 0f) _tabs.Remove(t);
        }
        Invalidate();
        if (!busy) _anim.Stop();
    }

    int FullWidth(Tab t, Graphics? g = null)
    {
        float k = Kit.K(this);
        int tw = TextRenderer.MeasureText(t.Title, Font, new Size(int.MaxValue, 100), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
        int w = tw + (int)((t.Closable ? 54 : 32) * k);
        return Math.Clamp(w, (int)(96 * k), (int)(190 * k));
    }

    List<(Tab T, Rectangle R)> Slots()
    {
        float k = Kit.K(this);
        var res = new List<(Tab, Rectangle)>();
        int x = (int)(6 * k), gap = (int)(2 * k), top = (int)(5 * k);
        // se non c'è spazio le schede si stringono tutte allo stesso modo
        int avail = Width - x - (int)(6 * k);
        int need = _tabs.Sum(t => (int)(FullWidth(t) * t.W) + gap);
        float shrink = need > avail && need > 0 ? (float)avail / need : 1f;
        foreach (var t in _tabs)
        {
            int w = (int)(FullWidth(t) * t.W * shrink);
            res.Add((t, new Rectangle(x, top, Math.Max(0, w), Height - top)));
            x += w + (int)(gap * shrink);
        }
        return res;
    }

    (Tab? T, Rectangle R, bool Close) HitTest(Point p)
    {
        float k = Kit.K(this);
        foreach (var (t, r) in Slots())
        {
            if (t.Target == 0 || !r.Contains(p)) continue;
            int s = (int)(16 * k);
            var cx = new Rectangle(r.Right - s - (int)(8 * k), r.Y + (Height - r.Y - s) / 2, s, s);
            return (t, r, t.Closable && cx.Contains(p));
        }
        return (null, Rectangle.Empty, false);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        float k = Kit.K(this);
        g.Clear(Theme.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var pen = new Pen(Theme.Border)) g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
        foreach (var (t, r) in Slots())
        {
            if (r.Width < 4) continue;
            bool sel = t.Key == _sel, hot = t == _hot;
            g.SetClip(new Rectangle(0, 0, Width, Height - (sel ? 0 : 1)));
            if (sel || hot)
            {
                var shape = new Rectangle(r.X, r.Y, r.Width, r.Height + (int)(10 * k));
                using var path = Kit.Round(shape, (int)(8 * k));
                using var br = new SolidBrush(sel ? Theme.Bg : Theme.Hover);
                g.FillPath(br, path);
                if (sel)
                {
                    using var pen = new Pen(Theme.Border);
                    g.DrawPath(pen, path);
                    using var cover = new SolidBrush(Theme.Bg);
                    g.FillRectangle(cover, r.X + 1, Height - 2, r.Width - 1, 2);   // la scheda si fonde col contenuto
                }
            }
            g.ResetClip();
            int s = (int)(16 * k);
            bool showX = t.Closable && (sel || hot) && r.Width > 70 * k;
            var textR = new Rectangle(r.X + (int)(12 * k), r.Y, r.Width - (int)(12 * k) - (showX ? s + (int)(14 * k) : (int)(10 * k)), Height - r.Y - 1);
            if (textR.Width > 8)
                TextRenderer.DrawText(g, t.Title, Font, textR, sel ? Theme.Text : Theme.Muted, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
            if (t.Badge)
            {
                int d = (int)(9 * k);
                var br2 = new Rectangle(r.Right - d - (int)(5 * k), r.Y + (int)(3 * k), d, d);
                using var ob = new SolidBrush(Color.FromArgb(255, 140, 0));
                g.FillEllipse(ob, br2);
            }
            if (showX)
            {
                var cx = new Rectangle(r.Right - s - (int)(8 * k), r.Y + (Height - r.Y - s) / 2, s, s);
                if (hot && _hotClose) { using var hb = new SolidBrush(Theme.Border); g.FillEllipse(hb, cx); }
                using var xp = new Pen(hot && _hotClose ? Theme.Text : Theme.Muted, Math.Max(1.4f, 1.4f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                float m = s * 0.3f;
                g.DrawLine(xp, cx.X + m, cx.Y + m, cx.Right - m, cx.Bottom - m);
                g.DrawLine(xp, cx.Right - m, cx.Y + m, cx.X + m, cx.Bottom - m);
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        float k = Kit.K(this);
        if (_press != null && e.Button == MouseButtons.Left && !_pressClose)
        {
            if (!_press.Closable) return;
            // fuori dalla barra: diventa una finestra, e il trascinamento continua con lei
            if (e.Y < -(int)(18 * k) || e.Y > Height + (int)(18 * k))
            {
                var key = _press.Key;
                _press = null;
                Capture = false;
                TabDetachRequested?.Invoke(key, true);
                return;
            }
            // dentro la barra: si riordina (la scheda Chat resta la prima)
            var lay = Slots();
            int idx = _tabs.IndexOf(_press);
            if (idx > 0)
            {
                if (idx + 1 < _tabs.Count && lay[idx + 1].R.Width > 0 && e.X > lay[idx + 1].R.X + lay[idx + 1].R.Width / 2 && _tabs[idx + 1].Target > 0) { (_tabs[idx], _tabs[idx + 1]) = (_tabs[idx + 1], _tabs[idx]); Invalidate(); }
                else if (idx - 1 > 0 && e.X < lay[idx - 1].R.X + lay[idx - 1].R.Width / 2) { (_tabs[idx], _tabs[idx - 1]) = (_tabs[idx - 1], _tabs[idx]); Invalidate(); }
            }
            return;
        }
        var h = HitTest(e.Location);
        if (h.T != _hot || h.Close != _hotClose) { _hot = h.T; _hotClose = h.Close; Cursor = Cursors.Default; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hot != null && _press == null) { _hot = null; _hotClose = false; Invalidate(); } }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var h = HitTest(e.Location);
        if (h.T == null) return;
        if (e.Button == MouseButtons.Middle) { if (h.T.Closable) TabCloseRequested?.Invoke(h.T.Key); return; }
        if (e.Button != MouseButtons.Left) return;
        _press = h.T; _pressPt = e.Location; _pressClose = h.Close;
        if (!h.Close && h.T.Key != _sel) TabSelected?.Invoke(h.T.Key);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var p = _press; bool wasClose = _pressClose;
        _press = null; _pressClose = false;
        if (p != null && wasClose && e.Button == MouseButtons.Left && HitTest(e.Location) is { Close: true } h && h.T == p) TabCloseRequested?.Invoke(p.Key);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        var h = HitTest(e.Location);
        if (h.T is { Closable: true } && !h.Close && e.Button == MouseButtons.Left) { _press = null; TabDetachRequested?.Invoke(h.T.Key, false); }
    }
}
