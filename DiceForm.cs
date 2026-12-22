// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Drawing.Drawing2D;

namespace Concilium;

/// <summary>Un dado da gioco di ruolo disegnato a icona (d4, d6, d8, d10, d12, d20, d100): cliccandolo si lancia.</summary>
sealed class DieButton : Control
{
    public int Faces { get; }
    public int Count { get => _count; set { _count = value; Invalidate(); } }
    int _count = 1;
    bool _hover, _down;

    public DieButton(int faces)
    {
        Faces = faces;
        Size = new Size(72, 72);
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
    }

    public string Formula => $"{_count}d{Faces}";

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

    /// <summary>Dadi in visuale isometrica: contorno esterno e facce interne, in coordinate 0..1 del riquadro.
    /// Label = dove va scritto il numero (centro e metà larghezza).</summary>
    static (PointF[][] Outlines, PointF[][] Inner, PointF Label) Shape(int faces)
    {
        PointF P(float x, float y) => new(x, y);
        PointF[] Poly(int n, float cx, float cy, float r, double start)
        {
            var p = new PointF[n];
            for (int i = 0; i < n; i++) { double a = start + i * 2 * Math.PI / n; p[i] = new PointF(cx + r * (float)Math.Cos(a), cy + r * (float)Math.Sin(a)); }
            return p;
        }
        PointF[] Kite(float x, float y, float w, float h) => new[] { P(x + w * .5f, y), P(x + w, y + h * .42f), P(x + w * .5f, y + h), P(x, y + h * .42f) };
        PointF[][] KiteFaces(float x, float y, float w, float h)
        {
            var hub = P(x + w * .5f, y + h * .64f);
            return new[]
            {
                new[] { P(x, y + h * .42f), hub, P(x + w, y + h * .42f) },
                new[] { P(x + w * .5f, y), hub },
                new[] { P(x + w * .5f, y + h), hub },
            };
        }
        switch (faces)
        {
            case 4:   // tetraedro: la punta davanti sporge sotto la base
            {
                var A = P(.5f, .03f); var L = P(.03f, .78f); var F = P(.6f, .97f); var R = P(.97f, .74f);
                return (new[] { new[] { A, L, F, R } }, new[] { new[] { A, F }, new[] { L, F, R } }, P(.5f, .66f));
            }
            case 6:   // cubo isometrico
            {
                var T = P(.5f, .02f); var UR = P(.93f, .27f); var LR = P(.93f, .73f); var B = P(.5f, .98f); var LL = P(.07f, .73f); var UL = P(.07f, .27f); var C = P(.5f, .5f);
                return (new[] { new[] { T, UR, LR, B, LL, UL } }, new[] { new[] { UL, C, UR }, new[] { C, B } }, P(.5f, .52f));
            }
            case 8:   // ottaedro
            {
                var T = P(.5f, .02f); var R = P(.96f, .5f); var B = P(.5f, .98f); var L = P(.04f, .5f); var F = P(.5f, .64f);
                return (new[] { new[] { T, R, B, L } }, new[] { new[] { T, F }, new[] { L, F, R }, new[] { F, B } }, P(.5f, .5f));
            }
            case 10:  // trapezoedro pentagonale
                return (new[] { Kite(.07f, .02f, .86f, .96f) }, KiteFaces(.07f, .02f, .86f, .96f), P(.5f, .5f));
            case 12:  // dodecaedro: pentagono con la faccia frontale al centro
            {
                var o = Poly(5, .5f, .54f, .47f, -Math.PI / 2);
                var i = Poly(5, .5f, .54f, .24f, -Math.PI / 2);
                var inner = new List<PointF[]> { i.Append(i[0]).ToArray() };
                for (int k = 0; k < 5; k++) inner.Add(new[] { i[k], o[k] });
                return (new[] { o }, inner.ToArray(), P(.5f, .54f));
            }
            case 20:  // icosaedro: esagono con triangolo centrale
            {
                var H = Poly(6, .5f, .5f, .48f, -Math.PI / 2);
                var P0 = P(.5f, .76f); var P1 = P(.275f, .37f); var P2 = P(.725f, .37f);
                return (new[] { H }, new[]
                {
                    new[] { P0, P1, P2, P0 },
                    new[] { H[0], P1 }, new[] { H[0], P2 }, new[] { H[1], P2 }, new[] { H[2], P2 }, new[] { H[2], P0 },
                    new[] { H[3], P0 }, new[] { H[4], P0 }, new[] { H[4], P1 }, new[] { H[5], P1 },
                }, P(.5f, .5f));
            }
            default:  // d100: due d10 uno davanti all'altro
            {
                var back = Kite(.0f, .0f, .62f, .7f); var front = Kite(.38f, .28f, .62f, .7f);
                var inner = new List<PointF[]>(KiteFaces(.0f, .0f, .62f, .7f));
                inner.AddRange(KiteFaces(.38f, .28f, .62f, .7f));
                return (new[] { back, front }, inner.ToArray(), P(.69f, .64f));
            }
        }
    }

