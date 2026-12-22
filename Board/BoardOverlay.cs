// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Concilium;

/// <summary>
/// Strato trasparente sopra lo schermo che stai condividendo: ci disegni sopra con la penna della lavagna.
/// Fa parte dello schermo: chi guarda la condivisione vede i tratti. In modalità «Usa il PC» i clic lo attraversano,
/// e anche in «Disegna» lascia passare i clic sulle zone indicate (la colonna degli strumenti, la barra della condivisione).
/// </summary>
sealed class BoardOverlay : Form
{
    readonly BoardSession _s;
    readonly BoardCanvas _tools;                 // da qui si leggono colore, spessore e gomma
    readonly Func<Rectangle?> _getRect;
    readonly Func<Rectangle[]> _passThrough;
    readonly List<Stroke> _strokes = new();
    readonly Dictionary<ulong, Stroke> _byId = new();
    readonly System.Windows.Forms.Timer _t = new() { Interval = 30 };
    readonly List<PointF> _pend = new();
    Rectangle _r;
    bool _dirty = true, _draw = true;
    ulong _cur;
    PointF _last;
    bool _shapeOn, _imgOp, _selShown;
    PointF _shapeA, _shapeB;
    long _lastRectCheck, _lastStyleCheck;
    readonly uint? _only;                        // chi guarda: lo strato mostra solo i suoi tratti (gli altri li vede già nel video)
    readonly Form? _owner;
    readonly Func<uint, string>? _nameOf;
    // puntatori di chi guarda e indica un punto dello schermo: chiave -> posizione nella lavagna e ultimo aggiornamento
    readonly Dictionary<uint, (PointF P, long At)> _ptrs = new();
    const int PointerLife = 2500;

    const int WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;

    public BoardOverlay(BoardSession s, BoardCanvas tools, Rectangle rect, Func<Rectangle?> getRect, Func<Rectangle[]> passThrough,
        uint? onlyAuthor = null, Form? owner = null, Func<uint, string>? nameOf = null)
    {
        _nameOf = nameOf;
        _s = s; _tools = tools; _getRect = getRect; _passThrough = passThrough; _r = rect; _only = onlyAuthor; _owner = owner;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = onlyAuthor == null;   // chi guarda sta sopra la sola finestra di Concilium
        Bounds = rect;
        Cursor = Cursors.Cross;
        Reload();
        _s.StrokeChanged += OnStroke;
        _s.Reset += OnReset;
        _s.ImagesChanged += OnImages;
        _s.Pointer += OnPointer;
        _t.Tick += (_, _) => Tick();
        _t.Start();
    }

    /// <summary>La barra di Windows (e ogni area riservata) resta fuori dallo strato: si vede e si può usare anche mentre si annota.</summary>
    void ClipTaskbar()
    {
        if (!IsHandleCreated) return;
        try
        {
            var wa = Screen.FromRectangle(_r).WorkingArea;
            var vis = Rectangle.Intersect(_r, wa);
            if (vis.Width < 50 || vis.Height < 50) { Region = null; return; }
            vis.Offset(-_r.X, -_r.Y);
            var old = Region;
            Region = new Region(vis);
            old?.Dispose();
        }
        catch { }
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyMode();
        ClipTaskbar();
        _dirty = true;
    }

    /// <summary>true = disegni sul PC; false = i clic passano al PC sotto.</summary>
    public bool DrawMode
    {
        get => _draw;
        set { _draw = value; ApplyMode(); _dirty = true; if (!value) EndStroke(); else Rearm(); }
    }

    /// <summary>Tornando a disegnare: stile, ordine delle finestre e immagine si riapplicano subito.</summary>
    void Rearm()
    {
        if (!IsHandleCreated) return;
        if (_only == null) SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        _lastRectCheck = 0;
        _dirty = false;
        Push();
    }

