// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Concilium;

/// <summary>Riquadri delle persone nella stanza: video se la webcam è accesa, altrimenti l'iniziale e il nome.</summary>
sealed class TilePanel : Control
{
    public sealed class Tile
    {
        public uint Key;
        public string Name = "";
        public bool Self;
        public bool Mirror;
        public Bitmap? Bmp;
        public string Note = "";     // es. "Webcam spenta", "Connessione…"
        public bool HasVideo;
    }

    List<Tile> _tiles = new();
    public new uint? Focus;     // riquadro ingrandito (doppio clic)
    Dictionary<uint, Rectangle> _rects = new();
    public string? Overlay;                // numero del conto alla rovescia, scritto su ogni riquadro
    public HashSet<uint>? Voted;           // chi ha già aderito al selfie di gruppo (segno di spunta sul riquadro)

    public event Action? FocusChanged;

    public TilePanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Color.FromArgb(24, 24, 24);
    }

    public void SetTiles(List<Tile> tiles) { _tiles = tiles; Invalidate(); }

    new List<Tile> Visible() => Focus is uint f && _tiles.Any(t => t.Key == f) ? _tiles.Where(t => t.Key == f).ToList() : _tiles;

    static Dictionary<uint, Rectangle> ComputeLayout(List<Tile> vis, int width, int height)
    {
        var rects = new Dictionary<uint, Rectangle>();
        int n = vis.Count;
        if (n == 0) return rects;
        const int gap = 6;
        int bestCols = 1; double bestArea = -1;
        for (int cols = 1; cols <= n; cols++)
        {
            int rows = (n + cols - 1) / cols;
            double cw = (width - gap * (cols + 1)) / (double)cols, ch = (height - gap * (rows + 1)) / (double)rows;
            if (cw <= 0 || ch <= 0) continue;
            double w = Math.Min(cw, ch * 16 / 9), h = w * 9 / 16;
            if (w * h > bestArea) { bestArea = w * h; bestCols = cols; }
        }
        int c = bestCols, r = (n + c - 1) / c;
        int tw = (width - gap * (c + 1)) / c, th = (height - gap * (r + 1)) / r;
        // l'ultima riga, se incompleta, si centra
        for (int i = 0; i < n; i++)
        {
            int row = i / c, col = i % c;
            int inRow = row == r - 1 ? n - row * c : c;
            int x0 = gap + (width - gap * 2 - inRow * (tw + gap) + gap) / 2;
            rects[vis[i].Key] = new Rectangle(x0 + col * (tw + gap), gap + row * (th + gap), tw, th);
        }
        return rects;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var vis = Visible();
        _rects = ComputeLayout(vis, Width, Height);
        DrawTiles(e.Graphics, vis, _rects, Size, true);
    }

    /// <summary>Immagine di tutti i riquadri (senza ingrandimento, conto alla rovescia e segni di adesione): solo l'area delle webcam.</summary>
    public Bitmap Snapshot(HashSet<uint>? exclude = null)
    {
        var tiles = exclude == null ? _tiles : _tiles.Where(t => !exclude.Contains(t.Key)).ToList();
        int w = Math.Max(320, Width), h = Math.Max(180, Height);
        var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(bmp);
        DrawTiles(g, tiles, ComputeLayout(tiles, w, h), new Size(w, h), false);
        return bmp;
    }

    void DrawTiles(Graphics g, List<Tile> vis, Dictionary<uint, Rectangle> rects, Size size, bool live)
    {
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        foreach (var t in vis)
        {
            if (!rects.TryGetValue(t.Key, out var rc) || rc.Width < 10 || rc.Height < 10) continue;
            using (var br = new SolidBrush(Color.FromArgb(40, 40, 44))) g.FillRectangle(br, rc);

            bool drawn = false;
            if (t.HasVideo && t.Bmp != null)
            {
              try   // l'immagine può essere liberata dal timer mentre si disegna (cambio risoluzione, persona uscita): in quel caso si salta il fotogramma
              {
                double ar = (double)t.Bmp.Width / t.Bmp.Height;
                int w = rc.Width, h = (int)(w / ar);
                if (h > rc.Height) { h = rc.Height; w = (int)(h * ar); }
                var dst = new Rectangle(rc.X + (rc.Width - w) / 2, rc.Y + (rc.Height - h) / 2, w, h);
                g.InterpolationMode = InterpolationMode.Bilinear;
                if (t.Mirror)
                    g.DrawImage(t.Bmp, new[] { new Point(dst.Right, dst.Y), new Point(dst.X, dst.Y), new Point(dst.Right, dst.Bottom) });
                else
                    g.DrawImage(t.Bmp, dst);
                drawn = true;
              }
              catch (ArgumentException) { }
            }
            if (!drawn)
            {
                int d = Math.Min(rc.Width, rc.Height) / 3;
                var circle = new Rectangle(rc.X + (rc.Width - d) / 2, rc.Y + (rc.Height - d) / 2 - 8, d, d);
                using (var br = new SolidBrush(ColorFor(t.Key))) g.FillEllipse(br, circle);
                string initial = t.Name.Length > 0 ? t.Name.Substring(0, 1).ToUpperInvariant() : "?";
                using (var f = Loc.UiFont(Math.Max(10, d / 3.2f), FontStyle.Bold))
                    TextRenderer.DrawText(g, initial, f, circle, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                if (t.Note.Length > 0)
                    TextRenderer.DrawText(g, t.Note, Font, new Rectangle(rc.X, circle.Bottom + 6, rc.Width, 20), Color.Silver, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top);
            }

            // nome in basso a sinistra
            string label = t.Self ? t.Name + " (tu)" : t.Name;
            var sz = TextRenderer.MeasureText(g, label, Font);
            var lr = new Rectangle(rc.X + 6, rc.Bottom - sz.Height - 10, sz.Width + 12, sz.Height + 4);
            using (var br = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) g.FillRectangle(br, lr);
            TextRenderer.DrawText(g, label, Font, new Point(lr.X + 6, lr.Y + 2), Color.White);

            if (!live) continue;
            // selfie di gruppo: spunta su chi ha aderito, numero grande su ogni riquadro durante il conto alla rovescia
            if (Voted != null && Voted.Contains(t.Key))
            {
                var ck = new Rectangle(rc.Right - 34, rc.Y + 8, 26, 26);
                using (var br = new SolidBrush(Color.FromArgb(40, 170, 80))) g.FillEllipse(br, ck);
                TextRenderer.DrawText(g, "✓", Font, ck, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            if (!string.IsNullOrEmpty(Overlay))
            {
                using (var br = new SolidBrush(Color.FromArgb(110, 0, 0, 0))) g.FillRectangle(br, rc);
                using var f = Loc.UiFont(Math.Max(24f, Math.Min(rc.Width, rc.Height) / 2.2f), FontStyle.Bold);
                TextRenderer.DrawText(g, Overlay, f, rc, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
        if (vis.Count == 0)
            TextRenderer.DrawText(g, L("Entra nella stanza per vedere le persone"), Font, new Rectangle(Point.Empty, size), Color.Gray,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    static Color ColorFor(uint key)
    {
        Color[] pal = { Color.FromArgb(70, 110, 200), Color.FromArgb(180, 90, 70), Color.FromArgb(70, 150, 110), Color.FromArgb(150, 90, 170), Color.FromArgb(190, 140, 50), Color.FromArgb(60, 140, 160) };
        return pal[key % (uint)pal.Length];
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (Focus != null) { Focus = null; FocusChanged?.Invoke(); Invalidate(); return; }
        foreach (var kv in _rects)
            if (kv.Value.Contains(e.Location)) { Focus = kv.Key; FocusChanged?.Invoke(); Invalidate(); return; }
    }
}

/// <summary>Finestra unica con le webcam di tutta la stanza (anche la tua): ridimensionabile e fissabile in primo piano.</summary>
sealed class WebcamForm : Form
{
    readonly Func<RoomNet?> _net;
    readonly Func<WebcamStreamer?> _cam;
    readonly Func<string> _myName;
    readonly Settings _s;
    readonly Action _save;

    readonly FlowLayoutPanel _bar = new();
    readonly ToolIcon _preview, _live, _settings, _addCam, _mirror, _top, _selfie;
    readonly ToolTip _tip = new() { ShowAlways = true, InitialDelay = 350, ReshowDelay = 100 };
    readonly Label _info = new();
    readonly Label _note = new();
    readonly TilePanel _tiles = new();
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 33 };

    readonly Dictionary<uint, StreamViewer> _viewers = new();
    readonly Dictionary<uint, long> _retryAt = new();
    readonly Dictionary<uint, Bitmap> _bitmaps = new();
    readonly Dictionary<uint, int> _counters = new();

    /// <summary>Le impostazioni di sistema sono cambiate dalla finestra dei settaggi.</summary>
    public void SyncFromSettings()
    {
        _mirror.Checked = _s.CamMirror;
        _top.Checked = _s.CamTopMost;
    }
    Bitmap? _selfBmp;
    int _selfCounter = -1;
    int _tick;
    bool _syncing, _reallyClose;

    // ---- selfie di gruppo
    sealed class SelfieState
    {
        public uint Id, Initiator;
        public long Started, GoAt;      // GoAt = 0: conto alla rovescia non ancora partito
        public HashSet<uint> Votes = new();
    }
    const long SelfieWindowMs = 10000, SelfieCountMs = 3000;
    SelfieState? _sf;
    readonly HashSet<uint> _sfDeclined = new();            // chi ha rifiutato (non è richiesto e non compare nell'immagine)
    readonly HashSet<uint> _sfRefused = new();             // richieste a cui ho già risposto «rifiuto»
    readonly Dictionary<uint, long> _sfLastStart = new();  // ultima richiesta di ciascuno: massimo una ogni 5 minuti
    const long SelfieIntervalMs = 5 * 60 * 1000;
    readonly HashSet<uint> _sfDone = new();   // richieste già concluse: i pacchetti in ritardo non ne fanno ripartire una nuova
    RoomNet? _sfNet;
    uint _selfKey;
    List<uint> _videoKeys = new();
    long _noteUntil;
    /// <summary>Selfie salvato (percorso, chiavi di chi ha partecipato tranne te): chi ospita la finestra lo invia.</summary>
    public event Action<string, List<uint>>? SelfieSaved;
    /// <summary>Qualcuno propone un selfie di gruppo (nome): la finestra principale avvisa se questa non è in primo piano.</summary>
    public event Action<string>? SelfieRequested;

    public WebcamForm(Func<RoomNet?> net, Func<WebcamStreamer?> cam, Func<string> myName, Settings s, Action save)
    {
        _net = net; _cam = cam; _myName = myName; _s = s; _save = save;

        Text = L("Webcam");
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = Loc.UiFont(9f);
        ClientSize = new Size(900, 560);
        MinimumSize = new Size(480, 320);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(24, 24, 24);
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = true;
        ShowInTaskbar = true;

        _bar.Dock = DockStyle.Top;
        _bar.AutoSize = true;
        _bar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _bar.WrapContents = true;
        _bar.Padding = new Padding(12, 8, 12, 6);
        _bar.Tag = "bar";
        _bar.BackColor = Theme.Surface;

        ToolIcon Ico(int kind, string tip, bool toggle = false, bool onDanger = false, string caption = "")
        {
            var t = new ToolIcon(kind) { Toggle = toggle, OnDanger = onDanger };
            if (caption.Length > 0) t.Caption = caption;
            _tip.SetToolTip(t, tip);
            return t;
        }
        _preview = Ico(Glyphs.Eye, L("Anteprima"), toggle: true);
        _live = Ico(Glyphs.Cam, L("Trasmetti"), toggle: true, onDanger: true);
        _addCam = Ico(Glyphs.Plus, L("Aggiungi webcam"));
        _addCam.Click += (_, _) => ShowAddMenu();
        _settings = Ico(Glyphs.Gear, L("Impostazioni…"));
        _settings.Click += (_, _) => OpenSettings();
        _mirror = Ico(Glyphs.Mirror, L("Specchio (solo per te)"), toggle: true);
        _mirror.Checked = _s.CamMirror;
        _mirror.CheckedChanged += (_, _) => { _s.CamMirror = _mirror.Checked; _save(); };
        _top = Ico(Glyphs.Pin, L("Sempre in primo piano"), toggle: true);
        _top.Checked = _s.CamTopMost;
        TopMost = _top.Checked;
        _top.CheckedChanged += (_, _) => { TopMost = _top.Checked; _s.CamTopMost = _top.Checked; _save(); };

        _info.AutoSize = true;
        _info.ForeColor = Color.DimGray;
        _info.Margin = new Padding(6, 9, 3, 3);

        _selfie = Ico(Glyphs.Users, L("Selfie di gruppo"), caption: L("Selfie di gruppo"));
        _selfie.Click += (_, _) => SelfieClick();

        _note.AutoSize = true;
        _note.ForeColor = Theme.Accent;
        _note.Margin = new Padding(3, 9, 3, 3);
        _note.Tag = "nofit";

        _bar.Controls.AddRange(new Control[] { _preview, _live, _addCam, new ToolSep(), _selfie, _mirror, _top, _settings, _info, _note });

        _tiles.Dock = DockStyle.Fill;
        Controls.Add(_tiles);
        Controls.Add(_bar);
        _tiles.BringToFront();

        _preview.CheckedChanged += (_, _) => { if (!_syncing) TogglePreview(); };
        _live.CheckedChanged += (_, _) => { if (!_syncing) ToggleLive(); };

        _timer.Tick += (_, _) => OnTick();
        VisibleChanged += (_, _) =>
        {
            if (Visible) { _timer.Start(); }
            else
            {
                _timer.Stop();
                DisposeViewers();   // nascosta (anche solo cambiando scheda): la webcam continua, si fermano solo le anteprime degli altri
            }
        };
        FormClosing += (_, e) =>
        {
            if (_reallyClose) return;
            e.Cancel = true;
            var c = _cam();
            if (c != null && c.CameraOn) c.StopCamera();   // chiusa davvero (x della scheda o della finestra): la webcam si spegne e smette di trasmettere
            Hide();
        };
    
        Disposed += (_, _) => _tip.Dispose();
        Theme.Apply(this, false);
    }

    public void Shutdown() { if (_sfNet != null) _sfNet.SelfieReceived -= OnSelfieNet; _timer.Stop(); DisposeViewers(); _reallyClose = true; Close(); }

    // ---------------------------------------------------------------- comandi

    void TogglePreview()
    {
        var c = _cam();
        if (c == null) { SyncUi(); return; }
        try
        {
            if (_preview.Checked) { ApplySettingsToCam(c); c.StartCamera(); }
            else if (!c.IsLive) c.StopCamera();
        }
        catch (Exception ex) { Fail(ex.Message); }
        SyncUi();
    }

    void ToggleLive()
    {
        var c = _cam();
        if (c == null) { SyncUi(); return; }
        try
        {
            if (_live.Checked)
            {
                ApplySettingsToCam(c);
                c.GoLive();
            }
            else
            {
                c.StopLive();
                c.StopCamera();   // «Spegni webcam»: spenge tutto
            }
        }
        catch (Exception ex) { Fail(ex.Message); }
        SyncUi();
    }

    void Fail(string msg)
    {
        Diag.Log("Webcam: " + msg);
        Msg.Show(this, msg, "Webcam", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    public void ApplySettingsToCam(WebcamStreamer c)
    {
        c.DeviceLink = _s.CamDevice;
        c.ModeKey = _s.CamMode.Length > 0 ? _s.CamMode : null;
        c.Quality = _s.CamQuality;
        c.Blur = _s.CamBlur;
        c.Count = _s.CamCount;
        c.ExtraLinks = _s.CamExtra;
        c.AllowNew = _s.CamAllowNew;
    }

    /// <summary>Menu rapido: aggiunge un'altra webcam al tuo riquadro (fino a 4) o ne toglie una.</summary>
    void ShowAddMenu()
    {
        var c = _cam();
        if (c == null) return;
        List<CameraDevice> devs;
        try { devs = CameraSource.Devices(); } catch { devs = new(); }
        var extra = _s.CamExtra.Take(Math.Max(0, _s.CamCount - 1)).Where(x => !string.IsNullOrEmpty(x)).ToList();
        var used = new HashSet<string>(extra) { _s.CamDevice.Length > 0 ? _s.CamDevice : devs.FirstOrDefault()?.Link ?? "" };
        var menu = new ContextMenuStrip();
        int count = 1 + extra.Count;
        if (count >= 4) menu.Items.Add(new ToolStripMenuItem(L("Massimo 4 webcam")) { Enabled = false });
        else
        {
            var free = devs.Where(d => !used.Contains(d.Link)).ToList();
            if (free.Count == 0) menu.Items.Add(new ToolStripMenuItem(L("Nessun'altra webcam disponibile")) { Enabled = false });
            foreach (var d in free)
            {
                string link = d.Link;
                menu.Items.Add(d.Name, null, (_, _) => SetExtras(c, extra.Append(link).ToList()));
            }
        }
        if (extra.Count > 0)
        {
            menu.Items.Add(new ToolStripSeparator());
            foreach (var link in extra)
            {
                string l2 = link;
                string name = devs.FirstOrDefault(d => d.Link == l2)?.Name ?? l2;
                menu.Items.Add(LF("Togli: {0}", name), null, (_, _) => SetExtras(c, extra.Where(x => x != l2).ToList()));
            }
        }
        menu.Show(_addCam, new Point(0, _addCam.Height));
    }

    void SetExtras(WebcamStreamer c, List<string> extra)
    {
        _s.CamCount = 1 + extra.Count;
        var arr = new string[3];
        for (int i = 0; i < extra.Count && i < 3; i++) arr[i] = extra[i];
        _s.CamExtra = arr;
        ApplySettingsToCam(c);
        _save();
        try { if (c.CameraOn) c.Restart(); }
        catch (Exception ex) { Fail(ex.Message); }
        if (c.ExtraError != null) Fail(c.ExtraError);
        SyncUi();
    }

    void OpenSettings()
    {
        var c = _cam();
        if (c == null) return;
        using var f = new WebcamSettingsForm(_s, c, _net, _save);
        f.TopMost = TopMost;   // se questa finestra sta sempre in primo piano, le impostazioni devono stare sopra
        f.ShowDialog(this);
    }

    /// <summary>Allinea pulsanti e testi allo stato reale (chiamato anche dagli eventi della webcam).</summary>
    public void SyncUi()
    {
        var c = _cam();
        _syncing = true;
        bool live = c?.IsLive == true, on = c?.CameraOn == true;
        _live.Checked = live;
        _preview.Checked = on && !live;   // in onda l'anteprima è per forza accesa: il tasto resta spento e non cliccabile
        _preview.Enabled = c != null && !live;
        _live.Enabled = c != null;
        _tip.SetToolTip(_live, live ? L("Spegni webcam") : L("Trasmetti"));
        _syncing = false;
    }

    // ---------------------------------------------------------------- aggiornamento riquadri

    void OnTick()
    {
        var net = _net();
        var cam = _cam();
        if (net == null) { _sf = null; _tiles.Overlay = null; _tiles.Voted = null; _tiles.SetTiles(new()); return; }
        if (!ReferenceEquals(net, _sfNet))
        {
            if (_sfNet != null) _sfNet.SelfieReceived -= OnSelfieNet;
            _sfNet = net;
            net.SelfieReceived += OnSelfieNet;
            _sf = null;
        }

        if (++_tick % 15 == 0) SyncViewers(net);

        var members = net.GetMembers();
        var tiles = new List<TilePanel.Tile>();
        bool changed = false;
        foreach (var (key, name, self, _, _) in members)
        {
            if (self) _selfKey = key;
            var t = new TilePanel.Tile { Key = key, Name = name, Self = self };
            if (self)
            {
                t.Mirror = _mirror.Checked;
                if (cam != null && cam.CameraOn)
                {
                    cam.WithPreview((buf, w, h) => { Update(ref _selfBmp, buf, w, h); changed = true; }, ref _selfCounter);
                    if (_selfBmp != null) { t.Bmp = _selfBmp; t.HasVideo = true; }
                }
                else { t.Note = L("Webcam spenta"); }
            }
            else
            {
                if (_viewers.TryGetValue(key, out var v))
                {
                    int last = _counters.TryGetValue(key, out int lc) ? lc : -1;
                    if (v.FrameCounter != last && v.Width > 0)
                    {
                        _bitmaps.TryGetValue(key, out var bmp);
                        v.WithFrame((buf, w, h) => Update(ref bmp, buf, w, h));
                        if (bmp != null) _bitmaps[key] = bmp;
                        _counters[key] = v.FrameCounter;
                        changed = true;
                    }
                    if (_bitmaps.TryGetValue(key, out var b2) && v.FrameCounter > 0) { t.Bmp = b2; t.HasVideo = true; }
                    else t.Note = v.Status;
                }
                else
                {
                    t.Note = net.GetStream(key, StreamKind.Cam) != null ? L("Connessione…") : L("Webcam spenta");
                }
            }
            tiles.Add(t);
        }
        _videoKeys = tiles.Where(t => t.HasVideo).Select(t => t.Key).ToList();
        SelfieTick(net);
        _tiles.SetTiles(tiles);
        if (!changed) { /* niente di nuovo: Invalidate già chiamato da SetTiles, ma è leggero */ }

        if (_tick % 30 == 0) UpdateInfo(cam);
    }

    // ---------------------------------------------------------------- selfie di gruppo

    void SetNote(string text, long ms = 6000) { _note.Text = text; _noteUntil = Environment.TickCount64 + ms; }

    void SelfieClick()
    {
        var net = _net();
        var cam = _cam();
        if (net == null) return;
        if (cam == null || !cam.CameraOn) { SetNote(L("Accendi la webcam per fare il selfie di gruppo.")); return; }
        if (_s.SelfieDecline) { SetNote(L("Hai rifiutato i selfie di gruppo nelle impostazioni.")); return; }
        if (_sf == null)
        {
            long since = Environment.TickCount64 - (_sfLastStart.TryGetValue(_selfKey, out long ls) ? ls : -SelfieIntervalMs);
            if (since < SelfieIntervalMs)
            {
                SetNote(LF("Puoi chiedere un selfie di gruppo una volta ogni 5 minuti: riprova tra {0} secondi.", (SelfieIntervalMs - since + 999) / 1000));
                return;
            }
            if (_videoKeys.Count < 2) { SetNote(L("Servono almeno due webcam accese per il selfie di gruppo.")); return; }
            _sf = new SelfieState { Id = (uint)Random.Shared.Next(1, int.MaxValue), Initiator = _selfKey, Started = Environment.TickCount64 };
            _sf.Votes.Add(_selfKey);
            _sfDeclined.Clear();
            _sfLastStart[_selfKey] = _sf.Started;
            net.SendSelfie(1, _sf.Id);
        }
        else if (_sf.Votes.Add(_selfKey))
            net.SendSelfie(1, _sf.Id);
    }

    void OnSelfieNet(uint from, byte op, uint id)
    {
        if (!IsHandleCreated || IsDisposed) return;
        try { BeginInvoke(new Action(() => HandleSelfie(from, op, id))); } catch { }
    }

    void HandleSelfie(uint from, byte op, uint id)
    {
        long now = Environment.TickCount64;
        var cam = _cam();
        switch (op)
        {
            case 1:
                if (_sfDone.Contains(id)) break;
                if (_s.SelfieDecline)
                {
                    // nessuna richiesta all'utente: rispondo solo, una volta, che non partecipo
                    if (_sfRefused.Add(id)) _sfNet?.SendSelfie(4, id);
                    break;
                }
                if (_sf == null)
                {
                    if (_sfLastStart.TryGetValue(from, out long last) && now - last < SelfieIntervalMs) break;   // troppe richieste da questa persona
                    _sfLastStart[from] = now;
                    _sf = new SelfieState { Id = id, Initiator = from, Started = now };
                    _sf.Votes.Add(from);
                    var name = _tiles_name(from);
                    SetNote(LF("{0} propone un selfie di gruppo: premi il pulsante entro 10 secondi.", name), 10000);
                    if (cam != null && cam.CameraOn) SelfieRequested?.Invoke(name);   // se la tua webcam è spenta non puoi partecipare: niente avviso
                }
                else if (_sf.Id == id) _sf.Votes.Add(from);
                else if (id < _sf.Id && _sf.GoAt == 0)
                {
                    // due persone hanno premuto insieme: vince la richiesta con l'id più basso
                    bool iVoted = _sf.Votes.Contains(_selfKey);
                    _sfLastStart[from] = now;
                    _sf = new SelfieState { Id = id, Initiator = from, Started = now };
                    _sf.Votes.Add(from);
                    if (iVoted) { _sf.Votes.Add(_selfKey); _sfNet?.SendSelfie(1, id); }
                }
                break;
            case 4:
                _sfDeclined.Add(from);
                break;
            case 2:
                if (_sf != null && _sf.Id == id && _sf.Initiator == from && _sf.GoAt == 0) _sf.GoAt = now + SelfieCountMs;
                break;
            case 3:
                if (_sf != null && _sf.Id == id && _sf.Initiator == from)
                {
                    _sfDone.Add(id);
                    _sf = null;
                    SetNote(L("Selfie di gruppo annullato: non tutti hanno premuto in tempo."));
                }
                break;
        }
    }

    string _tiles_name(uint key)
    {
        var net = _net();
        if (net != null)
            foreach (var (k, name, _, _, _) in net.GetMembers()) if (k == key) return name;
        return "?";
    }

    void SelfieTick(RoomNet net)
    {
        long now = Environment.TickCount64;
        var sf = _sf;
        if (_note.Text.Length > 0 && now > _noteUntil) _note.Text = "";

        if (sf != null)
        {
            bool mine = sf.Initiator == _selfKey;
            if (sf.GoAt == 0)
            {
                if (mine)
                {
                    var need = _videoKeys.Where(k => !_sfDeclined.Contains(k) || k == _selfKey).ToList();
                    if (need.Count >= 2 && need.All(sf.Votes.Contains))
                    {
                        sf.GoAt = now + SelfieCountMs;
                        net.SendSelfie(2, sf.Id);
                    }
                    else if (now - sf.Started > SelfieWindowMs)
                    {
                        net.SendSelfie(3, sf.Id);
                        _sfDone.Add(sf.Id);
                        _sf = null; sf = null;
                        SetNote(L("Selfie di gruppo annullato: non tutti hanno premuto in tempo."));
                    }
                }
                else if (now - sf.Started > SelfieWindowMs + 3000) { _sfDone.Add(sf.Id); _sf = null; sf = null; }   // chi l'aveva proposto non risponde più
            }
            else if (now >= sf.GoAt)
            {
                _sfDone.Add(sf.Id);
                _sf = null;
                _tiles.Overlay = null;
                if (mine) SelfieCapture(sf);
                sf = null;
            }
        }

        _tiles.Voted = sf?.Votes;
        _tiles.Overlay = sf != null && sf.GoAt != 0 ? ((sf.GoAt - now + 999) / 1000).ToString() : null;

        string text;
        if (sf == null) text = L("Selfie di gruppo");
        else
        {
            var req = _videoKeys.Where(k => !_sfDeclined.Contains(k)).ToList();
            int have = req.Count(sf.Votes.Contains), need = Math.Max(req.Count, have);
            text = LF(sf.Votes.Contains(_selfKey) ? "In attesa ({0}/{1})" : "Partecipa ({0}/{1})", have, need);
        }
        if (_selfie.Caption != text) { _selfie.Caption = text; _tip.SetToolTip(_selfie, text); }
        bool enable = sf == null || (sf.GoAt == 0 && !sf.Votes.Contains(_selfKey));
        if (_selfie.Enabled != enable) _selfie.Enabled = enable;
    }

    void SelfieCapture(SelfieState sf)
    {
        try
        {
            string dir = _s.ReceiveDir;   // i selfie stanno nella cartella dei file ricevuti
            try { Directory.CreateDirectory(dir); } catch { dir = Path.GetTempPath(); }   // cartella non valida o non scrivibile: cartella temporanea
            string path = Path.Combine(dir, L("Selfie di gruppo") + " " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".png");
            using (var bmp = _tiles.Snapshot(_sfDeclined)) bmp.Save(path, ImageFormat.Png);
            SetNote(LF("Selfie di gruppo salvato: {0}", path), 12000);
            SelfieSaved?.Invoke(path, sf.Votes.Where(k => k != _selfKey).ToList());
        }
        catch (Exception ex) { Diag.Log("Selfie: " + ex.Message); }
    }

    static void Update(ref Bitmap? bmp, byte[] bgra, int w, int h)
    {
        if (w <= 0 || h <= 0 || bgra.Length < w * h * 4) return;   // dimensioni e buffer non ancora allineati (cambio risoluzione)
        if (bmp == null || bmp.Width != w || bmp.Height != h)
        {
            bmp?.Dispose();
            bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb);
        }
        var d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        try
        {
            for (int y = 0; y < h; y++)
                System.Runtime.InteropServices.Marshal.Copy(bgra, y * w * 4, d.Scan0 + y * d.Stride, w * 4);
        }
        finally { bmp.UnlockBits(d); }
    }

    void UpdateInfo(WebcamStreamer? c)
    {
        if (c == null || !c.CameraOn) { _info.Text = ""; return; }
        var s = c.Stats;
        string cam = c.DeviceName ?? "";
        _info.Text = c.IsLive
            ? LF("{0} · {1} {2}×{3} · {4} fps · {5} Mbit/s · {6}", cam, s.Level, s.Width, s.Height, s.Fps, (s.Kbps / 1000.0).ToString("0.0", System.Globalization.CultureInfo.CurrentCulture), LN("{0} spettatore", "{0} spettatori", s.Viewers))
            : cam + L(" · solo anteprima (nessuno ti vede)");
    }

    void SyncViewers(RoomNet net)
    {
        long now = Environment.TickCount64;
        var want = net.GetStreams(StreamKind.Cam).Select(s => s.Key).ToHashSet();
        foreach (var key in _viewers.Keys.ToList())
        {
            if (!want.Contains(key) || _viewers[key].Ended)
            {
                bool ended = _viewers[key].Ended;
                DisposeViewer(key);
                if (ended && want.Contains(key)) _retryAt[key] = now + 4000;
            }
        }
        foreach (var key in want)
        {
            if (_viewers.ContainsKey(key)) continue;
            if (_retryAt.TryGetValue(key, out long at) && now < at) continue;
            var v = new StreamViewer(net, key, _myName(), -1, StreamKind.Cam);
            _viewers[key] = v;
            v.Start();
        }
    }

    void DisposeViewer(uint key)
    {
        if (_viewers.Remove(key, out var v)) v.Dispose();
        if (_bitmaps.Remove(key, out var b)) b.Dispose();
        _counters.Remove(key);
    }

    void DisposeViewers()
    {
        foreach (var k in _viewers.Keys.ToList()) DisposeViewer(k);
        _retryAt.Clear();
    }
}
