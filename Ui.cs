// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
namespace Concilium;

/// <summary>Riquadro con bordo sottile e un titolo: separa in modo netto un gruppo di comandi dagli altri. Le righe si aggiungono una sotto l'altra.</summary>
/// <summary>Elenco senza sfarfallii quando le righe cambiano.</summary>
sealed class FlickerFreeList : ListBox
{
    const int WM_ERASEBKGND = 0x0014, WM_PAINT = 0x000F;
    bool _erase = true;

    public FlickerFreeList() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); }

    /// <summary>Il prossimo ridisegno cancella anche lo sfondo (serve quando cambia il numero di righe, il tema o la misura).</summary>
    public void EraseNext() { _erase = true; Invalidate(); }

    // ridimensionando in fretta Windows ridisegna solo la parte nuova: le icone disegnate a mano sul bordo destro restavano a metà o duplicate
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); _erase = true; Invalidate(); }
    protected override void OnBackColorChanged(EventArgs e) { base.OnBackColorChanged(e); _erase = true; }
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); _erase = true; }

    // cambiando una sola riga (parla, ping, icone) lo sfondo non si cancella: ogni riga ridisegna tutto il suo spazio, quindi non c'è lo sfarfallio
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_ERASEBKGND && !_erase) { m.Result = (IntPtr)1; return; }
        base.WndProc(ref m);
        if (m.Msg == WM_PAINT) _erase = false;
    }
}

/// <summary>Piccola bandiera dell'Unione europea, a colori (dodici stelle gialle in cerchio su fondo blu), disegnata a mano: nessuna immagine.</summary>
sealed class EuFlag : Control
{
    public EuFlag()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(24, 16);
        TabStop = false;
        Margin = new Padding(8, 0, 0, 0);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Size = new Size(LogicalToDeviceUnits(24), LogicalToDeviceUnits(16));
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        Size = new Size(LogicalToDeviceUnits(24), LogicalToDeviceUnits(16));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var r = new RectangleF(0, 0, Width - 1, Height - 1);
        using (var bg = new SolidBrush(Color.FromArgb(0, 51, 153))) g.FillRectangle(bg, r);
        float cx = r.Width / 2f, cy = r.Height / 2f, ring = r.Height / 3f, outer = r.Height / 10f, inner = outer * 0.4f;
        using var star = new SolidBrush(Color.FromArgb(255, 204, 0));
        for (int i = 0; i < 12; i++)
        {
            double a = i * Math.PI / 6 - Math.PI / 2;
            float sx = cx + (float)Math.Cos(a) * ring, sy = cy + (float)Math.Sin(a) * ring;
            var pts = new PointF[10];
            for (int k = 0; k < 10; k++)
            {
                double b = -Math.PI / 2 + k * Math.PI / 5;
                float rad = k % 2 == 0 ? outer : inner;
                pts[k] = new PointF(sx + (float)Math.Cos(b) * rad, sy + (float)Math.Sin(b) * rad);
            }
            g.FillPolygon(star, pts);
        }
        using var pen = new Pen(Color.FromArgb(90, 0, 0, 0));
        g.DrawRectangle(pen, 0, 0, r.Width, r.Height);
    }
}

sealed class Card : TableLayoutPanel
{
    public Card(string? title = null)
    {
        ColumnCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(14, 10, 14, 12);
        Margin = new Padding(0, 0, 0, 12);
        DoubleBuffered = true;
        if (title != null)
        {
            var h = new Label { Text = title.ToUpperInvariant(), Tag = "head", AutoSize = true, Margin = new Padding(0, 0, 0, 8) };
            h.Font = new Font(Font.FontFamily, 8f, FontStyle.Bold);
            Add(h);
        }
    }

    /// <summary>Aggiunge una riga; con fill la riga prende tutto lo spazio rimasto (per elenchi e chat).</summary>
    public void Add(Control c, bool fill = false)
    {
        if (c.Dock == DockStyle.None && c is not Label) c.Dock = DockStyle.Fill;
        if (c is Label && c.Dock == DockStyle.None) c.Anchor = AnchorStyles.Left;
        if (c.Margin == new Padding(3)) c.Margin = new Padding(0, 3, 0, 3);
        Controls.Add(c);
        RowCount = Controls.Count;
        while (RowStyles.Count < RowCount) RowStyles.Add(new RowStyle(SizeType.AutoSize));
        if (fill) RowStyles[Controls.Count - 1] = new RowStyle(SizeType.Percent, 100);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Theme.Border);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }
}

/// <summary>Riga di testo secondario che va a capo da sola secondo la larghezza disponibile.</summary>
sealed class Hint : Label
{
    public Hint(string text)
    {
        Text = text;
        Tag = "muted";
        AutoSize = true;
        Dock = DockStyle.Fill;
        Margin = new Padding(0, 2, 0, 6);
    }

    int _cw = -1, _ch;
    string? _ct;
    Font? _cf;