    /// <summary>Contorno rimpicciolito verso il centro: forma il secondo bordo del dado.</summary>
    static PointF[] Inset(PointF[] pts, float f)
    {
        float cx = pts.Average(p => p.X), cy = pts.Average(p => p.Y);
        return pts.Select(p => new PointF(cx + (p.X - cx) * f, cy + (p.Y - cy) * f)).ToArray();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.Surface);
        float k = Kit.K(this);
        var box = new RectangleF(3 * k, 3 * k, Width - 6 * k, Height - 6 * k);
        if (_down) box.Inflate(-1.5f * k, -1.5f * k);
        PointF Map(PointF p) => new(box.X + p.X * box.Width, box.Y + p.Y * box.Height);
        var (outlines, inner, label) = Shape(Faces);
        Color edge = _hover ? Theme.Accent : Theme.Muted;
        Color fill = _hover ? Theme.Hover : Theme.Surface;
        using var thick = new Pen(edge, Math.Max(1.8f, 1.9f * k)) { LineJoin = LineJoin.Round };
        using var second = new Pen(Color.FromArgb(190, edge), Math.Max(1f, 1.1f * k)) { LineJoin = LineJoin.Round };
        using var thin = new Pen(Color.FromArgb(150, edge), Math.Max(0.8f, 0.9f * k)) { LineJoin = LineJoin.Round };
        using var fillBr = new SolidBrush(fill);
        // ogni dado (due per il d100): riempimento, facce interne sottili, poi il bordo doppio
        int idx = 0;
        foreach (var o in outlines)
        {
            var pts = o.Select(Map).ToArray();
            var inset = Inset(pts, 0.84f);
            g.FillPolygon(fillBr, pts);
            // le facce interne di questo dado: nel d100 le linee sono divise a metà tra i due dadi
            var mine = outlines.Length == 1 ? inner : inner.Skip(idx * (inner.Length / outlines.Length)).Take(inner.Length / outlines.Length).ToArray();
            using (var clip = new GraphicsPath())
            {
                clip.AddPolygon(pts);
                g.SetClip(clip, CombineMode.Replace);
                foreach (var line in mine) g.DrawLines(thin, line.Select(Map).ToArray());
                g.ResetClip();
            }
            g.DrawPolygon(thick, pts);
            g.DrawPolygon(second, inset);
            idx++;
        }
        string text = (_count == 1 ? "" : _count.ToString()) + "d" + Faces;
        float size = text.Length > 5 ? 7f : text.Length > 3 ? 8f : 9f;
        using var f = new Font(Font.FontFamily, size, FontStyle.Bold);
        var lc = Map(label);
        var sz = TextRenderer.MeasureText(g, text, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        var plate = new RectangleF(lc.X - sz.Width / 2f - 2 * k, lc.Y - sz.Height / 2f - 1 * k, sz.Width + 4 * k, sz.Height + 2 * k);
        using (var pp = Kit.Round(Rectangle.Round(plate), (int)(4 * k))) g.FillPath(fillBr, pp);   // fondino: il numero resta leggibile sopra le facce
        TextRenderer.DrawText(g, text, f, Rectangle.Round(plate), _hover ? Theme.Accent : Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
    }
}

/// <summary>Freccia a «V» molto schiacciata (su o giù) con ripetizione tenendo premuto.</summary>
sealed class Chevron : Control
{
    readonly bool _up;
    bool _hover, _down, _enabled = true;
    readonly System.Windows.Forms.Timer _rep = new() { Interval = 380 };
    public event Action? Step;

