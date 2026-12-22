// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace Concilium;

/// <summary>Elenco dei trasferimenti disegnato a mano: una scheda per trasferimento, con freccia, avanzamento, velocità e stato.</summary>
sealed class TransferList : ScrollableControl
{
    List<TransferItem> _items = new();
    int _selId;
    Font? _bold;
    public event EventHandler? SelectionChanged;
    public event EventHandler? ItemActivated;
    public event Action<TransferItem, string>? ItemAction;   // "accept", "decline", "pause"
    (int Id, string Act) _hot;

    /// <summary>Pulsanti della scheda: Accetta/Rifiuta per le proposte in arrivo, Pausa/Riprendi per lo scarico in corso.</summary>
    List<(string Act, string Text, Rectangle R)> Buttons(TransferItem it, Rectangle card, Graphics? g = null)
    {
        var defs = new List<(string, string)>();
        if (it.Incoming && it.State == TransferState.Offered) { defs.Add(("accept", L("Accetta"))); defs.Add(("decline", L("Rifiuta"))); }
        else if (it.Incoming && it.State == TransferState.Active) defs.Add(("pause", it.Paused ? L("Riprendi") : L("Pausa")));
        var res = new List<(string, string, Rectangle)>();
        float k = Kit.K(this);
        int h = (int)(26 * k), gap = (int)(6 * k), x = card.Right - (int)(12 * k);
        for (int i = defs.Count - 1; i >= 0; i--)
        {
            int w = TextRenderer.MeasureText(defs[i].Item2, Font, new Size(int.MaxValue, h), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + (int)(24 * k);
            x -= w;
            res.Insert(0, (defs[i].Item1, defs[i].Item2, new Rectangle(x, card.Y + (card.Height - h) / 2, w, h)));
            x -= gap;
        }
        return res;
    }

    Rectangle CardRect(int index) { float k = Kit.K(this); int inset = (int)(3 * k); return new Rectangle(0, index * RowH + AutoScrollPosition.Y + inset, ClientSize.Width - 1, RowH - 2 * inset); }

    (int Id, string Act) ButtonAt(Point p)
    {
        int i = IndexAt(p.Y);
        if (i < 0) return (0, "");
        foreach (var b in Buttons(_items[i], CardRect(i))) if (b.R.Contains(p)) return (_items[i].Id, b.Act);
        return (0, "");
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var h = ButtonAt(e.Location);
        if (h != _hot) { _hot = h; Cursor = h.Id != 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hot.Id != 0) { _hot = (0, ""); Cursor = Cursors.Default; Invalidate(); } }
    public string EmptyText { get; set; } = "";

    public TransferList()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoScroll = true;
    }

    int RowH => (int)(66 * Kit.K(this));
    public TransferItem? Selected => _items.FirstOrDefault(i => i.Id == _selId);

    public void SetItems(IReadOnlyList<TransferItem> items)
    {
        var list = items.Reverse().ToList();   // i più recenti in alto
        _items = list;
        var min = new Size(0, list.Count * RowH);
        if (AutoScrollMinSize != min) AutoScrollMinSize = min;
        if (_selId != 0 && Selected == null) { _selId = 0; SelectionChanged?.Invoke(this, EventArgs.Empty); }
        Invalidate();
    }

