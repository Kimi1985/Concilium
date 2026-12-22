// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Drawing.Drawing2D;

namespace Concilium;

/// <summary>Strato disegnato dentro l'area video della scheda di visione (niente finestre sopra lo schermo).</summary>
interface IVideoLayer
{
    bool Active { get; }
    /// <summary>Il cursore da mostrare sul video mentre lo strato è attivo.</summary>
    Cursor Cur { get; }
    /// <summary>Disegna sopra il video; dest = dove sta l'immagine nel controllo.</summary>
    void Paint(Graphics g, RectangleF dest);
    /// <summary>true = il clic è stato gestito (non sposta più l'immagine).</summary>
    bool MouseDown(Point p, RectangleF dest, MouseButtons b);
    void MouseMove(Point p, RectangleF dest, MouseButtons b);
    void MouseUp(Point p, RectangleF dest, MouseButtons b);
    void MouseLeave();
}

/// <summary>
/// Annotazioni di chi guarda una condivisione schermo: gli strumenti stanno in una barra in alto nella scheda (come nella lavagna)
/// e si disegna direttamente sul video. Tratti e immagini vanno a chi condivide, che li vede sul suo schermo e quindi li mostra a tutti.
/// Il pulsante «Puntatore» mostra a tutti, con il tuo nome, il punto che stai indicando col mouse.
/// </summary>
sealed class ViewerNotes : IVideoLayer, IDisposable
{
    readonly BoardSession _s;
    readonly uint _self;
    readonly VideoPanel _video;
    readonly BoardCanvas _canvas;                     // non si vede: tiene penna, colore, figure e immagini
    readonly BoardToolset _kit;
    readonly ToolTip _tip = new() { ShowAlways = true, InitialDelay = 350, ReshowDelay = 100 };
    readonly ToolIcon _pointer;
    readonly System.Windows.Forms.Timer _t = new() { Interval = 30 };
    readonly List<Stroke> _strokes = new();
    readonly Dictionary<ulong, Stroke> _byId = new();
    readonly List<PointF> _pend = new();
    List<BoardImage> _imgs = new();
    readonly Dictionary<ulong, Bitmap> _imgBmps = new();
    ulong _cur;
    PointF _last, _shapeA, _shapeB;
    bool _shapeOn, _imgOp, _dirty = true, _disposed, _enabled = true, _ptrSent;
    long _lastPtr;

    /// <summary>La barra degli strumenti, da mettere in alto nella scheda.</summary>
    public readonly FlowLayoutPanel Bar = new();
    public event Action? Ended;

    public ViewerNotes(BoardSession s, uint self, VideoPanel video, Form host)
    {
        _s = s; _self = self; _video = video;
        _canvas = new BoardCanvas(s);
        _kit = new BoardToolset(s, _canvas, host, null, _tip, () => host);

        Bar.Dock = DockStyle.Top;
        Bar.AutoSize = true;
        Bar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Bar.WrapContents = true;
        Bar.Padding = new Padding(8, 5, 8, 5);
        Bar.Tag = "bar";

        _pointer = BoardToolset.Ico(_tip, Glyphs.Cursor, L("Mostra a tutti dove indichi, con il tuo nome"), toggle: true, caption: L("Puntatore"));
        _pointer.CheckedChanged += (_, _) => SyncMode();
        var end = BoardToolset.Ico(_tip, Glyphs.Stop, L("Fine annotazione"), danger: true);
        end.Click += (_, _) => Ended?.Invoke();
        Bar.Controls.AddRange(new Control[]
        {
            _kit.Pens, new ToolSep(), _kit.Colors, new ToolSep(), _kit.Actions, new ToolSep(),
            BoardToolset.Group(_pointer), new ToolSep(), BoardToolset.Group(end)
        });

        _s.StrokeChanged += OnStroke;
        _s.Reset += OnReset;
        _s.ImagesChanged += OnImages;
        _s.WriteChanged += OnWriteChanged;
        _s.Closed += OnClosed;
        Reload();
        _t.Tick += (_, _) => Tick();
        _t.Start();
        SyncCursor();
    }

    /// <summary>Con il controllo remoto acceso mouse e tastiera vanno al PC di chi condivide: le annotazioni si fermano.</summary>
    public bool Enabled
    {
        get => _enabled;
        set { if (_enabled == value) return; _enabled = value; if (!value) { EndStroke(); StopPointer(); } SyncCursor(); _video.Invalidate(); }
    }

    public bool Active => _enabled && !_disposed && _s.CanWrite;

    public Cursor Cur => _pointer.Checked ? Cursors.Hand : Cursors.Cross;

    void SyncCursor() { if (!_video.Remote) _video.Cursor = Active ? Cur : Cursors.Default; }

    /// <summary>Puntatore e disegno si escludono: con il puntatore acceso gli strumenti sono spenti e il mouse non disegna; spento, si torna a disegnare.</summary>
    void SyncMode()
    {
        bool draw = !_pointer.Checked;
        if (!draw) EndStroke(); else StopPointer();
        _kit.Pens.Enabled = _kit.Colors.Enabled = _kit.Actions.Enabled = draw;
        SyncCursor();
        _dirty = true;
    }

