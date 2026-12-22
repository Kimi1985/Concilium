// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Drawing.Drawing2D;

namespace Concilium;

enum ChatKind { Mine, Other, System }

/// <summary>Un messaggio della chat. Who: nome di chi scrive (per Mine non serve, per System è «Concilium»).</summary>
sealed record ChatMsg(DateTime At, string Who, string Text, ChatKind Kind, bool Roll);

/// <summary>
/// La chat (globale o privata) in due aspetti, a scelta nei settaggi: classico (una riga per messaggio con l'ora, come sempre)
/// oppure moderno (fumetti: i tuoi a destra, quelli degli altri a sinistra, e i messaggi di Concilium come fasce sobri a tutta larghezza).
/// I messaggi stanno nella lista data (di chi crea il pannello): cambiare aspetto, tema o scala riscrive tutto da lì.
/// </summary>
sealed class ChatPane : Control
{
    const int MaxMessages = 500;

    readonly List<ChatMsg> _store;
    readonly bool _private;
    readonly RichTextBox _rt = new();
    readonly BubbleView _bv;
    bool _modern = true;
    bool _busy;
    Font? _reg, _bold;
    int _dpi;
    float _px;

    public ChatPane(List<ChatMsg> store, bool isPrivate)
    {
        _store = store; _private = isPrivate;
        _bv = new BubbleView { Dock = DockStyle.Fill, ShowNames = !isPrivate };
        _rt.Dock = DockStyle.Fill;
        _rt.ReadOnly = true;
        _rt.BorderStyle = BorderStyle.None;
        _rt.DetectUrls = false;
        _rt.TabStop = false;
        _rt.HideSelection = false;   // la selezione resta visibile anche quando il focus è nella casella di scrittura
        _rt.ShortcutsEnabled = false;
        _rt.KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.C) { CopyClassic(); e.SuppressKeyPress = true; e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.A) { _rt.SelectAll(); e.SuppressKeyPress = true; e.Handled = true; }
        };
        var cm = new ContextMenuStrip();
        var cmCopy = new ToolStripMenuItem(Loc.L("Copia"));
        cmCopy.Click += (_, _) => CopyClassic();
        var cmAll = new ToolStripMenuItem(Loc.L("Seleziona tutto"));
        cmAll.Click += (_, _) => _rt.SelectAll();
        cm.Items.AddRange(new ToolStripItem[] { cmCopy, cmAll });
        cm.Opening += (_, _) => cmCopy.Enabled = _rt.SelectionLength > 0;
        _rt.ContextMenuStrip = cm;
        _rt.HandleCreated += (_, _) => { if (!_busy && IsHandleCreated && !IsDisposed && _store.Count > 0 && !_modern) BeginInvoke(new Action(Rebuild)); };   // se il controllo viene ricreato la chat si riscrive con i suoi colori
        Controls.Add(_rt);
        Controls.Add(_bv);
        _bv.SetAll(_store);
        SetStyle(ControlStyles.Selectable, false);
        Theme.Changed += OnTheme;
        ApplyMode();
    }

    void OnTheme() { if (!IsDisposed) { Theme.ApplyTo(this); Rebuild(); } }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { Theme.Changed -= OnTheme; _reg?.Dispose(); _bold?.Dispose(); }
        base.Dispose(disposing);
    }

    public bool Modern
    {
        get => _modern;
        set { if (_modern == value) return; _modern = value; ApplyMode(); Rebuild(); }
    }

    void ApplyMode()
    {
        _bv.Visible = _modern;
        _rt.Visible = !_modern;
    }

    public void Add(ChatMsg m)
    {
        _store.Add(m);
        if (_store.Count > MaxMessages) { _store.RemoveRange(0, _store.Count - MaxMessages + 50); Rebuild(); return; }
        if (_modern) _bv.Append(m);
        else WriteClassic(m);
    }

    public void Clear() { _store.Clear(); Rebuild(); }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(Rebuild));   // cambiando monitor la casella ricrea il suo contenuto: si riscrive
    }

    public void Rebuild()
    {
        if (IsDisposed) return;
        if (_modern) { _bv.SetAll(_store); return; }
        _dpi = 0;
        EnsureFonts();
        _busy = true;
        try
        {
            _rt.BackColor = Theme.Field;
            _rt.ForeColor = Theme.Text;
            _rt.Clear();
            foreach (var m in _store) WriteClassic(m);
        }
        finally { _busy = false; }
    }

    // ---- aspetto classico

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

    /// <summary>Una sola dimensione (in pixel, proporzionata alla scala dello schermo) per ora, nomi e testo: cambiando monitor non cambia da sola.</summary>
    void EnsureFonts()
    {
        int dpi = DeviceDpi;
        if (_reg != null && _dpi == dpi) return;
        _reg?.Dispose(); _bold?.Dispose();
        if (_px == 0) _px = 12f * dpi / 96f;
        _reg = new Font(Font.FontFamily, _px, FontStyle.Regular, GraphicsUnit.Pixel);
        _bold = new Font(Font.FontFamily, _px, FontStyle.Bold, GraphicsUnit.Pixel);
        _dpi = dpi;
        _rt.Font = _reg;
    }

    void WriteClassic(ChatMsg m)
    {
        // disegno sospeso mentre si compone la riga: niente «refresh» a ogni messaggio
        SendMessage(_rt.Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);
        try { WriteClassic2(m); }
        finally { SendMessage(_rt.Handle, 0x000B, (IntPtr)1, IntPtr.Zero); _rt.Invalidate(); }
    }

    /// <summary>Copia la selezione con gli a capo di Windows: incollando restano tutte le righe, non solo la prima.</summary>
    void CopyClassic()
    {
        string t = _rt.SelectedText;
        if (t.Length == 0) return;
        try { Clipboard.SetText(t.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n")); } catch { }
    }

    void WriteClassic2(ChatMsg m)
    {
        // un nuovo messaggio non deve annullare la selezione di chi sta copiando
        int ss = _rt.SelectionStart, sl = _rt.SelectionLength;
        try { WriteClassic3(m); }
        finally
        {
            if (sl > 0) { _rt.Select(ss, sl); SendMessage(_rt.Handle, 0x0115, (IntPtr)7, IntPtr.Zero); }   // la selezione resta, la chat scorre in fondo
        }
    }

    void WriteClassic3(ChatMsg m)
    {
        EnsureFonts();
        var reg = _reg!;
        string who = m.Kind switch { ChatKind.Mine => Loc.L("Tu"), ChatKind.System => "Concilium", _ => m.Who };
        _rt.SelectionStart = _rt.TextLength;
        _rt.SelectionFont = reg;
        _rt.SelectionColor = Theme.Muted;
        _rt.AppendText(m.At.ToString("HH:mm") + "  ");
        _rt.SelectionColor = _private ? Theme.Priv : Theme.Accent;
        _rt.SelectionFont = _bold!;
        _rt.AppendText(who + ": ");
        _rt.SelectionFont = reg;
        _rt.SelectionColor = _rt.ForeColor;
        if (m.Roll)
        {
            // lancio di dadi vero: ciò che sta tra ** ** è in grassetto
            var seg = m.Text.Split("**");
            for (int i = 0; i < seg.Length; i++)
            {
                _rt.SelectionFont = i % 2 == 1 ? _bold! : reg;
                _rt.AppendText(seg[i]);
            }
            _rt.SelectionFont = reg;
            _rt.AppendText("\n");
        }
        else _rt.AppendText(m.Text + "\n");
        _rt.ScrollToCaret();
    }
}

/// <summary>Aspetto «moderno»: fumetti disegnati a mano con scorrimento. Mostra solo, non si scrive qui.</summary>
sealed class BubbleView : ScrollableControl, IMessageFilter
{
    sealed class Seg { public string S = ""; public bool Bold; public int X, W; }
    sealed class Line { public List<Seg> Segs = new(); public int W; }

    sealed class Row
    {
        public ChatMsg M = null!;
        public int Y, H;                 // posizione e altezza (con lo spazio sopra)
        public Rectangle Box;            // il fumetto, relativo alla cima della riga
        public List<Line> Lines = new();
        public int TextX, TextY;         // dove parte il testo (relativo)
        public int NameY = -1;           // riga del nome (solo per gli altri)
        public Point TimePos;
        public int TimeW;
        public bool Grouped;
        public int LineH;
        public string Time = "";
    }

    readonly List<Row> _rows = new();
    readonly HashSet<ChatMsg> _sel = new(ReferenceEqualityComparer.Instance);   // messaggi selezionati (si copiano con Ctrl+C o dal menu)
    ChatMsg? _anchor;
    bool _dragSel;
    List<ChatMsg> _all = new();
    Font? _reg, _bold, _small;
    int _dpi, _laidW;
    bool _stick = true;
    public bool ShowNames { get; set; } = true;

    public BubbleView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoScroll = true;
        DoubleBuffered = true;
        var menu = new ContextMenuStrip();
        var copyOne = new ToolStripMenuItem(Loc.L("Copia il messaggio"));
        copyOne.Click += (_, _) => CopySelection();
        var copyMany = new ToolStripMenuItem(Loc.L("Copia i messaggi selezionati"));
        copyMany.Click += (_, _) => CopySelection();
        var all = new ToolStripMenuItem(Loc.L("Seleziona tutto"));
        all.Click += (_, _) => { _sel.Clear(); foreach (var m in _all) _sel.Add(m); Invalidate(); };
        menu.Items.AddRange(new ToolStripItem[] { copyOne, copyMany, all });
        ContextMenuStrip = menu;
        menu.Opening += (_, e) =>
        {
            if (_all.Count == 0) { e.Cancel = true; return; }
            copyOne.Visible = _sel.Count <= 1;
            copyMany.Visible = _sel.Count > 1;
            copyOne.Enabled = _sel.Count == 1;
            copyMany.Enabled = _sel.Count > 1;
        };
        Theme.Changed += OnTheme;
    }

    /// <summary>Un solo messaggio: solo il testo. Più messaggi: una riga ciascuno con ora e nome, come nella chat classica.</summary>
    void CopySelection()
    {
        var list = _all.Where(_sel.Contains).ToList();
        if (list.Count == 0) return;
        string text = list.Count == 1
            ? list[0].Text.Replace("**", "")
            : string.Join("\r\n", list.Select(m =>
                m.At.ToString("HH:mm") + "  " + (m.Kind switch { ChatKind.Mine => Loc.L("Tu"), ChatKind.System => "Concilium", _ => m.Who }) + ": " + m.Text.Replace("**", "").Replace("\r\n", "\n").Replace("\n", " ")));
        try { Clipboard.SetText(text); } catch { }
    }

    int IndexAtY(int y)
    {
        int yy = y - AutoScrollPosition.Y;
        for (int i = 0; i < _rows.Count; i++)
            if (yy >= _rows[i].Y && yy < _rows[i].Y + _rows[i].H) return i;
        return yy < 0 ? 0 : _rows.Count - 1;
    }

    void SelectRange(int a, int b)
    {
        if (a > b) (a, b) = (b, a);
        _sel.Clear();
        for (int i = Math.Max(0, a); i <= b && i < _rows.Count; i++) _sel.Add(_rows[i].M);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (_rows.Count == 0 || (e.Button != MouseButtons.Left && e.Button != MouseButtons.Right)) return;
        var hit = RowAt(e.Location);
        bool ctrl = (ModifierKeys & Keys.Control) != 0, shift = (ModifierKeys & Keys.Shift) != 0;
        if (hit == null) { if (e.Button == MouseButtons.Left && !ctrl) _sel.Clear(); _dragSel = false; Invalidate(); return; }
        int i = _rows.IndexOf(hit);
        if (e.Button == MouseButtons.Right) { if (!_sel.Contains(hit.M)) { _sel.Clear(); _sel.Add(hit.M); _anchor = hit.M; } Invalidate(); return; }
        if (shift && _anchor != null) { int a = _rows.FindIndex(r => ReferenceEquals(r.M, _anchor)); SelectRange(a < 0 ? i : a, i); }
        else if (ctrl) { if (!_sel.Remove(hit.M)) _sel.Add(hit.M); _anchor = hit.M; }
        else { _sel.Clear(); _sel.Add(hit.M); _anchor = hit.M; _dragSel = true; }
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragSel || (e.Button & MouseButtons.Left) == 0 || _anchor == null || _rows.Count == 0) return;
        if (e.Y < 0) ScrollTo(-AutoScrollPosition.Y - 24);          // trascinando fuori dal bordo la chat scorre
        else if (e.Y > ClientSize.Height) ScrollTo(-AutoScrollPosition.Y + 24);
        int a = _rows.FindIndex(r => ReferenceEquals(r.M, _anchor));
        if (a >= 0) { SelectRange(a, IndexAtY(Math.Clamp(e.Y, 0, ClientSize.Height - 1))); Invalidate(); }
    }

    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _dragSel = false; }

    void OnTheme() { if (!IsDisposed) Invalidate(); }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Application.AddMessageFilter(this);
        BeginInvoke(new Action(() => { if (!IsDisposed && _all.Count > 0 && _rows.Count != _all.Count) Relayout(true); }));
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        Application.RemoveMessageFilter(this);
        base.OnHandleDestroyed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { Theme.Changed -= OnTheme; Application.RemoveMessageFilter(this); _reg?.Dispose(); _bold?.Dispose(); _small?.Dispose(); }
        base.Dispose(disposing);
    }

    /// <summary>La rotellina scorre la chat anche quando il cursore è sopra di lei e il focus sta nella casella di scrittura.</summary>
    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg == 0x0100 && (Keys)(int)m.WParam == Keys.C && (ModifierKeys & Keys.Control) != 0 && _sel.Count > 0 && Visible && IsHandleCreated && !IsDisposed
            && FindForm() is { } af && af == Form.ActiveForm)
        {
            // Ctrl+C copia i messaggi selezionati, a meno che nella casella di scrittura ci sia del testo selezionato
            if (Control.FromHandle(GetFocus()) is TextBoxBase tb && tb.SelectionLength > 0) return false;
            CopySelection();
            return true;
        }
        if (m.Msg != 0x020A || !Visible || !IsHandleCreated || IsDisposed) return false;
        try
        {
            var pos = Cursor.Position;
            if (!ClientRectangle.Contains(PointToClient(pos))) return false;
            if (Control.FromHandle(WindowFromPoint(new Point(pos.X, pos.Y))) != this) return false;   // un'altra finestra davanti: non è per la chat
            if (FindForm() is not { } f || !f.Visible) return false;
            int delta = (short)((long)m.WParam >> 16);
            ScrollTo(-AutoScrollPosition.Y - delta / 120 * 3 * Math.Max(16, Font.Height + 4));
            _stick = AtBottom();
            return true;
        }
        catch { return false; }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetFocus();

    float K => Math.Max(1f, DeviceDpi / 96f);

    void EnsureFonts()
    {
        if (_reg != null && _dpi == DeviceDpi) return;
        _reg?.Dispose(); _bold?.Dispose(); _small?.Dispose();
        float px = 13.5f * K;   // il testo è un po' più grande; l'ora resta com'era (12 px × 0,86)
        _reg = new Font(Font.FontFamily, px, FontStyle.Regular, GraphicsUnit.Pixel);
        _bold = new Font(Font.FontFamily, px, FontStyle.Bold, GraphicsUnit.Pixel);
        _small = new Font(Font.FontFamily, 12f * K * 0.86f, FontStyle.Regular, GraphicsUnit.Pixel);
        _dpi = DeviceDpi;
    }

    const TextFormatFlags Tf = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.Left;
    static int Measure(string s, Font f) => s.Length == 0 ? 0 : TextRenderer.MeasureText(s, f, new Size(int.MaxValue, 200), Tf).Width;

    // ---- dati

    public void SetAll(List<ChatMsg> msgs)
    {
        _all = msgs;
        _sel.RemoveWhere(m => !msgs.Contains(m));
        Relayout(true);
    }

    public void Append(ChatMsg m)
    {
        if (!IsHandleCreated || ClientSize.Width < 50) { _laidW = 0; return; }   // si impagina quando sarà visibile
        if (_rows.Count != _all.Count - 1 || _laidW != ClientSize.Width) { Relayout(true); return; }
        EnsureFonts();
        bool stick = AtBottom();
        var prev = _rows.Count > 0 ? _rows[^1].M : null;
        var r = LayoutRow(m, prev, ClientSize.Width);
        r.Y = _rows.Count > 0 ? _rows[^1].Y + _rows[^1].H : 0;
        _rows.Add(r);
        SetExtent();
        if (stick) ScrollTo(int.MaxValue); else Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (ClientSize.Width != _laidW && ClientSize.Width > 50) Relayout(_stick);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && ClientSize.Width > 50 && (_laidW != ClientSize.Width || _rows.Count != _all.Count)) Relayout(true);
    }

    void Relayout(bool toEnd)
    {
        if (!IsHandleCreated || ClientSize.Width < 50) { _laidW = 0; return; }
        EnsureFonts();
        _rows.Clear();
        int y = 0;
        ChatMsg? prev = null;
        foreach (var m in _all)
        {
            var r = LayoutRow(m, prev, ClientSize.Width);
            r.Y = y;
            y += r.H;
            _rows.Add(r);
            prev = m;
        }
        _laidW = ClientSize.Width;
        SetExtent();
        if (toEnd) ScrollTo(int.MaxValue); else Invalidate();
    }

    void SetExtent()
    {
        int total = _rows.Count == 0 ? 0 : _rows[^1].Y + _rows[^1].H + (int)(8 * K);
        AutoScrollMinSize = new Size(0, total);
        Invalidate();
    }

    bool AtBottom()
    {
        int total = AutoScrollMinSize.Height;
        return total <= ClientSize.Height || -AutoScrollPosition.Y + ClientSize.Height >= total - (int)(8 * K);
    }

    void ScrollTo(int y)
    {
        int max = Math.Max(0, AutoScrollMinSize.Height - ClientSize.Height);
        AutoScrollPosition = new Point(0, Math.Clamp(y, 0, max));
        Invalidate();
    }

    protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); _stick = AtBottom(); Invalidate(); }

    // ---- impaginazione

    /// <summary>Spezza il testo in righe di al più maxW pixel; con roll, ciò che sta tra ** ** è in grassetto.</summary>
    List<Line> Wrap(string text, bool roll, int maxW, int spaceW)
    {
        var lines = new List<Line>();
        var cur = new Line();
        lines.Add(cur);
        void NewLine() { cur = new Line(); lines.Add(cur); }
        var parts = roll ? text.Split("**") : new[] { text };
        for (int pi = 0; pi < parts.Length; pi++)
        {
            bool bold = roll && pi % 2 == 1;
            var font = bold ? _bold! : _reg!;
            var paragraphs = parts[pi].Replace("\r", "").Split('\n');
            for (int qi = 0; qi < paragraphs.Length; qi++)
            {
                if (qi > 0) NewLine();
                foreach (var word0 in paragraphs[qi].Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    string word = word0;
                    while (true)
                    {
                        int w = Measure(word, font);
                        int need = cur.Segs.Count > 0 ? cur.W + spaceW + w : w;
                        if (need <= maxW) { Place(cur, word, bold, w, spaceW); break; }
                        if (cur.Segs.Count > 0) { NewLine(); continue; }
                        // parola più larga della riga: si spezza
                        int n = word.Length;
                        while (n > 1 && Measure(word[..n], font) > maxW) n--;
                        Place(cur, word[..n], bold, Measure(word[..n], font), spaceW);
                        word = word[n..];
                        NewLine();
                        if (word.Length == 0) break;
                    }
                }
            }
        }
        while (lines.Count > 1 && lines[^1].Segs.Count == 0) lines.RemoveAt(lines.Count - 1);
        return lines;
    }

    static void Place(Line l, string s, bool bold, int w, int spaceW)
    {
        int x = l.Segs.Count > 0 ? l.W + spaceW : 0;
        l.Segs.Add(new Seg { S = s, Bold = bold, X = x, W = w });
        l.W = x + w;
    }

    Row LayoutRow(ChatMsg m, ChatMsg? prev, int W)
    {
        float k = K;
        var r = new Row { M = m, Time = m.At.ToString("HH:mm") };
        int spaceW = Math.Max(3, Measure("a a", _reg!) - Measure("aa", _reg!));
        r.LineH = Math.Max(_reg!.Height, _bold!.Height);
        int margin = (int)(12 * k);

        if (m.Kind == ChatKind.System)
        {
            // fascia sobria a tutta larghezza, testo piccolo e centrato
            int maxW = Math.Max(80, W - (int)(56 * k));
            string txt = r.Time + "  ·  " + m.Text.Replace("**", "");
            var sl = WrapSmall(txt, maxW);
            int lh = _small!.Height;
            int padY = (int)(5 * k);
            int boxH = sl.Count * lh + 2 * padY;
            int gap = (int)(10 * k);
            r.Lines = sl;
            r.LineH = lh;
            r.Box = new Rectangle(0, gap, W, boxH);
            r.TextY = gap + padY;
            r.H = gap + boxH;
            return r;
        }

        bool mine = m.Kind == ChatKind.Mine;
        r.Grouped = prev != null && prev.Kind == m.Kind && (m.Kind == ChatKind.Mine || prev.Who == m.Who) && (m.At - prev.At).TotalSeconds < 120;
        int top = prev == null ? (int)(8 * k) : r.Grouped ? (int)(2 * k) : (int)(9 * k);
        int padX = (int)(10 * k), padYb = (int)(6 * k);
        int maxBubble = Math.Max((int)(W * 0.72), Math.Min(W - 2 * margin, (int)(260 * k)));
        int maxText = Math.Max(60, maxBubble - 2 * padX);
        r.Lines = Wrap(m.Text, m.Roll, maxText, spaceW);
        int tw = r.Lines.Max(l => l.W);
        int lineH = r.LineH;
        bool name = !mine && ShowNames && !r.Grouped && m.Who.Length > 0;
        int nameW = name ? Measure(m.Who, _bold!) : 0;
        r.TimeW = Measure(r.Time, _small!);
        // l'ora, piccola, sta accanto all'ultima riga se c'è posto (altrimenti sotto), mezza riga più in basso del testo
        int lastW = r.Lines[^1].W, tgap = (int)(8 * k), drop = lineH / 2;
        bool inline = lastW + tgap + r.TimeW <= maxText;
        int contentW = Math.Max(Math.Max(tw, nameW), inline ? lastW + tgap + r.TimeW : r.TimeW);
        int nameH = name ? lineH + (int)(2 * k) : 0;
        int contentH = nameH + r.Lines.Count * lineH + (inline ? 0 : _small!.Height) + drop;
        int bw = contentW + 2 * padX, bh = contentH + 2 * padYb;
        int bx = mine ? W - margin - bw : margin;
        r.Box = new Rectangle(bx, top, bw, bh);
        r.TextX = bx + padX;
        r.TextY = top + padYb + nameH;
        if (name) r.NameY = top + padYb;
        int timeY = (inline ? r.TextY + (r.Lines.Count - 1) * lineH + (lineH - _small!.Height) : r.TextY + r.Lines.Count * lineH) + drop;
        r.TimePos = new Point(bx + bw - padX - r.TimeW, timeY);
        r.H = top + bh;
        return r;
    }

    List<Line> WrapSmall(string text, int maxW)
    {
        var lines = new List<Line>();
        var cur = new Line();
        lines.Add(cur);
        int spaceW = Math.Max(3, Measure("a a", _small!) - Measure("aa", _small!));
        foreach (var word0 in text.Replace("\r", "").Replace("\n", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string word = word0;
            while (true)
            {
                int w = Measure(word, _small!);
                int need = cur.Segs.Count > 0 ? cur.W + spaceW + w : w;
                if (need <= maxW) { Place(cur, word, false, w, spaceW); break; }
                if (cur.Segs.Count > 0) { cur = new Line(); lines.Add(cur); continue; }
                int n = word.Length;
                while (n > 1 && Measure(word[..n], _small!) > maxW) n--;
                Place(cur, word[..n], false, Measure(word[..n], _small!), spaceW);
                word = word[n..];
                cur = new Line(); lines.Add(cur);
                if (word.Length == 0) break;
            }
        }
        while (lines.Count > 1 && lines[^1].Segs.Count == 0) lines.RemoveAt(lines.Count - 1);
        return lines;
    }

    Row? RowAt(Point p)
    {
        int y = p.Y - AutoScrollPosition.Y;
        foreach (var r in _rows)
            if (y >= r.Y && y < r.Y + r.H)
            {
                var b = r.Box; b.Offset(0, r.Y);
                return b.Contains(p.X, y) ? r : null;
            }
        return null;
    }

    // ---- disegno

    static GraphicsPath Round(Rectangle b, int tl, int tr, int br, int bl)
    {
        var p = new GraphicsPath();
        p.AddArc(b.X, b.Y, tl * 2, tl * 2, 180, 90);
        p.AddArc(b.Right - tr * 2, b.Y, tr * 2, tr * 2, 270, 90);
        p.AddArc(b.Right - br * 2, b.Bottom - br * 2, br * 2, br * 2, 0, 90);
        p.AddArc(b.X, b.Bottom - bl * 2, bl * 2, bl * 2, 90, 90);
        p.CloseFigure();
        return p;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Field);
        if (_reg == null || _rows.Count == 0) return;
        var reg = _reg!; var bold = _bold!; var fSmall = _small!;
        float k = K;
        int off = AutoScrollPosition.Y;
        int vis0 = e.ClipRectangle.Top - off, vis1 = e.ClipRectangle.Bottom - off;
        foreach (var r in _rows)
        {
            if (r.Y + r.H < vis0) continue;
            if (r.Y > vis1) break;
            int y0 = r.Y + off;
            if (_sel.Contains(r.M)) using (var hb = new SolidBrush(Color.FromArgb(60, Theme.Accent))) g.FillRectangle(hb, 0, y0, ClientSize.Width, r.H);   // messaggio selezionato
            if (r.M.Kind == ChatKind.System) { PaintSystem(g, r, y0); continue; }
            bool mine = r.M.Kind == ChatKind.Mine;
            var box = r.Box; box.Offset(0, y0);
            int big = (int)(13 * k), small = (int)(4 * k);
            int rad = Math.Min(big, box.Height / 2);
            using (var path = mine ? Round(box, rad, rad, Math.Min(small, rad), rad) : Round(box, rad, rad, rad, Math.Min(small, rad)))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var b = new SolidBrush(mine ? Theme.Accent : Theme.Surface)) g.FillPath(b, path);
                if (!mine) using (var p = new Pen(Theme.Border)) g.DrawPath(p, path);
                g.SmoothingMode = SmoothingMode.Default;
            }
            Color fg = mine ? Theme.AccentText : Theme.Text;
            Color tc = mine ? Color.FromArgb(185, Theme.AccentText) : Theme.Muted;
            if (r.NameY >= 0) TextRenderer.DrawText(g, r.M.Who, bold, new Point(r.TextX, r.NameY + y0), Theme.Accent, Tf);
            for (int li = 0; li < r.Lines.Count; li++)
                foreach (var s in r.Lines[li].Segs)
                    TextRenderer.DrawText(g, s.S, s.Bold ? bold : reg, new Point(r.TextX + s.X, r.TextY + li * r.LineH + y0), fg, Tf);
            TextRenderer.DrawText(g, r.Time, fSmall, new Point(r.TimePos.X, r.TimePos.Y + y0), tc, Tf);
        }
    }

    void PaintSystem(Graphics g, Row r, int y0)
    {
        var box = r.Box; box.Offset(0, y0);
        var band = Blend(Theme.Field, Theme.Border, 0.35f);
        using (var b = new SolidBrush(band)) g.FillRectangle(b, box);
        using (var p = new Pen(Color.FromArgb(90, Theme.Border)))
        {
            g.DrawLine(p, box.Left, box.Top, box.Right, box.Top);
            g.DrawLine(p, box.Left, box.Bottom - 1, box.Right, box.Bottom - 1);
        }
        for (int li = 0; li < r.Lines.Count; li++)
        {
            var l = r.Lines[li];
            int x0 = (ClientSize.Width - l.W) / 2;
            foreach (var s in l.Segs)
                TextRenderer.DrawText(g, s.S, _small!, new Point(x0 + s.X, r.TextY + li * r.LineH + y0), Theme.Muted, Tf);
        }
    }

    static Color Blend(Color a, Color b, float t) =>
        Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
}