    public override Size GetPreferredSize(Size proposedSize)
    {
        int w = proposedSize.Width > 20 && proposedSize.Width < 100000 ? proposedSize.Width : Math.Max(200, Parent?.ClientSize.Width ?? 300);
        // l'impaginazione chiede la stessa misura molte volte a ogni ridimensionamento: si ricorda l'ultima (misurare il testo è la parte lenta)
        if (w == _cw && ReferenceEquals(_cf, Font) && _ct == Text) return new Size(w, _ch);
        var sz = TextRenderer.MeasureText(Text, Font, new Size(w, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        _cw = w; _ch = sz.Height + 2; _cf = Font; _ct = Text;
        return new Size(w, _ch);
    }
}

/// <summary>Voce dell'elenco laterale (come nelle impostazioni di Windows): si ridisegna con i colori del tema, sempre aggiornati.</summary>
sealed class NavItem : Control
{
    bool _hover, _selected;
    public event Action? Chosen;

    public NavItem(string text)
    {
        Text = text;
        Height = 38;
        Dock = DockStyle.Top;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
    }

    public bool Selected { get => _selected; set { _selected = value; Invalidate(); } }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnClick(EventArgs e) { base.OnClick(e); Chosen?.Invoke(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var parentBack = Parent?.BackColor ?? Theme.Surface;
        g.Clear(_selected ? Theme.Hover : _hover ? Color.FromArgb(Theme.Hover.A, (Theme.Hover.R + parentBack.R) / 2, (Theme.Hover.G + parentBack.G) / 2, (Theme.Hover.B + parentBack.B) / 2) : parentBack);
        if (_selected) using (var br = new SolidBrush(Theme.Accent)) g.FillRectangle(br, 0, 6, 4, Height - 12);
        using var f = new Font(Font, _selected ? FontStyle.Bold : FontStyle.Regular);
        TextRenderer.DrawText(g, Text, f, new Rectangle(16, 0, Width - 20, Height), Theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}


/// <summary>Scrittura da destra a sinistra (arabo): specchia la disposizione dei comandi.</summary>
static class RtlLayout
{
    /// <summary>Da chiamare una volta su ogni finestra, dopo che ha la sua dimensione definitiva (evento Load).</summary>
    public static void Apply(Form f)
    {
        if (!Loc.Rtl) return;
        f.RightToLeft = RightToLeft.Yes;
        f.RightToLeftLayout = false;   // lo specchio di Windows capovolgerebbe anche video e lavagna: la disposizione si specchia a mano
        Mirror(f);
    }

    /// <summary>Come Apply, ma per un pezzo costruito dopo che la finestra è già stata specchiata.</summary>
    public static void MirrorTree(Control c) { if (Loc.Rtl) Mirror(c); }

    static void Mirror(Control parent)
    {
        bool auto = parent is TableLayoutPanel or FlowLayoutPanel;   // queste disposizioni si specchiano da sole con RightToLeft
        foreach (Control c in parent.Controls)
        {
            if (c.Tag as string == "norl") continue;                 // aree di disegno (video, lavagna) restano come sono
            if (!auto)
            {
                switch (c.Dock)
                {
                    case DockStyle.Left: c.Dock = DockStyle.Right; break;
                    case DockStyle.Right: c.Dock = DockStyle.Left; break;
                    case DockStyle.None:
                        int w = parent.ClientSize.Width;
                        c.Left = w - c.Left - c.Width;
                        var a = c.Anchor;
                        bool l = (a & AnchorStyles.Left) != 0, r = (a & AnchorStyles.Right) != 0;
                        a &= ~(AnchorStyles.Left | AnchorStyles.Right);
                        if (r) a |= AnchorStyles.Left;
                        if (l) a |= AnchorStyles.Right;
                        c.Anchor = a;
                        break;
                }
            }
            c.RightToLeft = RightToLeft.Yes;
            if (c is TextBoxBase tb) tb.RightToLeft = RightToLeft.Yes;
            Mirror(c);
        }
    }
}

/// <summary>Finestre di messaggio (stesse della libreria di Windows, ma con la scrittura da destra a sinistra quando serve).</summary>
static class Msg
{
    public static DialogResult Show(IWin32Window? owner, string text, string caption = "Concilium", MessageBoxButtons buttons = MessageBoxButtons.OK,
        MessageBoxIcon icon = MessageBoxIcon.None, MessageBoxDefaultButton def = MessageBoxDefaultButton.Button1) =>
        MsgForm.Run(owner, text, caption, buttons, icon, def);

    public static DialogResult Show(string text, string caption = "Concilium", MessageBoxButtons buttons = MessageBoxButtons.OK,
        MessageBoxIcon icon = MessageBoxIcon.None, MessageBoxDefaultButton def = MessageBoxDefaultButton.Button1) =>
        MsgForm.Run(null, text, caption, buttons, icon, def);
}

/// <summary>Rete di sicurezza per le traduzioni lunghe: se il testo di un pulsante, di una casella o di un'etichetta a misura fissa non ci sta,
/// il carattere si rimpicciolisce di mezzo punto alla volta (fino a 7 pt) invece di tagliare le parole. Le traduzioni sono già scritte per starci:
/// questo scatta solo nei casi limite (nomi di dispositivo, caratteri più alti, scale di Windows insolite).</summary>
static class FitText
{
    static System.Runtime.CompilerServices.ConditionalWeakTable<Control, Font> _orig = new();      // carattere di partenza di ogni controllo
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, object> _shrunk = new();   // controlli a cui ho ridotto il carattere
    /// <summary>Dimenticare i caratteri di partenza (dopo un cambio di tema o di scala dello schermo).</summary>
    public static void Reset() => _orig = new();

    /// <summary>Riadatta i testi quando la finestra cambia dimensione o passa su un monitor con altra scala.</summary>
    public static void Hook(Form f)
    {
        var t = new System.Windows.Forms.Timer { Interval = 150 };
        t.Tick += (_, _) => { t.Stop(); if (!f.IsDisposed && f.Visible && f.WindowState != FormWindowState.Minimized) Apply(f); };
        f.SizeChanged += (_, _) => { t.Stop(); t.Start(); };
        f.DpiChanged += (_, _) => { Reset(); t.Stop(); t.Start(); };
        f.Disposed += (_, _) => t.Dispose();
    }

    public static void Apply(Control root)
    {
        foreach (Control c in root.Controls)
        {
            if (c.Name == "lazyfit" && !c.Visible) continue;   // pagina nascosta dei settaggi: si adatta quando la si apre
            Fit(c);
            Apply(c);
        }
    }

    static void Fit(Control c)
    {
        if (c.Tag as string is "norl" or "nofit") return;
        // larghezza decisa dall'impaginazione (riempie la riga, si allarga con la finestra) o adattata al testo: qui non c'è nulla da rimpicciolire.
        // Misurarla prima dell'impaginazione dava larghezze finte (circa 100 px) e riduceva i caratteri a caso nelle pagine delle impostazioni.
        // (i pulsanti già impaginati e visibili si adattano comunque: con schermi piccoli o scala alta il testo non deve uscire dal tasto)
        bool flexible = c.Dock is DockStyle.Fill or DockStyle.Top or DockStyle.Bottom
            || (c.Anchor & (AnchorStyles.Left | AnchorStyles.Right)) == (AnchorStyles.Left | AnchorStyles.Right);
        if (flexible && !(c is Button or CheckBox && c.Visible && c.Width >= 40)) return;
        if (c.AutoSize && c is not Label) return;
        bool wraps;
        int availW, extra;
        switch (c)
        {
            case Button: wraps = c.Height >= 2 * c.Font.Height; availW = c.Width - 14; extra = 6; break;
            case CheckBox or RadioButton: wraps = c.Height >= 2 * c.Font.Height; availW = c.Width - 24; extra = 2; break;
            case Label l when !l.AutoSize && l.Dock is DockStyle.None or DockStyle.Left or DockStyle.Right: wraps = true; availW = c.Width; extra = 0; break;
            default: return;
        }
        string text = c.Text;
        if (string.IsNullOrEmpty(text) || availW < 20 || c.Height < 10) return;
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | (wraps ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine);
        var baseFont = _orig.GetValue(c, x => x.Font);
        float size = baseFont.Size;
        Font f = baseFont;
        bool changed = false;
        while (size > 7f)
        {
            var m = TextRenderer.MeasureText(text, f, new Size(availW, wraps ? int.MaxValue : 0), flags);
            if (m.Width <= availW && m.Height <= c.Height - extra + 2) break;
            size -= 0.5f;
            if (changed) f.Dispose();
            f = new Font(baseFont.FontFamily, size, baseFont.Style);
            changed = true;
        }
        if (changed) { c.Font = f; _shrunk.AddOrUpdate(c, true); }
        else if (_shrunk.TryGetValue(c, out _)) { c.Font = baseFont; _shrunk.Remove(c); }
    }
}


/// <summary>Icona del programma (Concilium.ico incorporata): per tutte le finestre e per l'icona accanto all'orologio.</summary>
static class AppIcon
{
    static byte[]? _data;
    static Icon? _window;

    public static Stream Open()
    {
        if (_data == null)
        {
            using var s = typeof(AppIcon).Assembly.GetManifestResourceStream("Concilium.ico");
            if (s == null) return new MemoryStream();
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            _data = ms.ToArray();
        }
        return new MemoryStream(_data);
    }

    /// <summary>Icona delle finestre (la dimensione giusta per barra del titolo e barra delle applicazioni viene scelta da Windows).</summary>
    public static Icon? Window
    {
        get
        {
            if (_window != null) return _window;
            try { _window = new Icon(Open()); } catch { }
            return _window;
        }
    }

    /// <summary>Blu del logo → arancione (rosso e blu si scambiano, il verde dà un po' di giallo): il bianco resta bianco.</summary>
    static readonly System.Drawing.Imaging.ColorMatrix OrangeTint = new(new[]
    {
        new[] { 0f, .5f, 1f, 0, 0 }, new[] { 0f, .3f, 0, 0, 0 }, new[] { 1f, .5f, 0, 0, 0 },
        new[] { 0f, 0, 0, 1, 0 }, new[] { 0f, 0, 0, 0, 1 }
    });

    static readonly Dictionary<int, Icon> _windowNormal = new();
    /// <summary>Icona normale della finestra nella dimensione chiesta (per rimettere esplicitamente il logo dopo l'avviso arancione).</summary>
    public static Icon? WindowNormal(Size size)
    {
        int w = Math.Max(16, size.Width);
        if (_windowNormal.TryGetValue(w, out var cached)) return cached;
        try { return _windowNormal[w] = new Icon(Open(), new Size(w, w)); } catch { return Window; }
    }

    static readonly Dictionary<int, Icon> _windowAlert = new();
    /// <summary>Icona della finestra in arancione (c'è un avviso che non hai ancora visto), nella dimensione chiesta: una per la barra del titolo, una per la barra delle applicazioni.</summary>
    public static Icon? WindowAlert(Size size)
    {
        int w = Math.Max(16, size.Width);
        if (_windowAlert.TryGetValue(w, out var cached)) return cached;
        try
        {
            using var ico = new Icon(Open(), new Size(w, w));
            using var src = ico.ToBitmap();
            using var bmp = new Bitmap(w, w);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                using var ia = new System.Drawing.Imaging.ImageAttributes();
                ia.SetColorMatrix(OrangeTint);
                g.DrawImage(src, new Rectangle(0, 0, w, w), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
            return _windowAlert[w] = Icon.FromHandle(bmp.GetHicon());   // restano vive per tutta la durata del programma
        }
        catch { return null; }
    }

    /// <summary>Icona accanto all'orologio: il logo, in grigio se non sei connesso, con un puntino verde (parli) o rosso (webcam accesa) e barre rosse se sei muto:
    /// una barra «/» = microfono muto, una barra «\» = cuffie silenziate, entrambe (una X) = tutti e due.
    /// state: 0 grigio; 1..12 = 1 + puntino*4 + silenzi (puntino 0 nessuno, 1 verde, 2 rosso; silenzi: bit 1 microfono, bit 2 cuffie).</summary>
    public static Icon Tray(int state, bool alert = false)
    {
        var sz = SystemInformation.SmallIconSize;
        using var ico = new Icon(Open(), sz);
        using var src = ico.ToBitmap();
        using var bmp = new Bitmap(sz.Width, sz.Height);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.Clear(Color.Transparent);
            var dst = new Rectangle(0, 0, sz.Width, sz.Height);
            if (state == 0)
            {
                var cm = new System.Drawing.Imaging.ColorMatrix(new[]
                {
                    new[] { .3f, .3f, .3f, 0, 0 }, new[] { .59f, .59f, .59f, 0, 0 }, new[] { .11f, .11f, .11f, 0, 0 },
                    new[] { 0f, 0, 0, 1, 0 }, new[] { 0f, 0, 0, 0, 1 }
                });
                using var ia = new System.Drawing.Imaging.ImageAttributes();
                ia.SetColorMatrix(cm);
                g.DrawImage(src, dst, 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
            else if (alert)
            {
                using var ia = new System.Drawing.Imaging.ImageAttributes();
                ia.SetColorMatrix(OrangeTint);
                g.DrawImage(src, dst, 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);   // avviso non visto: logo arancione
            }
            else g.DrawImage(src, dst);
            int dotKind = state >= 1 ? (state - 1) / 4 : 0;
            int mutes = state >= 1 ? (state - 1) % 4 : 0;
            if (mutes != 0)
            {
                float pw = Math.Max(2f, sz.Width / 6f);
                using var halo = new Pen(Color.White, pw + 2f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
                using var red = new Pen(Color.FromArgb(220, 50, 47), pw) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
                if ((mutes & 1) != 0) { g.DrawLine(halo, 2, sz.Height - 3, sz.Width - 3, 2); g.DrawLine(red, 2, sz.Height - 3, sz.Width - 3, 2); }   // microfono: «/»
                if ((mutes & 2) != 0) { g.DrawLine(halo, 2, 2, sz.Width - 3, sz.Height - 3); g.DrawLine(red, 2, 2, sz.Width - 3, sz.Height - 3); }   // cuffie: «\»
            }
            if (dotKind >= 1)
            {
                int d = Math.Max(6, sz.Width * 11 / 20);
                var r = new Rectangle(sz.Width - d, sz.Height - d, d - 1, d - 1);
                using var ring = new SolidBrush(Color.White);
                g.FillEllipse(ring, r);
                r.Inflate(-1, -1);
                using var dot = new SolidBrush(dotKind == 1 ? Color.FromArgb(40, 200, 64) : Color.FromArgb(220, 50, 47));
                g.FillEllipse(dot, r);
            }
        }
        return Icon.FromHandle(bmp.GetHicon());   // restano vive per tutta la durata del programma
    }
}


/// <summary>Icone disegnate a mano (stesse per l'elenco dei presenti e per i pulsanti della home).</summary>
static class Glyphs
{
    public const int Cam = 0, Board = 1, Screen = 2, Mic = 3, Phones = 4, Transfer = 5, Gear = 6, Link = 7, Poll = 8, Vote = 9, Dice = 10, Leave = 11, Pause = 12, Play = 13, Stop = 14, Source = 15, Cursor = 16, Stats = 17, Eye = 18, Info = 19, Remote = 20,
        Pen = 21, Eraser = 22, Line = 23, Arrow = 24, Rect = 25, Ellipse = 26, Move = 27, Image = 28, Trash = 29, Undo = 30, Save = 31, Width = 32, Opacity = 33, Background = 34, Open = 35, Drop = 37, Wipe = 38, Users = 39, Plus = 40, Mirror = 41, Pin = 42, Fullscreen = 43, Send = 44;

    public static void Draw(Graphics g, int kind, Rectangle r, Color c, bool slashed = false)
    {
        float s = r.Width, w = Math.Max(1.5f, s / 10f), x = r.X, y = r.Y;
        using var pen = new Pen(c, w) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round, StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
        using var br = new SolidBrush(c);
        var old = g.SmoothingMode;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        switch (kind)
        {
            case Cam:     // webcam: corpo e obiettivo
                g.FillRectangle(br, x, y + s * 0.22f, s * 0.68f, s * 0.56f);
                g.FillPolygon(br, new[] { new PointF(x + s * 0.74f, y + s * 0.5f), new PointF(x + s, y + s * 0.28f), new PointF(x + s, y + s * 0.72f) });
                break;
            case Board:   // lavagna: tavola con un tratto a mano libera
                g.DrawRectangle(pen, x + w / 2, y + s * 0.12f, s - w, s * 0.66f);
                g.DrawLines(pen, new[] { new PointF(x + s * 0.22f, y + s * 0.55f), new PointF(x + s * 0.42f, y + s * 0.3f), new PointF(x + s * 0.6f, y + s * 0.5f), new PointF(x + s * 0.78f, y + s * 0.28f) });
                g.DrawLine(pen, x + s * 0.3f, y + s * 0.95f, x + s * 0.7f, y + s * 0.95f);
                break;
            case Screen:  // schermo: monitor con piede
                g.DrawRectangle(pen, x + w / 2, y + s * 0.1f, s - w, s * 0.62f);
                g.DrawLine(pen, x + s * 0.5f, y + s * 0.72f, x + s * 0.5f, y + s * 0.92f);
                g.DrawLine(pen, x + s * 0.28f, y + s * 0.94f, x + s * 0.72f, y + s * 0.94f);
                break;
            case Mic:     // microfono: capsula, arco, stelo
                g.FillEllipse(br, x + s * 0.35f, y + s * 0.04f, s * 0.3f, s * 0.3f);
                g.FillRectangle(br, x + s * 0.35f, y + s * 0.19f, s * 0.3f, s * 0.26f);
                g.FillEllipse(br, x + s * 0.35f, y + s * 0.3f, s * 0.3f, s * 0.3f);
                g.DrawArc(pen, x + s * 0.22f, y + s * 0.26f, s * 0.56f, s * 0.5f, 0, 180);
                g.DrawLine(pen, x + s * 0.5f, y + s * 0.76f, x + s * 0.5f, y + s * 0.92f);
                g.DrawLine(pen, x + s * 0.34f, y + s * 0.94f, x + s * 0.66f, y + s * 0.94f);
                break;
            case Phones:  // cuffie: archetto e due padiglioni
                g.DrawArc(pen, x + s * 0.14f, y + s * 0.1f, s * 0.72f, s * 0.72f, 180, 180);
                g.FillRectangle(br, x + s * 0.06f, y + s * 0.46f, s * 0.2f, s * 0.38f);
                g.FillRectangle(br, x + s * 0.74f, y + s * 0.46f, s * 0.2f, s * 0.38f);
                break;
            case Transfer: // due frecce: su e giù
                g.DrawLine(pen, x + s * 0.3f, y + s * 0.88f, x + s * 0.3f, y + s * 0.16f);
                g.DrawLines(pen, new[] { new PointF(x + s * 0.1f, y + s * 0.38f), new PointF(x + s * 0.3f, y + s * 0.14f), new PointF(x + s * 0.5f, y + s * 0.38f) });
                g.DrawLine(pen, x + s * 0.7f, y + s * 0.12f, x + s * 0.7f, y + s * 0.84f);
                g.DrawLines(pen, new[] { new PointF(x + s * 0.5f, y + s * 0.62f), new PointF(x + s * 0.7f, y + s * 0.86f), new PointF(x + s * 0.9f, y + s * 0.62f) });
                break;
            case Link:    // connessione: punto e tre archi concentrici, come il segnale di una rete
                g.FillEllipse(br, x + s * 0.42f, y + s * 0.74f, s * 0.16f, s * 0.16f);
                foreach (float rr in new[] { 0.22f, 0.4f, 0.58f })
                    g.DrawArc(pen, x + s * (0.5f - rr), y + s * (0.82f - rr), s * rr * 2, s * rr * 2, 225, 90);
                break;
            case Poll:    // sondaggio: tre barre di altezza diversa su una base
                g.FillRectangle(br, x + s * 0.12f, y + s * 0.5f, s * 0.2f, s * 0.4f);
                g.FillRectangle(br, x + s * 0.4f, y + s * 0.15f, s * 0.2f, s * 0.75f);
                g.FillRectangle(br, x + s * 0.68f, y + s * 0.35f, s * 0.2f, s * 0.55f);
                break;
            case Vote:    // votazione: urna con la scheda che entra dalla fessura
                g.DrawRectangle(pen, x + s * 0.12f + w / 2, y + s * 0.46f, s * 0.76f - w, s * 0.42f);
                g.DrawLine(pen, x + s * 0.34f, y + s * 0.58f, x + s * 0.66f, y + s * 0.58f);
                g.FillRectangle(br, x + s * 0.34f, y + s * 0.08f, s * 0.32f, s * 0.38f);
                break;
            case Leave:   // uscita: porta aperta a sinistra e freccia che esce verso destra
                g.DrawLines(pen, new[] { new PointF(x + s * 0.46f, y + s * 0.14f), new PointF(x + s * 0.14f, y + s * 0.14f), new PointF(x + s * 0.14f, y + s * 0.86f), new PointF(x + s * 0.46f, y + s * 0.86f) });
                g.DrawLine(pen, x + s * 0.36f, y + s * 0.5f, x + s * 0.88f, y + s * 0.5f);
                g.DrawLines(pen, new[] { new PointF(x + s * 0.68f, y + s * 0.3f), new PointF(x + s * 0.88f, y + s * 0.5f), new PointF(x + s * 0.68f, y + s * 0.7f) });
                break;
            case Dice:    // dado: quadrato arrotondato con cinque punti
            {
                float d = s * 0.84f, o = s * 0.08f, rr = s * 0.2f;
                using var gp = new System.Drawing.Drawing2D.GraphicsPath();
                gp.AddArc(x + o, y + o, rr * 2, rr * 2, 180, 90);
                gp.AddArc(x + o + d - rr * 2, y + o, rr * 2, rr * 2, 270, 90);
                gp.AddArc(x + o + d - rr * 2, y + o + d - rr * 2, rr * 2, rr * 2, 0, 90);
                gp.AddArc(x + o, y + o + d - rr * 2, rr * 2, rr * 2, 90, 90);
                gp.CloseFigure();
                g.DrawPath(pen, gp);
                float pr = s * 0.07f;
                foreach (var (px, py) in new[] { (0.3f, 0.3f), (0.7f, 0.3f), (0.5f, 0.5f), (0.3f, 0.7f), (0.7f, 0.7f) })
                    g.FillEllipse(br, x + s * px - pr, y + s * py - pr, pr * 2, pr * 2);
                break;
            }
            case Pause:   // pausa: due barre
                g.FillRectangle(br, x + s * 0.2f, y + s * 0.14f, s * 0.22f, s * 0.72f);
                g.FillRectangle(br, x + s * 0.58f, y + s * 0.14f, s * 0.22f, s * 0.72f);
                break;
            case Play:    // riproduci: triangolo
                g.FillPolygon(br, new[] { new PointF(x + s * 0.24f, y + s * 0.1f), new PointF(x + s * 0.24f, y + s * 0.9f), new PointF(x + s * 0.9f, y + s * 0.5f) });
                break;
            case Stop:    // ferma: quadrato
                g.FillRectangle(br, x + s * 0.16f, y + s * 0.16f, s * 0.68f, s * 0.68f);
                break;
            case Source:  // cambia sorgente: due frecce opposte
                g.DrawLine(pen, x + s * 0.1f, y + s * 0.32f, x + s * 0.88f, y + s * 0.32f);
                g.DrawLines(pen, new[] { new PointF(x + s * 0.68f, y + s * 0.12f), new PointF(x + s * 0.9f, y + s * 0.32f), new PointF(x + s * 0.68f, y + s * 0.52f) });
                g.DrawLine(pen, x + s * 0.9f, y + s * 0.7f, x + s * 0.12f, y + s * 0.7f);
                g.DrawLines(pen, new[] { new PointF(x + s * 0.32f, y + s * 0.5f), new PointF(x + s * 0.1f, y + s * 0.7f), new PointF(x + s * 0.32f, y + s * 0.9f) });
                break;
            case Cursor:  // cursore del mouse: freccia
                g.FillPolygon(br, new[] { new PointF(x + s * 0.22f, y + s * 0.06f), new PointF(x + s * 0.22f, y + s * 0.8f), new PointF(x + s * 0.4f, y + s * 0.63f),
                    new PointF(x + s * 0.54f, y + s * 0.94f), new PointF(x + s * 0.67f, y + s * 0.88f), new PointF(x + s * 0.53f, y + s * 0.58f), new PointF(x + s * 0.78f, y + s * 0.58f) });
                break;
            case Stats:   // statistiche: assi e andamento
                g.DrawLines(pen, new[] { new PointF(x + s * 0.1f, y + s * 0.1f), new PointF(x + s * 0.1f, y + s * 0.9f), new PointF(x + s * 0.94f, y + s * 0.9f) });
                g.DrawLines(pen, new[] { new PointF(x + s * 0.24f, y + s * 0.7f), new PointF(x + s * 0.44f, y + s * 0.44f), new PointF(x + s * 0.6f, y + s * 0.6f), new PointF(x + s * 0.88f, y + s * 0.2f) });
                break;
            case Eye:     // occhio: contorno a mandorla e pupilla
                g.DrawBezier(pen, x + s * 0.04f, y + s * 0.5f, x + s * 0.3f, y + s * 0.12f, x + s * 0.7f, y + s * 0.12f, x + s * 0.96f, y + s * 0.5f);
                g.DrawBezier(pen, x + s * 0.04f, y + s * 0.5f, x + s * 0.3f, y + s * 0.88f, x + s * 0.7f, y + s * 0.88f, x + s * 0.96f, y + s * 0.5f);
                g.FillEllipse(br, x + s * 0.34f, y + s * 0.34f, s * 0.32f, s * 0.32f);
                break;
            case Remote:  // controllo remoto: schermo con il cursore che lo guida
                g.DrawRectangle(pen, x + w / 2, y + s * 0.1f, s - w, s * 0.58f);
                g.DrawLine(pen, x + s * 0.22f, y + s * 0.9f, x + s * 0.5f, y + s * 0.9f);
                g.FillPolygon(br, new[] { new PointF(x + s * 0.5f, y + s * 0.34f), new PointF(x + s * 0.5f, y + s * 0.88f), new PointF(x + s * 0.63f, y + s * 0.76f),
                    new PointF(x + s * 0.72f, y + s * 0.96f), new PointF(x + s * 0.81f, y + s * 0.92f), new PointF(x + s * 0.72f, y + s * 0.72f), new PointF(x + s * 0.9f, y + s * 0.72f) });
                break;
            case Info:    // informazione: cerchio con una «i»
                g.DrawEllipse(pen, x + w / 2, y + w / 2, s - w, s - w);
                g.FillEllipse(br, x + s * 0.5f - w * 0.6f, y + s * 0.26f, w * 1.2f, w * 1.2f);
                g.DrawLine(pen, x + s * 0.5f, y + s * 0.45f, x + s * 0.5f, y + s * 0.75f);
                break;
            case Pen:     // matita
                g.FillPolygon(br, new[] { new PointF(x + s * 0.12f, y + s * 0.88f), new PointF(x + s * 0.2f, y + s * 0.6f), new PointF(x + s * 0.4f, y + s * 0.8f) });
                g.DrawPolygon(pen, new[] { new PointF(x + s * 0.24f, y + s * 0.56f), new PointF(x + s * 0.58f, y + s * 0.22f), new PointF(x + s * 0.78f, y + s * 0.42f), new PointF(x + s * 0.44f, y + s * 0.76f) });
                break;
            case Eraser:  // gomma: blocco inclinato con la metà inferiore piena
            {
                var blk = new[] { new PointF(x + s * 0.16f, y + s * 0.58f), new PointF(x + s * 0.5f, y + s * 0.2f), new PointF(x + s * 0.88f, y + s * 0.5f), new PointF(x + s * 0.54f, y + s * 0.88f) };
                g.FillPolygon(br, new[] { blk[0], new PointF(x + s * 0.5f, y + s * 0.2f), new PointF(x + s * 0.69f, y + s * 0.35f), new PointF(x + s * 0.35f, y + s * 0.73f) });
                g.DrawPolygon(pen, blk);
                break;
            }
            case Line:    // linea
                g.DrawLine(pen, x + s * 0.14f, y + s * 0.86f, x + s * 0.86f, y + s * 0.14f);
                break;
            case Arrow:   // freccia
                g.DrawLine(pen, x + s * 0.14f, y + s * 0.86f, x + s * 0.84f, y + s * 0.16f);
                g.DrawLines(pen, new[] { new PointF(x + s * 0.48f, y + s * 0.16f), new PointF(x + s * 0.84f, y + s * 0.16f), new PointF(x + s * 0.84f, y + s * 0.52f) });
                break;
            case Rect:    // rettangolo
                g.DrawRectangle(pen, x + s * 0.14f, y + s * 0.2f, s * 0.72f, s * 0.6f);
                break;
            case Ellipse: // ellisse
                g.DrawEllipse(pen, x + s * 0.1f, y + s * 0.2f, s * 0.8f, s * 0.6f);
                break;
            case Move:    // sposta: quattro frecce
                g.DrawLine(pen, x + s * 0.5f, y + s * 0.1f, x + s * 0.5f, y + s * 0.9f);
                g.DrawLine(pen, x + s * 0.1f, y + s * 0.5f, x + s * 0.9f, y + s * 0.5f);
                g.DrawLines(pen, new[] { new PointF(x + s * 0.38f, y + s * 0.24f), new PointF(x + s * 0.5f, y + s * 0.1f), new PointF(x + s * 0.62f, y + s * 0.24f) });
                g.DrawLines(pen, new[] { new PointF(x + s * 0.38f, y + s * 0.76f), new PointF(x + s * 0.5f, y + s * 0.9f), new PointF(x + s * 0.62f, y + s * 0.76f) });
                g.DrawLines(pen, new[] { new PointF(x + s * 0.24f, y + s * 0.38f), new PointF(x + s * 0.1f, y + s * 0.5f), new PointF(x + s * 0.24f, y + s * 0.62f) });
                g.DrawLines(pen, new[] { new PointF(x + s * 0.76f, y + s * 0.38f), new PointF(x + s * 0.9f, y + s * 0.5f), new PointF(x + s * 0.76f, y + s * 0.62f) });
                break;
            case Image:   // immagine: cornice, montagna e sole
                g.DrawRectangle(pen, x + s * 0.1f, y + s * 0.16f, s * 0.8f, s * 0.68f);
                g.DrawLines(pen, new[] { new PointF(x + s * 0.1f, y + s * 0.74f), new PointF(x + s * 0.38f, y + s * 0.46f), new PointF(x + s * 0.56f, y + s * 0.64f), new PointF(x + s * 0.7f, y + s * 0.52f), new PointF(x + s * 0.9f, y + s * 0.72f) });
                g.FillEllipse(br, x + s * 0.62f, y + s * 0.24f, s * 0.14f, s * 0.14f);
                break;
            case Trash:   // cestino
                g.DrawLine(pen, x + s * 0.14f, y + s * 0.24f, x + s * 0.86f, y + s * 0.24f);
                g.DrawLines(pen, new[] { new PointF(x + s * 0.38f, y + s * 0.24f), new PointF(x + s * 0.38f, y + s * 0.12f), new PointF(x + s * 0.62f, y + s * 0.12f), new PointF(x + s * 0.62f, y + s * 0.24f) });
                g.DrawPolygon(pen, new[] { new PointF(x + s * 0.22f, y + s * 0.24f), new PointF(x + s * 0.28f, y + s * 0.9f), new PointF(x + s * 0.72f, y + s * 0.9f), new PointF(x + s * 0.78f, y + s * 0.24f) });
                g.DrawLine(pen, x + s * 0.42f, y + s * 0.4f, x + s * 0.42f, y + s * 0.75f);
                g.DrawLine(pen, x + s * 0.58f, y + s * 0.4f, x + s * 0.58f, y + s * 0.75f);
                break;
            case Undo:    // annulla: freccia che torna indietro
                g.DrawBezier(pen, x + s * 0.14f, y + s * 0.4f, x + s * 0.4f, y + s * 0.12f, x + s * 0.9f, y + s * 0.2f, x + s * 0.86f, y + s * 0.8f);
                g.DrawLines(pen, new[] { new PointF(x + s * 0.34f, y + s * 0.2f), new PointF(x + s * 0.14f, y + s * 0.4f), new PointF(x + s * 0.38f, y + s * 0.56f) });
                break;
            case Save:    // salva: dischetto
                g.DrawRectangle(pen, x + s * 0.12f, y + s * 0.12f, s * 0.76f, s * 0.76f);
                g.DrawRectangle(pen, x + s * 0.3f, y + s * 0.12f, s * 0.4f, s * 0.24f);
                g.DrawRectangle(pen, x + s * 0.28f, y + s * 0.56f, s * 0.44f, s * 0.32f);
                break;
            case Width:   // spessore: tre barre sempre più grosse
                g.FillRectangle(br, x + s * 0.12f, y + s * 0.2f, s * 0.76f, s * 0.08f);
                g.FillRectangle(br, x + s * 0.12f, y + s * 0.42f, s * 0.76f, s * 0.14f);
                g.FillRectangle(br, x + s * 0.12f, y + s * 0.68f, s * 0.76f, s * 0.22f);
                break;
            case Opacity: // trasparenza: cerchio pieno a metà
                g.DrawEllipse(pen, x + s * 0.1f, y + s * 0.1f, s * 0.8f, s * 0.8f);
                g.FillPie(br, x + s * 0.1f, y + s * 0.1f, s * 0.8f, s * 0.8f, 90, 180);
                break;
            case Background: // sfondo: quadrettatura
                g.DrawRectangle(pen, x + s * 0.12f, y + s * 0.12f, s * 0.76f, s * 0.76f);
                g.DrawLine(pen, x + s * 0.37f, y + s * 0.12f, x + s * 0.37f, y + s * 0.88f);
                g.DrawLine(pen, x + s * 0.63f, y + s * 0.12f, x + s * 0.63f, y + s * 0.88f);
                g.DrawLine(pen, x + s * 0.12f, y + s * 0.37f, x + s * 0.88f, y + s * 0.37f);
                g.DrawLine(pen, x + s * 0.12f, y + s * 0.63f, x + s * 0.88f, y + s * 0.63f);
                break;
            case Open:    // apri: cartella
                g.DrawPolygon(pen, new[] { new PointF(x + s * 0.08f, y + s * 0.22f), new PointF(x + s * 0.38f, y + s * 0.22f), new PointF(x + s * 0.46f, y + s * 0.32f), new PointF(x + s * 0.92f, y + s * 0.32f), new PointF(x + s * 0.92f, y + s * 0.8f), new PointF(x + s * 0.08f, y + s * 0.8f) });
                break;
            case Drop:    // colore: goccia
            {
                using var dp = new System.Drawing.Drawing2D.GraphicsPath();
                dp.AddBezier(x + s * 0.5f, y + s * 0.06f, x + s * 0.32f, y + s * 0.34f, x + s * 0.2f, y + s * 0.5f, x + s * 0.2f, y + s * 0.66f);
                dp.AddArc(x + s * 0.2f, y + s * 0.36f, s * 0.6f, s * 0.6f, 180, -180);
                dp.AddBezier(x + s * 0.8f, y + s * 0.66f, x + s * 0.8f, y + s * 0.5f, x + s * 0.68f, y + s * 0.34f, x + s * 0.5f, y + s * 0.06f);
                g.FillPath(br, dp);
                break;
            }
            case Wipe:    // svuota: quadrato con una croce
                g.DrawRectangle(pen, x + s * 0.12f, y + s * 0.12f, s * 0.76f, s * 0.76f);
                g.DrawLine(pen, x + s * 0.3f, y + s * 0.3f, x + s * 0.7f, y + s * 0.7f);
                g.DrawLine(pen, x + s * 0.7f, y + s * 0.3f, x + s * 0.3f, y + s * 0.7f);
                break;
            case Users:   // persone: due teste con le spalle
                g.FillEllipse(br, x + s * 0.2f, y + s * 0.14f, s * 0.28f, s * 0.28f);
                g.DrawArc(pen, x + s * 0.1f, y + s * 0.5f, s * 0.48f, s * 0.5f, 180, 180);
                g.FillEllipse(br, x + s * 0.58f, y + s * 0.2f, s * 0.24f, s * 0.24f);
                g.DrawArc(pen, x + s * 0.52f, y + s * 0.54f, s * 0.4f, s * 0.44f, 180, 180);
                break;
            case Plus:    // aggiungi
                g.DrawLine(pen, x + s * 0.5f, y + s * 0.14f, x + s * 0.5f, y + s * 0.86f);
                g.DrawLine(pen, x + s * 0.14f, y + s * 0.5f, x + s * 0.86f, y + s * 0.5f);
                break;
            case Mirror:  // specchio: due triangoli ai lati di un asse tratteggiato
                g.DrawLine(pen, x + s * 0.5f, y + s * 0.08f, x + s * 0.5f, y + s * 0.24f);
                g.DrawLine(pen, x + s * 0.5f, y + s * 0.38f, x + s * 0.5f, y + s * 0.62f);
                g.DrawLine(pen, x + s * 0.5f, y + s * 0.76f, x + s * 0.5f, y + s * 0.92f);
                g.DrawPolygon(pen, new[] { new PointF(x + s * 0.4f, y + s * 0.3f), new PointF(x + s * 0.08f, y + s * 0.8f), new PointF(x + s * 0.4f, y + s * 0.8f) });
                g.FillPolygon(br, new[] { new PointF(x + s * 0.6f, y + s * 0.3f), new PointF(x + s * 0.92f, y + s * 0.8f), new PointF(x + s * 0.6f, y + s * 0.8f) });
                break;
            case Pin:     // puntina: sempre in primo piano
                g.DrawPolygon(pen, new[] { new PointF(x + s * 0.34f, y + s * 0.12f), new PointF(x + s * 0.66f, y + s * 0.12f), new PointF(x + s * 0.62f, y + s * 0.44f), new PointF(x + s * 0.78f, y + s * 0.58f), new PointF(x + s * 0.22f, y + s * 0.58f), new PointF(x + s * 0.38f, y + s * 0.44f) });
                g.DrawLine(pen, x + s * 0.5f, y + s * 0.58f, x + s * 0.5f, y + s * 0.92f);
                break;
            case Fullscreen: // schermo intero: quattro angoli
                g.DrawLines(pen, new[] { new PointF(x + s * 0.1f, y + s * 0.36f), new PointF(x + s * 0.1f, y + s * 0.1f), new PointF(x + s * 0.36f, y + s * 0.1f) });
                g.DrawLines(pen, new[] { new PointF(x + s * 0.64f, y + s * 0.1f), new PointF(x + s * 0.9f, y + s * 0.1f), new PointF(x + s * 0.9f, y + s * 0.36f) });
                g.DrawLines(pen, new[] { new PointF(x + s * 0.1f, y + s * 0.64f), new PointF(x + s * 0.1f, y + s * 0.9f), new PointF(x + s * 0.36f, y + s * 0.9f) });
                g.DrawLines(pen, new[] { new PointF(x + s * 0.9f, y + s * 0.64f), new PointF(x + s * 0.9f, y + s * 0.9f), new PointF(x + s * 0.64f, y + s * 0.9f) });
                break;
            case Send:    // invia: aeroplano di carta
                g.DrawPolygon(pen, new[] { new PointF(x + s * 0.1f, y + s * 0.14f), new PointF(x + s * 0.92f, y + s * 0.5f), new PointF(x + s * 0.1f, y + s * 0.86f), new PointF(x + s * 0.26f, y + s * 0.5f) });
                g.DrawLine(pen, x + s * 0.26f, y + s * 0.5f, x + s * 0.58f, y + s * 0.5f);
                break;
            case Gear:    // ingranaggio: 8 denti pieni con il foro al centro
            {
                float cx = x + s / 2f, cy = y + s / 2f, ro = s * 0.48f, ri = s * 0.34f, hole = s * 0.15f;
                var pts = new List<PointF>();
                for (int i = 0; i < 8; i++)
                {
                    double a0 = i * Math.PI / 4;
                    foreach (var (da, rad) in new[] { (-0.30, ri), (-0.17, ro), (0.17, ro), (0.30, ri) })
                        pts.Add(new PointF(cx + (float)Math.Cos(a0 + da) * rad, cy + (float)Math.Sin(a0 + da) * rad));
                }
                using var path = new System.Drawing.Drawing2D.GraphicsPath(System.Drawing.Drawing2D.FillMode.Alternate);
                path.AddPolygon(pts.ToArray());
                path.AddEllipse(cx - hole, cy - hole, hole * 2, hole * 2);
                g.FillPath(br, path);
                break;
            }
        }
        if (slashed)   // barrato
        {
            using var slash = new Pen(c, w * 1.3f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
            g.DrawLine(slash, x + s * 0.08f, y + s * 0.92f, x + s * 0.92f, y + s * 0.08f);
        }
        g.SmoothingMode = old;
    }

    /// <summary>Corpo di un pulsante a icona: sfondo (normale, sotto il mouse, attivo) e icona al centro.</summary>
    /// <summary>Colore pieno dello sfondo dietro il controllo (i contenitori trasparenti lasciavano gli angoli neri).</summary>
    static Color OpaqueBack(Control c)
    {
        for (var p = c.Parent; p != null; p = p.Parent)
            if (p.BackColor.A == 255) return p.BackColor;
        return Theme.Bg;
    }

    public static void PaintButton(Graphics g, Control c, int kind, bool on, bool hover, bool danger, bool slashed)
    {
        g.Clear(OpaqueBack(c));
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, c.Width - 1, c.Height - 1);
        Color fill = on ? (danger ? Theme.Danger : Theme.Accent) : hover ? Theme.Hover : Theme.Surface;
        Color border = on ? fill : Theme.Border;
        using (var path = Round(r, (int)(6 * c.DeviceDpi / 96f)))
        {
            using (var b = new SolidBrush(fill)) g.FillPath(b, path);
            using (var p = new Pen(border)) g.DrawPath(p, path);
        }
        int s = Math.Min(c.Height - (int)(14 * c.DeviceDpi / 96f), (int)(24 * c.DeviceDpi / 96f));
        var ir = new Rectangle((c.Width - s) / 2, (c.Height - s) / 2, s, s);
        Color ic = !c.Enabled ? Theme.Muted : on ? (danger ? Color.White : Theme.AccentText) : Theme.Accent;
        Draw(g, kind, ir, ic, slashed);
    }

    static System.Drawing.Drawing2D.GraphicsPath Round(Rectangle r, int rad)
    {
        var p = new System.Drawing.Drawing2D.GraphicsPath();
        int d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

/// <summary>Pulsante con la sola icona (il testo serve da suggerimento e per l'accessibilità).</summary>
sealed class GlyphButton : Button
{
    public int Kind;
    bool _hover, _active;
    /// <summary>Evidenzia il pulsante (es. condivisione in corso).</summary>
    public bool Active { get => _active; set { if (_active != value) { _active = value; Invalidate(); } } }
    public GlyphButton() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); Cursor = Cursors.Hand; }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e) => Glyphs.PaintButton(e.Graphics, this, Kind, _active, _hover, false, false);
}

/// <summary>Interruttore a icona (microfono, cuffie): quando è attivo l'icona è barrata e il fondo rosso.</summary>
sealed class GlyphToggle : CheckBox
{
    public int Kind;
    bool _hover;
    public GlyphToggle()
    {
        Appearance = Appearance.Button;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Cursor = Cursors.Hand;
    }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
    protected override void OnPaint(PaintEventArgs e) => Glyphs.PaintButton(e.Graphics, this, Kind, Checked, _hover, true, Checked);
}