    public Chevron(bool up)
    {
        _up = up;
        Size = new Size(72, 18);
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        _rep.Tick += (_, _) => { _rep.Interval = 70; if (_down && _enabled) Step?.Invoke(); };
    }

    public bool Limit { get => !_enabled; set { _enabled = !value; Cursor = value ? Cursors.Default : Cursors.Hand; Invalidate(); } }

    protected override void Dispose(bool disposing) { if (disposing) _rep.Dispose(); base.Dispose(disposing); }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; _rep.Stop(); Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && _enabled) { _down = true; Step?.Invoke(); _rep.Interval = 380; _rep.Start(); Invalidate(); }
        base.OnMouseDown(e);
    }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; _rep.Stop(); Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.Surface);
        float k = Kit.K(this);
        float cx = Width / 2f, cy = Height / 2f, dx = 11 * k, dy = 3.5f * k * (_up ? -1 : 1);   // V molto schiacciata
        Color c = !_enabled ? Color.FromArgb(70, Theme.Muted) : _hover ? Theme.Accent : Theme.Muted;
        using var pen = new Pen(c, Math.Max(2f, 2f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(pen, new[] { new PointF(cx - dx, cy - dy), new PointF(cx, cy + dy), new PointF(cx + dx, cy - dy) });
    }
}

/// <summary>Finestra dei dadi: sette dadi in fila; cliccandone uno si lancia in chat, le frecce sopra e sotto cambiano quanti dadi lanciare.
/// È solo un'interfaccia: il lancio e la visualizzazione in chat sono gli stessi di quando si scrive /2d6.</summary>
sealed class DiceForm : KitDialog
{
    static readonly int[] Faces = { 100, 20, 12, 10, 8, 6, 4 };
    const int MaxCount = 100;   // come nella formula scritta: da 1 a 100 dadi

    readonly Action<string> _roll;
    readonly ToolTip _tip = new();

    public DiceForm(Action<string> roll) : base("Concilium · " + L("Dadi"))
    {
        _roll = roll;
        var body = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = Faces.Length, RowCount = 3, Padding = new Padding(16, 14, 16, 6), Margin = Padding.Empty };
        for (int i = 0; i < Faces.Length; i++) body.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (int r = 0; r < 3; r++) body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var syncs = new List<Action>();
        void ResetAll() { foreach (var s in syncs) s(); }
        for (int i = 0; i < Faces.Length; i++)
        {
            var die = new DieButton(Faces[i]) { Margin = new Padding(4, 0, 4, 0) };
            var up = new Chevron(true) { Margin = new Padding(4, 0, 4, 0) };
            var down = new Chevron(false) { Margin = new Padding(4, 0, 4, 0) };
            syncs.Add(() => { die.Count = 1; Sync(); });
            void Sync()
            {
                up.Limit = die.Count >= MaxCount;
                down.Limit = die.Count <= 1;
                _tip.SetToolTip(die, LF("Lancia {0}", die.Formula));
            }
            up.Step += () => { if (die.Count < MaxCount) { die.Count++; Sync(); } };
            down.Step += () => { if (die.Count > 1) { die.Count--; Sync(); } };
            die.Click += (_, _) => { _roll("/" + die.Formula); ResetAll(); };   // dopo il lancio il numero di dadi torna a uno, per tutti i dadi
            _tip.SetToolTip(up, L("Più dadi"));
            _tip.SetToolTip(down, L("Meno dadi"));
            Sync();
            body.Controls.Add(up, i, 0);
            body.Controls.Add(die, i, 1);
            body.Controls.Add(down, i, 2);
        }
        body.Padding = new Padding(16, 14, 16, 12);
        Build(body, null, 0);
        FormClosed += (_, _) => _tip.Dispose();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

}
