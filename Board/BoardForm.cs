// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Drawing.Drawing2D;

namespace Concilium;

/// <summary>Permessi della lavagna, decisi da chi l'ha avviata. Di default tutti possono vedere e scrivere; si può togliere a chi si vuole.</summary>
sealed class BoardPerms
{
    readonly object _lock = new();
    readonly HashSet<uint> _noRead = new(), _noWrite = new();

    public bool CanRead(uint k) { lock (_lock) return !_noRead.Contains(k); }
    public bool CanWrite(uint k) { lock (_lock) return !_noRead.Contains(k) && !_noWrite.Contains(k); }

    public void Set(uint k, bool read, bool write)
    {
        lock (_lock)
        {
            if (read) _noRead.Remove(k); else _noRead.Add(k);
            if (write) _noWrite.Remove(k); else _noWrite.Add(k);
        }
    }
}

/// <summary>La superficie di disegno: sfondo, tratti di tutti, e il tuo pennello.</summary>
sealed class BoardCanvas : Control
{
    readonly BoardSession _s;
    readonly List<Stroke> _strokes = new();
    readonly Dictionary<ulong, Stroke> _byId = new();
    Bitmap? _bg, _layer;
    bool _bgDirty = true, _layerDirty = true;
    readonly System.Windows.Forms.Timer _flush = new() { Interval = 30 };
    readonly List<PointF> _pend = new();
    ulong _cur;
    PointF _last;
    string? _msg;

    // immagini
    List<BoardImage> _images = new();
    readonly Dictionary<ulong, Bitmap> _imgBmps = new();
    public bool SelectMode;
    ulong _selImg;
    enum Op { None, Move, Resize, Rotate }
    Op _op;
    BoardImage? _opImg;
    PointF _opStart;
    float _opX, _opY, _opW, _opH;
    bool _imgDirty;
    public event Action? SelectionChanged;
    public bool HasSelection => _selImg != 0;
    long _msgUntil;
    bool _flashing;

    public bool Eraser;
    public ShapeKind Shape;
    bool _shapeOn;
    PointF _shapeA, _shapeB;
    public int PenArgb = unchecked((int)0xFF1B1D23);
    public float PenWidth = 4;

    public BoardCanvas(BoardSession s)
    {
        _s = s;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Cross;
        _flush.Tick += (_, _) =>
        {
            Flush();
            SendImage();
            if (_msgUntil != 0 && Environment.TickCount64 > _msgUntil) { _msg = null; _msgUntil = 0; _flashing = false; Invalidate(); }
        };
        _flush.Start();
        LoadAll();
    }

    // ---------------------------------------------------------------- stato

    public void LoadAll()
    {
        _strokes.Clear();
        _byId.Clear();
        foreach (var st in _s.Snapshot()) { _strokes.Add(st); _byId[st.Id] = st; }
        _bgDirty = _layerDirty = true;
        LoadImages();
        Invalidate();
    }

    internal static Bitmap? Decode(byte[] d)
    {
        try
        {
            using var ms = new MemoryStream(d);
            using var img = Image.FromStream(ms);
            if ((long)img.Width * img.Height > 40_000_000) return null;   // difesa da immagini enormi
            return new Bitmap(img);
        }
        catch { return null; }
    }

    /// <summary>Rilegge le immagini dalla lavagna (decodifica solo quelle nuove).</summary>
    public void LoadImages()
    {
        var list = _s.SnapshotImages();
        if (_opImg != null)   // se la sto trascinando io, tengo la mia copia
        {
            int i = list.FindIndex(x => x.Id == _opImg.Id);
            if (i >= 0) list[i] = _opImg;
        }
        _images = list;
        var ids = list.Select(x => x.Id).ToHashSet();
        foreach (var k in _imgBmps.Keys.Where(k => !ids.Contains(k)).ToList()) { _imgBmps[k].Dispose(); _imgBmps.Remove(k); }
        foreach (var im in list)
            if (!_imgBmps.ContainsKey(im.Id)) { var b = Decode(im.Data); if (b != null) _imgBmps[im.Id] = b; }
        if (_selImg != 0 && !ids.Contains(_selImg)) { _selImg = 0; SelectionChanged?.Invoke(); }
        Invalidate();
    }

    /// <summary>Mette un'immagine (già ridimensionata e codificata) al centro della lavagna e la seleziona.</summary>
    public void PlaceImage(byte[] data, int pw, int ph)
    {
        float k = Math.Min(640f / pw, 400f / ph);
        int n = _images.Count % 6;
        ulong id = _s.AddImage(data, 800 + n * 24, 450 + n * 24, pw * k, ph * k);
        if (id == 0) { Notify(L("Non riesco ad aggiungere l'immagine (troppe o troppo pesanti, o non hai il permesso)"), 3500, true); return; }
        _selImg = id;
        SelectionChanged?.Invoke();
    }

    public void DeleteSelected()
    {
        if (_selImg == 0) return;
        _s.RemoveImage(_selImg);
        _selImg = 0;
        SelectionChanged?.Invoke();
        LoadImages();
    }