    int IndexAt(int y) { int i = (y - AutoScrollPosition.Y) / RowH; return i >= 0 && i < _items.Count ? i : -1; }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var hit = ButtonAt(e.Location);
        if (hit.Id != 0 && e.Button == MouseButtons.Left)
        {
            var target = _items.FirstOrDefault(x => x.Id == hit.Id);
            if (target != null) { ItemAction?.Invoke(target, hit.Act); Invalidate(); }
            return;
        }
        int i = IndexAt(e.Y);
        int id = i < 0 ? 0 : _items[i].Id;
        if (id != _selId) { _selId = id; SelectionChanged?.Invoke(this, EventArgs.Empty); Invalidate(); }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (IndexAt(e.Y) >= 0) ItemActivated?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(); }

    protected override void Dispose(bool disposing) { if (disposing) _bold?.Dispose(); base.Dispose(disposing); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        float k = Kit.K(this);
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (_items.Count == 0)
        {
            TextRenderer.DrawText(g, EmptyText, Font, ClientRectangle, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            return;
        }
        if (_bold == null || _bold.FontFamily.Name != Font.FontFamily.Name || _bold.Size != Font.Size) { _bold?.Dispose(); _bold = new Font(Font, FontStyle.Bold); }
        const TextFormatFlags tf = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;
        int rh = RowH, inset = (int)(3 * k), pad = (int)(12 * k);
        for (int i = 0; i < _items.Count; i++)
        {
            int top = i * rh + AutoScrollPosition.Y;
            if (top + rh < 0 || top > Height) continue;
            var it = _items[i];
            var card = new Rectangle(0, top + inset, ClientSize.Width - 1, rh - 2 * inset);
            var btns = Buttons(it, card);
            bool sel = it.Id == _selId;
            using (var path = Kit.Round(card, (int)(8 * k)))
            {
                using (var br = new SolidBrush(Theme.Surface)) g.FillPath(br, path);
                using var pen = new Pen(sel ? Theme.Accent : Theme.Border, sel ? 1.6f : 1f);
                g.DrawPath(pen, path);
            }
            bool bad = it.State is TransferState.Failed or TransferState.Declined;
            bool off = it.State == TransferState.Cancelled;
            Color tone = bad ? Theme.Danger : off || it.Paused || it.State == TransferState.Offered ? Theme.Muted : Theme.Accent;

            // freccia in un cerchio: giù = ricevi, su = invia
            int d = (int)(34 * k);
            var circ = new Rectangle(card.X + pad, card.Y + (card.Height - d) / 2, d, d);
            using (var br = new SolidBrush(Color.FromArgb(38, tone))) g.FillEllipse(br, circ);
            using (var pen = new Pen(tone, Math.Max(1.8f, 1.8f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                float cx = circ.X + d / 2f, cy = circ.Y + d / 2f, h = d * 0.2f, a = d * 0.14f;
                float dir = it.Incoming ? 1 : -1;
                g.DrawLine(pen, cx, cy - h * dir, cx, cy + h * dir);
                g.DrawLines(pen, new[] { new PointF(cx - a, cy + (h - a) * dir), new PointF(cx, cy + h * dir), new PointF(cx + a, cy + (h - a) * dir) });
            }

            int left = circ.Right + pad, right = (btns.Count > 0 ? btns[0].R.X : card.Right) - pad;
            int lineH = (int)(18 * k);
            string st = TransfersForm.StateText(it) + (it.Error != null && it.State is TransferState.Failed ? " — " + it.Error : "");
            int sw = Math.Min((right - left) / 2, TextRenderer.MeasureText(g, st, Font, new Size(int.MaxValue, lineH), tf).Width);
            string title = it.Title + (it.State == TransferState.Active && it.FileCount > 1 ? "  (" + it.CurrentFile + ")" : "");
            int y1 = card.Y + (int)(8 * k);
            TextRenderer.DrawText(g, title, _bold, new Rectangle(left, y1, right - left - sw - pad, lineH), Theme.Text, tf);
            TextRenderer.DrawText(g, st, Font, new Rectangle(right - sw, y1, sw, lineH), bad ? Theme.Danger : Theme.Muted, tf | TextFormatFlags.Right);

            // barra di avanzamento
            int bh = Math.Max(4, (int)(6 * k)), by = card.Y + (int)(32 * k);
            var track = new Rectangle(left, by, right - left, bh);
            using (var tp = Kit.Round(track, bh / 2)) using (var br = new SolidBrush(Theme.Border)) g.FillPath(br, tp);
            double frac = it.State == TransferState.Done ? 1 : it.Total <= 0 ? 0 : Math.Min(1, it.Done / (double)it.Total);
            int fw = (int)(track.Width * frac);
            if (fw > 0)
            {
                var fill = new Rectangle(track.X, track.Y, Math.Max(fw, bh), bh);
                using var fp = Kit.Round(fill, bh / 2);
                using var br = new SolidBrush(tone);
                g.FillPath(br, fp);
            }

            // sotto: persona e numeri, a destra velocità
            string prog = it.Total == 0 ? "" : $"{(int)(it.Done * 100 / Math.Max(1, it.Total))}% · {FileTransferService.FormatSize(it.Done)} / {FileTransferService.FormatSize(it.Total)}";
            string info = it.PeerName + (prog.Length > 0 ? " · " + prog : "");
            string sp = TransfersForm.Speed(it);
            int spw = sp.Length == 0 ? 0 : TextRenderer.MeasureText(g, sp, Font, new Size(int.MaxValue, lineH), tf).Width + pad;
            int y2 = by + bh + (int)(4 * k);
            TextRenderer.DrawText(g, info, Font, new Rectangle(left, y2, right - left - spw, lineH), Theme.Muted, tf);
            if (spw > 0) TextRenderer.DrawText(g, sp, Font, new Rectangle(right - spw + pad, y2, spw - pad, lineH), Theme.Muted, tf | TextFormatFlags.Right);

            foreach (var b in btns)
            {
                bool primary = b.Act == "accept", hot = _hot.Id == it.Id && _hot.Act == b.Act;
                using var bp = Kit.Round(b.R, (int)(6 * k));
                using (var br = new SolidBrush(primary ? (hot ? ControlPaint.Light(Theme.Accent, 0.15f) : Theme.Accent) : hot ? Theme.Hover : Theme.Surface)) g.FillPath(br, bp);
                if (!primary) using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, bp);
                TextRenderer.DrawText(g, b.Text, Font, b.R, primary ? Theme.AccentText : Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }
    }
}

/// <summary>Finestra dei trasferimenti di file, con avanzamento, velocità e annullamento.</summary>
sealed class TransfersForm : Form
{
    readonly Func<FileTransferService?> _svc;
    readonly TransferList _list = new();
    readonly ToolIcon _send, _cancel, _open, _clear;
    readonly ToolTip _tip = new() { ShowAlways = true, InitialDelay = 350, ReshowDelay = 100 };
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 500 };
    bool _reallyClose;

    public TransfersForm(Func<FileTransferService?> svc, Action sendFiles, Action<TransferItem> accept, Action<string[]>? dropFiles = null)
    {
        _svc = svc;
        Text = L("Trasferimento file");
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = Loc.UiFont(9f);
        ClientSize = new Size(760, 360);
        MinimumSize = new Size(480, 260);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = true;
        ShowInTaskbar = true;

        ToolIcon Ico(int kind, string tip, bool primary = false, string caption = "")
        {
            var t = new ToolIcon(kind) { Primary = primary };
            if (caption.Length > 0) t.Caption = caption;
            _tip.SetToolTip(t, tip);
            return t;
        }
        _send = Ico(Glyphs.Transfer, L("Invia file…"), primary: true, caption: L("Invia file…"));
        _send.Click += (_, _) => sendFiles();
        _cancel = Ico(Glyphs.Stop, L("Annulla", "trasferimento"));
        _cancel.Click += (_, _) => { if (_list.Selected is { Finished: false } it) it.Cancel(); };
        _open = Ico(Glyphs.Open, L("Mostra nella cartella"));
        _open.Click += (_, _) => OpenFolder();
        _clear = Ico(Glyphs.Trash, L("Svuota elenco"));
        _clear.Click += (_, _) => { _svc()?.ClearFinished(); Refresh2(); };

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(10, 6, 10, 6), Tag = "bar" };
        bar.Controls.AddRange(new Control[] { _send, new ToolSep(), _cancel, _open, _clear });

        _list.Dock = DockStyle.Fill;
        _list.EmptyText = dropFiles != null ? L("Nessun trasferimento. Trascina qui dei file per inviarli.") : L("Nessun trasferimento.");
        _list.SelectionChanged += (_, _) => UpdateButtons();
        _list.ItemAction += (it, act) =>
        {
            switch (act)
            {
                case "accept": accept(it); break;
                case "decline": it.Decline(); break;
                case "pause": it.SetPaused(!it.Paused); break;
            }
            Refresh2();
        };
        _list.ItemActivated += (_, _) => OpenFolder();
        if (dropFiles != null)
        {
            // trascinare file o cartelle sulla finestra equivale a «Invia file…»
            AllowDrop = true;
            _list.AllowDrop = true;
            DragEventHandler enter = (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
            DragEventHandler drop = (_, e) =>
            {
                if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0)
                    BeginInvoke(() => dropFiles(paths));   // fuori dal ciclo di trascinamento: le finestre di conferma non devono bloccare Esplora risorse
            };
            DragEnter += enter; DragDrop += drop;
            _list.DragEnter += enter; _list.DragDrop += drop;
        }

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 10, 12, 12) };
        body.Controls.Add(_list);
        Controls.Add(body);
        Controls.Add(bar);

        _timer.Tick += (_, _) => { if (Visible) Refresh2(); };
        _timer.Start();
        FormClosing += (_, e) => { if (!_reallyClose) { e.Cancel = true; Hide(); } };
        Disposed += (_, _) => { _timer.Dispose(); _tip.Dispose(); };
        UpdateButtons();
        Theme.Apply(this);
    }

    public void Shutdown() { _timer.Stop(); _reallyClose = true; Close(); }

    void UpdateButtons()
    {
        var it = _list.Selected;
        _cancel.Enabled = it is { Finished: false };
        _open.Enabled = it is { Folder: not null };
    }

    void OpenFolder()
    {
        var it = _list.Selected;
        if (it?.Folder == null) return;
        try
        {
            if (it.FirstPath != null && File.Exists(it.FirstPath)) Process.Start("explorer.exe", $"/select,\"{it.FirstPath}\"");
            else Process.Start("explorer.exe", $"\"{it.Folder}\"");
        }
        catch { }
    }

    internal static string Speed(TransferItem it)
    {
        if (it.State != TransferState.Active || it.Paused || it.Speed <= 0) return "";
        string s = FileTransferService.FormatSize((long)it.Speed) + "/s";
        long left = it.Total - it.Done;
        if (left > 0)
        {
            int sec = (int)Math.Min(99 * 3600, left / it.Speed);
            s += sec >= 3600 ? $" · {sec / 3600}h {sec % 3600 / 60}m" : $" · {sec / 60}:{sec % 60:00}";
        }
        return s;
    }

    internal static string StateText(TransferItem it) => it.State switch
    {
        TransferState.Waiting => it.Incoming ? L("In attesa") : L("In attesa di risposta"),
        TransferState.Offered => L("Vuole inviarti dei file"),
        TransferState.Active => it.Incoming ? (it.Paused ? L("In pausa") : L("In ricezione")) : L("In invio"),
        TransferState.Done => L("Completato"),
        TransferState.Cancelled => L("Annullato"),
        TransferState.Declined => L("Rifiutato"),
        _ => L("Non riuscito")
    };

    public void RefreshNow() => Refresh2();

    void Refresh2()
    {
        _list.SetItems(_svc()?.Items() ?? new List<TransferItem>());
        UpdateButtons();
    }

}


