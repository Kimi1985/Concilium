// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace Concilium;

/// <summary>
/// Riquadro della propria webcam da mettere dentro la condivisione dello schermo: si sposta e si ridimensiona,
/// ma resta sempre dentro l'area condivisa. La finestra serve solo a posizionarlo (non compare nella condivisione):
/// la webcam viene composta nel video dal programma, nella stessa posizione e della stessa grandezza.
/// </summary>
sealed class WebcamInsetForm : Form
{
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);

    readonly WebcamStreamer _cam;
    readonly ScreenStreamer _streamer;
    readonly Func<Rectangle?> _source;
    readonly System.Windows.Forms.Timer _t = new() { Interval = 40 };
    Bitmap? _bmp;
    int _counter;
    long _lastSourceCheck;
    Rectangle _src;
    public event Action? RemoveRequested;

    const int WM_NCHITTEST = 0x84, WM_MOVING = 0x216, WM_SIZING = 0x214, WM_NCLBUTTONDBLCLK = 0xA3;
    const int Grip = 8;

    public WebcamInsetForm(WebcamStreamer cam, ScreenStreamer streamer, Func<Rectangle?> source)
    {
        _cam = cam; _streamer = streamer; _source = source;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Black;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        MinimumSize = new Size(96, 54);
        _src = source() ?? Screen.PrimaryScreen!.Bounds;
        int w = Math.Max(160, _src.Width / 5), h = w * 9 / 16;
        Bounds = new Rectangle(_src.Right - w - 24, _src.Bottom - h - 24, w, h);   // di partenza in basso a destra
        var menu = new ContextMenuStrip();
        menu.Items.Add(L("Togli la webcam dalla condivisione"), null, (_, _) => RemoveRequested?.Invoke());
        ContextMenuStrip = menu;
        _t.Tick += (_, _) => Tick();
        _t.Start();
        Publish();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x00000080; return cp; }   // NOACTIVATE | TOOLWINDOW
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try { SetWindowDisplayAffinity(Handle, 0x11); } catch { }   // la finestra non finisce nella cattura: la webcam la compone il programma
    }

    /// <summary>Posizione e grandezza, come frazioni dell'area condivisa (così valgono a qualunque risoluzione).</summary>
    void Publish()
    {
        if (_src.Width < 10 || _src.Height < 10) return;
        _streamer.InsetRect = new RectangleF(
            (Left - _src.Left) / (float)_src.Width, (Top - _src.Top) / (float)_src.Height,
            Width / (float)_src.Width, Height / (float)_src.Height);
    }

    void Tick()
    {
        long now = Environment.TickCount64;
        if (now - _lastSourceCheck > 250)
        {
            _lastSourceCheck = now;
            var r = _source();
            if (r is Rectangle rr && rr.Width > 50 && rr.Height > 50 && rr != _src)
            {
                _src = rr;
                Bounds = Clamp(Bounds);   // la finestra condivisa si è mossa o ridimensionata: il riquadro la segue restando dentro
            }
        }
        bool changed = _cam.WithPreview((buf, w, h) =>
        {
            if (_bmp == null || _bmp.Width != w || _bmp.Height != h)
            {
                _bmp?.Dispose(); _bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                BeginInvoke(() => { if (!IsDisposed) Bounds = Clamp(new Rectangle(Left, Top, Width, Math.Max(1, (int)Math.Round(Width * (double)h / w)))); });   // proporzioni della webcam
            }
            var d = _bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            try { for (int y = 0; y < h; y++) Marshal.Copy(buf, y * w * 4, d.Scan0 + y * d.Stride, w * 4); }
            finally { _bmp.UnlockBits(d); }
        }, ref _counter);
        if (changed) Invalidate();
    }

    /// <summary>Ridimensionando si mantengono le proporzioni della webcam, restando dentro l'area condivisa.</summary>
    Rectangle KeepAspect(Rectangle rc, int edge)
    {
        double ar = _bmp != null ? _bmp.Width / (double)_bmp.Height : 16.0 / 9;
        bool vertical = edge == 3 || edge == 6;                 // bordo alto o basso: la larghezza segue l'altezza
        bool fixRight = edge == 1 || edge == 4 || edge == 7;    // si trascina il lato sinistro: il destro sta fermo
        bool fixBottom = edge == 3 || edge == 4 || edge == 5;   // si trascina il lato alto: il basso sta fermo
        int w = rc.Width, h = rc.Height;
        if (vertical) w = (int)Math.Round(h * ar); else h = (int)Math.Round(w / ar);
        int maxW = fixRight ? rc.Right - _src.Left : _src.Right - rc.Left;
        int maxH = fixBottom ? rc.Bottom - _src.Top : _src.Bottom - rc.Top;
        double k = Math.Min(1.0, Math.Min(maxW / (double)Math.Max(1, w), maxH / (double)Math.Max(1, h)));
        w = Math.Max(MinimumSize.Width, (int)(w * k)); h = Math.Max(1, (int)Math.Round(w / ar));
        int left = fixRight ? rc.Right - w : rc.Left;
        int top = fixBottom ? rc.Bottom - h : rc.Top;
        return new Rectangle(left, top, w, h);
    }

    Rectangle Clamp(Rectangle r)
    {
        int w = Math.Min(r.Width, _src.Width), h = Math.Min(r.Height, _src.Height);
        int x = Math.Clamp(r.X, _src.Left, _src.Right - w), y = Math.Clamp(r.Y, _src.Top, _src.Bottom - h);
        return new Rectangle(x, y, w, h);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Color.Black);
        if (_bmp != null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.DrawImage(_bmp, ClientRectangle);
        }
        else TextRenderer.DrawText(g, L("Webcam…"), Font, ClientRectangle, Color.Silver, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        using var pen = new Pen(Theme.Accent, 2f);
        g.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);   // il bordo serve solo a te per trovare il riquadro: nel video non c'è
        using var grip = new SolidBrush(Theme.Accent);
        g.FillRectangle(grip, Width - 14, Height - 14, 12, 12);   // maniglia
    }

    protected override void OnMove(EventArgs e) { base.OnMove(e); Publish(); }
    protected override void OnResize(EventArgs e) { base.OnResize(e); Publish(); }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case WM_NCHITTEST:
            {
                long l = m.LParam.ToInt64();
                var p = PointToClient(new Point((short)(l & 0xFFFF), (short)((l >> 16) & 0xFFFF)));
                bool left = p.X < Grip, right = p.X >= Width - Grip, top = p.Y < Grip, bottom = p.Y >= Height - Grip;
                m.Result = (IntPtr)(top && left ? 13 : top && right ? 14 : bottom && left ? 16 : bottom && right ? 17
                    : left ? 10 : right ? 11 : top ? 12 : bottom ? 15 : 2);   // bordi = ridimensiona, dentro = sposta (HTCAPTION)
                return;
            }
            case WM_MOVING:
            case WM_SIZING:
            {
                // il riquadro non può uscire dall'area condivisa
                var r = Marshal.PtrToStructure<RECT>(m.LParam);
                var rc = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                if (m.Msg == WM_MOVING)
                {
                    int x = Math.Clamp(rc.X, _src.Left, Math.Max(_src.Left, _src.Right - rc.Width));
                    int y = Math.Clamp(rc.Y, _src.Top, Math.Max(_src.Top, _src.Bottom - rc.Height));
                    rc = new Rectangle(x, y, rc.Width, rc.Height);
                }
                else
                {
                    rc = KeepAspect(rc, (int)m.WParam);
                }
                r.Left = rc.Left; r.Top = rc.Top; r.Right = rc.Right; r.Bottom = rc.Bottom;
                Marshal.StructureToPtr(r, m.LParam, false);
                m.Result = (IntPtr)1;
                return;
            }
        }
        base.WndProc(ref m);
    }

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _t.Dispose(); _bmp?.Dispose(); _streamer.InsetRect = RectangleF.Empty; }
        base.Dispose(disposing);
    }
}