    // ---- geometria delle immagini (coordinate della lavagna)
    static PointF Rot(float x, float y, float deg)
    {
        double a = deg * Math.PI / 180;
        return new PointF((float)(x * Math.Cos(a) - y * Math.Sin(a)), (float)(x * Math.Sin(a) + y * Math.Cos(a)));
    }
    static PointF ImgToBoard(BoardImage im, float lx, float ly) { var p = Rot(lx, ly, im.Rot); return new PointF(im.X + p.X, im.Y + p.Y); }
    static PointF BoardToImg(BoardImage im, PointF b) => Rot(b.X - im.X, b.Y - im.Y, -im.Rot);
    static float Dist(PointF a, PointF b) => (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    float? _extScale;   // usato dallo strato sullo schermo, dove la tela è nascosta
    float Scale() => _extScale ?? BoardRect().Width / BoardSession.BoardW;
    public BoardImage? OpImage => _opImg;
    public bool ImageOpActive => _op != Op.None;
    /// <summary>Muovi immagine dallo strato sullo schermo (p in coordinate lavagna, scale = pixel dello schermo per unità lavagna).</summary>
    public bool ImageDown(PointF p, float scale) { _extScale = scale; bool r = StartImageOp(p); if (r) _ext = true; return r; }
    public void ImageMove(PointF p) => ContinueImageOp(p);
    public void ImageUp() { EndImageOp(); _ext = false; _extScale = null; }
    bool _ext;

    void DrawImages(Graphics g, RectangleF r)
    {
        float s = r.Width / BoardSession.BoardW;
        g.SetClip(r);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        foreach (var im in _images)
        {
            if (!_imgBmps.TryGetValue(im.Id, out var bmp)) continue;
            var st = g.Save();
            g.TranslateTransform(r.X + im.X * s, r.Y + im.Y * s);
            g.RotateTransform(im.Rot);
            g.DrawImage(bmp, -im.W * s / 2, -im.H * s / 2, im.W * s, im.H * s);
            g.Restore(st);
        }
        g.ResetClip();
    }

    public void DrawSelection(Graphics g, RectangleF r)
    {
        var im = _images.FirstOrDefault(x => x.Id == _selImg);
        if (im == null) return;
        float s = r.Width / BoardSession.BoardW;
        PointF Scr(PointF b) => new(r.X + b.X * s, r.Y + b.Y * s);
        var c = new[] { Scr(ImgToBoard(im, -im.W / 2, -im.H / 2)), Scr(ImgToBoard(im, im.W / 2, -im.H / 2)), Scr(ImgToBoard(im, im.W / 2, im.H / 2)), Scr(ImgToBoard(im, -im.W / 2, im.H / 2)) };
        var top = Scr(ImgToBoard(im, 0, -im.H / 2));
        var rh = Scr(ImgToBoard(im, 0, -im.H / 2 - 30 / s));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(Theme.Accent, 2f);
        g.DrawPolygon(pen, c);
        g.DrawLine(pen, top, rh);
        using var fill = new SolidBrush(Color.White);
        foreach (var p in c) { g.FillRectangle(fill, p.X - 5, p.Y - 5, 10, 10); g.DrawRectangle(pen, p.X - 5, p.Y - 5, 10, 10); }
        g.FillEllipse(fill, rh.X - 6, rh.Y - 6, 12, 12);
        g.DrawEllipse(pen, rh.X - 6, rh.Y - 6, 12, 12);
    }

    bool StartImageOp(PointF p)
    {
        float s = Scale();
        if (s <= 0) return false;
        var sel = _images.FirstOrDefault(x => x.Id == _selImg);
        if (sel != null)
        {
            if (Dist(p, ImgToBoard(sel, 0, -sel.H / 2 - 30 / s)) <= 12 / s) return Begin(sel, Op.Rotate, p);
            foreach (var (sx, sy) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                if (Dist(p, ImgToBoard(sel, sx * sel.W / 2, sy * sel.H / 2)) <= 12 / s) return Begin(sel, Op.Resize, p);
        }
        for (int i = _images.Count - 1; i >= 0; i--)
        {
            var im = _images[i];
            var l = BoardToImg(im, p);
            if (Math.Abs(l.X) <= im.W / 2 && Math.Abs(l.Y) <= im.H / 2)
            {
                if (_selImg != im.Id) { _selImg = im.Id; SelectionChanged?.Invoke(); }
                return Begin(im, Op.Move, p);
            }
        }
        if (_selImg != 0) { _selImg = 0; SelectionChanged?.Invoke(); Invalidate(); }
        return false;
    }

    bool Begin(BoardImage im, Op op, PointF p)
    {
        _op = op; _opImg = im; _opStart = p;
        _opX = im.X; _opY = im.Y; _opW = im.W; _opH = im.H;
        if (!_ext) Capture = true;
        Invalidate();
        return true;
    }

    void ContinueImageOp(PointF p)
    {
        var im = _opImg;
        if (im == null) return;
        switch (_op)
        {
            case Op.Move:
                im.X = _opX + (p.X - _opStart.X);
                im.Y = _opY + (p.Y - _opStart.Y);
                break;
            case Op.Resize:
            {
                var l = Rot(p.X - im.X, p.Y - im.Y, -im.Rot);
                float f = (Math.Abs(l.X) / (_opW / 2) + Math.Abs(l.Y) / (_opH / 2)) / 2;
                float w = Math.Clamp(_opW * f, 20f, 3000f);
                im.H = _opH * (w / _opW);
                im.W = w;
                break;
            }
            case Op.Rotate:
            {
                double a = Math.Atan2(p.Y - im.Y, p.X - im.X) * 180 / Math.PI + 90;
                float rot = (float)(((a % 360) + 360) % 360);
                float snap = (float)Math.Round(rot / 15) * 15;
                im.Rot = Math.Abs(snap - rot) < 4 ? snap % 360 : rot;
                break;
            }
        }
        _imgDirty = true;
        Invalidate();
    }

    void EndImageOp()
    {
        if (_opImg == null) return;
        SendImage();
        _op = Op.None;
        _opImg = null;
        if (!_ext) Capture = false;
    }

    void SendImage()
    {
        if (_opImg == null || !_imgDirty) return;
        _imgDirty = false;
        _s.SetImage(_opImg.Id, _opImg.X, _opImg.Y, _opImg.W, _opImg.H, _opImg.Rot);
    }

    /// <summary>Avviso temporaneo sopra la lavagna.</summary>
    public void Notify(string text, int ms, bool warning = false)
    {
        _msg = text;
        _flashing = warning;
        _msgUntil = Environment.TickCount64 + ms;
        Invalidate();
    }

    public void BackgroundChanged() { _bgDirty = true; Invalidate(); }

    public void StrokeUpdated(ulong id)
    {
        var c = _s.CopyStroke(id);
        if (c == null) return;
        if (_byId.TryGetValue(id, out var old))
        {
            int i = _strokes.IndexOf(old);
            if (i >= 0) _strokes[i] = c;
        }
        else _strokes.Add(c);
        _byId[id] = c;
        if (c.Done && old != null && !old.Done || c.Done && old == null)
            AppendToLayer(c);
        Invalidate();
    }

    void AppendToLayer(Stroke st)
    {
        if (_layer == null || _layerDirty) return;
        var r = BoardRect();
        if (r.Width < 1) { _layerDirty = true; return; }   // ridotta a icona: il livello si ridisegna al ripristino
        using var g = Graphics.FromImage(_layer);
        Prepare(g, r.Width / BoardSession.BoardW);
        DrawStroke(g, st);
    }

    // ---------------------------------------------------------------- geometria

    RectangleF BoardRect()
    {
        float s = Math.Min(ClientSize.Width / (float)BoardSession.BoardW, ClientSize.Height / (float)BoardSession.BoardH);
        float w = BoardSession.BoardW * s, h = BoardSession.BoardH * s;
        return new RectangleF((ClientSize.Width - w) / 2, (ClientSize.Height - h) / 2, w, h);
    }

    PointF ToBoard(Point p)
    {
        var r = BoardRect();
        float s = r.Width / BoardSession.BoardW;
        return s <= 0 ? PointF.Empty : new PointF((p.X - r.X) / s, (p.Y - r.Y) / s);
    }

    // ---------------------------------------------------------------- disegno

    static void Prepare(Graphics g, float scale)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ResetTransform();
        scale = Math.Max(scale, 0.001f);   // finestra ridotta a icona: dimensione 0 → ScaleTransform solleverebbe «Parameter is not valid»
        g.ScaleTransform(scale, scale);
    }

    static void DrawStroke(Graphics g, Stroke st)
    {
        if (st.Pts.Count == 0) return;
        var col = Color.FromArgb(st.Argb);
        if (st.Pts.Count == 1)
        {
            using var br = new SolidBrush(col);
            var p = st.Pts[0];
            g.FillEllipse(br, p.X - st.Width / 2, p.Y - st.Width / 2, st.Width, st.Width);
            return;
        }
        using var pen = new Pen(col, st.Width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(pen, st.Pts.ToArray());
    }

    void DrawBackground(Graphics g, Color? under = null)
    {
        var (kind, argb, alpha) = _s.Background;
        g.Clear(under ?? Theme.Bg);
        var col = Color.FromArgb(argb);
        using (var br = new SolidBrush(Color.FromArgb(alpha * 255 / 100, col))) g.FillRectangle(br, 0, 0, BoardSession.BoardW, BoardSession.BoardH);
        if (kind == 0) return;

        // linee: colore opaco ottenuto avvicinando lo sfondo al suo contrasto (così non si scuriscono dove si sovrappongono)
        double lum = (0.299 * col.R + 0.587 * col.G + 0.114 * col.B) / 255.0;
        var contrast = lum > 0.5 ? Color.Black : Color.White;
        const double k = 0.22;
        var line = Color.FromArgb((int)(col.R + (contrast.R - col.R) * k), (int)(col.G + (contrast.G - col.G) * k), (int)(col.B + (contrast.B - col.B) * k));
        using var pen = new Pen(line, 1.2f);
        const int step = 40;
        if (kind == 1)
            for (int y = step; y < BoardSession.BoardH; y += step) g.DrawLine(pen, 0, y, BoardSession.BoardW, y);
        else if (kind == 2)
        {
            for (int y = step; y < BoardSession.BoardH; y += step) g.DrawLine(pen, 0, y, BoardSession.BoardW, y);
            for (int x = step; x < BoardSession.BoardW; x += step) g.DrawLine(pen, x, 0, x, BoardSession.BoardH);
        }
        else
        {
            const float R = 30f;
            float w = (float)(Math.Sqrt(3) * R);
            var pts = new PointF[6];
            for (int r = -1; r * 1.5f * R < BoardSession.BoardH + R; r++)
                for (int c = -1; c * w < BoardSession.BoardW + w; c++)
                {
                    float cx = c * w + (r & 1) * w / 2, cy = r * 1.5f * R;
                    for (int i = 0; i < 6; i++)
                    {
                        double a = Math.PI / 180 * (60 * i - 30);
                        pts[i] = new PointF(cx + R * (float)Math.Cos(a), cy + R * (float)Math.Sin(a));
                    }
                    g.DrawPolygon(pen, pts);
                }
        }
    }

    /// <summary>Disegna tutta la lavagna (sfondo, immagini, tratti) a 1600 × 900, per salvarla come immagine. Sfondi trasparenti su bianco.</summary>
    public Bitmap RenderExport()
    {
        int W = BoardSession.BoardW, H = BoardSession.BoardH;
        var bmp = new Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using var g = Graphics.FromImage(bmp);
        Prepare(g, 1f);
        DrawBackground(g, Color.White);
        DrawImages(g, new RectangleF(0, 0, W, H));
        Prepare(g, 1f);
        foreach (var st in _strokes) DrawStroke(g, st);
        return bmp;
    }

    void EnsureCaches(RectangleF r)
    {
        int w = Math.Max(2, (int)Math.Round(r.Width)), h = Math.Max(2, (int)Math.Round(r.Height));
        if (_bg == null || _bg.Width != w || _bg.Height != h) { _bg?.Dispose(); _bg = new Bitmap(w, h); _bgDirty = true; }
        if (_layer == null || _layer.Width != w || _layer.Height != h) { _layer?.Dispose(); _layer = new Bitmap(w, h); _layerDirty = true; }
        float scale = w / (float)BoardSession.BoardW;
        if (_bgDirty)
        {
            using var g = Graphics.FromImage(_bg);
            Prepare(g, scale);
            DrawBackground(g);
            _bgDirty = false;
        }
        if (_layerDirty)
        {
            using var g = Graphics.FromImage(_layer);
            g.Clear(Color.Transparent);
            Prepare(g, scale);
            foreach (var st in _strokes) if (st.Done) DrawStroke(g, st);
            _layerDirty = false;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        var r = BoardRect();
        if (r.Width < 4 || r.Height < 4) return;
        EnsureCaches(r);
        g.DrawImageUnscaled(_bg!, (int)Math.Round(r.X), (int)Math.Round(r.Y));
        DrawImages(g, r);
        g.DrawImageUnscaled(_layer!, (int)Math.Round(r.X), (int)Math.Round(r.Y));

        // tratti in corso (di chiunque)
        g.SetClip(r);
        g.TranslateTransform(r.X, r.Y);
        float sc = Math.Max(r.Width / BoardSession.BoardW, 0.001f);
        g.ScaleTransform(sc, sc);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        foreach (var st in _strokes) if (!st.Done) DrawStroke(g, st);
        if (_shapeOn)   // anteprima della figura che stai trascinando
            DrawStroke(g, new Stroke { Argb = PenArgb, Width = PenWidth, Pts = Shapes.Build(Shape, _shapeA, _shapeB, PenWidth) });
        g.ResetTransform();
        g.ResetClip();
        if (SelectMode || _selImg != 0) DrawSelection(g, r);
        using var pen = new Pen(Theme.Border);
        g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);

        // avviso: sola lettura (sempre visibile) o messaggio temporaneo
        string? text = _msg ?? (_s.CanWrite ? null : L("Sola lettura: non hai il permesso di scrivere"));
        if (text != null)
        {
            bool warn = _flashing || _msg == null;
            using var f = new Font(Font.FontFamily, Font.Size + 1f, FontStyle.Bold);
            var sz = TextRenderer.MeasureText(g, text, f);
            var box = new Rectangle((Width - sz.Width - 28) / 2, 12, sz.Width + 28, sz.Height + 14);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = RoundRect(box, 10))
            using (var br = new SolidBrush(Color.FromArgb(warn ? 235 : 225, warn ? Theme.Danger : Theme.Accent)))
                g.FillPath(br, path);
            TextRenderer.DrawText(g, text, f, box, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    static GraphicsPath RoundRect(Rectangle r, int rad)
    {
        int d = rad * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    // ---------------------------------------------------------------- mouse

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (!_s.CanWrite)
        {
            Notify(L("Non hai il permesso di scrivere: chi ha avviato la lavagna può dartelo."), 2500, true);
            return;
        }
        Focus();
        var p = ToBoard(e.Location);
        if (SelectMode) { StartImageOp(p); return; }
        if (Eraser) { EraseAt(p); _last = p; Capture = true; _cur = ulong.MaxValue; return; }
        if (Shape != ShapeKind.Free) { _shapeOn = true; _shapeA = _shapeB = p; Capture = true; Invalidate(); return; }
        _cur = _s.BeginStroke(PenArgb, PenWidth, p);
        _last = p;
        Capture = _cur != 0;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_op != Op.None && (e.Button & MouseButtons.Left) != 0) { ContinueImageOp(ToBoard(e.Location)); return; }
        if (_shapeOn && (e.Button & MouseButtons.Left) != 0) { _shapeB = ToBoard(e.Location); Invalidate(); return; }
        if (_cur == 0 || (e.Button & MouseButtons.Left) == 0) return;
        var p = ToBoard(e.Location);
        float dx = p.X - _last.X, dy = p.Y - _last.Y;
        if (dx * dx + dy * dy < 1.5f * 1.5f) return;
        _last = p;
        if (_cur == ulong.MaxValue) EraseAt(p);
        else _pend.Add(p);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        EndImageOp();
        if (_shapeOn) { _shapeB = ToBoard(e.Location); CommitShape(); }
        EndStroke();
    }

    /// <summary>Rilascio del mouse: la figura viene inviata come un unico tratto.</summary>
    void CommitShape()
    {
        _shapeOn = false;
        Capture = false;
        Invalidate();
        if (Shapes.TooSmall(_shapeA, _shapeB) || !_s.CanWrite) return;
        var pts = Shapes.Build(Shape, _shapeA, _shapeB, PenWidth);
        if (pts.Count < 2) return;
        ulong id = _s.BeginStroke(PenArgb, PenWidth, pts[0]);
        if (id == 0) return;
        _s.AddPoints(id, pts.Skip(1).ToList());
        _s.EndStroke(id);
    }

    public void EndStroke()
    {
        if (_shapeOn) { _shapeOn = false; Capture = false; Invalidate(); }
        if (_cur == 0) return;
        Flush();
        if (_cur != ulong.MaxValue) _s.EndStroke(_cur);
        _cur = 0;
        Capture = false;
    }

    void Flush()
    {
        if (_pend.Count == 0) return;
        if (_cur != 0 && _cur != ulong.MaxValue) _s.AddPoints(_cur, _pend.ToArray());
        _pend.Clear();
    }

    /// <summary>Gomma: toglie il tratto toccato (quello più in alto).</summary>
    void EraseAt(PointF p)
    {
        for (int i = _strokes.Count - 1; i >= 0; i--)
        {
            var st = _strokes[i];
            float tol = st.Width / 2 + 8;
            if (Hit(st, p, tol)) { _s.Remove(st.Id); return; }
        }
    }

    internal static bool Hit(Stroke st, PointF p, float tol)
    {
        var pts = st.Pts;
        if (pts.Count == 1) return Dist2(p, pts[0], pts[0]) <= tol * tol;
        for (int i = 1; i < pts.Count; i++)
            if (Dist2(p, pts[i - 1], pts[i]) <= tol * tol) return true;
        return false;
    }

    static float Dist2(PointF p, PointF a, PointF b)
    {
        float dx = b.X - a.X, dy = b.Y - a.Y;
        float len2 = dx * dx + dy * dy;
        float t = len2 < 1e-6f ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2, 0, 1);
        float cx = a.X + t * dx - p.X, cy = a.Y + t * dy - p.Y;
        return cx * cx + cy * cy;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _flush.Dispose(); _bg?.Dispose(); _layer?.Dispose(); foreach (var b in _imgBmps.Values) b.Dispose(); }
        base.Dispose(disposing);
    }
}

/// <summary>La finestra della lavagna: strumenti, sfondo (solo per chi l'ha avviata) e permessi.</summary>
sealed class BoardForm : Form
{
    readonly BoardSession _s;
    readonly BoardPerms? _perms;
    readonly Func<List<(uint Key, string Name)>> _members;
    readonly Action _permsChanged;
    readonly Action _closeBoard;
    readonly ToolTip _tip = new() { ShowAlways = true, InitialDelay = 350, ReshowDelay = 100 };
    readonly bool _host;
    readonly BoardCanvas _canvas;
    readonly BoardToolset _kit;
    readonly FlowLayoutPanel _bar = new();
    readonly ToolIcon _bgColor;
    readonly SliderBar _bgTr = new() { Minimum = 0, Maximum = 100, Value = 0, SmallChange = 1, LargeChange = 5 };
    readonly Label _bgVal = new(), _status = new();
    readonly ComboBox _bgKind = new();
    readonly Panel _permPanel = new();
    readonly FlowLayoutPanel _permRows = new();
    readonly System.Windows.Forms.Timer _tick = new() { Interval = 1000 };
    string _permSig = "";
    int _lastColor = unchecked((int)0xFFFFFFFF);
    bool _loading = true, _reallyClose, _asking;