    public void Undo() { if (Active) _s.UndoMine(); }

    // ---------------------------------------------------------------- stato condiviso

    void OnClosed(string _) => Post(() => Ended?.Invoke());
    void OnWriteChanged() => Post(() => { if (!_s.CanWrite) Ended?.Invoke(); else SyncCursor(); });
    void OnReset() => Post(Reload);
    void OnImages() => Post(ReloadImages);
    void OnStroke(Stroke st)
    {
        ulong id = st.Id;
        Post(() =>
        {
            var c = _s.CopyStroke(id);
            if (c == null) return;
            if (_byId.TryGetValue(id, out var old)) { int i = _strokes.IndexOf(old); if (i >= 0) _strokes[i] = c; }
            else _strokes.Add(c);
            _byId[id] = c;
            _dirty = true;
        });
    }

    void Post(Action a)
    {
        if (_disposed || !_video.IsHandleCreated || _video.IsDisposed) return;
        try { _video.BeginInvoke(a); } catch { }
    }

    void Reload()
    {
        _strokes.Clear(); _byId.Clear();
        foreach (var st in _s.Snapshot()) { _strokes.Add(st); _byId[st.Id] = st; }
        ReloadImages();
        _dirty = true;
    }

    void ReloadImages()
    {
        var list = _s.SnapshotImages();
        var ids = list.Select(x => x.Id).ToHashSet();
        foreach (var k in _imgBmps.Keys.Where(k => !ids.Contains(k)).ToList()) { _imgBmps[k].Dispose(); _imgBmps.Remove(k); }
        foreach (var im in list)
            if (!_imgBmps.ContainsKey(im.Id)) { var b = BoardCanvas.Decode(im.Data); if (b != null) _imgBmps[im.Id] = b; }
        _imgs = list;
        _canvas.LoadImages();   // anche gli strumenti (muovi, ridimensiona, ruota) devono conoscere le immagini: senza, il clic non ne trova nessuna
        _dirty = true;
    }

    void Tick()
    {
        if (_disposed) return;
        if (_pend.Count > 0 && _cur != 0 && _cur != ulong.MaxValue) { _s.AddPoints(_cur, _pend.ToArray()); _pend.Clear(); }
        // il puntatore resta acceso anche se il mouse sta fermo: chi condivide lo spegne dopo un paio di secondi senza notizie
        if (_ptrSent && Environment.TickCount64 - _lastPtr > 700 && _lastPtrPos is PointF p) { _lastPtr = Environment.TickCount64; _s.SendPointer(p, true); }
        if (_dirty || _canvas.SelectMode) { _dirty = false; _video.Invalidate(); }
    }

    // ---------------------------------------------------------------- coordinate

    /// <summary>Lo schermo condiviso sta nella lavagna 1600×900 mantenendo le proporzioni: la stessa corrispondenza di chi condivide.</summary>
    static (float K, float Ox, float Oy) Map(RectangleF d)
    {
        float k = Math.Min(BoardSession.BoardW / Math.Max(1f, d.Width), BoardSession.BoardH / Math.Max(1f, d.Height));
        return (k, (BoardSession.BoardW - d.Width * k) / 2, (BoardSession.BoardH - d.Height * k) / 2);
    }

    static PointF ToBoard(Point p, RectangleF d)
    {
        var (k, ox, oy) = Map(d);
        return new PointF((p.X - d.X) * k + ox, (p.Y - d.Y) * k + oy);
    }

    // ---------------------------------------------------------------- disegno