    void ApplyMode()
    {
        if (!IsHandleCreated) return;
        int ex = GetWindowLong(Handle, -20);
        ex = _draw ? ex & ~WS_EX_TRANSPARENT : ex | WS_EX_TRANSPARENT;
        SetWindowLong(Handle, -20, ex);
        SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020);   // applica il nuovo stile subito
    }

    // ---------------------------------------------------------------- stato dei tratti

    // immagini messe sulla lavagna: vanno disegnate anche qui, sotto i tratti (come sulla lavagna)
    List<BoardImage> _imgs = new();
    readonly Dictionary<ulong, Bitmap> _imgBmps = new();

    void ReloadImages()
    {
        var list = _s.SnapshotImages();
        var ids = list.Select(x => x.Id).ToHashSet();
        lock (_imgBmps)
        {
            foreach (var k in _imgBmps.Keys.Where(k => !ids.Contains(k)).ToList()) { _imgBmps[k].Dispose(); _imgBmps.Remove(k); }
            foreach (var im in list)
                if (!_imgBmps.ContainsKey(im.Id)) { var b = BoardCanvas.Decode(im.Data); if (b != null) _imgBmps[im.Id] = b; }
            _imgs = list;
        }
        _dirty = true;
    }

    void OnPointer(uint key, PointF p, bool on)
    {
        lock (_ptrs) { if (on) _ptrs[key] = (p, Environment.TickCount64); else _ptrs.Remove(key); }
        _dirty = true;
    }

    void OnImages() { if (IsHandleCreated && !IsDisposed) BeginInvoke(ReloadImages); }

    void Reload()
    {
        lock (_strokes)
        {
            _strokes.Clear(); _byId.Clear();
            foreach (var st in _s.Snapshot()) { _strokes.Add(st); _byId[st.Id] = st; }
        }
        ReloadImages();
        _dirty = true;
    }

    void OnReset() { if (IsHandleCreated && !IsDisposed) BeginInvoke(Reload); }

    void OnStroke(Stroke st)
    {
        ulong id = st.Id;
        if (IsHandleCreated && !IsDisposed) BeginInvoke(() =>
        {
            var c = _s.CopyStroke(id);
            if (c == null) return;
            lock (_strokes)
            {
                if (_byId.TryGetValue(id, out var old)) { int i = _strokes.IndexOf(old); if (i >= 0) _strokes[i] = c; }
                else _strokes.Add(c);
                _byId[id] = c;
            }
            _dirty = true;
        });
    }

    // ---------------------------------------------------------------- disegno e aggiornamento della finestra

    void Tick()
    {
        long now = Environment.TickCount64;
        if (now - _lastRectCheck > 250)
        {
            _lastRectCheck = now;
            var nr = _getRect();
            if (_only != null)   // chi guarda: lo strato sparisce se il video non si vede (scheda cambiata, finestra ridotta, zoom)
            {
                if (nr == null) { if (Visible) Hide(); return; }
                if (!Visible) { if (_owner != null) Show(_owner); else Show(); _dirty = true; }
            }
            if (nr is Rectangle r && r.Width > 50 && r.Height > 50 && r != _r) { _r = r; Bounds = r; _dirty = true; ClipTaskbar(); }
        }
        lock (_ptrs)
            foreach (var k in _ptrs.Where(x => now - x.Value.At > PointerLife).Select(x => x.Key).ToList()) { _ptrs.Remove(k); _dirty = true; }
        if (_draw && IsHandleCreated && now - _lastStyleCheck > 500)   // se per qualsiasi motivo i clic non arrivano più (stile «trasparente» rimasto), si ripristina
        {
            _lastStyleCheck = now;
            if ((GetWindowLong(Handle, -20) & WS_EX_TRANSPARENT) != 0) ApplyMode();
        }
        bool selNow = _tools.SelectMode && _tools.HasSelection;
        if (selNow != _selShown) { _selShown = selNow; _dirty = true; }   // cambiando strumento la selezione sparisce subito
        if (_pend.Count > 0 && _cur != 0 && _cur != ulong.MaxValue) { _s.AddPoints(_cur, _pend.ToArray()); _pend.Clear(); }
        if (_dirty && IsHandleCreated) { _dirty = false; Push(); }
    }

    /// <summary>Stessa corrispondenza che usa chi guarda: lo schermo sta nella lavagna 1600×900 mantenendo le proporzioni.</summary>
    (float K, float Ox, float Oy) Map()
    {
        float k = Math.Min(BoardSession.BoardW / (float)_r.Width, BoardSession.BoardH / (float)_r.Height);
        return (k, (BoardSession.BoardW - _r.Width * k) / 2, (BoardSession.BoardH - _r.Height * k) / 2);
    }

    /// <summary>I puntatori di chi guarda: un cerchio colorato con il nome accanto, in pixel dello schermo (non scalati come i tratti).</summary>
    void DrawPointers(Graphics g)
    {
        List<KeyValuePair<uint, (PointF P, long At)>> list;
        lock (_ptrs) list = _ptrs.ToList();
        if (list.Count == 0) return;
        g.ResetTransform();
        var (k, ox, oy) = Map();
        float u = Math.Max(1f, DeviceDpi / 96f);
        using var font = new Font("Segoe UI", 10f * u * 0.75f, FontStyle.Bold, GraphicsUnit.Pixel);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        foreach (var kv in list)
        {
            float x = (kv.Value.P.X - ox) / k, y = (kv.Value.P.Y - oy) / k;
            var col = PointerColors[(int)(kv.Key % (uint)PointerColors.Length)];
            string name = _nameOf?.Invoke(kv.Key) ?? "";
            if (name.Length == 0) name = L("Qualcuno");
            if (name.Length > 24) name = name[..24] + "…";
            float r = 9 * u;
            using (var halo = new SolidBrush(Color.FromArgb(70, col))) g.FillEllipse(halo, x - r * 1.8f, y - r * 1.8f, r * 3.6f, r * 3.6f);
            using (var br = new SolidBrush(col)) g.FillEllipse(br, x - r, y - r, r * 2, r * 2);
            using (var pen = new Pen(Color.White, 2f * u)) g.DrawEllipse(pen, x - r, y - r, r * 2, r * 2);
            var sz = g.MeasureString(name, font);
            var box = new RectangleF(x + r * 1.4f, y - sz.Height / 2 - 2 * u, sz.Width + 12 * u, sz.Height + 4 * u);
            if (box.Right > _r.Width) box.X = x - r * 1.4f - box.Width;   // vicino al bordo destro il nome va a sinistra
            using (var path = RoundRect(box, 6 * u)) { using (var bb = new SolidBrush(col)) g.FillPath(bb, path); }
            using (var tb = new SolidBrush(Color.White)) g.DrawString(name, font, tb, box.X + 6 * u, box.Y + 2 * u);
        }
    }

    static readonly Color[] PointerColors =
    {
        Color.FromArgb(0xE5, 0x39, 0x35), Color.FromArgb(0x1E, 0x88, 0xE5), Color.FromArgb(0x43, 0xA0, 0x47), Color.FromArgb(0x8E, 0x24, 0xAA),
        Color.FromArgb(0xF4, 0x51, 0x1E), Color.FromArgb(0x00, 0x89, 0x7B)
    };

    static GraphicsPath RoundRect(RectangleF r, float rad)
    {
        float d = rad * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    void Push()
    {
        int w = _r.Width, h = _r.Height;
        if (w < 2 || h < 2) return;
        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(_draw ? Color.FromArgb(1, 0, 0, 0) : Color.Transparent);   // quasi invisibile, ma riceve il mouse
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var (k, ox, oy) = Map();
            g.ScaleTransform(1 / k, 1 / k);
            g.TranslateTransform(-ox, -oy);
            lock (_imgBmps)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                var op = _tools.OpImage;
                foreach (var im0 in _imgs)
                {
                    var im = op != null && op.Id == im0.Id ? op : im0;
                    if (_only != null && im.Author != _only) continue;
                    if (!_imgBmps.TryGetValue(im.Id, out var ib)) continue;
                    var gs = g.Save();
                    g.TranslateTransform(im.X, im.Y);
                    g.RotateTransform(im.Rot);
                    g.DrawImage(ib, -im.W / 2, -im.H / 2, im.W, im.H);
                    g.Restore(gs);
                }
            }
            if (_tools.SelectMode) _tools.DrawSelection(g, new RectangleF(0, 0, BoardSession.BoardW, BoardSession.BoardH));
            List<Stroke> copy;
            lock (_strokes) copy = _strokes.ToList();
            foreach (var st in copy)
            {
                if (st.Pts.Count == 0 || (_only != null && st.Author != _only)) continue;
                var col = Color.FromArgb(st.Argb);
                if (st.Pts.Count == 1)
                {
                    using var br = new SolidBrush(col);
                    var p = st.Pts[0];
                    g.FillEllipse(br, p.X - st.Width / 2, p.Y - st.Width / 2, st.Width, st.Width);
                }
                else
                {
                    using var pen = new Pen(col, st.Width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                    g.DrawLines(pen, st.Pts.ToArray());
                }
            }
            if (_shapeOn)   // anteprima della figura che stai trascinando
            {
                var sp = Shapes.Build(_tools.Shape, _shapeA, _shapeB, _tools.PenWidth);
                if (sp.Count >= 2)
                {
                    using var pen = new Pen(Color.FromArgb(_tools.PenArgb), _tools.PenWidth) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                    g.DrawLines(pen, sp.ToArray());
                }
            }
            DrawPointers(g);
        }

        IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), hb = bmp.GetHbitmap(Color.FromArgb(0)), old = SelectObject(mem, hb);
        try
        {
            var size = new SIZE { cx = w, cy = h };
            var src = new POINT();
            var dst = new POINT { x = _r.X, y = _r.Y };
            var bf = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
            UpdateLayeredWindow(Handle, screen, ref dst, ref size, mem, ref src, 0, ref bf, 2);
        }
        finally
        {
            SelectObject(mem, old);
            DeleteObject(hb);
            DeleteDC(mem);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    // ---------------------------------------------------------------- icone sempre utilizzabili

    /// <summary>Sulla colonna degli strumenti e sulla barra della condivisione lo strato è «trasparente» al mouse:
    /// i loro tasti funzionano anche con una penna in mano, qualunque sia l'ordine delle finestre.</summary>
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0084 && _draw)   // WM_NCHITTEST
        {
            long l = m.LParam.ToInt64();
            var pt = new Point((short)(l & 0xFFFF), (short)((l >> 16) & 0xFFFF));
            foreach (var r in _passThrough())
                if (r.Contains(pt)) { m.Result = new IntPtr(-1); return; }   // HTTRANSPARENT
        }
        base.WndProc(ref m);
    }

    // ---------------------------------------------------------------- mouse

    PointF ToBoard(Point p)
    {
        var (k, ox, oy) = Map();
        return new PointF(p.X * k + ox, p.Y * k + oy);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        if (_draw && !Capture) { _cur = 0; _pend.Clear(); _shapeOn = false; _imgOp = false; }   // niente di rimasto a metà da una uscita precedente
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && (_cur != 0 || _shapeOn || _imgOp)) { EndStroke(); if (_imgOp) { _imgOp = false; _tools.ImageUp(); } }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !_draw || !_s.CanWrite) return;
        var p = ToBoard(e.Location);
        _last = p;
        if (_tools.SelectMode)
        {
            _dirty = true;
            if (_tools.ImageDown(p, 1f)) { _imgOp = true; Capture = true; }
            return;
        }
        if (_tools.Eraser) { EraseAt(p); _cur = ulong.MaxValue; Capture = true; return; }
        if (_tools.Shape != ShapeKind.Free) { _shapeOn = true; _shapeA = _shapeB = p; Capture = true; _dirty = true; return; }
        _cur = _s.BeginStroke(_tools.PenArgb, _tools.PenWidth, p);
        Capture = _cur != 0;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_imgOp) { if ((e.Button & MouseButtons.Left) != 0) { _tools.ImageMove(ToBoard(e.Location)); _dirty = true; } return; }
        if (_shapeOn && (e.Button & MouseButtons.Left) != 0) { _shapeB = ToBoard(e.Location); _dirty = true; return; }
        if (_cur == 0 || (e.Button & MouseButtons.Left) == 0) return;
        var p = ToBoard(e.Location);
        float dx = p.X - _last.X, dy = p.Y - _last.Y;
        if (dx * dx + dy * dy < 1.5f * 1.5f) return;
        _last = p;
        if (_cur == ulong.MaxValue) EraseAt(p); else _pend.Add(p);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_imgOp) { _imgOp = false; _tools.ImageUp(); Capture = false; ReloadImages(); return; }
        if (_shapeOn) { _shapeB = ToBoard(e.Location); CommitShape(); }
        EndStroke();
    }

    void CommitShape()
    {
        _shapeOn = false;
        Capture = false;
        _dirty = true;
        if (Shapes.TooSmall(_shapeA, _shapeB) || !_s.CanWrite) return;
        var pts = Shapes.Build(_tools.Shape, _shapeA, _shapeB, _tools.PenWidth);
        if (pts.Count < 2) return;
        ulong id = _s.BeginStroke(_tools.PenArgb, _tools.PenWidth, pts[0]);
        if (id == 0) return;
        _s.AddPoints(id, pts.Skip(1).ToList());
        _s.EndStroke(id);
    }

    void EndStroke()
    {
        if (_shapeOn) { _shapeOn = false; Capture = false; _dirty = true; }
        if (_cur == 0) return;
        if (_cur != ulong.MaxValue)
        {
            if (_pend.Count > 0) { _s.AddPoints(_cur, _pend.ToArray()); _pend.Clear(); }
            _s.EndStroke(_cur);
        }
        _cur = 0;
        Capture = false;
    }

    void EraseAt(PointF p)
    {
        Stroke? hit = null;
        lock (_strokes)
            for (int i = _strokes.Count - 1; i >= 0; i--)
                if (BoardCanvas.Hit(_strokes[i], p, _strokes[i].Width / 2 + 8)) { hit = _strokes[i]; break; }
        if (hit != null) _s.Remove(hit.Id);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _t.Dispose();
            _s.StrokeChanged -= OnStroke;
            _s.Reset -= OnReset;
            _s.ImagesChanged -= OnImages;
            _s.Pointer -= OnPointer;
            foreach (var b in _imgBmps.Values) b.Dispose();
            _imgBmps.Clear();
        }
        base.Dispose(disposing);
    }

    // ---------------------------------------------------------------- Win32

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
}