    public BoardForm(BoardSession s, BoardPerms? perms, string owner, Func<List<(uint Key, string Name)>> members, Action permsChanged, Action closeBoard)
    {
        _s = s; _perms = perms; _members = members; _permsChanged = permsChanged; _closeBoard = closeBoard;
        _host = s.IsHost;

        Text = _host ? L("Lavagna (tua)") : LF("Lavagna di {0}", owner);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = Loc.UiFont(9f);
        ClientSize = new Size(1040, 700);
        MinimumSize = new Size(620, 420);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;

        _canvas = new BoardCanvas(s) { Dock = DockStyle.Fill };

        // ---- barra degli strumenti: solo icone, il nome compare come suggerimento
        _bar.Dock = DockStyle.Top;
        _bar.AutoSize = true;
        _bar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _bar.WrapContents = true;
        _bar.Padding = new Padding(8, 5, 8, 5);
        _bar.Tag = "bar";

        _kit = new BoardToolset(s, _canvas, this, null, _tip, () => this);
        var save = Ico(Glyphs.Save, L("Salva…"));
        var saveMenu = new ContextMenuStrip();
        saveMenu.Items.Add(L("Come immagine (PNG)…"), null, (_, _) => SaveImage());
        saveMenu.Items.Add(L("Come lavagna da riaprire (.ccum)…"), null, (_, _) => SaveBoardFile());
        save.Click += (_, _) => saveMenu.Show(save, new Point(0, save.Height));
        _kit.Actions.Controls.Add(save);
        _bar.Controls.AddRange(new Control[] { _kit.Pens, new ToolSep(), _kit.Colors, new ToolSep(), _kit.Actions });

        // ---- solo per chi ha avviato la lavagna: sfondo, apri, svuota, permessi
        if (_host)
        {
            var bgBtn = Ico(Glyphs.Background, L("Sfondo"));
            _bgColor = Ico(Glyphs.Drop, L("Altro…"), caption: L("Altro…"));
            var bgFly = new Flyout(bgBtn, this);
            _bgKind.DropDownStyle = ComboBoxStyle.DropDownList;
            _bgKind.Width = 130;
            _bgKind.Margin = new Padding(2, 2, 2, 6);
            _bgKind.Items.AddRange(new object[] { L("Tinta unita"), L("Righe"), L("Quadretti"), L("Esagoni") });
            var presets = new List<Control>();
            foreach (int c in new[] { unchecked((int)0xFFFFFFFF), unchecked((int)0xFF1B1D23), unchecked((int)0xFFFFF6C8), unchecked((int)0xFFD9ECFF) })
            {
                var sw = new ToolIcon(0) { Swatch = Color.FromArgb(c) };
                sw.Click += (_, _) => ApplyBg(c);
                presets.Add(sw);
            }
            _bgColor.Click += (_, _) =>
            {
                bgFly.Dismiss();
                var (_, argb, _) = _s.Background;
                using var d = new ColorDialog { Color = Color.FromArgb(argb), FullOpen = true };
                if (d.ShowDialog(this) == DialogResult.OK) ApplyBg(d.Color.ToArgb() | unchecked((int)0xFF000000));
            };
            presets.Add(_bgColor);
            bgFly.AddRow(_bgKind);
            bgFly.AddRow(presets.ToArray());
            bgFly.AddRow(BoardToolset.RowLbl("Trasparenza sfondo", _kit.LabelWidth), _bgTr, BoardToolset.ValLbl(_bgVal));
            bgBtn.Click += (_, _) => bgFly.Toggle();
            _bgKind.SelectedIndexChanged += (_, _) => ApplyBg(null);
            _bgTr.Scroll += (_, _) => ApplyBg(null);

            var open = Ico(Glyphs.Open, L("Apri lavagna…"));
            open.Click += (_, _) => OpenBoardFile();
            var clear = Ico(Glyphs.Wipe, L("Svuota lavagna"), danger: true);
            clear.Click += (_, _) =>
            {
                if (Msg.Show(this, L("Cancellare tutto quello che c'è sulla lavagna, per tutti?"), "Concilium",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes) _s.Clear();
            };
            var perm = Ico(Glyphs.Users, L("Permessi…"));
            perm.Click += (_, _) => { _permPanel.Visible = !_permPanel.Visible; if (_permPanel.Visible) RebuildPerms(true); };
            _bar.Controls.AddRange(new Control[] { new ToolSep(), bgBtn, new ToolSep(), open, clear, perm });
            SyncBgControls();
        }
        else _bgColor = Ico(Glyphs.Drop, "");

        // ---- pannello dei permessi
        _permPanel.Dock = DockStyle.Right;
        _permPanel.Width = 250;
        _permPanel.Visible = false;
        _permPanel.Tag = "bar";
        var head = new Label { Text = L("Chi può vedere e scrivere"), Dock = DockStyle.Top, Height = 30, Padding = new Padding(8, 8, 0, 0) };
        _permRows.Dock = DockStyle.Fill;
        _permRows.FlowDirection = FlowDirection.TopDown;
        _permRows.WrapContents = false;
        _permRows.AutoScroll = true;
        _permRows.Tag = "bar";
        _permPanel.Controls.Add(_permRows);
        _permPanel.Controls.Add(head);

        _status.Dock = DockStyle.Bottom;
        _status.Height = 24;
        _status.Padding = new Padding(8, 4, 0, 0);
        _status.Tag = "muted";

        Controls.Add(_canvas);
        if (_host) Controls.Add(_permPanel);
        Controls.Add(_status);
        Controls.Add(_bar);

        // ---- eventi della lavagna (arrivano da altri thread)
        _s.StrokeChanged += st => Ui(() => _canvas.StrokeUpdated(st.Id));
        _s.ImagesChanged += () => Ui(() => _canvas.LoadImages());
        _s.Reset += () => Ui(() => { _canvas.LoadAll(); _canvas.BackgroundChanged(); SyncBgControls(); });
        _s.WriteChanged += () => Ui(() =>
        {
            _canvas.EndStroke();
            UpdateStatus();
            _canvas.Notify(_s.CanWrite ? L("Ora puoi disegnare sulla lavagna") : L("Il proprietario ti ha tolto il permesso di scrivere"), 3500, !_s.CanWrite);
            if (!_s.CanWrite) FlashWindow();
        });

        AllowDrop = true;
        DragEnter += (_, e) => e.Effect = BoardToolset.DropHasImage(e.Data) || DropHasBoard(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (_, e) =>
        {
            if (e.Data == null) return;
            if (DropHasBoard(e.Data) && e.Data.GetData(DataFormats.FileDrop) is string[] bf)
            {
                var f0 = bf.First(IsBoardFile);
                BeginInvoke(() => LoadBoardFile(f0));   // fuori dal trascinamento: la conferma non blocca Esplora risorse
                return;
            }
            _kit.Drop(e.Data);
        };
        KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.Z) { _s.UndoMine(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.V && ActiveControl is not TextBox && _kit.PasteImage()) { e.Handled = true; e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Delete && _canvas.HasSelection) { _canvas.DeleteSelected(); e.Handled = true; }
        };
        FormClosing += (_, e) =>
        {
            if (_reallyClose) return;
            if (e.CloseReason != CloseReason.UserClosing) { _reallyClose = true; _closeBoard(); return; }   // chiusura del programma o di Windows: senza domande
            if (!_host) { _reallyClose = true; _closeBoard(); return; }   // un partecipante, chiudendo, esce
            // chi ha aperto la lavagna: la X la chiude per tutti (ridotta a icona resta attiva). La domanda esce dopo, a chiusura annullata.
            e.Cancel = true;
            if (_asking) return;
            _asking = true;
            BeginInvoke(new Action(() =>
            {
                try
                {
                    if (Msg.Show(this, L("Chiudere la lavagna per tutti? Quello che c'è disegnato andrà perso."), "Concilium",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                    _reallyClose = true;
                    _closeBoard();
                }
                finally { _asking = false; }
            }));
        };
        _tick.Tick += (_, _) => { if (_host && _permPanel.Visible) RebuildPerms(false); UpdateStatus(); };
        _tick.Start();
        Disposed += (_, _) => { _tick.Dispose(); _tip.Dispose(); };

        UpdateStatus();
        _loading = false;
        Theme.Apply(this, false);
        Action themeH = () => { if (!IsDisposed) _bar.Invalidate(true); };
        Theme.Changed += themeH;
        Disposed += (_, _) => Theme.Changed -= themeH;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool FlashWindow(IntPtr h, bool invert);
    void FlashWindow() { try { if (!Focused && IsHandleCreated) FlashWindow(Handle, true); } catch { } }

    public void ForceClose() { if (IsDisposed) return; _reallyClose = true; Close(); }

    void Ui(Action a) { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); }

    ToolIcon Ico(int kind, string text, bool danger = false, string caption = "") => BoardToolset.Ico(_tip, kind, text, danger: danger, caption: caption);

    // ---------------------------------------------------------------- sfondo

    void ApplyBg(int? argb)
    {
        if (_loading || !_host) return;
        if (argb != null) _lastColor = argb.Value;
        _bgColor.Underline = Color.FromArgb(_lastColor);
        _bgVal.Text = _bgTr.Value + " %";
        _s.SetBackground(_bgKind.SelectedIndex, _lastColor, 100 - _bgTr.Value);
    }

    /// <summary>Allinea i comandi dello sfondo a quello della lavagna (all'avvio e quando si apre una lavagna da file).</summary>
    void SyncBgControls()
    {
        if (!_host) return;
        var (k, a, al) = _s.Background;
        bool was = _loading;
        _loading = true;
        _lastColor = a;
        _bgKind.SelectedIndex = Math.Clamp(k, 0, 3);
        _bgColor.Underline = Color.FromArgb(_lastColor);
        _bgTr.Value = 100 - al;
        _bgVal.Text = _bgTr.Value + " %";
        _loading = was;
    }

    // ---------------------------------------------------------------- salvataggio e apertura

    void SaveImage()
    {
        using var d = new SaveFileDialog { Title = L("Salva la lavagna come immagine"), Filter = L("Immagine PNG") + "|*.png", FileName = L("Lavagna") + " " + DateTime.Now.ToString("yyyy-MM-dd HH.mm") + ".png" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            using var bmp = _canvas.RenderExport();
            bmp.Save(d.FileName, System.Drawing.Imaging.ImageFormat.Png);
            _canvas.Notify(L("Immagine salvata"), 2000, false);
        }
        catch (Exception ex) { Msg.Show(this, LF("Non riesco a salvare l'immagine: {0}", ex.Message), "Concilium", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    void SaveBoardFile()
    {
        using var d = new SaveFileDialog { Title = L("Salva la lavagna"), Filter = L("Lavagna Concilium") + "|*.ccum", DefaultExt = "ccum", FileName = L("Lavagna") + " " + DateTime.Now.ToString("yyyy-MM-dd HH.mm") + ".ccum" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            File.WriteAllBytes(d.FileName, _s.ExportFile());
            _canvas.Notify(L("Lavagna salvata"), 2000, false);
        }
        catch (Exception ex) { Msg.Show(this, LF("Non riesco a salvare la lavagna: {0}", ex.Message), "Concilium", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    void OpenBoardFile()
    {
        using var d = new OpenFileDialog { Title = L("Apri una lavagna salvata"), Filter = L("Lavagna Concilium") + "|*.ccum|" + L("Tutti i file") + "|*.*" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        LoadBoardFile(d.FileName);
    }

    /// <summary>Sostituisce la lavagna (per tutti) con quella di un file salvato; solo chi l'ha avviata.</summary>
    void LoadBoardFile(string path)
    {
        if (Msg.Show(this, L("Sostituire quello che c'è ora sulla lavagna (per tutti) con la lavagna salvata?"), "Concilium",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        try
        {
            if (new FileInfo(path).Length > 80L * 1024 * 1024) { Msg.Show(this, L("Il file è troppo grande."), "Concilium"); return; }
            var err = _s.ImportFile(File.ReadAllBytes(path));
            if (err != null) Msg.Show(this, err, "Concilium", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else _canvas.Notify(L("Lavagna aperta"), 2000, false);
        }
        catch (Exception ex) { Msg.Show(this, LF("Non riesco ad aprire il file: {0}", ex.Message), "Concilium", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    static bool IsBoardFile(string f) => Path.GetExtension(f).Equals(".ccum", StringComparison.OrdinalIgnoreCase);
    bool DropHasBoard(IDataObject? d) => _host && d?.GetData(DataFormats.FileDrop) is string[] fs && fs.Any(IsBoardFile);

    // ---------------------------------------------------------------- permessi

    void RebuildPerms(bool force)
    {
        if (_perms == null) return;
        var list = _members();
        string sig = string.Join("|", list.Select(m => m.Key + ":" + m.Name));
        if (!force && sig == _permSig) return;
        _permSig = sig;
        _permRows.SuspendLayout();
        _permRows.Controls.Clear();
        foreach (var (key, name) in list)
        {
            var row = new Panel { Width = 226, Height = 54, Margin = new Padding(4, 2, 4, 2), Tag = "bar" };
            var lbl = new Label { Text = name, Left = 4, Top = 2, Width = 216, Height = 20, AutoEllipsis = true };
            var read = new CheckBox { Text = L("Vede"), Left = 4, Top = 26, Width = 80, Checked = _perms.CanRead(key) };
            var write = new CheckBox { Text = L("Scrive"), Left = 100, Top = 26, Width = 90, Checked = _perms.CanWrite(key), Enabled = read.Checked };
            uint k = key;
            read.CheckedChanged += (_, _) =>
            {
                write.Enabled = read.Checked;
                if (!read.Checked) write.Checked = false;
                _perms.Set(k, read.Checked, write.Checked);
                _permsChanged();
            };
            write.CheckedChanged += (_, _) => { _perms.Set(k, read.Checked, write.Checked); _permsChanged(); };
            row.Controls.AddRange(new Control[] { lbl, read, write });
            _permRows.Controls.Add(row);
        }
        _permRows.ResumeLayout();
        Theme.Apply(this, false);
    }

    void UpdateStatus()
    {
        _status.Text = _host
            ? LF("Lavagna tua · {0} · «Permessi…» per decidere chi vede e chi scrive", LN("{0} tratto", "{0} tratti", _s.StrokeCount))
            : _s.CanWrite ? L("Puoi disegnare · Ctrl+Z annulla il tuo ultimo tratto") : L("Sola lettura: chi ha avviato la lavagna non ti ha dato il permesso di scrivere");
        _canvas.Cursor = _s.CanWrite ? Cursors.Cross : Cursors.Default;
    }
}