/// <summary>Scelta di chi riceverà i file: un elenco con una spunta per ogni persona in stanza (più «Tutti» e «Nessuno»).
/// Dimensioni automatiche: i pulsanti ci sono sempre, qualunque sia il numero di persone o la scala dello schermo.</summary>
sealed class FileTargetForm : KitDialog
{
    readonly CheckList _list = new();
    readonly ToolIcon _ok = new(-1) { Caption = L("Invia"), Primary = true, Result = DialogResult.OK };
    readonly List<uint> _keys = new();

    public IEnumerable<uint> Selected => _list.CheckedIndices.Cast<int>().Select(i => _keys[i]);

    public FileTargetForm(IReadOnlyList<(uint Key, string Name)> people, uint? preselect, int fileCount) : base(L("Concilium · invia file"))
    {
        var body = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Padding = new Padding(16, 14, 16, 4), Margin = Padding.Empty };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var l1 = new Label { Text = LF("A chi vuoi inviare {0}?", LN("{0} file", "{0} file", fileCount)), AutoSize = true, MaximumSize = new Size(360, 0), Tag = "muted", Margin = new Padding(0, 0, 0, 6) };
        body.Controls.Add(l1);

        int rows = Math.Min(Math.Max(people.Count, 3), 9);
        _list.Size = new Size(360, rows * 24 + 6);
        _list.Margin = new Padding(0, 0, 0, 6);
        foreach (var p in people)
        {
            _keys.Add(p.Key);
            _list.Items.Add(p.Name, preselect == null || preselect == p.Key);   // senza una persona selezionata nell'elenco: tutti
        }
        _list.ItemCheck += (_, _) => BeginInvoke(new Action(Sync));
        body.Controls.Add(_list);

        var all = new ToolIcon(-1) { Caption = L("Tutti") };
        all.Click += (_, _) => { for (int i = 0; i < _list.Items.Count; i++) _list.SetItemChecked(i, true); };
        var none = new ToolIcon(-1) { Caption = L("Nessuno", "persone") };
        none.Click += (_, _) => { for (int i = 0; i < _list.Items.Count; i++) _list.SetItemChecked(i, false); };
        var sel = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, WrapContents = false };
        all.Margin = new Padding(0, 0, 6, 0);
        sel.Controls.Add(all); sel.Controls.Add(none);
        body.Controls.Add(sel);

        var cancel = new ToolIcon(-1) { Caption = L("Annulla"), Result = DialogResult.Cancel };
        AcceptItem = _ok; CancelItem = cancel;
        Build(body, Band(cancel, _ok), 392);
        Sync();
    }

    void Sync() => _ok.Enabled = _list.CheckedItems.Count > 0;
}
