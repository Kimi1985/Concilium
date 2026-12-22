// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Drawing.Drawing2D;

namespace Concilium;

/// <summary>
/// Gli strumenti di disegno, uguali per la lavagna (in una barra orizzontale) e per le annotazioni sullo schermo (in colonna):
/// penna, figure, gomma, «Muovi immagine», colore, spessore e trasparenza, annulla, cancella i miei, immagini.
/// Chi li usa mette i tre gruppi dove vuole e può aggiungere le sue icone ad <see cref="Actions"/>.
/// </summary>
sealed class BoardToolset
{
    static readonly int[] Palette =
    {
        unchecked((int)0xFF1B1D23), unchecked((int)0xFFFFFFFF), unchecked((int)0xFFE53935), unchecked((int)0xFFFB8C00),
        unchecked((int)0xFFFDD835), unchecked((int)0xFF43A047), unchecked((int)0xFF1E88E5), unchecked((int)0xFF8E24AA)
    };

    readonly BoardSession _s;
    readonly BoardCanvas _canvas;
    readonly Func<IWin32Window> _own;
    readonly ToolTip _tip;
    readonly ToolIcon _pen, _line, _arrow, _rect, _ell, _eraser, _select, _color, _addImg, _delImg;
    readonly ToolIcon[] _palIcons;
    readonly SliderBar _width = new() { Minimum = 1, Maximum = 40, Value = 4, SmallChange = 1, LargeChange = 5 };
    readonly SliderBar _penTr = new() { Minimum = 0, Maximum = 90, Value = 0, SmallChange = 1, LargeChange = 5 };
    readonly Label _widthVal = new(), _penVal = new();
    int _argb = Palette[0];
    bool _ready;

    /// <summary>Penne e figure, colore e spessore, azioni (annulla, cancella i miei, immagini).</summary>
    public readonly FlowLayoutPanel Pens, Colors, Actions;
    public readonly Flyout ColorFly, StrokeFly;

