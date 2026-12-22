// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Concilium;

/// <summary>Area video: mostra l'ultima immagine, adattata alla finestra o ingrandita (rotella) e trascinabile.</summary>
sealed class VideoPanel : Control
{
    Bitmap? _bmp;
    float _zoom;            // 0 = adatta; altrimenti fattore (1 = pixel per pixel)
    PointF _pan;            // spostamento in modalità ingrandita, in pixel dello schermo
    Point _drag;
    bool _dragging;

    // controllo remoto: quando è attivo mouse e tastiera vanno al PC di chi condivide
    bool _remote;
    long _lastMove;
    readonly HashSet<int> _downKeys = new();
    readonly HashSet<int> _downButtons = new();
    public event Action<byte[]>? RemoteInput;
    /// <summary>Sta per essere premuto Ctrl+V: prima si manda al PC remoto il testo copiato qui.</summary>
    public event Action? PasteAboutToSend;

    public bool Remote
    {
        get => _remote;
        set
        {
            if (_remote == value) return;
            if (!value) ReleaseRemote();
            _remote = value;
            Cursor = value ? Cursors.Cross : Cursors.Default;
            Invalidate();
        }
    }

    bool MapRemote(Point p, out ushort nx, out ushort ny)
    {
        nx = ny = 0;
        if (_bmp == null) return false;
        var r = Dest();
        if (r.Width < 1 || r.Height < 1 || !r.Contains(p)) return false;
        nx = (ushort)Math.Clamp((p.X - r.X) / r.Width * 65535f, 0, 65535);
        ny = (ushort)Math.Clamp((p.Y - r.Y) / r.Height * 65535f, 0, 65535);
        return true;
    }

    static int ButtonIndex(MouseButtons b) => b switch { MouseButtons.Left => 0, MouseButtons.Right => 1, MouseButtons.Middle => 2, _ => -1 };

    /// <summary>Rilascia tasti e pulsanti rimasti premuti (cambio di finestra, pausa, fine del controllo).</summary>
    public void ReleaseRemote()
    {
        foreach (int vk in _downKeys.ToList()) RemoteInput?.Invoke(InputWire.Key((ushort)vk, false, false));
        foreach (int b in _downButtons.ToList()) RemoteInput?.Invoke(InputWire.Button((byte)b, false, 0, 0));
        _downKeys.Clear();
        _downButtons.Clear();
    }

    public override bool PreProcessMessage(ref Message msg)
    {
        if (_remote && Focused && (msg.Msg == 0x100 || msg.Msg == 0x101 || msg.Msg == 0x104 || msg.Msg == 0x105))
        {
            int vk = (int)(msg.WParam.ToInt64() & 0xFFFF);
            bool down = msg.Msg == 0x100 || msg.Msg == 0x104;
            bool ext = ((msg.LParam.ToInt64() >> 24) & 1) != 0;
            int scan = (int)((msg.LParam.ToInt64() >> 16) & 0xFF);
            // Windows qui dà Maiusc/Ctrl/Alt generici: li distinguo (sinistro/destro) dal codice fisico del tasto
            if (vk == 0x10) vk = scan == 0x36 ? 0xA1 : 0xA0;
            else if (vk == 0x11) vk = ext ? 0xA3 : 0xA2;
            else if (vk == 0x12) vk = ext ? 0xA5 : 0xA4;
            if (down && vk == 0x56 && (_downKeys.Contains(0x11) || _downKeys.Contains(0xA2) || _downKeys.Contains(0xA3))) PasteAboutToSend?.Invoke();
            if (down) _downKeys.Add(vk); else _downKeys.Remove(vk);
            RemoteInput?.Invoke(InputWire.Key((ushort)vk, down, ext));
            return true;   // niente di tutto questo deve agire sul tuo PC
        }
        return base.PreProcessMessage(ref msg);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        if (_remote) ReleaseRemote();
        base.OnLostFocus(e);
    }