/// <summary>Chat privata con una persona: una scheda della home (come le altre, si stacca e si riattacca) con solo i messaggi tra voi due.</summary>
sealed class ChatForm : Form
{
    readonly ChatPane _pane;
    readonly TextBox _msg = new();
    readonly ToolIcon _send = new(Glyphs.Send) { Primary = true };
    readonly ToolTip _tip = new() { ShowAlways = true, InitialDelay = 350, ReshowDelay = 100 };
    readonly Func<string, bool> _sender;
    readonly List<string> _hist = new();
    int _histPos;
    string _draft = "";

    public ChatPane Pane => _pane;

    public ChatForm(string name, List<ChatMsg> store, bool modern, Func<string, bool> send)
    {
        _sender = send;
        Text = name;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = Loc.UiFont(9f);
        ClientSize = new Size(520, 480);
        MinimumSize = new Size(340, 300);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = true;

        _pane = new ChatPane(store, true) { Dock = DockStyle.Fill, Modern = modern };
        var card = new Card { Dock = DockStyle.Fill, AutoSize = false, Margin = new Padding(0) };
        card.Add(_pane, fill: true);

        var row = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, Tag = "plain", Margin = new Padding(0) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44));
        _msg.MaxLength = 300;
        _msg.PlaceholderText = Loc.L("Scrivi un messaggio…");
        _msg.Dock = DockStyle.Fill;
        _msg.Margin = new Padding(0, 4, 8, 3);
        _msg.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down) { e.SuppressKeyPress = true; e.Handled = true; HistoryStep(e.KeyCode == Keys.Up ? -1 : 1); return; }
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            Send();
        };
        _tip.SetToolTip(_send, Loc.L("Invia"));
        _send.Click += (_, _) => Send();
        _send.AutoSize = false;
        _send.Dock = DockStyle.Fill;
        _send.Height = 1;
        _send.MinimumSize = new Size(40, 0);
        _send.Margin = new Padding(0, 4, 0, 3);
        row.Controls.Add(_msg, 0, 0);
        row.Controls.Add(_send, 1, 0);
        card.Add(row);

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 10, 12, 12) };
        body.Controls.Add(card);
        Controls.Add(body);
        Disposed += (_, _) => _tip.Dispose();
        Theme.Apply(this);
    }

    /// <summary>Se la persona è uscita dalla stanza non si può scriverle.</summary>
    public void SetPresent(bool on) { _msg.Enabled = on; _send.Enabled = on; }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && IsHandleCreated) BeginInvoke(new Action(() => { if (!IsDisposed && _msg.Enabled) _msg.Focus(); }));
    }

    void Send()
    {
        string t = _msg.Text.Trim();
        if (t.Length == 0) return;
        if (!_sender(t)) return;   // non inviato (troppo in fretta, formula dadi errata…): il testo resta
        if (_hist.Count == 0 || _hist[^1] != t) _hist.Add(t);
        if (_hist.Count > 50) _hist.RemoveAt(0);
        _histPos = _hist.Count;
        _msg.Clear();
    }

    void HistoryStep(int dir)
    {
        if (_hist.Count == 0) return;
        if (_histPos >= _hist.Count) { _histPos = _hist.Count; if (dir < 0) _draft = _msg.Text; }
        int np = Math.Clamp(_histPos + dir, 0, _hist.Count);
        if (np == _histPos) return;
        _histPos = np;
        _msg.Text = np == _hist.Count ? _draft : _hist[np];
        _msg.SelectionStart = _msg.TextLength;
    }
}