    /// <param name="host">La finestra che ospita i menu a comparsa (colore, spessore).</param>
    /// <param name="left">Se la finestra è una colonna a destra, i menu si aprono verso sinistra.</param>
    /// <param name="own">Finestra «madre» delle finestre di dialogo.</param>
    public BoardToolset(BoardSession s, BoardCanvas canvas, Form host, ILeftHost? left, ToolTip tip, Func<IWin32Window> own)
    {
        _s = s; _canvas = canvas; _tip = tip; _own = own;

        _pen = Ico(Glyphs.Pen, L("Penna"), radio: true);
        _line = Ico(Glyphs.Line, L("Linea"), radio: true);
        _arrow = Ico(Glyphs.Arrow, L("Freccia"), radio: true);
        _rect = Ico(Glyphs.Rect, L("Rettangolo"), radio: true);
        _ell = Ico(Glyphs.Ellipse, L("Ellisse"), radio: true);
        _eraser = Ico(Glyphs.Eraser, L("Gomma"), radio: true);
        _select = Ico(Glyphs.Move, L("Muovi immagine"), radio: true);
        foreach (var rb in new[] { _pen, _line, _arrow, _rect, _ell, _eraser, _select })
            rb.CheckedChanged += (_, _) =>
            {
                _canvas.Eraser = _eraser.Checked;
                _canvas.Shape = _line.Checked ? ShapeKind.Line : _arrow.Checked ? ShapeKind.Arrow : _rect.Checked ? ShapeKind.Rect : _ell.Checked ? ShapeKind.Ellipse : ShapeKind.Free;
                _canvas.SelectMode = _select.Checked;
                _canvas.Cursor = _select.Checked ? Cursors.Default : _s.CanWrite ? Cursors.Cross : Cursors.Default;
                _canvas.Invalidate();
            };
        _pen.Checked = true;
        Pens = Group(_pen, _line, _arrow, _rect, _ell, _eraser, _select);

        // colore: pannellino con la tavolozza
        _color = Ico(Glyphs.Drop, L("Colore"));
        var colorFly = ColorFly = new Flyout(_color, host, left);
        var pal = new List<ToolIcon>();
        foreach (int c in Palette)
        {
            var sw = new ToolIcon(0) { Swatch = Color.FromArgb(c) };
            sw.Click += (_, _) => { PickColor(c); colorFly.Dismiss(); };
            pal.Add(sw);
        }
        _palIcons = pal.ToArray();
        var other = Ico(Glyphs.Drop, L("Altro…"), caption: L("Altro…"));
        other.Click += (_, _) =>
        {
            colorFly.Dismiss();
            using var d = new ColorDialog { Color = Color.FromArgb(_argb), FullOpen = true };
            if (d.ShowDialog(_own()) == DialogResult.OK) PickColor(d.Color.ToArgb() | unchecked((int)0xFF000000));
        };
        colorFly.AddRow(_palIcons);
        colorFly.AddRow(other);
        _color.Click += (_, _) => colorFly.Toggle();

        // spessore e trasparenza della penna
        var strokeBtn = Ico(Glyphs.Width, L("Spessore e trasparenza"));
        var strokeFly = StrokeFly = new Flyout(strokeBtn, host, left);
        int lw = new[] { "Spessore", "Trasparenza penna", "Trasparenza sfondo" }.Max(t => TextRenderer.MeasureText(L(t), host.Font).Width) + 6;
        strokeFly.AddRow(RowLbl("Spessore", lw), _width, ValLbl(_widthVal));
        strokeFly.AddRow(RowLbl("Trasparenza penna", lw), _penTr, ValLbl(_penVal));
        strokeBtn.Click += (_, _) => strokeFly.Toggle();
        Colors = Group(_color, strokeBtn);
        LabelWidth = lw;

        var undo = Ico(Glyphs.Undo, L("Annulla", "annulla l'ultimo tratto"));
        undo.Click += (_, _) => _s.UndoMine();
        var clearMine = Ico(Glyphs.Trash, L("Cancella i miei"));
        clearMine.Click += (_, _) =>
        {
            if (Msg.Show(_own(), L("Cancellare tutto quello che hai disegnato o aggiunto tu sulla lavagna? Il lavoro degli altri non viene toccato."), "Concilium",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes) _s.ClearMine();
        };
        _addImg = Ico(Glyphs.Image, L("Immagine…"));
        _addImg.Click += (_, _) => AddImageClick();
        _delImg = Ico(Glyphs.Image, L("Elimina immagine"));
        _delImg.Slashed = true;
        _delImg.Enabled = false;
        _delImg.Click += (_, _) => _canvas.DeleteSelected();
        _canvas.SelectionChanged += () => _delImg.Enabled = _canvas.HasSelection;
        Actions = Group(undo, clearMine, _addImg, _delImg);

        _width.Scroll += (_, _) => ApplyPen();
        _penTr.Scroll += (_, _) => ApplyPen();
        PickColor(_argb);
        ApplyPen();
        _ready = true;
    }

    /// <summary>Larghezza del più largo dei due menu (serve a una colonna per riservare lo spazio prima di mostrarsi).</summary>
    public int FlyoutWidth => Math.Max(ColorFly.PreferredWidth(), StrokeFly.PreferredWidth());

    /// <summary>Larghezza delle etichette dei cursori (la stessa serve a chi aggiunge altre righe ai menu).</summary>
    public int LabelWidth { get; }

    // ---------------------------------------------------------------- costruzione

    /// <summary>Icona con il suo suggerimento.</summary>
    public static ToolIcon Ico(ToolTip tip, int kind, string text, bool radio = false, bool toggle = false, bool danger = false, bool primary = false, string caption = "")
    {
        var t = new ToolIcon(kind) { Radio = radio, Toggle = toggle, Danger = danger, Primary = primary };
        if (caption.Length > 0) t.Caption = caption;
        tip.SetToolTip(t, text);
        return t;
    }

    ToolIcon Ico(int kind, string text, bool radio = false, string caption = "") => Ico(_tip, kind, text, radio: radio, caption: caption);

    public static Label RowLbl(string t, int w) => new() { Text = L(t), AutoSize = true, MinimumSize = new Size(w, 0), Margin = new Padding(0, 7, 6, 0) };
    public static Label ValLbl(Label v) { v.AutoSize = true; v.MinimumSize = new Size(46, 0); v.Margin = new Padding(4, 7, 0, 0); return v; }

    /// <summary>Raggruppa dei comandi che devono andare a capo insieme.</summary>
    public static FlowLayoutPanel Group(params Control[] items)
    {
        var g = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Tag = "plain", Margin = new Padding(0), Padding = Padding.Empty };
        g.Controls.AddRange(items);
        return g;
    }

    // ---------------------------------------------------------------- penna

    public void PickColor(int argb)
    {
        _argb = argb | unchecked((int)0xFF000000);
        _color.Underline = Color.FromArgb(_argb);
        foreach (var p in _palIcons) p.Checked = p.Swatch is { } sc && (sc.ToArgb() | unchecked((int)0xFF000000)) == _argb;
        if (_ready) { if (_eraser.Checked || _select.Checked) _pen.Checked = true; ApplyPen(); }   // figure e penna restano com'erano; da gomma o «Muovi» si torna alla penna
    }

    void ApplyPen()
    {
        _widthVal.Text = _width.Value + " px";
        _penVal.Text = _penTr.Value + " %";
        int alpha = (int)Math.Round((100 - _penTr.Value) * 2.55);
        _canvas.PenArgb = (_argb & 0xFFFFFF) | (alpha << 24);
        _canvas.PenWidth = _width.Value;
    }