    /// <summary>Dove sta l'immagine sullo schermo (per le annotazioni); null se non c'è o se è ingrandita oltre la finestra.</summary>
    public Rectangle? ScreenDest()
    {
        if (_zoom > 0 || !IsHandleCreated || !Visible) return null;
        if (FindForm() is not Form f || !f.Visible || f.WindowState == FormWindowState.Minimized) return null;
        var r = Dest();
        if (r.Width < 50 || r.Height < 50) return null;
        return new Rectangle(PointToScreen(new Point((int)Math.Round(r.X), (int)Math.Round(r.Y))), new Size((int)Math.Round(r.Width), (int)Math.Round(r.Height)));
    }

    public float Zoom
    {
        get => _zoom;
        set { _zoom = value; _pan = PointF.Empty; Invalidate(); ZoomChanged?.Invoke(); }
    }
    public event Action? ZoomChanged;

    /// <summary>Strato di annotazioni disegnato sopra il video (chi guarda e può scrivere).</summary>
    public IVideoLayer? Layer { get; set; }

    string? _overlay;
    /// <summary>Messaggio al centro, sopra l'ultima immagine oscurata.</summary>
    public string? Overlay { get => _overlay; set { _overlay = value; Invalidate(); } }

    public VideoPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        BackColor = Color.Black;
        TabStop = true;
    }

    /// <summary>Copia i pixel BGRA nell'immagine mostrata.</summary>
    public void SetFrame(byte[] bgra, int w, int h)
    {
        if (w <= 0 || h <= 0 || bgra.Length < w * h * 4) return;
        if (_bmp == null || _bmp.Width != w || _bmp.Height != h)
        {
            _bmp?.Dispose();
            _bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb);
        }
        var d = _bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        try
        {
            for (int y = 0; y < h; y++)
                System.Runtime.InteropServices.Marshal.Copy(bgra, y * w * 4, d.Scan0 + y * d.Stride, w * 4);
        }
        finally { _bmp.UnlockBits(d); }
        Invalidate();
    }

    RectangleF Dest()
    {
        if (_bmp == null) return RectangleF.Empty;
        float s = _zoom <= 0 ? Math.Min((float)Width / _bmp.Width, (float)Height / _bmp.Height) : _zoom;
        float w = _bmp.Width * s, h = _bmp.Height * s;
        float x = (Width - w) / 2 + _pan.X, y = (Height - h) / 2 + _pan.Y;
        if (_zoom > 0)
        {
            // niente bordi vuoti inutili quando l'immagine è più grande della finestra
            if (w > Width) x = Math.Clamp(x, Width - w, 0);
            if (h > Height) y = Math.Clamp(y, Height - h, 0);
        }
        return new RectangleF(x, y, w, h);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Color.Black);
        if (_bmp == null) { DrawOverlay(e.Graphics); return; }
        var r = Dest();
        // la qualità alta solo quando serve davvero (forte riduzione); altrimenti il disegno costa molta CPU ad ogni quadro
        bool strongShrink = r.Width < _bmp.Width * 0.5f;
        e.Graphics.InterpolationMode = (_zoom > 0 && _zoom >= 2) ? InterpolationMode.NearestNeighbor : strongShrink ? InterpolationMode.HighQualityBilinear : InterpolationMode.Bilinear;
        e.Graphics.CompositingQuality = CompositingQuality.HighSpeed;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
        e.Graphics.DrawImage(_bmp, r);
        Layer?.Paint(e.Graphics, r);
        DrawOverlay(e.Graphics);
    }

    void DrawOverlay(Graphics g)
    {
        if (string.IsNullOrEmpty(_overlay)) return;
        using (var dim = new SolidBrush(Color.FromArgb(170, 0, 0, 0))) g.FillRectangle(dim, ClientRectangle);
        using var f = Loc.UiFont(16f, FontStyle.Bold);
        TextRenderer.DrawText(g, _overlay, f, ClientRectangle, Color.White,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_remote)
        {
            if (MapRemote(e.Location, out var wx, out var wy)) RemoteInput?.Invoke(InputWire.Wheel((short)Math.Clamp(e.Delta, -1200, 1200), false, wx, wy));
            return;
        }
        if (_bmp == null) return;
        float cur = _zoom <= 0 ? Math.Min((float)Width / _bmp.Width, (float)Height / _bmp.Height) : _zoom;
        float next = Math.Clamp(cur * (e.Delta > 0 ? 1.25f : 0.8f), 0.25f, 6f);
        _zoom = next;
        Invalidate();
        ZoomChanged?.Invoke();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (_remote)
        {
            int b = ButtonIndex(e.Button);
            if (b >= 0 && MapRemote(e.Location, out var dx, out var dy)) { _downButtons.Add(b); RemoteInput?.Invoke(InputWire.Button((byte)b, true, dx, dy)); }
            return;
        }
        if (Layer is { Active: true } ly && ly.MouseDown(e.Location, Dest(), e.Button)) return;   // si annota: il clic non sposta l'immagine
        if (e.Button == MouseButtons.Left && _zoom > 0) { _dragging = true; _drag = e.Location; Cursor = Cursors.SizeAll; }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_remote)
        {
            long now = Environment.TickCount64;
            if (now - _lastMove >= 12 && MapRemote(e.Location, out var mx, out var my)) { _lastMove = now; RemoteInput?.Invoke(InputWire.Move(mx, my)); }
            return;
        }
        if (Layer is { Active: true } lm) lm.MouseMove(e.Location, Dest(), e.Button);
        if (!_dragging) return;
        _pan = new PointF(_pan.X + e.X - _drag.X, _pan.Y + e.Y - _drag.Y);
        _drag = e.Location;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_remote)
        {
            int b = ButtonIndex(e.Button);
            if (b >= 0 && _downButtons.Remove(b))
            {
                MapRemote(e.Location, out var ux, out var uy);
                RemoteInput?.Invoke(InputWire.Button((byte)b, false, ux, uy));
            }
            return;
        }
        Layer?.MouseUp(e.Location, Dest(), e.Button);
        _dragging = false;
        Cursor = Layer is { Active: true } lc ? lc.Cur : Cursors.Default;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        Layer?.MouseLeave();
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _bmp?.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>Una finestra di visione per ogni condivisione: video, volume proprio, zoom, schermo intero, statistiche.</summary>
sealed class ViewerForm : Form
{
    readonly StreamViewer _viewer;
    readonly VideoPanel _video = new();
    readonly TableLayoutPanel _bar = new();
    readonly Label _info = new();
    readonly Label _status = new();
    readonly SliderBar _vol = new();
    readonly ToolIcon _mute = new(Glyphs.Phones) { Toggle = true, OnDanger = true };
    readonly ToolIcon _fit = new(Glyphs.Screen);
    readonly ToolIcon _full = new(Glyphs.Fullscreen);
    readonly ToolIcon _ctlBtn = new(Glyphs.Remote) { OnDanger = true, Floating = true }, _endBtn = new(Glyphs.Stop) { Danger = true, Floating = true };
    readonly ToolIcon _noteBtn = new(Glyphs.Pen) { Toggle = true, Floating = true };
    readonly ToolTip _tip = new() { ShowAlways = true, InitialDelay = 350, ReshowDelay = 100 };
    readonly RoomNet _net;
    ViewerNotes? _notes;          // le annotazioni sul video (strumenti nella barra in alto), se chi condivide te le ha permesse
    bool _noteConnecting;
    bool _controlOn, _hadControl;
    string? _note;
    long _noteUntil;
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 33 };
    readonly string _who;
    int _lastFrame = -1;
    int _tickCount;
    bool _closing;
    bool _fullscreen;
    FormBorderStyle _prevStyle;
    FormWindowState _prevState;
    Rectangle _prevBounds;

    public uint StreamerKey { get; }

    public ViewerForm(RoomNet net, uint streamerKey, string streamerName, string myName, int outDevice, float mainGain)
    {
        StreamerKey = streamerKey;
        _net = net;
        _who = streamerName;
        _viewer = new StreamViewer(net, streamerKey, myName, outDevice) { MainGain = mainGain };

        Text = LF("Schermo di {0}", streamerName);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = Loc.UiFont(9f);
        ClientSize = new Size(960, 600);
        MinimumSize = new Size(520, 360);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(30, 30, 30);
        KeyPreview = true;

        // barra in basso con la stessa logica delle impostazioni: colonne che si adattano, testi lunghi tagliati con «…» invece di sovrapporsi
        _bar.Dock = DockStyle.Bottom;
        _bar.AutoSize = true;
        _bar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _bar.ColumnCount = 5;
        _bar.RowCount = 1;
        _bar.Padding = new Padding(12, 6, 12, 6);
        _bar.Tag = "bar";
        _bar.BackColor = Theme.Surface;
        _bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));   // muta
        _bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));   // volume
        _bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));   // zoom
        _bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));   // schermo intero

        var left = new TableLayoutPanel { ColumnCount = 1, RowCount = 2, Dock = DockStyle.Fill, AutoSize = true, Tag = "plain", Margin = new Padding(0) };
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var l in new[] { _status, _info })
        {
            l.AutoSize = false;
            l.Dock = DockStyle.Fill;
            l.AutoEllipsis = true;
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.Margin = new Padding(0);
            l.Height = 20;
        }
        _info.ForeColor = Color.Gray;
        left.Controls.Add(_status, 0, 0);
        left.Controls.Add(_info, 0, 1);

        _vol.AutoSize = false;
        _vol.Height = 32;
        _vol.Dock = DockStyle.Fill;
        _vol.Margin = new Padding(0);
        _vol.Minimum = 0;
        _vol.Maximum = 200;
        _vol.Value = 100;
        _vol.SmallChange = 5;
        _vol.LargeChange = 20;
        _vol.Scroll += (_, _) => _viewer.Volume = _vol.Value / 100f;

        void Btn(ToolIcon c)
        {
            c.Anchor = AnchorStyles.Left;
            c.Margin = new Padding(8, 0, 0, 0);
        }
        _mute.CheckedChanged += (_, _) =>
        {
            _viewer.Muted = _mute.Checked;
            _mute.Slashed = _mute.Checked;
            _tip.SetToolTip(_mute, _mute.Checked ? L("MUTO") : L("Muta"));
        };
        _tip.SetToolTip(_mute, L("Muta"));
        Btn(_mute);
        _mute.Margin = new Padding(12, 0, 4, 0);

        _fit.Caption = L("Adatta");
        _fit.Click += (_, _) => { _video.Zoom = _video.Zoom <= 0 ? 1f : 0f; UpdateZoomText(); };
        _video.ZoomChanged += UpdateZoomText;
        Btn(_fit);

        _tip.SetToolTip(_full, L("Schermo intero"));
        _full.Click += (_, _) => ToggleFullscreen();
        Btn(_full);

        _bar.Controls.Add(left, 0, 0);
        _bar.Controls.Add(_mute, 1, 0);
        _bar.Controls.Add(_vol, 2, 0);
        _bar.Controls.Add(_fit, 3, 0);
        _bar.Controls.Add(_full, 4, 0);

        _video.Dock = DockStyle.Fill;
        _video.DoubleClick += (_, _) => { if (!_video.Remote) ToggleFullscreen(); };

        // controllo remoto: compare solo se chi condivide te lo ha dato
        _ctlBtn.Visible = false;
        _ctlBtn.Click += (_, _) => { _controlOn = !_controlOn; SyncControl(); _video.Focus(); };
        _video.Controls.Add(_ctlBtn);
        _endBtn.Visible = false;
        _endBtn.Caption = L("Termina il controllo");
        _endBtn.Click += (_, _) => { _viewer.SendInput(InputWire.Release()); _video.Focus(); };
        _video.Controls.Add(_endBtn);
        _noteBtn.Visible = false;
        _noteBtn.Caption = L("Annota");
        _tip.SetToolTip(_noteBtn, L("Annota lo schermo di chi condivide (te lo ha permesso)"));
        _noteBtn.Click += (_, _) => ToggleNotes();
        _video.Controls.Add(_noteBtn);
        _video.Resize += (_, _) => PlaceControlButtons();
        _video.RemoteInput += d => _viewer.SendInput(d);
        _video.PasteAboutToSend += () =>
        {
            try { if (Clipboard.ContainsText()) _viewer.SendClip(Clipboard.GetText()); } catch { }
        };
        _viewer.ClipReceived += t =>
        {
            if (IsHandleCreated && !IsDisposed) BeginInvoke(() => { try { Clipboard.SetText(t); } catch { } });
        };
        _viewer.ControlChanged += () => { if (IsHandleCreated && !IsDisposed) BeginInvoke(SyncControl); };

        Controls.Add(_video);
        Controls.Add(_bar);

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.F11 || (e.KeyCode == Keys.Enter && e.Alt)) { ToggleFullscreen(); e.Handled = true; }
            else if (e.KeyCode == Keys.Escape && _fullscreen) { ToggleFullscreen(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.Z && _notes != null) { _notes.Undo(); e.Handled = true; }   // annulla il tuo ultimo tratto
        };

        _viewer.StatusChanged += () => { if (IsHandleCreated && !IsDisposed) BeginInvoke(UpdateInfo); };
        _viewer.PausedChanged += () => { if (IsHandleCreated && !IsDisposed) BeginInvoke(UpdateInfo); };
        _timer.Tick += (_, _) => Tick();
        Shown += (_, _) => { _viewer.Start(); _timer.Start(); UpdateInfo(); };
        FormClosed += (_, _) => { _timer.Stop(); EndNotes(); _viewer.Dispose(); _tip.Dispose(); };
    
        Theme.Apply(this, false);
    }

    public void SetMainGain(float g) => _viewer.MainGain = g;

    void SyncControl()
    {
        bool granted = _viewer.HasControl;
        if (granted && !_hadControl) { _controlOn = true; Note(LF("Hai il controllo del PC di {0}: mouse e tastiera vanno al suo PC", _who), 6000); }
        if (!granted && _hadControl) { _controlOn = false; Note(LF("Il controllo del PC di {0} è terminato", _who), 6000); }
        _hadControl = granted;
        _video.Remote = granted && _controlOn;
        if (_notes != null) _notes.Enabled = !_video.Remote;   // con il controllo remoto acceso il mouse va al PC di chi condivide
        _ctlBtn.Visible = granted;
        _endBtn.Visible = granted;
        _ctlBtn.Caption = _controlOn ? L("Controllo attivo · clic per mettere in pausa") : L("Controllo in pausa · clic per riprendere");
        _ctlBtn.Checked = _controlOn;
        PlaceControlButtons();
        UpdateInfo();
    }

    /// <summary>I due pulsanti del controllo remoto stanno in alto a destra sopra il video.</summary>
    void PlaceControlButtons()
    {
        int x = _video.Width - 14;
        foreach (var b in new[] { _ctlBtn, _endBtn, _noteBtn })
        {
            if (!b.Visible) continue;
            x -= b.Width;
            b.Location = new Point(Math.Max(0, x), 10);
            x -= 8;
            b.BringToFront();
        }
    }

    /// <summary>L'icona «Annota» compare solo se chi condivide ha aperto le annotazioni e ti ha abilitato a scrivere.</summary>
    void SyncNotes()
    {
        bool offered = _net.GetStream(StreamerKey, StreamKind.Notes) != null;
        bool show = offered || _notes != null;
        if (_noteBtn.Visible != show) { _noteBtn.Visible = show; PlaceControlButtons(); }
        _noteBtn.Checked = _notes != null;
    }

    async void ToggleNotes()
    {
        if (_notes != null) { EndNotes(); SyncNotes(); return; }
        if (_noteConnecting) return;
        var si = _net.GetStream(StreamerKey, StreamKind.Notes);
        var addr = _net.AddressOf(StreamerKey);
        if (si == null || addr == null) { Note(L("Annotazioni non disponibili."), 4000); return; }
        _noteConnecting = true;
        uint me = RoomNet.Key(_net.SelfIp);
        var (sess, err) = await BoardSession.ConnectAsync(_net.SelfIp, me, addr, si.Port, _net.RoomHash,
            a => { uint k = RoomNet.Key(a); return _net.IsPeer(k) ? k : (uint?)null; });
        _noteConnecting = false;
        if (IsDisposed || _closing || _notes != null) { sess?.Dispose(); return; }
        if (sess == null) { Note(err ?? L("Annotazioni non raggiungibili."), 5000); return; }
        _notes = new ViewerNotes(sess, me, _video, this) { Enabled = !_video.Remote };
        _video.Layer = _notes;
        Controls.Add(_notes.Bar);                       // gli strumenti stanno in alto nella scheda, come nella lavagna
        Theme.ApplyTo(_notes.Bar);
        _notes.Ended += () => { if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() => { EndNotes(); SyncNotes(); })); };
        _video.Invalidate();
        SyncNotes();
    }

    void EndNotes()
    {
        var n = _notes;
        _notes = null;
        _video.Layer = null;
        if (n == null) return;
        n.Dispose();
        try { Controls.Remove(n.Bar); n.Bar.Dispose(); } catch { }
    }

    void Note(string text, int ms) { _note = text; _noteUntil = Environment.TickCount64 + ms; }

    void Tick()
    {
        _viewer.Suspended = !Visible || (TopLevel && WindowState == FormWindowState.Minimized);
        if (_viewer.Suspended) { if (++_tickCount % 30 == 0) UpdateInfo(); return; }
        int fc = _viewer.FrameCounter;
        if (fc != _lastFrame)
        {
            _lastFrame = fc;
            _viewer.WithFrame((buf, w, h) => _video.SetFrame(buf, w, h));
        }
        if (++_tickCount % 30 == 0) UpdateInfo();
    }

    void UpdateInfo()
    {
        SyncNotes();
        if (_note != null && Environment.TickCount64 > _noteUntil && !_viewer.HasControl) _note = null;
        _status.Text = _viewer.HasControl && _controlOn ? LF("Stai controllando il PC di {0}", _who) : _note ?? _viewer.Status;
        if (!_closing) _video.Overlay = _viewer.Paused ? LF("{0}: condivisione in pausa", _who) : null;
        if (_viewer.Ended && !_closing)
        {
            _closing = true;
            _video.Overlay = _viewer.Denied ? _viewer.Status : _who + ": " + _viewer.Status + "\n" + L("La finestra si chiude da sola.");
            var t = new System.Windows.Forms.Timer { Interval = 5000 };
            t.Tick += (_, _) => { t.Stop(); t.Dispose(); if (!IsDisposed) Close(); };
            t.Start();
        }
        _status.ForeColor = _viewer.Denied ? Theme.Danger : Theme.Text;
        _vol.Enabled = _mute.Enabled = _viewer.HasAudio;
        string audio = _viewer.HasAudio ? "" : L(" · senza audio");
        _info.Text = _viewer.Width > 0
            ? LF("{0}×{1} · {2} fps · {3} Mbit/s", _viewer.Width, _viewer.Height, _viewer.Fps, (_viewer.Kbps / 1000.0).ToString("0.0", System.Globalization.CultureInfo.CurrentCulture)) + audio
            : "";
        Text = LF("Schermo di {0}", _who) + (_viewer.Fps > 0 ? $" · {_viewer.Fps} fps" : "");
    }

    void UpdateZoomText() => _fit.Caption = _video.Zoom <= 0 ? "100%" : L("Adatta");

    public event Action? UndockRequested;

    void ToggleFullscreen()
    {
        if (!TopLevel) { UndockRequested?.Invoke(); if (!TopLevel) return; }   // se è una scheda, prima diventa finestra
        if (!_fullscreen)
        {
            _prevStyle = FormBorderStyle;
            _prevState = WindowState;
            _prevBounds = Bounds;
            WindowState = FormWindowState.Normal;
            FormBorderStyle = FormBorderStyle.None;
            Bounds = Screen.FromControl(this).Bounds;
            _bar.Visible = false;
            _fullscreen = true;
        }
        else
        {
            _fullscreen = false;
            _bar.Visible = true;
            FormBorderStyle = _prevStyle;
            Bounds = _prevBounds;
            WindowState = _prevState;
        }
        _video.Focus();
    }
}