    public void Paint(Graphics g, RectangleF dest)
    {
        if (dest.Width < 2 || dest.Height < 2) return;
        var gs = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var (k, ox, oy) = Map(dest);
        g.TranslateTransform(dest.X, dest.Y);
        g.ScaleTransform(1 / k, 1 / k);
        g.TranslateTransform(-ox, -oy);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        var op = _canvas.OpImage;
        foreach (var im0 in _imgs)
        {
            var im = op != null && op.Id == im0.Id ? op : im0;
            if (im.Author != _self || !_imgBmps.TryGetValue(im.Id, out var ib)) continue;
            var s2 = g.Save();
            g.TranslateTransform(im.X, im.Y);
            g.RotateTransform(im.Rot);
            g.DrawImage(ib, -im.W / 2, -im.H / 2, im.W, im.H);
            g.Restore(s2);
        }
        if (_canvas.SelectMode) _canvas.DrawSelection(g, new RectangleF(0, 0, BoardSession.BoardW, BoardSession.BoardH));
        foreach (var st in _strokes.ToList())   // solo i tuoi: quelli degli altri li vedi già nel video
        {
            if (st.Pts.Count == 0 || st.Author != _self) continue;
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
        if (_shapeOn)
        {
            var sp = Shapes.Build(_canvas.Shape, _shapeA, _shapeB, _canvas.PenWidth);
            if (sp.Count >= 2)
            {
                using var pen = new Pen(Color.FromArgb(_canvas.PenArgb), _canvas.PenWidth) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                g.DrawLines(pen, sp.ToArray());
            }
        }
        g.Restore(gs);
    }

    // ---------------------------------------------------------------- mouse

    PointF? _lastPtrPos;

    public bool MouseDown(Point loc, RectangleF dest, MouseButtons b)
    {
        if (!Active || b != MouseButtons.Left || _pointer.Checked) return false;   // con il puntatore acceso non si disegna
        var p = ToBoard(loc, dest);
        _last = p;
        if (_canvas.SelectMode)
        {
            _dirty = true;
            if (_canvas.ImageDown(p, 1f)) _imgOp = true;
            return true;
        }
        if (_canvas.Eraser) { EraseAt(p); _cur = ulong.MaxValue; return true; }
        if (_canvas.Shape != ShapeKind.Free) { _shapeOn = true; _shapeA = _shapeB = p; _dirty = true; return true; }
        _cur = _s.BeginStroke(_canvas.PenArgb, _canvas.PenWidth, p);
        return true;
    }

    public void MouseMove(Point loc, RectangleF dest, MouseButtons b)
    {
        if (!Active) return;
        var p = ToBoard(loc, dest);
        if (_pointer.Checked) { if (dest.Contains(loc)) SendPointer(p); return; }
        if (_imgOp) { if ((b & MouseButtons.Left) != 0) { _canvas.ImageMove(p); _dirty = true; } return; }
        if (_shapeOn && (b & MouseButtons.Left) != 0) { _shapeB = p; _dirty = true; return; }
        if (_cur == 0 || (b & MouseButtons.Left) == 0) return;
        float dx = p.X - _last.X, dy = p.Y - _last.Y;
        if (dx * dx + dy * dy < 1.5f * 1.5f) return;
        _last = p;
        if (_cur == ulong.MaxValue) EraseAt(p); else _pend.Add(p);
    }

    public void MouseUp(Point loc, RectangleF dest, MouseButtons b)
    {
        if (_imgOp) { _imgOp = false; _canvas.ImageUp(); ReloadImages(); return; }
        if (_shapeOn) { _shapeB = ToBoard(loc, dest); CommitShape(); }
        EndStroke();
    }

    public void MouseLeave()
    {
        if (_ptrSent) StopPointer(sendOff: true);   // uscito dal video: il puntatore sparisce da chi condivide
    }

    void SendPointer(PointF p)
    {
        long now = Environment.TickCount64;
        _lastPtrPos = p;
        if (now - _lastPtr < 40) return;
        _lastPtr = now;
        _ptrSent = true;
        _s.SendPointer(p, true);
    }

    void StopPointer(bool sendOff = true)
    {
        if (!_ptrSent) return;
        _ptrSent = false;
        _lastPtrPos = null;
        if (sendOff) _s.SendPointer(PointF.Empty, false);
    }

    void CommitShape()
    {
        _shapeOn = false;
        _dirty = true;
        if (Shapes.TooSmall(_shapeA, _shapeB) || !_s.CanWrite) return;
        var pts = Shapes.Build(_canvas.Shape, _shapeA, _shapeB, _canvas.PenWidth);
        if (pts.Count < 2) return;
        ulong id = _s.BeginStroke(_canvas.PenArgb, _canvas.PenWidth, pts[0]);
        if (id == 0) return;
        _s.AddPoints(id, pts.Skip(1).ToList());
        _s.EndStroke(id);
    }

    void EndStroke()
    {
        if (_shapeOn) { _shapeOn = false; _dirty = true; }
        if (_cur == 0) return;
        if (_cur != ulong.MaxValue)
        {
            if (_pend.Count > 0) { _s.AddPoints(_cur, _pend.ToArray()); _pend.Clear(); }
            _s.EndStroke(_cur);
        }
        _cur = 0;
    }

    void EraseAt(PointF p)
    {
        Stroke? hit = null;
        for (int i = _strokes.Count - 1; i >= 0; i--)
            if (_strokes[i].Author == _self && BoardCanvas.Hit(_strokes[i], p, _strokes[i].Width / 2 + 8)) { hit = _strokes[i]; break; }
        if (hit != null) _s.Remove(hit.Id);
    }

    public void Dispose()
    {
        if (_disposed) return;
        EndStroke();
        StopPointer();
        _disposed = true;
        _t.Dispose();
        _s.StrokeChanged -= OnStroke;
        _s.Reset -= OnReset;
        _s.ImagesChanged -= OnImages;
        _s.WriteChanged -= OnWriteChanged;
        _s.Closed -= OnClosed;
        Flyout.CloseOpen();
        foreach (var b in _imgBmps.Values) b.Dispose();
        _imgBmps.Clear();
        _canvas.Dispose();
        _s.Dispose();
        _tip.Dispose();
        if (!_video.Remote) _video.Cursor = Cursors.Default;
        _video.Invalidate();
    }
}