    // ---------------------------------------------------------------- immagini

    /// <summary>Sceglie un'immagine dal PC, la riduce (max 1600 px, circa 4 MB) e la mette sulla lavagna.</summary>
    void AddImageClick()
    {
        if (!_s.CanWrite) { _canvas.Notify(L("Non hai il permesso di scrivere sulla lavagna"), 2500, true); return; }
        using var d = new OpenFileDialog { Title = L("Scegli un'immagine"), Filter = L("Immagini") + "|*.png;*.jpg;*.jpeg;*.bmp;*.gif|" + L("Tutti i file") + "|*.*" };
        if (d.ShowDialog(_own()) != DialogResult.OK) return;
        PlaceImageFile(d.FileName);
    }

    public static bool DropHasImage(IDataObject? d) =>
        d != null && (d.GetDataPresent(DataFormats.Bitmap) || (d.GetData(DataFormats.FileDrop) is string[] fs && fs.Any(IsImageFile)));

    static readonly string[] ImageExts = { ".png", ".jpg", ".jpeg", ".bmp", ".gif" };
    public static bool IsImageFile(string f) => ImageExts.Contains(Path.GetExtension(f).ToLowerInvariant());

    /// <summary>Immagine trascinata sulla lavagna (file o bitmap).</summary>
    public void Drop(IDataObject data)
    {
        if (!_s.CanWrite) { _canvas.Notify(L("Non hai il permesso di scrivere sulla lavagna"), 2500, true); return; }
        if (data.GetData(DataFormats.FileDrop) is string[] files && files.FirstOrDefault(IsImageFile) is { } f) { PlaceImageFile(f); return; }
        if (data.GetData(DataFormats.Bitmap) is Image bmp) TryPlace(bmp);
    }

    void PlaceImageFile(string path)
    {
        try
        {
            if (new FileInfo(path).Length > 100L * 1024 * 1024) throw new InvalidDataException(L("file troppo grande"));
            using var img = Image.FromFile(path);
            PlaceImage(img);
        }
        catch (Exception ex) { Fail(ex); }
    }

    void TryPlace(Image img)
    {
        try { PlaceImage(img); }
        catch (Exception ex) { Fail(ex); }
    }

    void Fail(Exception ex) =>
        Msg.Show(_own(), LF("Non riesco a usare questa immagine: {0}", ex.Message), "Concilium", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    /// <summary>Immagine incollata (Ctrl+V). Restituisce true se c'era qualcosa da incollare.</summary>
    public bool PasteImage()
    {
        try
        {
            string? file = null;
            Image? img = null;
            if (Clipboard.ContainsImage()) { img = Clipboard.GetImage(); if (img == null) return false; }
            else if (Clipboard.ContainsFileDropList()) { file = Clipboard.GetFileDropList().Cast<string>().FirstOrDefault(IsImageFile); if (file == null) return false; }
            else return false;
            using (img)
            {
                if (!_s.CanWrite) { _canvas.Notify(L("Non hai il permesso di scrivere sulla lavagna"), 2500, true); return true; }
                if (img != null) TryPlace(img); else PlaceImageFile(file!);
            }
            return true;
        }
        catch { return false; }
    }

    /// <summary>Riduce l'immagine e la mette sulla lavagna.</summary>
    void PlaceImage(Image img)
    {
        if (img.Width < 1 || img.Height < 1 || (long)img.Width * img.Height > 200_000_000) throw new InvalidDataException(L("immagine non valida"));
        bool alpha = Image.IsAlphaPixelFormat(img.PixelFormat);
        float k = Math.Min(1f, 1600f / Math.Max(img.Width, img.Height));
        byte[]? data = null;
        int pw = 0, ph = 0;
        for (int attempt = 0; attempt < 7 && data == null; attempt++, k *= 0.7f)
        {
            pw = Math.Max(1, (int)(img.Width * k)); ph = Math.Max(1, (int)(img.Height * k));
            using var bmp = new Bitmap(pw, ph, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(img, 0, 0, pw, ph);
            }
            using var ms = new MemoryStream();
            if (alpha) bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            else
            {
                var codec = System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == System.Drawing.Imaging.ImageFormat.Jpeg.Guid);
                using var ep = new System.Drawing.Imaging.EncoderParameters(1);
                ep.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 85L);
                bmp.Save(ms, codec, ep);
            }
            if (ms.Length <= BoardSession.MaxImageBytes) data = ms.ToArray();
        }
        if (data == null) throw new InvalidDataException(L("immagine troppo pesante"));
        _select.Checked = true;
        _canvas.PlaceImage(data, pw, ph);
    }
}
