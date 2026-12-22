// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Net;
using System.Runtime.InteropServices;

namespace Concilium;

sealed partial class MainForm : Form
{
    const int LeftW = 345;   // larghezza fissa della colonna delle stanze (la chat non scende sotto questa larghezza)

    sealed record Row(uint Key, bool Self, string Name, string Text, string Ping, bool Speaking, bool Cam, bool Board, bool Screen, bool MicMuted, bool OutMuted,
        bool Header = false, bool Other = false, int Count = 0, bool Locked = false, bool Current = false, bool Unreach = false);

    readonly Settings _s = Settings.Load();

    readonly TextBox _name = new();
    readonly TextBox _ip = new();
    readonly Button _join = new();
    readonly Label _status = new();
    readonly ComboBox _mic = new();
    readonly ComboBox _spk = new();
    readonly TrackBar _micVol = new();
    readonly TrackBar _spkVol = new();
    readonly GlyphToggle _micMute = new() { Kind = Glyphs.Mic };
    readonly GlyphToggle _spkMute = new() { Kind = Glyphs.Phones };
    readonly CheckBox _nc = new();
    readonly GlyphButton _adv = new() { Kind = Glyphs.Gear };
    readonly GlyphButton _connBtn = new() { Kind = Glyphs.Link };
    readonly Label _loginErr = new();
    Control? _loginView, _homeView;
    long _statusUntil;
    readonly FlickerFreeList _list = new();
    readonly ToolTip _tip = new();
    string _tipText = "";
    readonly System.Windows.Forms.Timer _tick = new() { Interval = 150 };
    List<Row> _rows = new();
    bool _rowsDirty;   // da ricostruire anche se le righe risultano uguali (es. dopo l'uscita da una stanza l'elenco va svuotato)
    uint? _selKey;                 // persona selezionata nell'elenco
    bool _rebuilding;
    ChatPane _chatPane = null!;
    readonly TextBox _msg = new();
    readonly GlyphButton _share = new() { Kind = Glyphs.Screen };
    readonly GlyphButton _transfers = new() { Kind = Glyphs.Transfer };
    readonly GlyphButton _camBtn = new() { Kind = Glyphs.Cam };
    readonly GlyphButton _boardBtn = new() { Kind = Glyphs.Board };
    WebcamStreamer? _cam;
    WebcamForm? _camForm;
    HashSet<uint> _camSharers = new();

    // lavagna
    BoardSession? _board;
    BoardPerms? _boardPerms;
    BoardForm? _boardForm;
    HashSet<uint> _boardOwners = new();
    bool _boardConnecting;
    FileTransferService? _files;
    TransfersForm? _transfersForm;
    ShareForm? _shareForm;
    readonly Dictionary<uint, ViewerForm> _viewers = new();
    HashSet<uint> _sharers = new();
    bool _sharingNow;
    SettingsForm? _settingsForm;
    readonly ToolIcon _send = new(Glyphs.Send) { Primary = true };

    readonly List<(int Id, string Name)> _ins = AudioEngine.InputDevices();
    readonly List<(int Id, string Name)> _outs = AudioEngine.OutputDevices();

    RoomNet? _net;
    AudioEngine? _audio;

    // stanze: dopo l'accesso (IP e nome) si è nell'atrio con l'elenco delle stanze; da lì si entra o se ne crea una
    RoomDirectory? _dir;
    bool _loggedIn;
    string? _roomName;
    bool _roomLocked;
    byte[] _roomCheck = new byte[8];
    readonly Label _netNote = new();
    Font? _hdrFont, _nameFont, _italFont;
    string _noteSig = "", _noteShown = "";
    DateTime _noteSince;

    // icona vicino all'orologio: 0 = non connesso, 1 = connesso, 2 = parli, 3 = muto
    readonly NotifyIcon _tray = new();
    MiniGlyph? _diceIcon;
    DiceForm? _diceForm;
    readonly Icon[] _icons = Enumerable.Range(0, 13).Select(MakeIcon).ToArray();
    int _iconState = -1;
    string _trayText = "";

    public MainForm()
    {
        AudioEngine.LoadPersonal(_s.Personal);
        _chatPane = new ChatPane(_chatLog, false) { Modern = _s.ChatModern };
        var personalTimer = new System.Windows.Forms.Timer { Interval = 800 };
        personalTimer.Tick += (_, _) => { personalTimer.Stop(); _s.Personal = AudioEngine.SnapshotPersonal(); _s.Save(); };
        AudioEngine.PersonalChanged += () => { if (IsHandleCreated) BeginInvoke(new Action(() => { personalTimer.Stop(); personalTimer.Start(); })); };
        Text = "Concilium";
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(940, 680);
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        StartPosition = FormStartPosition.CenterScreen;
        Font = Loc.UiFont(9f);

        // ---- proprietà e comportamento dei controlli; la disposizione è in BuildLayout()
        _name.MaxLength = 13;
        _name.PlaceholderText = L("il tuo nome");
        _name.Text = _s.Name.Length > 13 ? _s.Name[..13] : _s.Name;

        _ip.PlaceholderText = L("es. 10.8.0.5");
        _ip.Text = _s.Ip;

        _join.Text = L("Entra");
        _join.Tag = "accent";
        _join.Click += (_, _) => { if (!_loggedIn) Login(); };

        // Invio vale L("Entra") solo dentro i campi nome, IP e password (non c'è un pulsante predefinito per tutta la finestra)
        foreach (var box in new[] { _name, _ip })
            box.KeyDown += (_, e) =>
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                if (!_loggedIn) Login();
            };

        _status.Font = Loc.UiFont(9f);
        _status.AutoEllipsis = true;
        _status.TextAlign = ContentAlignment.MiddleLeft;

        SetupCombo(_mic, _ins, _s.Mic);
        SetupSlider(_micVol, _s.MicVol);
        SetupMute(_micMute);

        SetupCombo(_spk, _outs, _s.Output);
        SetupSlider(_spkVol, _s.OutVol);
        SetupMute(_spkMute);

        _nc.Text = L("Cancellazione del rumore");
        _nc.Checked = _s.NoiseCancel;

        _connBtn.Text = L("Connesso");
        _connBtn.Click += (_, _) =>
        {
            if (!_loggedIn) return;
            if ((_board?.IsHost == true ? ConfirmBoardLoss() : Msg.Show(this, L("Vuoi tornare alla schermata di accesso?"), "Concilium", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)) { Logout(); _s.LoggedOut = true; SaveSettings(); }
        };   // torna all'accesso (nome e IP); l'uscita da una stanza è l'icona accanto al suo nome
        _adv.Text = L("Settaggi");
        _adv.Click += (_, _) =>
        {
            if (_settingsForm is { IsDisposed: false } sf0)   // accesa = aperta: se è la scheda davanti il clic la chiude, altrimenti la porta davanti
            {
                if (_docks.TryGetValue("settings", out var sd) && sd.Docked && _tabSel != "settings") SelectTab("settings");
                else if (_docks.TryGetValue("settings", out var sd2) && sd2.Docked) CloseTab("settings");
                else if (_docks.TryGetValue("settings", out var sd3) && !sd3.Docked) { if (sf0.WindowState == FormWindowState.Minimized) sf0.WindowState = FormWindowState.Normal; sf0.Activate(); }   // finestra: in primo piano
                else sf0.Close();
                return;
            }
            var f = _settingsForm = new SettingsForm(_s, () => _audio, () => (_outs[_spk.SelectedIndex].Id, _spkVol.Value / 100f), () => { SaveSettings(); ApplyMediaSettings(); ApplyDice(); ApplyChatStyle(); }, MakeAudioBridge());
            f.FormClosed += (_, _) =>
            {
                _settingsForm = null;
                _adv.Active = false;
                if (_diceIcon != null) _diceIcon.Visible = _s.DiceEnabled;
                if (!_s.DiceEnabled) { try { _diceForm?.Close(); } catch { } }
                if (f.RestartRequested && !IsDisposed)
                    BeginInvoke(() =>
                    {
                        // la nuova copia aspetta un attimo che questa abbia liberato le porte di rete
                        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, "--riavvio") { UseShellExecute = true }); } catch { }
                        _restarting = true;
                        Close();
                    });
            };
            _adv.Active = true;
            OpenTab("settings", L("Settaggi"), f);   // una scheda della home; con doppio clic o trascinandola diventa finestra
        };

        _share.Text = L("Condividi schermo…");
        _share.Click += (_, _) =>
        {
            // se condividi già: con la scheda davanti il clic ferma, altrimenti porta davanti scheda/finestra con l'anteprima
            if (_shareForm != null && _shareForm.Sharing)
            {
                bool front = _docks.TryGetValue("share", out var sd) && IsOpen("share") && sd.Docked && _tabSel == "share";
                if (front) _shareForm.Stop(); else OpenShare();
            }
            else OpenShare();
        };

        _transfers.Text = L("Trasferimenti…");
        _transfers.Click += (_, _) =>
        {
            // accesa = aperta: se è la scheda davanti il clic la chiude, se è dietro la porta davanti
            if (!IsOpen("transfers")) ShowTransfers();
            else if (_docks["transfers"].Docked && _tabSel != "transfers") SelectTab("transfers");
            else if (_docks["transfers"].Docked) CloseTab("transfers");
            else if (_transfersForm != null) { if (_transfersForm.WindowState == FormWindowState.Minimized) _transfersForm.WindowState = FormWindowState.Normal; _transfersForm.Activate(); }   // finestra: in primo piano
        };

        _camBtn.Text = L("Webcam…");
        _camBtn.Click += (_, _) =>
        {
            // accesa (webcam trasmessa): scheda davanti = spegne la webcam, scheda dietro = la porta davanti, finestra = la porta in primo piano
            if (_cam?.CameraOn == true && _camForm is { IsDisposed: false } && IsOpen("cam"))
            {
                var cd = _docks["cam"];
                if (!cd.Docked) { OpenWebcams(); return; }
                if (_tabSel != "cam") { SelectTab("cam"); return; }
                try { _cam.StopCamera(); } catch { }
                _camForm.SyncUi();
                return;
            }
            OpenWebcams();
        };
        _boardBtn.Text = L("Lavagna…");
        _boardBtn.Click += (_, _) =>
        {
            // accesa: scheda davanti = la chiude (con la solita conferma), scheda dietro = la porta davanti, finestra = la porta in primo piano
            if (_board != null && _boardForm is { IsDisposed: false } && _docks.TryGetValue("board", out var bd))
            {
                if (!bd.Docked) { OpenBoard(); return; }
                if (_tabSel != "board") { SelectTab("board"); return; }
                CloseTab("board");
                return;
            }
            OpenBoard();
        };

        _list.AllowDrop = true;   // trascina file o cartelle sul nome di una persona per inviarglieli
        _list.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true && _net != null ? DragDropEffects.Copy : DragDropEffects.None;
        _list.DragOver += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true && _net != null ? DragDropEffects.Copy : DragDropEffects.None;
        _list.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is not string[] paths || _net == null) return;
            int idx = _list.IndexFromPoint(_list.PointToClient(new Point(e.X, e.Y)));
            if (idx < 0 || idx >= _rows.Count || _rows[idx].Header || _rows[idx].Other) { SetStatus(L("Trascina i file sul nome di una persona."), true); return; }
            var row = _rows[idx];
            if (row.Self) { SetStatus(L("Non puoi inviare file a te stesso."), true); return; }
            SendPaths(new[] { row.Key }, paths);
        };

        _list.DrawMode = DrawMode.OwnerDrawFixed;
        _list.ItemHeight = 30;
        _list.IntegralHeight = false;
        _list.BorderStyle = BorderStyle.None;
        _list.Tag = "flat";
        _list.SelectionMode = SelectionMode.One;
        _list.DrawItem += DrawRow;
        _list.SelectedIndexChanged += (_, _) =>
        {
            if (_rebuilding) return;
            _selKey = _list.SelectedIndex >= 0 && _list.SelectedIndex < _rows.Count && !_rows[_list.SelectedIndex].Header && !_rows[_list.SelectedIndex].Other ? _rows[_list.SelectedIndex].Key : null;
            SyncWhisperTarget();
        };
        _list.MouseDown += ListMouseDown;
        _list.MouseMove += ListMouseMove;
        _list.MouseLeave += (_, _) => { _list.Cursor = Cursors.Default; SetTip(""); };
        _list.DoubleClick += (_, _) =>   // doppio clic su un nome = scrivigli in privato
        {
            int si = _list.SelectedIndex;
            if (si >= 0 && si < _rows.Count && _rows[si].Header) { JoinRoomNamed(_rows[si].Name); return; }   // doppio clic su una stanza = entra (o passa) in quella stanza
            if (_selKey is not uint key || _net == null) return;
            if (_net.GetStream(key) != null) { OpenViewer(key); return; }
            OpenPrivate(key);
        };

        _tick.Tick += (_, _) => { RefreshList(); UpdateTray(); SyncViewers(); UpdateActive(); UpdateNetNote(); };
        _tick.Start();

        _msg.MaxLength = 300;
        _msg.PlaceholderText = L("Scrivi un messaggio…");
        _msg.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down) { e.SuppressKeyPress = true; e.Handled = true; HistoryStep(e.KeyCode == Keys.Up ? -1 : 1); return; }
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            SendChat();
        };
        _tip.SetToolTip(_send, L("Invia"));
        _send.Click += (_, _) => SendChat();

        _micMute.CheckedChanged += (_, _) => { StyleMute(_micMute); if (_audio != null) _audio.MicMuted = _micMute.Checked; _audio?.PlayMuteCue(_micMute.Checked, true); SendFlags(); RememberMute(); };
        _spkMute.CheckedChanged += (_, _) => { if (_spkMute.Checked && _s.MuteMicWithPhones && !_micMute.Checked) _micMute.Checked = true; StyleMute(_spkMute); if (_audio != null) _audio.OutMuted = _spkMute.Checked; _audio?.PlayMuteCue(_spkMute.Checked, false); SendFlags(); RememberMute(); };

        BuildLayout();
        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 768);
        MinimumSize = Size.Empty;
        ClientSize = new Size(Math.Min(16 + LeftW + 12 + LeftW + 16, wa.Width), Math.Min(460, wa.Height));
        MinimumSize = new Size(Math.Min(Width, wa.Width), Math.Min(Height, wa.Height));   // la chat non scende sotto la larghezza delle stanze, mai oltre lo schermo
        // il minimo si ricorda in misure «logiche» (a 96 dpi): spostando la finestra su un altro schermo, con altra scala, si ricalcola da qui
        // e non da quello che è diventato dopo i vari ingrandimenti e riduzioni (prima restava troppo alto e non si poteva più rimpicciolire)
        _minLogical = new Size((int)Math.Round(MinimumSize.Width * 96f / DeviceDpi), (int)Math.Round(MinimumSize.Height * 96f / DeviceDpi));
        // dimensioni e posizione si applicano dopo il ridimensionamento automatico di Windows (scala dello schermo): prima, ogni apertura le avrebbe ingrandite
        Load += (_, _) => ApplyHomeBounds();
        ResizeEnd += (_, _) => { CaptureHomeBounds(); try { SaveSettings(); } catch { } };   // dopo ogni spostamento o ridimensionamento

        Icon = AppIcon.Window ?? _icons[1];
        _tray.Icon = _icons[0];
        _tray.Text = "Concilium · " + L("non connesso");
        _tray.Visible = true;
        if (!_s.TrayPinned) _ = Task.Delay(4000).ContinueWith(_ => PinTrayIcon());   // una volta sola: l'icona accanto all'orologio resta visibile senza passare dalle opzioni di Windows
        _tray.MouseClick += (_, e) =>   // clic sull'icona = porta la finestra davanti
        {
            if (e.Button != MouseButtons.Left) return;
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        };

        Theme.Set(_s.Theme);
        Theme.Apply(this);
        _voteTimer.Tick += (_, _) =>
        {
            if (_vote is not { } v) return;
            // chi ha indetto chiude allo scadere; gli altri aspettano il suo risultato (5 s di margine) e poi usano quello che hanno visto
            if (DateTime.UtcNow >= v.Ends.AddSeconds(v.Mine ? 0 : 5)) FinishVote();
        };
        Theme.Changed += () => { if (!IsDisposed) { _rowsDirty = true; RefreshList(); UpdateStatus(); } };

        Shown += (_, _) =>
        {
            // dopo una chiusura voluta valgono le impostazioni; dopo un crash o un riavvio microfono e cuffie tornano com'erano
            bool byUser = _s.LastExitByUser;
            _s.LastExitByUser = false;   // la chiusura voluta lo rimette a vero: se non succede, la sessione è finita da sola
            if (!byUser) { _restoreMute = true; _micMute.Checked = _s.LastMicMuted; _spkMute.Checked = _s.LastOutMuted; }
            _muteTrack = true;
            SaveSettings();
            if (_s.AutoStart != 0) AutoStart.Apply(_s.AutoStart);   // tiene aggiornato il percorso se il programma è stato spostato
            bool ready = _name.Text.Trim().Length > 0 && IPAddress.TryParse(_ip.Text.Trim(), out _);
            if (ready && !_s.LoggedOut) Login();
        };
        var trayMenu = new ContextMenuStrip();
        trayMenu.Items.Add(L("Chiudi Concilium"), null, (_, _) => { _exitFromTray = true; Close(); });
        _tray.ContextMenuStrip = trayMenu;
    }

    bool _restoreMute;    // primo ingresso dopo una sessione finita da sola: il microfono resta com'era, senza l'impostazione «entra silenziato»
    bool _muteTrack;      // da quando si ricorda lo stato di microfono e cuffie

    void RememberMute()
    {
        if (!_muteTrack) return;
        _s.LastMicMuted = _micMute.Checked;
        _s.LastOutMuted = _spkMute.Checked;
        SaveSettings();
    }

    bool _exitFromTray;   // chiusura chiesta dal menu dell'icona: ignora «riduci a icona»
    bool _restarting;     // chiusura per il riavvio (cambio lingua): niente domande
    bool _confirmed;      // alla domanda «vuoi chiudere?» è stato risposto di sì
    bool _asking;         // la domanda è già a schermo

    /// <summary>C'è almeno un'altra persona nella stanza? Con un tempo massimo: la chiusura non deve mai restare in attesa della rete.</summary>
    bool OthersInRoom()
    {
        var net = _net;
        if (net == null) return false;
        try
        {
            var t = Task.Run(() => net.GetMembers().Any(m => !m.IsSelf));
            return t.Wait(500) && t.Result;
        }
        catch { return false; }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        Program.Log($"chiusura richiesta: motivo={e.CloseReason} icona={_exitFromTray} riavvio={_restarting} riduci={_s.MinimizeOnClose} conferma={_s.ConfirmClose}");
        if (e.CloseReason == CloseReason.UserClosing && !_restarting && !_confirmed)
        {
            if (_s.MinimizeOnClose && !_exitFromTray) { e.Cancel = true; WindowState = FormWindowState.Minimized; Program.Log("ridotta a icona"); return; }
            bool others = _s.ConfirmClose && OthersInRoom();
            Program.Log("altre persone in stanza: " + others);
            if (others)
            {
                // la domanda compare fuori dalla gestione della chiusura (si annulla questa e, se la risposta è sì, se ne rilancia un'altra)
                e.Cancel = true;
                if (!_asking)
                {
                    _asking = true;
                    BeginInvoke(() =>
                    {
                        try
                        {
                            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                            Activate();
                            var ans = Msg.Show(this, L("Vuoi chiudere Concilium?"), "Concilium", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                            Program.Log("conferma: " + ans);
                            if (ans == DialogResult.Yes) { _confirmed = true; Close(); }
                            else _exitFromTray = false;
                        }
                        catch (Exception ex) { Program.Log("errore nella domanda: " + ex.Message); _confirmed = true; Close(); }
                        finally { _asking = false; }
                    });
                }
                return;
            }
        }
        _s.LastExitByUser = !_restarting && e.CloseReason is CloseReason.UserClosing or CloseReason.ApplicationExitCall;   // chiusura voluta (non spegnimento di Windows né riavvio per il cambio lingua)
        try { CaptureHomeBounds(); SaveSettings(); } catch { }   // posizione e dimensioni della home per la prossima volta
        Program.Log("avvio spegnimento");
        // rete di sicurezza: se qualcosa si blocca durante lo spegnimento (rete, audio, finestre), dopo 5 secondi il programma termina comunque
        var watchdog = new Thread(() => { Thread.Sleep(5000); Program.Log("spegnimento troppo lento: termino"); Environment.Exit(0); }) { IsBackground = true };
        watchdog.Start();
        try { base.OnFormClosing(e); } catch (Exception ex) { Program.Log("errore negli eventi di chiusura: " + ex.Message); }
        if (e.Cancel)
        {
            // qui la scelta di chiudere è già presa (la domanda e «riduci a icona» sono stati gestiti sopra): un annullamento in più non deve fermare la chiusura
            Program.Log("annullamento di troppo ignorato");
            e.Cancel = false;
        }
        // ogni passaggio è protetto: un errore in uno non deve impedire la chiusura
        static void Try(string what, Action a)
        {
            var t0 = Environment.TickCount64;
            try { a(); } catch (Exception ex) { Program.Log($"errore in «{what}»: {ex.Message}"); }
            long ms = Environment.TickCount64 - t0;
            if (ms > 500) Program.Log($"«{what}» ha impiegato {ms} ms");
        }
        Try("timer", () => _tick.Stop());
        Try("impostazioni", SaveSettings);
        Try("stanza", () => Disconnect(true));
        Try("condivisione", () => _shareForm?.Shutdown());
        Try("trasferimenti", () => _transfersForm?.Shutdown());
        Try("webcam", () => _camForm?.Shutdown());
        Try("icona", () => { _tray.Visible = false; _tray.Dispose(); });
        Program.Log("spegnimento completato");
    }

    // ---------------------------------------------------------------- costruzione UI

    /// <summary>Disposizione: in alto le icone, i presenti e la connessione; sotto, a tutta larghezza, la chat. Tutto si adatta alla finestra.</summary>
    void BuildLayout()
    {
        SuspendLayout();

        // ---- riga in alto: [colonna di icone] [persone nella stanza]
        _status.Dock = DockStyle.Bottom;
        _status.AutoEllipsis = true;
        _status.AutoSize = false;
        _status.Height = 22;
        _status.Margin = new Padding(0, 2, 0, 0);
        _status.Visible = false;

        var people = new Card { Dock = DockStyle.Fill, AutoSize = false, Margin = new Padding(0, 0, 0, 12) };
        // intestazione: «STANZE» a sinistra, a destra l'icona per crearne una (stesso stile di sondaggio e votazione)
        var roomHead = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, Tag = "plain", Margin = new Padding(0, 0, 0, 8) };
        roomHead.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        roomHead.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var roomTitle = new Label { Text = L("Stanze").ToUpperInvariant(), Tag = "head", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0) };
        roomTitle.Font = new Font(roomTitle.Font.FontFamily, 8f, FontStyle.Bold);
        var newRoomIcon = new MiniGlyph(Glyphs.Plus) { Anchor = AnchorStyles.Right, Margin = new Padding(6, 0, 0, 0) };
        _tip.SetToolTip(newRoomIcon, L("Crea stanza…"));
        newRoomIcon.Click += (_, _) => NewRoom();
        roomHead.Controls.Add(roomTitle, 0, 0);
        roomHead.Controls.Add(newRoomIcon, 1, 0);
        people.Add(roomHead);
        _list.Dock = DockStyle.Fill;
        _list.Margin = new Padding(0, 0, 0, 4);
        people.Add(_list, fill: true);
        _netNote.AutoSize = false;
        _netNote.Height = 44;
        _netNote.Dock = DockStyle.Top;
        _netNote.ForeColor = Theme.Danger;
        _netNote.Visible = false;
        people.Add(_netNote);
        people.Add(_status);
        // un clic in qualunque punto vuoto del riquadro stanze toglie l'evidenziazione
        void Deselect(object? o, MouseEventArgs e) => _list.ClearSelected();
        people.MouseDown += Deselect;
        roomHead.MouseDown += Deselect;
        roomTitle.MouseDown += Deselect;
        _netNote.MouseDown += Deselect;

        // otto icone in fila, tutte uguali, in basso a sinistra sotto le stanze: connessione (accesa quando sei connesso), microfono, cuffie, schermo, webcam, lavagna, trasferimenti, settaggi
        var strip = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 8, RowCount = 1, Tag = "plain", Margin = new Padding(0), Padding = new Padding(0) };
        for (int i = 0; i < 8; i++) strip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 12.5f));   // le otto icone si dividono la larghezza della colonna: mai oltre il suo bordo
        strip.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        int bi = 0;
        foreach (Control b in new Control[] { _connBtn, _micMute, _spkMute, _share, _camBtn, _boardBtn, _transfers, _adv })
        {
            b.Dock = DockStyle.Fill;
            b.AutoSize = false;
            b.MinimumSize = Size.Empty;
            b.Margin = new Padding(0, 0, bi == 7 ? 0 : 4, 0);
            _tip.SetToolTip(b, b.Text);   // i pulsanti hanno solo l'icona: il testo compare al passaggio del mouse
            b.AccessibleName = b.Text;
            strip.Controls.Add(b, bi++, 0);
        }

        // ---- chat (sotto, a tutta larghezza)
        var chat = new Card { Dock = DockStyle.Fill, AutoSize = false, Margin = new Padding(0) };
        // intestazione: «CHAT» a sinistra, a fine riga due piccole icone discrete (sondaggio, votazione)
        var chatHead = new TableLayoutPanel { ColumnCount = 5, RowCount = 1, AutoSize = true, Tag = "plain", Margin = new Padding(0, 0, 0, 8) };
        chatHead.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        chatHead.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        chatHead.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        chatHead.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        chatHead.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var chatTitle = new Label { Text = "", Tag = "head", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0) };   // la scheda si chiama già «Chat»
        chatTitle.Font = new Font(chatTitle.Font.FontFamily, 8f, FontStyle.Bold);
        _diceIcon = new MiniGlyph(Glyphs.Dice) { Anchor = AnchorStyles.Right, Margin = new Padding(6, 0, 0, 0), Visible = _s.DiceEnabled };
        _tip.SetToolTip(_diceIcon, L("Dadi"));
        _diceIcon.Click += (_, _) => OpenDice();
        var pollIcon = new MiniGlyph(Glyphs.Poll) { Anchor = AnchorStyles.Right, Margin = new Padding(6, 0, 0, 0) };
        var voteIcon = new MiniGlyph(Glyphs.Vote) { Anchor = AnchorStyles.Right, Margin = new Padding(6, 0, 0, 0) };
        _tip.SetToolTip(pollIcon, L("Sondaggio"));
        _tip.SetToolTip(voteIcon, L("Votazione"));
        voteIcon.Click += (_, _) => StartVote(false);
        pollIcon.Click += (_, _) => StartVote(true);
        chatHead.Controls.Add(chatTitle, 0, 0);
        chatHead.Controls.Add(_diceIcon, 1, 0);
        chatHead.Controls.Add(pollIcon, 2, 0);
        chatHead.Controls.Add(voteIcon, 3, 0);
        var infoIcon = new MiniGlyph(Glyphs.Info) { Anchor = AnchorStyles.Right, Margin = new Padding(14, 0, 0, 0) };   // l'ultima a destra: informazioni
        _tip.SetToolTip(infoIcon, L("Informazioni su Concilium"));
        infoIcon.Click += (_, _) => { using var f = new AboutForm(); f.ShowDialog(this); };
        chatHead.Controls.Add(infoIcon, 4, 0);
        chat.Add(chatHead);
        _chatPane.Dock = DockStyle.Fill;
        chat.Add(_chatPane, fill: true);
        var msgRow = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, Tag = "plain", Margin = new Padding(0) };
        msgRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        msgRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44));
        _msg.Dock = DockStyle.Fill;
        _msg.Margin = new Padding(0, 4, 8, 3);
        _send.AutoSize = false;
        _send.Dock = DockStyle.Fill;
        _send.Height = 1;   // l'altezza la dà la riga: uguale a quella della casella di testo
        _send.MinimumSize = new Size(40, 0);
        _send.Margin = new Padding(0, 4, 0, 3);
        msgRow.Controls.Add(_msg, 0, 0);
        msgRow.Controls.Add(_send, 1, 0);
        chat.Add(msgRow);

        // ---- disposizione: a sinistra una colonna di larghezza fissa (stanze sopra, icone sotto), a destra la chat
        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0), Tag = "plain" };
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        people.Margin = new Padding(0, 0, 0, 10);
        left.Controls.Add(people, 0, 0);
        left.Controls.Add(strip, 0, 1);
        var zone = BuildTabZone(chat);
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(16, 14, 16, 16) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LeftW));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(left, 0, 0);
        root.Controls.Add(zone, 1, 0);
        _homeView = root;
        root.Visible = false;

        // ---- schermata di accesso (non connesso): i tre campi e Entra, al centro
        var login = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 3 };
        login.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        login.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 280));
        login.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        login.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        login.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        login.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        var form = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Tag = "plain", Dock = DockStyle.Fill, Margin = new Padding(0) };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        void Field(string label, Control tb)
        {
            form.Controls.Add(new Label { Text = L(label), AutoSize = true, Margin = new Padding(0, 6, 0, 0), Tag = "muted" });
            tb.Dock = DockStyle.Top;
            tb.Margin = new Padding(0, 2, 0, 4);
            form.Controls.Add(tb);
        }
        Field("Nome", _name);
        Field("IP LAN/VPN", _ip);
        _join.Dock = DockStyle.Top;
        _join.Height = 36;
        _join.Margin = new Padding(0, 12, 0, 4);
        form.Controls.Add(_join);
        _loginErr.Dock = DockStyle.Top;
        _loginErr.AutoSize = false;
        _loginErr.Height = 40;
        _loginErr.ForeColor = Theme.Danger;
        _loginErr.Visible = false;
        form.Controls.Add(_loginErr);
        login.Controls.Add(form, 1, 1);
        _loginView = login;

        Controls.Add(root);
        Controls.Add(login);
        ResumeLayout(true);
    }

    static void SetupCombo(ComboBox c, List<(int Id, string Name)> items, string saved)
    {
        c.Dock = DockStyle.Fill;
        c.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var it in items) c.Items.Add(it.Name);
        int idx = items.FindIndex(i => i.Name == saved);
        c.SelectedIndex = idx >= 0 ? idx : 0;
    }

    static void SetupSlider(TrackBar t, int value)
    {
        t.AutoSize = false;
        t.Height = 34;
        t.Minimum = 0;
        t.Maximum = 200;
        t.TickStyle = TickStyle.None;
        t.SmallChange = 5;
        t.LargeChange = 20;
        t.Value = Math.Clamp(value, 0, 200);
    }

    void SetupMute(CheckBox c)
    {
        c.Appearance = Appearance.Button;
        c.FlatStyle = FlatStyle.Flat;
        c.TextAlign = ContentAlignment.MiddleCenter;
        StyleMute(c);
    }

    /// <summary>Le icone di webcam e lavagna si accendono quando sono attive (come quella dello schermo).</summary>
    void UpdateActive()
    {
        _connBtn.Active = _loggedIn;   // accesa dopo il login, anche fuori da ogni stanza
        if (_status.Visible && Environment.TickCount64 > _statusUntil) { _status.Text = ""; _status.Visible = false; }
        _camBtn.Active = _cam?.IsLive == true;
        if (_alert && Attended) SetAlert(false);
        _boardBtn.Active = _board != null;
        _transfers.Active = IsOpen("transfers");
        _adv.Active = IsOpen("settings");
    }

    /// <summary>Annuncia a tutti se il microfono o l'audio sono muti (icona accanto al nome).</summary>
    void SendFlags()
    {
        var n = _net;
        if (n == null) return;
        n.MyFlags = (byte)((_micMute.Checked ? 1 : 0) | (_spkMute.Checked ? 2 : 0));
        n.AnnounceFlags();
    }

    AudioBridge MakeAudioBridge() => new()
    {
        Inputs = _ins.Select(i => i.Name).ToList(),
        Outputs = _outs.Select(i => i.Name).ToList(),
        GetIn = () => _mic.SelectedIndex, GetOut = () => _spk.SelectedIndex,
        GetMicVol = () => _micVol.Value, GetSpkVol = () => _spkVol.Value,
        GetNc = () => _nc.Checked,
        SetIn = i => { _mic.SelectedIndex = i; if (_audio != null) ReportError(_audio.SetInput(_ins[i].Id)); },
        SetOut = i => { _spk.SelectedIndex = i; if (_audio != null) ReportError(_audio.SetOutput(_outs[i].Id)); },
        SetMicVol = v => { _micVol.Value = Math.Clamp(v, 0, 200); if (_audio != null) _audio.MicGain = v / 100f; },
        SetSpkVol = v => { _spkVol.Value = Math.Clamp(v, 0, 200); if (_audio != null) _audio.OutGain = v / 100f; },
        SetNc = v => { _nc.Checked = v; if (_audio != null) _audio.NoiseCancel = v; },
    };

    void StyleMute(CheckBox c)
    {
        c.Text = c == _micMute ? (c.Checked ? L("Microfono silenziato") : L("Silenzia microfono"))
               : c == _spkMute ? (c.Checked ? L("Audio muto") : L("Muta audio"))
               : c.Checked ? L("MUTO") : L("Muta");
        Theme.StyleToggle(c);
        _tip.SetToolTip(c, c.Text);
    }

    // ---------------------------------------------------------------- elenco partecipanti

    string _hint = "";
    readonly Dictionary<uint, DateTime> _unreachSeen = new();

    /// <summary>Elenco a due livelli, come TeamSpeak: le stanze della rete e, sotto, le persone. Nella tua stanza le righe sono complete (icone, ping); nelle altre solo i nomi.</summary>
    static bool SameSlot(Row a, Row b) => a.Key == b.Key && a.Header == b.Header && a.Other == b.Other && a.Self == b.Self && a.Unreach == b.Unreach && a.Name == b.Name && a.Current == b.Current && a.Locked == b.Locked && a.Count == b.Count;

    // il ping oscilla di continuo (soprattutto con un gioco in esecuzione): lo mostro arrotondato e lo cambio al massimo ogni 5 secondi
    readonly Dictionary<uint, (string Text, long At)> _pingShown = new();
    string PingText(uint key, int ping)
    {
        string t = ping < 1 ? "<1" : ping < 20 ? ping.ToString() : (((ping + 2) / 5) * 5).ToString();
        long now = Environment.TickCount64;
        // cambia al massimo ogni 5 secondi, e solo se la differenza è visibile (almeno 10 ms)
        if (_pingShown.TryGetValue(key, out var s) && (s.Text == t || now - s.At < 5000 || (int.TryParse(s.Text.Replace("<", ""), out int o) && Math.Abs(o - ping) < 10))) return LF("{0} ms", s.Text);
        _pingShown[key] = (t, now);
        return LF("{0} ms", t);
    }

    // il nome di una persona resta fisso finché non esce dalla stanza: niente più scritte che cambiano o lampeggiano
    readonly Dictionary<uint, string> _nameLatch = new();
    string LatchName(uint key, string name)
    {
        if (_nameLatch.TryGetValue(key, out var n) && n.Length > 0) return n;
        if (name.Length > 0) _nameLatch[key] = name;
        return name;
    }

    // le icone (schermo, lavagna, webcam) si accendono subito ma si spengono solo se restano spente per un paio di secondi
    readonly Dictionary<(uint Key, int Kind), long> _sticky = new();
    bool Sticky(uint key, int kind, bool now)
    {
        long t = Environment.TickCount64;
        if (now) { _sticky[(key, kind)] = t; return true; }
        return _sticky.TryGetValue((key, kind), out var last) && t - last < 2500;
    }

    void RefreshList()
    {
        var net = _net;
        var audio = _audio;
        var rows = new List<Row>();
        if (_loggedIn)
        {
            uint selfKey = RoomNet.Key(IPAddress.TryParse(_ip.Text.Trim(), out var sip) ? sip : IPAddress.Any);
            var others = _dir?.Snapshot() ?? new List<RoomInfo>();
            var names = others.Select(r => r.Name).ToList();
            if (_roomName != null && !names.Contains(_roomName, StringComparer.OrdinalIgnoreCase)) names.Add(_roomName);
            if (!names.Contains(Program.RoomName, StringComparer.OrdinalIgnoreCase)) names.Add(Program.RoomName);   // la stanza principale non sparisce mai
            foreach (string room in names.OrderBy(n => n.Equals(Program.RoomName, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(n => n, StringComparer.CurrentCultureIgnoreCase))   // «Ingresso» sempre in cima
            {
                bool current = _roomName != null && room.Equals(_roomName, StringComparison.OrdinalIgnoreCase);
                var info = others.FirstOrDefault(r => r.Name.Equals(room, StringComparison.OrdinalIgnoreCase));
                if (current && net != null && audio != null)
                {
                    var members = net.GetMembers();
                    rows.Add(new Row(0, false, room, room, LN("{0} persona", "{0} persone", members.Count), false, false, false, false, false, false, Header: true, Count: members.Count, Locked: _roomLocked, Current: true));
                    for (int i = 0; i < members.Count; i++)
                    {
                        var (key, name, self, ping, ver) = members[i];
                        name = LatchName(key, name);   // il nome resta quello visto la prima volta finché la persona non esce
                        // le attività (webcam, lavagna, schermo) sono icone accanto al nome; qui restano solo le note
                        var tags = new List<string>();
                        bool hasScreen = Sticky(key, 1, self ? _sharingNow || net.GetStream(key) != null : net.GetStream(key) != null);
                        bool hasBoard = Sticky(key, 2, self ? _board?.IsHost == true : net.GetStream(key, StreamKind.Board) != null);
                        bool hasCam = Sticky(key, 3, self ? _cam?.IsLive == true : net.GetStream(key, StreamKind.Cam) != null);
                        if (self && audio.Whispering && _selKey is uint wk && members.FirstOrDefault(m => m.Key == wk).Name is string wn && wn != null)
                            tags.Add(LF("sussurri a {0}", wn));
                        else if (!self && audio.IsWhisperingToMe(key)) tags.Add(L("ti sussurra"));
                        if (!self && ver != Program.Version) tags.Add(ver.Length == 0 ? L("versione vecchia") : LF("versione {0}", ver));
                        string text = name + (self ? " " + L("(tu)") : "") + (tags.Count > 0 ? " · " + string.Join(" · ", tags) : "");

                        string p = self || ping < 0 ? "" : PingText(key, ping);
                        if (!self && audio.GetPersonal(key).Mute) p = p.Length == 0 ? L("muto per te") : L("muto per te") + " · " + p;

                        bool micMuted = self ? _micMute.Checked : (net.FlagsOf(key) & 1) != 0;
                        bool outMuted = self ? _spkMute.Checked : (net.FlagsOf(key) & 2) != 0;
                        rows.Add(new Row(key, self, name, text, p, self ? audio.SelfSpeaking : audio.IsSpeaking(key), hasCam, hasBoard, hasScreen, micMuted, outMuted));
                    }
                    // persone che altri vedono e tu no (altra sottorete): restano in elenco, con la X sul pallino
                    var un = net.GetUnreachable();
                    var now = DateTime.UtcNow;
                    foreach (var uk in _unreachSeen.Keys.Where(x => !un.Any(u => u.Key == x)).ToList()) _unreachSeen.Remove(uk);
                    foreach (var u in un)
                    {
                        if (!_unreachSeen.TryGetValue(u.Key, out var since)) _unreachSeen[u.Key] = since = now;
                        if (now - since < TimeSpan.FromSeconds(6)) continue;   // chi è appena uscito resta nell'elenco degli altri per un attimo
                        string un2 = u.Name.Length > 0 ? u.Name : IpText(u.Key);
                        rows.Add(new Row(u.Key, false, un2, un2 + " (" + L("non raggiungibile") + ")", "", false, false, false, false, false, false, Other: true, Unreach: true));
                    }
                }
                else if (info != null || room.Equals(Program.RoomName, StringComparison.OrdinalIgnoreCase))
                {
                    var ms = info?.Members.Where(m => m.Key != selfKey).ToList() ?? new();   // io non sono qui: se ho appena lasciato la stanza gli altri mi vedono ancora per qualche secondo
                    if (ms.Count == 0 && !room.Equals(Program.RoomName, StringComparison.OrdinalIgnoreCase)) continue;
                    rows.Add(new Row(0, false, room, room, LN("{0} persona", "{0} persone", ms.Count), false, false, false, false, false, false, Header: true, Count: ms.Count, Locked: info?.Locked == true));
                    foreach (var (k, n) in ms)
                        rows.Add(new Row(k, false, n, n, "", false, false, false, false, false, false, Other: true));
                }
            }
        }
        // chi non è più nella stanza: si dimentica il suo nome fissato e le icone in attesa di spegnersi
        if (_nameLatch.Count > 0 || _sticky.Count > 0)
        {
            var live = net?.GetMembers().Select(m => m.Key).ToHashSet() ?? new HashSet<uint>();
            foreach (var k in _nameLatch.Keys.Where(k => !live.Contains(k)).ToList()) _nameLatch.Remove(k);
            foreach (var k in _sticky.Keys.Where(k => !live.Contains(k.Key)).ToList()) _sticky.Remove(k);
            foreach (var k in _pingShown.Keys.Where(k => !live.Contains(k)).ToList()) _pingShown.Remove(k);
        }
        SyncPrivate(net);
        string hint = _loggedIn && _net == null ? (rows.Count == 0 ? L("Nessuna stanza in questa rete: creane una.") : L("Doppio clic su una stanza per entrarci, oppure creane una.")) : "";
        if (hint != _hint) { _hint = hint; if (_net == null) SetStatus(hint, false); }
        if (!_rowsDirty && rows.SequenceEqual(_rows)) return;
        // stessa struttura (stesse persone, stesso ordine): cambia solo qualche dettaglio (ping, parla, icone): si ridisegnano solo le righe diverse
        if (!_rowsDirty && rows.Count == _rows.Count && _list.Items.Count == rows.Count && Enumerable.Range(0, rows.Count).All(i => SameSlot(_rows[i], rows[i])))
        {
            var old = _rows;
            _rows = rows;
            for (int i = 0; i < rows.Count; i++)
                if (rows[i] != old[i]) _list.Invalidate(_list.GetItemRectangle(i));
            return;
        }
        _rowsDirty = false;
        _rows = rows;

        _rebuilding = true;
        _list.EraseNext();
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var r in rows) _list.Items.Add(r);
        int sel = _selKey is uint k0 ? rows.FindIndex(r => !r.Header && !r.Other && r.Key == k0) : -1;   // la selezione segue la persona, non la posizione
        if (sel >= 0) _list.SelectedIndex = sel;
        _list.EndUpdate();
        _rebuilding = false;

        if (sel < 0) _selKey = null;
        SyncWhisperTarget();
    }

    /// <summary>Il sussurro va alla persona selezionata nell'elenco (non a te stesso).</summary>
    void SyncWhisperTarget()
    {
        if (_audio == null) return;
        bool self = _selKey is uint k && _rows.Any(r => r.Key == k && r.Self);
        _audio.WhisperTo = _selKey is uint t && !self ? t : null;
    }

    /// <summary>Finestra dei dadi: una finestra a parte (non modale) che lancia in chat come se la formula fosse scritta.</summary>
    /// <summary>Dadi attivati o disattivati nei settaggi: l'icona e la finestra seguono subito.</summary>
    void ApplyDice()
    {
        if (_diceIcon != null) _diceIcon.Visible = _s.DiceEnabled;
        if (!_s.DiceEnabled) { try { _diceForm?.Close(); } catch { } }
    }

    void OpenDice()
    {
        if (!_s.DiceEnabled) return;
        if (_diceForm is { IsDisposed: false }) { _diceForm.Activate(); return; }
        var f = _diceForm = new DiceForm(formula => { if (_net == null) { SetStatus(L("Entra prima nella stanza."), true); return; } SendChat(formula); });
        f.FormClosed += (_, _) => _diceForm = null;
        f.Show(this);
    }

    /// <summary>Invia il testo della casella oppure, dalla finestra dei dadi, la formula indicata (senza toccare la casella né la cronologia).</summary>
    void SendChat(string? forced = null)
    {
        string text = (forced ?? _msg.Text).Trim();
        var net = _net;
        if (text.Length == 0 || net == null) return;
        if (ChatBlocked()) return;   // troppo in fretta: il testo resta nella casella
        string typed = text;      // nella cronologia (freccia su) resta ciò che hai scritto, non il risultato
        if (_s.DiceEnabled && Dice.LooksLikeRoll(text))
        {
            if (!Dice.TryRoll(text, out var rolled))
            {
                AppendChat("Concilium", L("Formula dei dadi non valida (il testo resta nella casella per correggerlo). Esempi: /2d6, /1d8+1, /4d6 max 3. Le regole sono in Settaggi › Chat."), false);
                return;
            }
            net.SendDice(rolled, null);
            AddChat(ChatKind.Mine, "", rolled, true);
        }
        else
        {
            net.SendChat(text, null);
            AddChat(ChatKind.Mine, "", text, false);
        }
        ChatSent();
        if (forced != null) return;
        if (_hist.Count == 0 || _hist[^1] != typed) _hist.Add(typed);
        if (_hist.Count > 50) _hist.RemoveAt(0);
        _histPos = _hist.Count;
        _msg.Clear();
    }

    // freno anti-spam: 8 messaggi di fila ravvicinati (meno di 2 s l'uno dall'altro), poi per 10 s uno ogni 2 s; finiti i 10 s si riparte da zero
    int _fastRun;
    long _lastSent, _slowUntil, _lastWarn;

    bool ChatBlocked(Action<string>? warn = null)
    {
        long now = Environment.TickCount64;
        if (_slowUntil != 0 && now >= _slowUntil) { _slowUntil = 0; _fastRun = 0; }
        if (_slowUntil == 0 || now - _lastSent >= 2000) return false;
        if (now - _lastWarn > 1500)
        {
            _lastWarn = now;
            string w = L("Stai scrivendo troppo in fretta: per qualche secondo puoi inviare un messaggio ogni 2 secondi.");
            if (warn != null) warn(w); else AppendChat("Concilium", w, false);
        }
        return true;
    }

    void ChatSent()
    {
        long now = Environment.TickCount64;
        _fastRun = now - _lastSent < 2000 ? _fastRun + 1 : 1;
        _lastSent = now;
        if (_slowUntil == 0 && _fastRun >= 8) _slowUntil = now + 10000;
    }

    readonly List<string> _hist = new();   // messaggi scritti, per la freccia su/giù
    int _histPos;
    string _histDraft = "";

    /// <summary>Freccia su: l'ultimo messaggio scritto, poi quelli prima; freccia giù: si torna avanti fino a ciò che stavi scrivendo.</summary>
    void HistoryStep(int dir)
    {
        if (_hist.Count == 0) return;
        if (_histPos >= _hist.Count) { _histPos = _hist.Count; if (dir < 0) _histDraft = _msg.Text; }
        int np = Math.Clamp(_histPos + dir, 0, _hist.Count);
        if (np == _histPos) return;
        _histPos = np;
        _msg.Text = np == _hist.Count ? _histDraft : _hist[np];
        _msg.SelectionStart = _msg.TextLength;
    }

    readonly List<ChatMsg> _chatLog = new();

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

    /// <summary>Messaggio di Concilium (avviso, esito, errore): nella chat della stanza è una fascia sobria a tutta larghezza.</summary>
    void AppendChat(string who, string text, bool priv, bool roll = false) => AddChat(ChatKind.System, "Concilium", text, roll);

    void AddChat(ChatKind kind, string who, string text, bool roll)
    {
        if (!roll) text = text.Replace(Dice.Mark, "");   // il segno dei dadi esiste solo nei lanci veri: chi lo scrive a mano non lo ottiene
        _chatPane.Add(new ChatMsg(DateTime.Now, who, text, kind, roll));
    }

    /// <summary>Aspetto della chat cambiato nei settaggi: la chat della stanza e le chat private aperte si riscrivono.</summary>
    void ApplyChatStyle()
    {
        _chatPane.Modern = _s.ChatModern;
        foreach (var pc in _priv.Values) if (pc.Form is { IsDisposed: false } f) f.Pane.Modern = _s.ChatModern;
    }

    // ---------------------------------------------------------------- chat private (una scheda per persona)

    sealed class PrivChat
    {
        public uint Key;
        public string Name = "";
        public bool Present = true;
        public readonly List<ChatMsg> Log = new();
        public ChatForm? Form;
    }

    readonly Dictionary<uint, PrivChat> _priv = new();
    static string PrivKey(uint k) => "priv:" + k;

    PrivChat GetPriv(uint key, string name)
    {
        if (!_priv.TryGetValue(key, out var pc)) _priv[key] = pc = new PrivChat { Key = key, Name = name };
        else if (name.Length > 0) pc.Name = name;
        return pc;
    }

    /// <summary>Apre (o porta davanti) la scheda della chat privata con quella persona: il titolo è il suo nome.</summary>
    void OpenPrivate(uint key)
    {
        var net = _net;
        if (net == null || _rows.Any(r => r.Key == key && r.Self)) return;
        string name = net.NameOf(key) ?? (_priv.TryGetValue(key, out var old) ? old.Name : "");
        if (name.Length == 0) return;
        var pc = GetPriv(key, name);
        if (pc.Form == null || pc.Form.IsDisposed)
        {
            var f = pc.Form = new ChatForm(name, pc.Log, _s.ChatModern, text => SendPrivate(key, text));
            f.SetPresent(pc.Present);
            f.FormClosed += (_, _) => { if (pc.Form == f) pc.Form = null; };
        }
        OpenTab(PrivKey(key), pc.Name, pc.Form);
        _tabs.SetBadge(PrivKey(key), false);
    }

    void AddPriv(uint key, ChatKind kind, string who, string text, bool roll)
    {
        var pc = GetPriv(key, who);
        if (!roll) text = text.Replace(Dice.Mark, "");
        var m = new ChatMsg(DateTime.Now, who, text, kind, roll);
        if (pc.Form is { IsDisposed: false } f) f.Pane.Add(m);
        else { pc.Log.Add(m); if (pc.Log.Count > 500) pc.Log.RemoveRange(0, 50); }
    }

    bool SendPrivate(uint key, string text)
    {
        var net = _net;
        text = text.Trim();
        if (net == null || text.Length == 0 || !_priv.TryGetValue(key, out var pc) || !pc.Present) return false;
        if (ChatBlocked(w => AddPriv(key, ChatKind.System, "Concilium", w, false))) return false;   // troppo in fretta: il testo resta nella casella
        if (_s.DiceEnabled && Dice.LooksLikeRoll(text))
        {
            if (!Dice.TryRoll(text, out var rolled))
            {
                AddPriv(key, ChatKind.System, "Concilium", L("Formula dei dadi non valida (il testo resta nella casella per correggerlo). Esempi: /2d6, /1d8+1, /4d6 max 3. Le regole sono in Settaggi › Chat."), false);
                return false;
            }
            net.SendDice(rolled, key);
            AddPriv(key, ChatKind.Mine, "", rolled, true);
        }
        else
        {
            net.SendChat(text, key);
            AddPriv(key, ChatKind.Mine, "", text, false);
        }
        ChatSent();
        return true;
    }

    /// <summary>Messaggio privato ricevuto: va solo nella scheda di quella persona, che si apre da sola in secondo piano (pallino sulla scheda).</summary>
    void PrivateIncoming(uint key, string from, string text, bool roll)
    {
        // la scheda compare da sola, in secondo piano: con il pallino si vede che c'è un messaggio, anche con i pop-up spenti
        var pc = GetPriv(key, from);
        if (pc.Form == null || pc.Form.IsDisposed)
        {
            var f = pc.Form = new ChatForm(pc.Name, pc.Log, _s.ChatModern, t => SendPrivate(key, t));
            f.SetPresent(pc.Present);
            f.FormClosed += (_, _) => { if (pc.Form == f) pc.Form = null; };
            OpenTabInBackground(PrivKey(key), pc.Name, f);
        }
        AddPriv(key, ChatKind.Other, from, text, roll);
        string shown = (roll ? text.Replace("**", "") : text);
        Notify(NotifyKind.Chat, LF("{0} (privato): ", from) + (shown.Length > 120 ? shown[..120] + "…" : shown), PrivKey(key), () => OpenPrivate(key), "priv" + key);
    }

    /// <summary>Ogni tanto: chi è uscito dalla stanza non si può più scrivere (lo dice la scheda); se cambia nome cambia il titolo.</summary>
    void SyncPrivate(RoomNet? net)
    {
        foreach (var pc in _priv.Values)
        {
            string? now = net?.NameOf(pc.Key);
            bool present = now != null;
            if (present && now != pc.Name)
            {
                pc.Name = now!;
                if (pc.Form is { IsDisposed: false } f) { f.Text = now!; _tabs.SetTitle(PrivKey(pc.Key), now!); if (_docks.TryGetValue(PrivKey(pc.Key), out var de)) de.Title = now!; }
            }
            if (present == pc.Present) continue;
            pc.Present = present;
            if (pc.Form is { IsDisposed: false } form)
            {
                form.SetPresent(present);
                AddPriv(pc.Key, ChatKind.System, "Concilium", present ? LF("{0} è tornato in stanza.", pc.Name) : LF("{0} non è più in stanza.", pc.Name), false);
            }
        }
    }

    void ClosePrivateChats()
    {
        foreach (var pc in _priv.Values.ToList()) { try { pc.Form?.Close(); } catch { } }
        _priv.Clear();
    }

    /// <summary>Posizione delle icone (webcam, lavagna, schermo) in una riga: a destra, prima dei ms. Usata sia per disegnare sia per il clic.</summary>
    sealed record RowIcons(Rectangle Mic, Rectangle Phones, Rectangle Cam, Rectangle Board, Rectangle Screen);

    /// <summary>Bordo destro del ping: subito a sinistra dell'icona più a sinistra (o del margine, se non ce ne sono).</summary>
    int PingRight(Row row, Rectangle b)
    {
        float f = _list.DeviceDpi / 96f;
        int n = (row.Screen ? 1 : 0) + (row.Board ? 1 : 0) + (row.Cam ? 1 : 0) + (row.OutMuted ? 1 : 0) + (row.MicMuted ? 1 : 0);
        return n == 0 ? b.Right - (int)(8 * f) : b.Right - (int)(8 * f) - n * (int)(16 * f) - (n - 1) * (int)(8 * f) - (int)(8 * f);
    }

    RowIcons IconRects(Row row, Rectangle b)
    {
        float f = _list.DeviceDpi / 96f;
        int s = (int)(16 * f), gap = (int)(8 * f);
        int x = b.Right - (int)(8 * f) - s, y = b.Y + (b.Height - s) / 2;   // le icone stanno all'estrema destra, il ping subito prima
        Rectangle Next(bool on) { if (!on) return default; var r = new Rectangle(x, y, s, s); x -= s + gap; return r; }
        // da destra a sinistra: schermo, lavagna, webcam, cuffie, microfono
        var scr = Next(row.Screen); var board = Next(row.Board); var cam = Next(row.Cam); var ph = Next(row.OutMuted); var mic = Next(row.MicMuted);
        return new RowIcons(mic, ph, cam, board, scr);
    }

    /// <summary>Icona «i» a destra delle persone non raggiungibili: passandoci sopra si leggono i dettagli.</summary>
    Rectangle InfoRect(Rectangle b)
    {
        float f = _list.DeviceDpi / 96f;
        int s = (int)(16 * f);
        return new Rectangle(b.Right - (int)(8 * f) - s, b.Y + (b.Height - s) / 2, s, s);
    }

    /// <summary>Dalla stanza principale non si esce (ci si torna uscendo dalle altre): l'icona c'è solo nelle altre.</summary>
    static bool CanLeave(Row r) => r.Header && r.Current && !r.Name.Equals(Program.RoomName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Icona di uscita accanto al nome della tua stanza.</summary>
    Rectangle LeaveRect(Row row, Rectangle b)
    {
        float f = Theme.Factor;
        var fnt = _hdrFont ?? _list.Font;
        int tw = TextRenderer.MeasureText(row.Text, fnt).Width;
        int sz = (int)(14 * f);
        return new Rectangle(b.X + (int)(8 * f) + tw + (int)(8 * f), b.Y + (b.Height - sz) / 2, sz, sz);
    }

    void DrawRow(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        if (e.Index >= _rows.Count) return;
        var row = _rows[e.Index];
        bool selected = (e.State & DrawItemState.Selected) != 0;
        var g = e.Graphics;
        using (var bg = new SolidBrush(selected ? Theme.Accent : _list.BackColor)) g.FillRectangle(bg, e.Bounds);
        Color fore = selected ? Theme.AccentText : Theme.Text;
        float f = Theme.Factor;
        if (_hdrFont == null || _hdrFont.FontFamily.Name != e.Font!.FontFamily.Name || _hdrFont.Size != e.Font.Size)
        {
            _hdrFont?.Dispose(); _nameFont?.Dispose(); _italFont?.Dispose();
            _hdrFont = new Font(e.Font!, FontStyle.Bold);
            _nameFont = new Font(e.Font!.FontFamily, e.Font.Size * 1.12f, FontStyle.Bold);   // il nome delle persone un poco più grande
            _italFont = new Font(e.Font, FontStyle.Italic);
        }
        if (row.Header)
        {
            // stanza: nome in grassetto (nell'accento se è la tua), a destra quante persone e se ha la password
            Color hc = selected ? fore : row.Current ? Theme.Accent : Theme.Text;
            int hy = e.Bounds.Y + (e.Bounds.Height - _hdrFont.Height) / 2;
            TextRenderer.DrawText(g, row.Text, _hdrFont, new Point(e.Bounds.X + (int)(8 * f), hy), hc);
            if (CanLeave(row)) Glyphs.Draw(g, Glyphs.Leave, LeaveRect(row, e.Bounds), selected ? fore : Theme.Muted);
            // a destra: «con password» (se c'è), l'icona delle persone e quante sono
            Color mc = selected ? fore : Theme.Muted;
            const TextFormatFlags mf = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
            int xr = e.Bounds.Right - (int)(8 * f);
            string cnt = row.Count.ToString();
            int cw = TextRenderer.MeasureText(g, cnt, e.Font!, new Size(int.MaxValue, e.Bounds.Height), mf).Width;
            TextRenderer.DrawText(g, cnt, e.Font!, new Rectangle(xr - cw, e.Bounds.Y, cw, e.Bounds.Height), mc, mf | TextFormatFlags.Right);
            int gs = (int)(16 * f);
            int gx = xr - cw - (int)(4 * f) - gs;
            Glyphs.Draw(g, Glyphs.Users, new Rectangle(gx, e.Bounds.Y + (e.Bounds.Height - gs) / 2, gs, gs), mc);
            if (row.Locked)
            {
                string lk = L("con password") + " · ";
                int lw = TextRenderer.MeasureText(g, lk, e.Font!, new Size(int.MaxValue, e.Bounds.Height), mf).Width;
                TextRenderer.DrawText(g, lk, e.Font!, new Rectangle(gx - (int)(6 * f) - lw, e.Bounds.Y, lw, e.Bounds.Height), mc, mf | TextFormatFlags.Right);
            }
            return;
        }
        int ind = (int)(18 * f);   // le persone stanno sotto la loro stanza
        if (row.Other) fore = selected ? fore : Theme.Muted;
        int d = (int)(12 * f);
        using var dot = new SolidBrush(row.Speaking ? Color.LimeGreen : selected ? Color.FromArgb(150, 255, 255, 255) : Theme.Border);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.FillEllipse(dot, e.Bounds.X + ind + (int)(6 * f), e.Bounds.Y + (e.Bounds.Height - d) / 2, d, d);
        if (row.Unreach)
        {
            // X sul pallino: la persona è in stanza ma tu non la raggiungi
            using var xp = new Pen(Color.FromArgb(200, 40, 40), Math.Max(1.5f, 1.6f * f));
            float cx = e.Bounds.X + ind + 6 * f, cy = e.Bounds.Y + (e.Bounds.Height - d) / 2f, q = d * 0.28f;
            g.DrawLine(xp, cx + d * 0.5f - q, cy + d * 0.5f - q, cx + d * 0.5f + q, cy + d * 0.5f + q);
            g.DrawLine(xp, cx + d * 0.5f - q, cy + d * 0.5f + q, cx + d * 0.5f + q, cy + d * 0.5f - q);
        }
        int ty = e.Bounds.Y + (e.Bounds.Height - e.Font!.Height) / 2;
        // in grassetto (e un poco più grande) solo il nome; «(tu)», sussurri ecc. restano normali, il numero di una versione vecchia in corsivo
        const TextFormatFlags nop = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        int tx = e.Bounds.X + ind + (int)(28 * f);
        string nm = row.Name.Length > 0 && row.Text.StartsWith(row.Name, StringComparison.Ordinal) ? row.Name : row.Text;
        int nty = e.Bounds.Y + (e.Bounds.Height - _nameFont!.Height) / 2;
        TextRenderer.DrawText(g, nm, _nameFont!, new Point(tx, nty), fore, nop);
        if (nm.Length < row.Text.Length)
        {
            int nw = TextRenderer.MeasureText(g, nm, _nameFont!, new Size(int.MaxValue, e.Bounds.Height), nop).Width;
            int x = tx + nw;
            string vOld = L("versione vecchia");
            var vp = LF("versione {0}", "\u0001").Split('\u0001');
            var parts = row.Text.Substring(nm.Length).Split(" · ");
            for (int pi = 0; pi < parts.Length; pi++)
            {
                string seg = (pi > 0 ? " · " : "") + parts[pi];
                string core = parts[pi];
                bool ital = pi > 0 && (core == vOld || (vp.Length == 2 && core.Length > vp[0].Length + vp[1].Length && core.StartsWith(vp[0], StringComparison.Ordinal) && core.EndsWith(vp[1], StringComparison.Ordinal)));
                var fnt = ital ? _italFont! : e.Font!;
                if (pi > 0) { TextRenderer.DrawText(g, " · ", e.Font!, new Point(x, ty), fore, nop); x += TextRenderer.MeasureText(g, " · ", e.Font!, new Size(int.MaxValue, e.Bounds.Height), nop).Width; seg = core; }
                TextRenderer.DrawText(g, seg, fnt, new Point(x, ty), fore, nop);
                x += TextRenderer.MeasureText(g, seg, fnt, new Size(int.MaxValue, e.Bounds.Height), nop).Width;
            }
        }
        if (row.Ping.Length > 0)
        {
            TextRenderer.DrawText(g, row.Ping, e.Font!,
                new Rectangle(e.Bounds.X, e.Bounds.Y, PingRight(row, e.Bounds) - e.Bounds.X, e.Bounds.Height),
                selected ? fore : Theme.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }
        var ir = IconRects(row, e.Bounds);
        Color ic = selected ? fore : Theme.Accent;   // le attività hanno tutte lo stesso colore (quello dell'accento)
        if (row.Unreach) Glyphs.Draw(g, Glyphs.Info, InfoRect(e.Bounds), ic);
        if (row.Cam) Glyphs.Draw(g, Glyphs.Cam, ir.Cam, ic);
        if (row.Board) Glyphs.Draw(g, Glyphs.Board, ir.Board, ic);
        if (row.Screen) Glyphs.Draw(g, Glyphs.Screen, ir.Screen, ic);
        Color red = selected ? Color.FromArgb(255, 175, 175) : Color.FromArgb(150, 20, 20);   // rosso scuro (più chiaro sulla riga selezionata, per vedersi)
        if (row.MicMuted) Glyphs.Draw(g, Glyphs.Mic, ir.Mic, red, true);
        if (row.OutMuted) Glyphs.Draw(g, Glyphs.Phones, ir.Phones, red, true);
    }

    void SetTip(string text)
    {
        if (text == _tipText) return;
        _tipText = text;
        _tip.SetToolTip(_list, text.Length == 0 ? null : text);
    }

    void ListMouseMove(object? sender, MouseEventArgs e)
    {
        int idx = _list.IndexFromPoint(e.Location);
        string tip = "";
        bool hand = false;
        if (idx >= 0 && idx < _rows.Count && CanLeave(_rows[idx]) && LeaveRect(_rows[idx], _list.GetItemRectangle(idx)).Contains(e.Location))
        {
            tip = L("Esci dalla stanza");
            hand = true;
        }
        else if (idx >= 0 && idx < _rows.Count && _rows[idx].Unreach)
        {
            if (InfoRect(_list.GetItemRectangle(idx)).Contains(e.Location))
              tip = L("Non raggiungibile: si trova su una rete diversa dalla tua.") + "\n" + L("Non può sentirti né parlarti.") + "\n" + L("Non potete comunicare in chat.") + "\n" + L("Non può vedere né inviare webcam, lavagna, condivisione schermo o file.");
        }
        else if (idx >= 0 && idx < _rows.Count && !_rows[idx].Header && !_rows[idx].Other)
        {
            var row = _rows[idx];
            var ir = IconRects(row, _list.GetItemRectangle(idx));
            if (row.MicMuted && ir.Mic.Contains(e.Location)) tip = L("Microfono silenziato");
            else if (row.OutMuted && ir.Phones.Contains(e.Location)) tip = L("Audio muto");
            else if (row.Cam && ir.Cam.Contains(e.Location)) { tip = L("webcam accesa"); hand = true; }
            else if (row.Board && ir.Board.Contains(e.Location)) { tip = row.Self ? L("lavagna tua") : L("lavagna aperta"); hand = true; }
            else if (row.Screen && ir.Screen.Contains(e.Location)) { tip = row.Self ? L("stai condividendo") : L("Guarda lo schermo"); hand = true; }   // le icone di attività aprono la rispettiva finestra
        }
        _list.Cursor = hand ? Cursors.Hand : Cursors.Default;
        SetTip(tip);
    }

    void ListMouseDown(object? sender, MouseEventArgs e)
    {
        int idx = _list.IndexFromPoint(e.Location);
        if (idx < 0 || idx >= _rows.Count || !_list.GetItemRectangle(idx).Contains(e.Location))
        {
            _list.ClearSelected();   // clic su uno spazio vuoto: nessun nome resta evidenziato
            return;
        }
        var row = _rows[idx];
        if (row.Header)
        {
            if (CanLeave(row) && e.Button == MouseButtons.Left && LeaveRect(row, _list.GetItemRectangle(idx)).Contains(e.Location)
                && (_board?.IsHost == true ? ConfirmBoardLoss() : Msg.Show(this, L("Vuoi uscire dalla stanza?"), "Concilium", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes))
                BeginInvoke(new Action(() => { LeaveRoom(true); EnterRoom(Program.RoomName, null); }));   // fuori dal clic; si torna all'Ingresso
            return;
        }
        if (row.Other) return;
        if (e.Button == MouseButtons.Right)
        {
            _list.SelectedIndex = idx;
            ShowPersonMenu(row, e.Location);
        }
        else if (e.Button == MouseButtons.Left)
        {
            var ir = IconRects(row, _list.GetItemRectangle(idx));
            if (row.Screen && ir.Screen.Contains(e.Location)) { if (row.Self) OpenShare(); else OpenViewer(row.Key); }   // il monitor: le tue impostazioni di condivisione, o lo schermo di quella persona
            else if (row.Cam && ir.Cam.Contains(e.Location)) OpenWebcams();                                          // la webcam apre la finestra delle webcam
            else if (row.Board && ir.Board.Contains(e.Location)) OpenBoardOf(row.Self ? null : row.Key);              // la lavagna apre quella persona
        }
    }

    /// <summary>Tasto destro su un nome: volume e silenzia, solo per te.</summary>
    void ShowPersonMenu(Row row, Point at)
    {
        var audio = _audio;
        if (row.Self || audio == null) return;
        var (vol, mute) = audio.GetPersonal(row.Key);
        var menu = new ContextMenuStrip { BackColor = _list.BackColor, ForeColor = Theme.Text };
        menu.Items.Add(new ToolStripLabel(row.Name) { Font = new Font(Font, FontStyle.Bold) });
        var priv = new ToolStripMenuItem(L("Chat privata"));
        priv.Click += (_, _) => OpenPrivate(row.Key);
        menu.Items.Add(priv);
        menu.Items.Add(new ToolStripSeparator());
        var lbl = new ToolStripLabel();
        var tb = new TrackBar
        {
            Minimum = 0, Maximum = 200, SmallChange = 5, LargeChange = 20, TickStyle = TickStyle.None,
            Value = Math.Clamp((int)Math.Round(vol * 100), 0, 200), Size = new Size((int)(190 * DeviceDpi / 96f), (int)(30 * DeviceDpi / 96f)),
        };
        var host = new ToolStripControlHost(tb) { AutoSize = false, Size = new Size(tb.Width + 16, tb.Height + 4), Padding = new Padding(8, 0, 8, 0) };
        var mi = new ToolStripMenuItem(L("Silenzia")) { Checked = mute, CheckOnClick = true };
        void Apply()
        {
            lbl.Text = LF("Volume: {0} %", tb.Value);
            audio.SetPersonal(row.Key, tb.Value / 100f, mi.Checked);
        }
        lbl.Text = LF("Volume: {0} %", tb.Value);
        tb.Scroll += (_, _) => Apply();
        mi.CheckedChanged += (_, _) => Apply();
        menu.Items.Add(lbl);
        menu.Items.Add(host);
        menu.Items.Add(mi);
        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        menu.Show(_list, at);
    }

    // ---------------------------------------------------------------- connessione

    // ---------------------------------------------------------------- accesso, stanze

    /// <summary>Accesso: nome e IP. Poi si vedono le stanze della rete e si entra in una o se ne crea una.</summary>
    void Login()
    {
        _loginErr.Text = "";
        _loginErr.Visible = false;
        string name = _name.Text.Trim();
        if (name.Length == 0)
        {
            ConnectError(L("Inserisci il tuo nome."));
            return;
        }
        if (!IPAddress.TryParse(_ip.Text.Trim(), out var ip))
        {
            ConnectError(L("Indirizzo IP non valido."));
            return;
        }
        try
        {
            var dir = new RoomDirectory(ip);
            dir.Current = () =>
            {
                var n = _net; var rn = _roomName;
                return n == null || rn == null ? null : new RoomInfo(rn, _roomLocked, _roomCheck, n.GetMembers().Select(m => (m.Key, m.Name)).ToList());
            };
            dir.Changed += () => { if (IsHandleCreated && !IsDisposed) BeginInvoke(RefreshList); };
            dir.Start();
            _dir = dir;
        }
        catch (Exception ex)
        {
            ConnectError(ex.Message);
            return;
        }
        _loggedIn = true;
        _s.LoggedOut = false;
        _s.Name = name;
        _s.Ip = ip.ToString();
        SaveSettings();
        _name.Enabled = false;
        _ip.Enabled = false;
        _join.Text = L("Esci");
        SetStatus(L("Non connesso."), false);
        _rowsDirty = true;
        _hint = "";
        ShowView(true);
        RefreshList();
        // dopo l'accesso: si rientra nell'ultima stanza in cui si era (con la sua password; se non c'è più la si ricrea); altrimenti «Ingresso»
        string last = _s.AutoLastRoom ? _s.LastRoom : "";
        if (last.Length > 0 && !last.Equals(Program.RoomName, StringComparison.OrdinalIgnoreCase))
        {
            // prima si lascia il tempo di scoprire le stanze della rete: se quel nome esiste già con un'altra password non lo si ricrea
            string lp = _s.Password;
            SetStatus(L("Cerco le stanze della rete…"), false);
            _ = Task.Delay(1500).ContinueWith(_ => { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() => AutoEnter(last, lp))); } catch { } });
        }
        else EnterRoom(Program.RoomName, null);
    }

    void AutoEnter(string last, string pass)
    {
        if (!_loggedIn || _net != null) return;   // nel frattempo si è già scelta una stanza
        var info = _dir?.Snapshot().FirstOrDefault(r => r.Name.Equals(last, StringComparison.OrdinalIgnoreCase));
        if (info != null)
        {
            bool same = info.Locked == (pass.Length > 0) && (!info.Locked || RoomSecurity.Check(pass, last).AsSpan().SequenceEqual(info.Check));
            if (!same)
            {
                EnterRoom(Program.RoomName, null);
                AppendChat("Concilium", LF("La stanza «{0}» esiste già con un'altra password: non ci sono entrato e sei in «{1}».", last, Program.RoomName), false);
                return;
            }
        }
        EnterRoom(last, pass.Length > 0 ? pass : null);
    }

    /// <summary>Windows 11 tiene un elenco delle icone accanto all'orologio: segnando la nostra come «promossa» resta visibile invece di finire nel menu nascosto.
    /// Si fa una volta sola, così se poi la nascondi a mano la scelta resta tua. Su Windows 10 non ha effetto (lì non c'è un modo ufficiale).</summary>
    void PinTrayIcon()
    {
        try
        {
            string exe = Environment.ProcessPath ?? "";
            if (exe.Length == 0) return;
            using var root = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings", true);
            if (root == null) return;
            bool found = false;
            foreach (var name in root.GetSubKeyNames())
            {
                using var k = root.OpenSubKey(name, true);
                if (k?.GetValue("ExecutablePath") is string p && string.Equals(p, exe, StringComparison.OrdinalIgnoreCase))
                {
                    k.SetValue("IsPromoted", 1, Microsoft.Win32.RegistryValueKind.DWord);
                    found = true;
                }
            }
            if (found && IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() => { _s.TrayPinned = true; SaveSettings(); }));
        }
        catch { }
    }

    /// <summary>Chi ha avviato la lavagna la perde uscendo dalla stanza (cambio stanza, ritorno all'Ingresso, schermata di accesso): chiede conferma. True = si può procedere.</summary>
    bool ConfirmBoardLoss()
    {
        if (_board?.IsHost != true) return true;
        return Msg.Show(this, L("Hai avviato tu la lavagna: se esci dalla stanza andrà persa per tutti. Vuoi uscire lo stesso?"), "Concilium",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    /// <summary>Dall'atrio o da un'altra stanza: nuova stanza con nome e password facoltativa.</summary>
    void NewRoom()
    {
        if (_dir == null) return;
        using var f = new RoomCreateForm(n => n.Equals(Program.RoomName, StringComparison.OrdinalIgnoreCase) || _dir?.Exists(n) == true);   // il nome della stanza iniziale è riservato
        if (f.ShowDialog(this) != DialogResult.OK) return;
        string room = f.RoomNameText;
        string? pass = f.Password.Length > 0 ? f.Password : null;
        if (!ConfirmBoardLoss()) return;
        if (_net != null) LeaveRoom(false);
        EnterRoom(room, pass);
    }

    /// <summary>Entra in una stanza vista in rete (con password se serve). Da dentro una stanza vale come cambio di stanza.</summary>
    void JoinRoom(RoomInfo r)
    {
        if (_roomName != null && _roomName.Equals(r.Name, StringComparison.OrdinalIgnoreCase)) return;
        string? pass = null;
        if (r.Locked)
        {
            using var f = new RoomPasswordForm(r.Name);
            if (f.ShowDialog(this) != DialogResult.OK) return;
            pass = f.Password;
            if (!RoomSecurity.Check(pass, r.Name).AsSpan().SequenceEqual(r.Check))
            {
                Msg.Show(this, L("Password errata."), "Concilium", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }
        if (!ConfirmBoardLoss()) return;
        if (_net != null) LeaveRoom(false);   // il segnale di ingresso nella nuova stanza avvisa del cambio
        EnterRoom(r.Name, pass);
    }

    void EnterRoom(string room, string? pass)
    {
        if (!IPAddress.TryParse(_ip.Text.Trim(), out var ip)) return;
        string name = _name.Text.Trim();
        try
        {
            RoomSecurity.Configure(pass, room);
            _roomName = room;
            _roomLocked = !string.IsNullOrEmpty(pass);
            _roomCheck = RoomSecurity.Check(pass ?? "", room);
            _chatPane.Clear();
            ClosePrivateChats();
            _hist.Clear();
            _histPos = 0;
            _net = new RoomNet(ip, room, name, Program.Version);
            _net.MyFlags = (byte)((_micMute.Checked ? 1 : 0) | (_spkMute.Checked ? 2 : 0));
            _net.PasswordMismatch += () => BeginInvoke(() =>
            {
                if (_net == null) return;
                SetStatus(L("Qualcuno usa una password diversa (o nessuna)."), true);
                AppendChat("Concilium", L("Qualcuno nella LAN/VPN prova a usare la stanza con una password diversa (o senza): non può né sentirti né leggerti."), false);
            });
            _audio = new AudioEngine(_net)
            {
                MicGain = _micVol.Value / 100f,
                OutGain = _spkVol.Value / 100f,
                MicMuted = _micMute.Checked,
                OutMuted = _spkMute.Checked,
                NoiseCancel = _nc.Checked,
                ThresholdDb = _s.ThresholdDb,
                NoiseStrength = _s.NoiseLevel,
                Kbps = _s.Kbps,
                NotifyGain = _s.NotifyVol / 100f,
                PttKey = _s.PttKey,
                PttReleaseMs = _s.PttReleaseMs,
                WhisperKey = _s.WhisperKey,
                WhisperTo = _selKey is uint wk && wk != RoomNet.Key(ip) ? wk : null
            };
            _net.AcceptWhispers = _s.AllowWhispers;
            if (_s.MuteOnJoin && !_restoreMute && !_micMute.Checked) _micMute.Checked = true;   // per sicurezza si entra con il microfono muto
            _restoreMute = false;
            _net.VoteReceived += (key, op, id, text) => { if (IsHandleCreated && !IsDisposed) BeginInvoke(() => OnVoteNet(key, op, id, text)); };
            _net.DiceReceived += (key, from, priv, text) =>
            {
                if (!IsHandleCreated || IsDisposed) return;
                // solo se il testo è proprio un risultato di lancio (inizia col segno): tutto il resto, anche da un altro programma, viene scartato
                if (!text.StartsWith(Dice.Mark)) return;
                BeginInvoke(() =>
                {
                    if (priv) { PrivateIncoming(key, from, text, true); return; }
                    AddChat(ChatKind.Other, from, text, true);
                    Notify(NotifyKind.Chat, from + ": " + text.Replace("**", ""), "chat", () => SelectTab("chat"), "chat" + key);
                });
            };
            _net.ChatReceived += (key, from, priv, text) =>
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke(() =>
                {
                    if (priv) { PrivateIncoming(key, from, text, false); return; }
                    AddChat(ChatKind.Other, from, text, false);
                    Notify(NotifyKind.Chat, from + ": " + (text.Length > 120 ? text[..120] + "…" : text), "chat", () => SelectTab("chat"), "chat" + key);
                });
            };
            var netRef = _net;
            _files = new FileTransferService(ip, netRef.RoomHash,
                a => { uint k = RoomNet.Key(a); return netRef.IsPeer(k) ? k : (uint?)null; },
                netRef.NameOf, netRef.AddressOf);
            _files.OfferReceived += it => Ui(() => OnOffer(it));
            _files.Finished += it => Ui(() => OnTransferFinished(it));
            _cam = new WebcamStreamer(netRef);
            _cam.DeviceLink = _s.CamDevice;
            _cam.ModeKey = _s.CamMode.Length > 0 ? _s.CamMode : null;
            _cam.Quality = _s.CamQuality;
            _cam.Blur = _s.CamBlur;
            _cam.Count = _s.CamCount;
            _cam.ExtraLinks = _s.CamExtra;
            _cam.AllowNew = _s.CamAllowNew;
            _cam.StateChanged += () => Ui(() => { _camForm?.SyncUi(); RefreshList(); UpdateCamTray(); });
            _cam.Failed += msg => Ui(() =>
            {
                _camForm?.SyncUi();
                Msg.Show(this, LF("Webcam: {0}", msg), "Concilium", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            });
            if (!_files.Start()) Diag.Log("File: ricezione non attiva (porta occupata)");
            _net.StreamsChanged += () =>
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke(OnStreamsChanged);
            };
            _net.StateChanged += () =>
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke(UpdateStatus);
            };

            string? errOut = _audio.SetOutput(_outs[_spk.SelectedIndex].Id);
            string? errIn = _audio.SetInput(_ins[_mic.SelectedIndex].Id);
            string? err = errOut ?? errIn;
            _audio.PlayCue(Cue.Join);
            _net.Start();
            UpdateStatus();
            ShowView(true);
            AppendChat("Concilium", LF("Sei entrato nella stanza «{0}».", room), false);
            _s.LastRoom = room;                 // ricordata per il prossimo accesso (la password, cifrata, solo se la stanza ne ha una)
            _s.Password = pass ?? "";
            _s.Save();
            _rowsDirty = true;
            RefreshList();
            if (err != null) SetStatus(err, true);
        }
        catch (Exception ex)
        {
            LeaveRoom(false);
            Msg.Show(this, ex.Message, "Concilium", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>Esce dalla stanza e torna all'atrio (se si è ancora collegati alla rete).</summary>
    void LeaveRoom(bool sound)
    {
        EndVoteSilently();
        CloseBoardLocal();
        try { _shareForm?.Stop(); } catch { }
        try { _camForm?.Hide(); _cam?.Dispose(); } catch { }
        _cam = null;
        UpdateCamTray();
        _camSharers.Clear();
        try { _files?.Dispose(); } catch { }
        _files = null;
        foreach (var v in _viewers.Values.ToList()) { try { v.Close(); } catch { } }
        _viewers.Clear();
        _sharers.Clear();
        if (sound && _audio != null && _net != null)
        {
            _audio.PlayCue(Cue.Leave);
            Thread.Sleep(320);   // il tempo di far suonare il segnale di uscita
        }
        try
        {
            if (_net != null && _roomName != null)
                foreach (var m in _net.GetMembers())
                    if (m.IsSelf) { _dir?.Goodbye(_roomName, m.Key, m.Name); break; }
        }
        catch { }
        _audio?.Dispose();
        _net?.Dispose();
        _audio = null;
        _net = null;
        _roomName = null;
        _roomLocked = false;
        _unreachSeen.Clear();
        RoomSecurity.Configure(null, "");
        if (IsDisposed) return;
        Text = "Concilium";
        _netNote.Text = "";
        _netNote.Visible = false;
        _noteSig = _noteShown = "";
        SetStatus(L("Non connesso."), false);
        _rowsDirty = true;
        _hint = "";
        if (_loggedIn) { ShowView(true); RefreshList(); }
        else ShowView(false);
    }

    /// <summary>Esce dall'atrio: si torna alla schermata di accesso.</summary>
    void Logout()
    {
        if (_net != null) LeaveRoom(true);
        try { _dir?.Dispose(); } catch { }
        _dir = null;
        _loggedIn = false;
        if (IsDisposed) return;
        _name.Enabled = true;
        _ip.Enabled = true;
        _join.Text = L("Entra");
        ShowView(false);
    }

    /// <summary>Chiusura completa (anche del programma).</summary>
    void Disconnect(bool sound)
    {
        if (_net != null) LeaveRoom(sound);
        Logout();
    }

    /// <summary>Doppio clic su una stanza dell'elenco.</summary>
    void JoinRoomNamed(string name)
    {
        var info = _dir?.Snapshot().FirstOrDefault(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (info == null && name.Equals(Program.RoomName, StringComparison.OrdinalIgnoreCase)) info = new RoomInfo(Program.RoomName, false, new byte[8], new());   // la stanza principale c'è anche se è vuota
        if (info != null) JoinRoom(info);
    }

    static string IpText(uint k) => $"{(k >> 24) & 255}.{(k >> 16) & 255}.{(k >> 8) & 255}.{k & 255}";

    /// <summary>Trasparenza sulle sottoreti: chi altri vede e tu no, e chi vedi tu ma non si vede con altri.</summary>
    void UpdateNetNote()
    {
        var net = _net;
        string text = "";
        if (net != null)
        {
            var parts = new List<string>();
            var bp = net.GetBlindPairs();
            foreach (var (a, b) in bp.Take(2))
                parts.Add(LF("Tu fai da ponte: {0} e {1} non si vedono tra loro.", a, b));
            text = string.Join(" ", parts);
        }
        if (text != _noteSig) { _noteSig = text; _noteSince = DateTime.UtcNow; }
        string shown = text.Length > 0 && DateTime.UtcNow - _noteSince > TimeSpan.FromSeconds(8) ? text : "";   // si aspetta: all'ingresso o all'uscita di qualcuno l'elenco è per un attimo incompleto
        if (shown == _noteShown) return;
        _noteShown = shown;
        _netNote.Text = shown;
        _netNote.Visible = shown.Length > 0;
        _tip.SetToolTip(_netNote, shown);
        if (shown.Length > 0) AppendChat("Concilium", shown, false);
    }

    // ---------------------------------------------------------------- condivisione schermo

    /// <summary>I settaggi di webcam e condivisione cambiati nella finestra dei settaggi arrivano subito a ciò che sta funzionando e alle finestre aperte.</summary>
    void ApplyMediaSettings()
    {
        try
        {
            if (_cam != null)
            {
                _cam.Quality = _s.CamQuality;
                _cam.Blur = _s.CamBlur;
                _cam.AllowNew = _s.CamAllowNew;
                // webcam predefinita cambiata nei settaggi: se è accesa si riapre subito con quella nuova
                string mode = _s.CamMode.Length > 0 ? _s.CamMode : "";
                if (_cam.DeviceLink != _s.CamDevice || (_cam.ModeKey ?? "") != mode)
                {
                    _cam.DeviceLink = _s.CamDevice;
                    _cam.ModeKey = mode.Length > 0 ? mode : null;
                    if (_cam.CameraOn) { try { _cam.Restart(); } catch (Exception ex) { Diag.Log("Webcam: cambio webcam: " + ex.Message); } }
                }
            }
            _shareForm?.SyncFromSettings();
            _camForm?.SyncFromSettings();
        }
        catch (Exception e) { Diag.Log("Settaggi media: " + e.Message); }
    }

    /// <summary>La finestra di condivisione (creata una volta sola, anche se non è aperta come scheda).</summary>
    void EnsureShareForm()
    {
        if (_shareForm == null || _shareForm.IsDisposed)
        {
            _shareForm = new ShareForm(_s, () => _net, SaveSettings, () => _cam);
            _shareForm.SharingChanged += () =>
            {
                bool now = _shareForm.Sharing;
                if (now != _sharingNow)
                {
                    _sharingNow = now;
                    _share.Text = now ? L("Condivisione attiva…") : L("Condividi schermo…");
                    _share.Active = now;
                    _tip.SetToolTip(_share, _share.Text);
                    AppendChat("Concilium", now ? L("Hai iniziato a condividere lo schermo.") : L("Hai smesso di condividere lo schermo."), false);
                }
            };
        }
    }

    void OpenShare()
    {
        if (_net == null) { SetStatus(L("Entra prima nella stanza per condividere."), true); return; }
        EnsureShareForm();
        OpenTab("share", L("Condivisione"), _shareForm!);
    }

    void OnStreamsChanged()
    {
        var net = _net;
        if (net == null) return;
        var now = net.GetStreams();
        var keys = now.Select(x => x.Key).ToHashSet();
        foreach (var (key, name, info) in now)
            if (!_sharers.Contains(key))
            {
                AppendChat("Concilium", LF("{0} sta condividendo lo schermo: doppio clic sul suo nome o «Guarda lo schermo».", name), false);
                var sk = key;
                Notify(NotifyKind.Screen, LF("{0} sta condividendo lo schermo.", name), "view:" + sk, () => OpenViewer(sk), "screen" + sk);
            }
        foreach (var k in _sharers)
            if (!keys.Contains(k))
                AppendChat("Concilium", LF("{0} ha smesso di condividere lo schermo.", net.NameOf(k) ?? L("Qualcuno")), false);
        _sharers = keys;

        var cams = net.GetStreams(StreamKind.Cam).Select(x => x.Key).ToHashSet();
        foreach (var k in cams)
            if (!_camSharers.Contains(k))
            {
                string m = LF("{0} ha acceso la webcam.", net.NameOf(k) ?? L("Qualcuno"));
                AppendChat("Concilium", m + " " + L("Apri «Webcam…» per vederla."), false);
                Notify(NotifyKind.Cam, m, "cam", OpenWebcams, "cam" + k);
            }
        foreach (var k in _camSharers)
            if (!cams.Contains(k) && net.IsPeer(k))
                AppendChat("Concilium", LF("{0} ha spento la webcam.", net.NameOf(k) ?? L("Qualcuno")), false);
        _camSharers = cams;

        var boards = net.GetStreams(StreamKind.Board).Select(x => x.Key).ToHashSet();
        foreach (var k in boards)
            if (!_boardOwners.Contains(k))
            {
                string m = LF("{0} ha aperto la lavagna.", net.NameOf(k) ?? L("Qualcuno"));
                AppendChat("Concilium", m + " " + L("Premi «Lavagna…» per partecipare."), false);
                Notify(NotifyKind.Board, m, "board", OpenBoard, "board" + k);
            }
        foreach (var k in _boardOwners)
            if (!boards.Contains(k) && net.IsPeer(k))
                AppendChat("Concilium", LF("{0} ha chiuso la lavagna.", net.NameOf(k) ?? L("Qualcuno")), false);
        _boardOwners = boards;
    }

    // ---------------------------------------------------------------- lavagna

    /// <summary>Se qualcuno ha già aperto la lavagna ci si collega, altrimenti la si avvia (e gli altri possono unirsi).</summary>
    void OpenBoard() => OpenBoardOf(null);

    /// <summary>Apre la lavagna: la tua (se l'hai avviata), quella di <paramref name="owner"/> se indicato, altrimenti la prima aperta nella stanza; se non ce n'è, ne crea una.</summary>
    async void OpenBoardOf(uint? owner)
    {
        var net = _net;
        if (net == null) { SetStatus(L("Entra prima nella stanza."), true); return; }
        if (_board != null && _boardForm != null)
        {
            OpenTab("board", L("Lavagna"), _boardForm);
            return;
        }
        if (_boardConnecting) return;

        var existing = net.GetStreams(StreamKind.Board);
        if (existing.Count > 0)
        {
            int ix = owner is uint ow ? existing.FindIndex(x => x.Key == ow) : 0;
            var (key, name, info) = existing[ix < 0 ? 0 : ix];
            var addr = net.AddressOf(key);
            if (addr == null) { SetStatus(L("Lavagna non raggiungibile."), true); return; }
            _boardConnecting = true;
            SetStatus(L("Collegamento alla lavagna…"), false);
            var (sess, err) = await BoardSession.ConnectAsync(net.SelfIp, RoomNet.Key(net.SelfIp), addr, info.Port, net.RoomHash,
                a => { uint k = RoomNet.Key(a); return net.IsPeer(k) ? k : (uint?)null; });
            _boardConnecting = false;
            if (_net != net) { sess?.Dispose(); return; }
            if (sess == null) { SetStatus(err ?? L("Lavagna non raggiungibile."), true); return; }
            UpdateStatus();
            _board = sess;
            sess.Closed += reason => Ui(() =>
            {
                if (_board != sess) return;
                CloseBoardLocal();
                AppendChat("Concilium", reason, false);
            });
            ShowBoardForm(sess, null, name);
            return;
        }

        StartOwnBoard(net);
    }

    /// <summary>Apre una lavagna tua (sei tu il proprietario).</summary>
    void StartOwnBoard(RoomNet net)
    {
        var perms = new BoardPerms();
        var host = BoardSession.CreateHost(net.SelfIp, RoomNet.Key(net.SelfIp), net.RoomHash,
            a => { uint k = RoomNet.Key(a); return net.IsPeer(k) ? k : (uint?)null; }, perms.CanRead, perms.CanWrite);
        if (!host.Start()) { host.Dispose(); SetStatus(L("Non riesco ad avviare la lavagna (porta occupata)."), true); return; }
        _board = host;
        _boardPerms = perms;
        net.SetMyStream(StreamKind.Board,
            new StreamInfo((uint)Random.Shared.Next(1, int.MaxValue), BoardSession.BoardW, BoardSession.BoardH, 0, false, host.ListenPort, "Lavagna"),
            perms.CanRead);
        ShowBoardForm(host, perms, _name.Text.Trim());
        AppendChat("Concilium", L("Hai aperto la lavagna: gli altri vedono «lavagna aperta» accanto al tuo nome. Con «Permessi…» decidi chi vede e chi scrive."), false);
    }

    void ShowBoardForm(BoardSession sess, BoardPerms? perms, string owner)
    {
        _boardForm = new BoardForm(sess, perms, owner,
            () => (_net?.GetMembers() ?? new()).Where(m => !m.IsSelf).Select(m => (m.Key, m.Name)).ToList(),
            () => { sess.RefreshPermissions(); try { _net?.AnnounceStream(); } catch { } },
            CloseBoardLocal);
        OpenTab("board", L("Lavagna"), _boardForm);
        RefreshList();
    }

    /// <summary>Chiude la lavagna: chi l'aveva avviata la chiude per tutti, un partecipante semplicemente esce.</summary>
    void CloseBoardLocal()
    {
        var f = _boardForm;
        var s = _board;
        _boardForm = null;
        _board = null;
        _boardPerms = null;
        if (s != null && s.IsHost) { try { _net?.SetMyStream(StreamKind.Board, null, null); } catch { } }
        try { s?.Dispose(); } catch { }
        if (f != null && !f.IsDisposed && f.IsHandleCreated)
        {
            try { f.BeginInvoke(f.ForceClose); } catch { }
        }
    }

    // ---------------------------------------------------------------- trasferimento file

    void Ui(Action a)
    {
        if (IsHandleCreated && !IsDisposed) BeginInvoke(a);
    }

    void ShowTransfers()
    {
        _transfersForm ??= new TransfersForm(() => _files, () => SendFilesClick(_transfersForm), AcceptOffer, paths => SendFilesClick(_transfersForm, paths));
        OpenTab("transfers", L("Trasferimento file"), _transfersForm);
        _transfersForm.RefreshNow();
    }

    void SendFilesClick(IWin32Window? owner = null, string[]? dropped = null)
    {
        owner ??= this;
        if (_net == null) { Msg.Show(owner, L("Entra prima nella stanza per inviare file."), "Concilium", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        var others = _net.GetMembers().Where(m => !m.IsSelf).ToList();
        if (others.Count == 0) { Msg.Show(owner, L("Non c'è nessun altro nella stanza."), "Concilium", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }

        string[] chosen;
        if (dropped != null) chosen = dropped;   // trascinati sulla finestra dei trasferimenti
        else
        {
            using var ofd = new OpenFileDialog { Multiselect = true, Title = L("Scegli i file da inviare (per le cartelle trascinale sul nome)") };
            if (ofd.ShowDialog(owner) != DialogResult.OK) return;
            chosen = ofd.FileNames;
        }

        uint[] targets;
        if (others.Count == 1) targets = new[] { others[0].Key };
        else
        {
            // si sceglie sempre esplicitamente: la persona selezionata nell'elenco è solo il suggerimento iniziale (altrimenti tutti)
            uint? pre = _selKey is uint k && others.Any(m => m.Key == k) ? k : null;
            using var dlg = new FileTargetForm(others.Select(m => (m.Key, m.Name)).ToList(), pre, chosen.Length);
            if (dlg.ShowDialog(owner) != DialogResult.OK) return;
            targets = dlg.Selected.ToArray();
        }
        SendPaths(targets, chosen);
    }

    void SendPaths(IEnumerable<uint> keys, string[] paths)
    {
        var svc = _files;
        if (svc == null) return;
        var list = new List<(string Full, string Rel)>();
        try
        {
            var opt = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System };
            foreach (var p in paths)
            {
                if (Directory.Exists(p))
                {
                    string full = Path.GetFullPath(p).TrimEnd(Path.DirectorySeparatorChar);
                    string baseName = Path.GetFileName(full);
                    foreach (var f in Directory.EnumerateFiles(full, "*", opt))
                        list.Add((f, baseName + "/" + Path.GetRelativePath(full, f).Replace('\\', '/')));
                }
                else if (File.Exists(p)) list.Add((p, Path.GetFileName(p)));
                if (list.Count > 20000) break;
            }
        }
        catch (Exception ex) { SetStatus(LF("Impossibile leggere i file: {0}", ex.Message), true); return; }
        if (list.Count == 0) { SetStatus(L("Nessun file da inviare."), true); return; }
        if (list.Count > 20000) { SetStatus(L("Troppi file (massimo 20000): invia una cartella più piccola."), true); return; }

        var names = new List<string>();
        foreach (var key in keys)
        {
            var it = svc.Send(key, list);
            names.Add(it.PeerName);
        }
        AppendChat("Concilium", LF("Invio di {0} a {1}: attendo che accettino.", list.Count == 1 ? "«" + list[0].Rel + "»" : LN("{0} file", "{0} file", list.Count), string.Join(", ", names)), false);
        ShowTransfers();
    }

    /// <summary>Cartella di salvataggio dei file ricevuti (dai settaggi; se vuota, Download).</summary>
    string ReceiveDir() => _s.ReceiveDir;

    /// <summary>Arriva una proposta di file: compare nell'elenco dei trasferimenti con Accetta / Rifiuta.</summary>
    void OnOffer(TransferItem it)
    {
        long total = it.Files.Sum(f => f.Size);
        string what = it.Files.Count == 1 ? $"«{it.Files[0].Name}» ({FileTransferService.FormatSize(total)})" : $"{LN("{0} file", "{0} file", it.Files.Count)} ({FileTransferService.FormatSize(total)})";
        string msg = LF("{0} vuole inviarti {1}.", it.PeerName, what);
        AppendChat("Concilium", msg + " " + L("Accetta o rifiuta nella finestra Trasferimento file."), false);
        _transfersForm?.RefreshNow();
        Notify(NotifyKind.File, msg, "transfers", ShowTransfers, "offer" + it.PeerName);
    }

    /// <summary>Accetta con il pulsante dell'elenco: avvisa se tra i file ci sono programmi, poi salva nella cartella dei settaggi.</summary>
    void AcceptOffer(TransferItem it)
    {
        if (it.State != TransferState.Offered) return;
        var risky = it.Files.Where(f => FileTransferService.IsRisky(f.Name)).Select(f => f.Name).ToList();
        if (risky.Count > 0)
        {
            string warn = (risky.Count == 1 ? L("⚠ ATTENZIONE: è un programma o uno script che può eseguire codice sul tuo PC.") : L("⚠ ATTENZIONE: tra questi ci sono programmi o script che possono eseguire codice sul tuo PC.")) + " " +
                LF("Accettalo solo se ti fidi di {0} e te lo aspettavi.", it.PeerName) + "\n\n" + string.Join("\n", risky.Take(8).Select(n => "• " + n));
            if (Msg.Show(_transfersForm ?? (IWin32Window)this, warn, "Concilium · " + L("file in arrivo"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        }
        string folder = ReceiveDir();
        try { Directory.CreateDirectory(folder); }
        catch (Exception e) { Msg.Show(_transfersForm ?? (IWin32Window)this, LF("Impossibile usare la cartella di salvataggio «{0}»: {1}", folder, e.Message) + "\n" + L("Cambiala nei settaggi, sezione File."), "Concilium", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        it.Accept(folder);
    }

    void OnTransferFinished(TransferItem it)
    {
        string? msg = (it.Incoming, it.State) switch
        {
            (false, TransferState.Done) => LF("Hai inviato {0} a {1}.", it.Title, it.PeerName),
            (true, TransferState.Done) => LF("Hai ricevuto {0} da {1}.", it.Title, it.PeerName),
            (false, TransferState.Declined) => LF("{0} ha rifiutato {1}.", it.PeerName, it.Title),
            (_, TransferState.Cancelled) => (it.Incoming ? LF("Trasferimento di {0} da {1} annullato.", it.Title, it.PeerName) : LF("Trasferimento di {0} a {1} annullato.", it.Title, it.PeerName)),
            (_, TransferState.Failed) => (it.Incoming ? LF("Trasferimento di {0} da {1} non riuscito: {2}", it.Title, it.PeerName, it.Error) : LF("Trasferimento di {0} a {1} non riuscito: {2}", it.Title, it.PeerName, it.Error)),
            _ => null
        };
        if (msg == null) return;
        AppendChat("Concilium", msg, false);
        bool bad = it.State is TransferState.Failed;   // chi invia non riceve avvisi per accettazione o rifiuto: restano solo le righe in chat
        if ((it.Incoming && it.State == TransferState.Done) || bad) Notify(NotifyKind.File, msg, "transfers", ShowTransfers, (bad ? "filebad" : "file") + it.PeerName, bad);   // il suono c'è già alla proposta
    }

    // ---------------------------------------------------------------- webcam

    void OpenWebcams()
    {
        if (_net == null || _cam == null) { SetStatus(L("Entra prima nella stanza per usare le webcam."), true); return; }
        if (_camForm == null)
        {
            _camForm = new WebcamForm(() => _net, () => _cam, () => _name.Text.Trim(), _s, SaveSettings) { Icon = Icon };
            _camForm.SelfieRequested += name =>
            {
                if (_camForm == null) return;
                Notify(NotifyKind.Cam, LF("{0} propone un selfie di gruppo: premi il pulsante entro 10 secondi.", name), "cam", OpenWebcams, "selfie");
            };
            _camForm.SelfieSaved += (path, keys) =>
            {
                AppendChat("Concilium", LF("Selfie di gruppo salvato: {0}", path), false);
                Notify(NotifyKind.Cam, LF("Selfie di gruppo salvato: {0}", path), "cam", OpenWebcams, "selfiesaved");
                if (keys.Count > 0) SendPaths(keys, new[] { path });
            };
        }
        OpenTab("cam", L("Webcam"), _camForm);
        _camForm.SyncUi();
    }

    readonly Dictionary<string, long> _popupAt = new();
    readonly Dictionary<string, long> _soundAt = new();

    /// <summary>kind: tipo di notifica; la stessa non si ripete per 15 secondi (accendi/spegni/riaccendi la webcam non deve inondare di avvisi).</summary>
    ToastStack? _toasts;

    /// <summary>Il limite ai pop-up: lo stesso tipo non si ripete prima di 15 secondi.</summary>
    bool Throttled(string? kind)
    {
        if (kind == null) return false;
        long now = Environment.TickCount64;
        if (_popupAt.TryGetValue(kind, out long last) && now - last < 15000) return true;
        _popupAt[kind] = now;
        return false;
    }


    // ---------------------------------------------------------------- votazione (sì/no) e sondaggio (più scelte), un minuto

    sealed class VoteState
    {
        public uint Id, Owner, Self;
        public bool Poll, OwnerVotes;
        public string Topic = "", OwnerName = "";
        public List<string> Options = new();
        public HashSet<uint> Eligible = new();            // chi può votare (chi indice, solo se ha spuntato «partecipo anch'io»)
        public Dictionary<uint, int> Votes = new();
        public DateTime Ends;
        public VoteForm? Box;
        public bool Mine => Owner == Self;
    }
    VoteState? _vote;
    readonly System.Windows.Forms.Timer _voteTimer = new() { Interval = 1000 };

    void StartVote(bool poll)
    {
        var net = _net;
        if (net == null) { SetStatus(L("Entra prima nella stanza per indire una votazione."), true); return; }
        if (_vote != null) { AppendChat("Concilium", L("C'è già una votazione o un sondaggio in corso."), false); return; }
        var members = net.GetMembers();
        if (members.Count < 2) { AppendChat("Concilium", L("Non c'è nessun altro nella stanza."), false); return; }
        using var f = new VoteCreateForm(poll);
        if (f.ShowDialog(this) != DialogResult.OK || f.Topic.Length == 0) return;
        if (_vote != null || _net != net) return;
        uint id = (uint)Random.Shared.Next(1, int.MaxValue);
        var opts = poll ? f.Options : new List<string> { L("Sì"), L("No") };
        if (poll && opts.Count < 2) return;
        // sul filo: byte «partecipa anche chi indice», poi tema e (per il sondaggio) le scelte, separati da a capo
        string wire = (f.OwnerVotes ? "1" : "0") + "\n" + f.Topic + (poll ? "\n" + string.Join("\n", opts) : "");
        net.SendVote(poll ? (byte)4 : (byte)1, id, wire);
        BeginVote(members.First(m => m.IsSelf).Key, id, poll, f.OwnerVotes, f.Topic, opts, net.GetMembers());
    }

    void BeginVote(uint owner, uint id, bool poll, bool ownerVotes, string topic, List<string> options, List<(uint Key, string Name, bool IsSelf, int PingMs, string Version)> members)
    {
        uint self = members.FirstOrDefault(m => m.IsSelf).Key;
        string name = members.FirstOrDefault(m => m.Key == owner).Name ?? L("Qualcuno");
        var v = new VoteState
        {
            Id = id, Owner = owner, Self = self, Poll = poll, OwnerVotes = ownerVotes, Topic = topic, Options = options, OwnerName = name,
            Ends = DateTime.UtcNow.AddSeconds(60),
            Eligible = members.Where(m => m.Key != owner || ownerVotes).Select(m => m.Key).ToHashSet(),
        };
        _vote = v;
        _voteTimer.Start();
        if (v.Mine)
            AppendChat("Concilium", poll ? LF("Hai indetto un sondaggio: «{0}» (dura 1 minuto).", topic) : LF("Hai indetto una votazione: «{0}» (dura 1 minuto).", topic), false);
        else
        {
            AppendChat("Concilium", poll ? LF("{0} ha indetto un sondaggio: «{1}» (dura 1 minuto).", name, topic) : LF("{0} ha indetto una votazione: «{1}» (dura 1 minuto).", name, topic), false);
            Notify(NotifyKind.Vote, poll ? LF("{0} ha indetto un sondaggio: «{1}»", name, topic) : LF("{0} ha indetto una votazione: «{1}»", name, topic), null, () => { try { v.Box?.Activate(); } catch { } });
        }
        if (!v.Eligible.Contains(self)) return;
        var box = new VoteForm(name, topic, options, v.Ends, poll);
        v.Box = box;
        box.Voted += i => CastVote(v, i);
        box.FormClosed += (_, _) => { if (v.Box == box) v.Box = null; };
        box.Show();
    }

    void CastVote(VoteState v, int choice)
    {
        if (_vote != v || _net == null) return;
        v.Votes[v.Self] = choice;
        _net.SendVote(2, v.Id, choice.ToString());
        CheckVoteDone();
    }

    void OnVoteNet(uint key, byte op, uint id, string text)
    {
        var net = _net;
        if (net == null) return;
        if (op == 1 || op == 4)
        {
            if (_vote != null) return;   // una alla volta (e le copie doppie dello stesso invito si scartano)
            var parts = text.Split('\n');
            if (parts.Length < 2) return;
            bool poll = op == 4;
            var opts = poll ? parts.Skip(2).Where(x => x.Length > 0).ToList() : new List<string> { L("Sì"), L("No") };
            if (poll && opts.Count < 2) return;
            BeginVote(key, id, poll, parts[0] == "1", parts[1], opts, net.GetMembers());
        }
        else if (op == 2 && _vote is { } v && v.Id == id && v.Eligible.Contains(key) && int.TryParse(text, out int c) && c >= 0 && c < v.Options.Count)
        {
            v.Votes[key] = c;
            CheckVoteDone();
        }
        else if (op == 3 && _vote is { } w && w.Id == id && key == w.Owner)
        {
            // il risultato lo decide chi ha indetto: così è identico per tutti
            var counts = text.Split(',').Select(x => int.TryParse(x, out int n) ? n : 0).ToList();
            ShowVoteResult(w, counts);
        }
    }

    void CheckVoteDone()
    {
        if (_vote is { Mine: true } v && v.Votes.Count >= v.Eligible.Count) FinishVote();
    }

    /// <summary>Chi ha indetto chiude e comunica il risultato a tutti; gli altri, se il risultato non arriva entro qualche secondo, usano i voti che hanno visto.</summary>
    void FinishVote()
    {
        var v = _vote;
        if (v == null) return;
        var counts = v.Options.Select((_, i) => v.Votes.Count(x => x.Value == i)).ToList();
        counts.Add(Math.Max(0, v.Eligible.Count - v.Votes.Count));
        if (v.Mine) _net?.SendVote(3, v.Id, string.Join(",", counts));
        ShowVoteResult(v, counts);
    }

    void ShowVoteResult(VoteState v, List<int> counts)
    {
        if (_vote != v) return;
        _vote = null;
        _voteTimer.Stop();
        try { v.Box?.Close(); } catch { }
        while (counts.Count < v.Options.Count + 1) counts.Add(0);
        string note = v.OwnerVotes ? LF("L'organizzatore ({0}) era tra i votanti.", v.OwnerName) : LF("L'organizzatore ({0}) non era tra i votanti.", v.OwnerName);
        int abst = counts[v.Options.Count];
        if (v.Poll)
        {
            // dalla scelta più votata alla meno votata (a parità, l'ordine in cui erano scritte); i non votanti restano per ultimi
            string list = string.Join(", ", v.Options.Select((o, i) => (o, i)).OrderByDescending(x => counts[x.i]).ThenBy(x => x.i).Select(x => "«" + x.o + "»: " + counts[x.i]));
            AppendChat("Concilium", LF("Sondaggio «{0}» concluso: {1}; {2} non votanti.", v.Topic, list, abst) + " " + note, false);
        }
        else
            AppendChat("Concilium", LF("Votazione «{0}» conclusa: {1} sì, {2} no, {3} non votanti.", v.Topic, counts[0], counts[1], abst) + " " + note, false);
    }

    void EndVoteSilently()
    {
        var v = _vote;
        _vote = null;
        _voteTimer.Stop();
        try { v?.Box?.Close(); } catch { }
    }

    void OpenViewer(uint key)
    {
        var net = _net;
        if (net == null) return;
        string tab = "view:" + key;
        if (_viewers.TryGetValue(key, out var existing) && !existing.IsDisposed) { OpenTab(tab, LF("Schermo di {0}", net.NameOf(key) ?? "?"), existing); return; }
        if (net.GetStream(key) == null) return;
        var v = new ViewerForm(net, key, net.NameOf(key) ?? "?", _name.Text.Trim(), _outs[_spk.SelectedIndex].Id, MainGain());
        v.FormClosed += (_, _) => _viewers.Remove(key);
        v.UndockRequested += () => UndockForm(tab, false);   // a schermo intero serve una finestra propria
        _viewers[key] = v;
        OpenTab(tab, LF("Schermo di {0}", net.NameOf(key) ?? "?"), v);   // si apre come scheda; trascinandola o con doppio clic diventa finestra
    }

    float MainGain() => _spkMute.Checked ? 0f : _spkVol.Value / 100f;

    void SyncViewers()
    {
        float g = MainGain();
        foreach (var v in _viewers.Values) v.SetMainGain(g);
    }

    const int HotkeyId = 0x4C43, RevokeHotkeyId = 0x4C44, MuteMicHotkeyId = 0x4C45, MuteOutHotkeyId = 0x4C46;
    int _regMic = -1, _regOut = -1;   // ultimi tasti muto registrati

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RegisterHotKey(Handle, HotkeyId, 0x0001 | 0x0002 | 0x4000, (int)Keys.S);   // Ctrl+Alt+S
        RegisterHotKey(Handle, RevokeHotkeyId, 0x0001 | 0x0002 | 0x4000, (int)Keys.R);   // Ctrl+Alt+R: toglie subito il controllo remoto
        RegisterMuteKeys();
        _clickFilter = new ClickAwayFilter(this);
        Application.AddMessageFilter(_clickFilter);
    }

    ClickAwayFilter? _clickFilter;

    /// <summary>Un clic su una zona «neutra» della finestra (sfondo, riquadri, etichette) toglie la selezione dall'elenco delle persone.
    /// I clic su pulsanti, cursori, caselle, chat ed elenco non la toccano: quei comandi lavorano proprio sulla persona selezionata.</summary>
    sealed class ClickAwayFilter : IMessageFilter
    {
        readonly MainForm _f;
        public ClickAwayFilter(MainForm f) => _f = f;
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x0201) return false;   // WM_LBUTTONDOWN
            var c = Control.FromHandle(m.HWnd);
            if (c == null || c.FindForm() != _f || _f._list.SelectedIndex < 0) return false;
            if (c is ListBox or ButtonBase or TrackBar or TextBoxBase or ComboBox or ScrollBar or ListView) return false;
            if (c is Form or Panel or TableLayoutPanel or FlowLayoutPanel or Label or GroupBox) _f._list.ClearSelected();
            return false;
        }
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (_clickFilter != null) { Application.RemoveMessageFilter(_clickFilter); _clickFilter = null; }
        UnregisterHotKey(Handle, HotkeyId);
        UnregisterHotKey(Handle, RevokeHotkeyId);
        UnregisterHotKey(Handle, MuteMicHotkeyId);
        UnregisterHotKey(Handle, MuteOutHotkeyId);
        base.OnHandleDestroyed(e);
    }

    /// <summary>(Ri)registra i tasti globali di muto scelti nelle impostazioni avanzate.</summary>
    void RegisterMuteKeys()
    {
        if (!IsHandleCreated) return;
        if (_regMic != _s.MuteMicKey) { UnregisterHotKey(Handle, MuteMicHotkeyId); _regMic = _s.MuteMicKey; RegisterMute(MuteMicHotkeyId, _s.MuteMicKey, true); }
        if (_regOut != _s.MuteOutKey) { UnregisterHotKey(Handle, MuteOutHotkeyId); _regOut = _s.MuteOutKey; RegisterMute(MuteOutHotkeyId, _s.MuteOutKey, false); }
    }

    static bool IsModKey(int vk) => vk >= 0xA0 && vk <= 0xA5;
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    System.Windows.Forms.Timer? _modTimerO;
    System.Windows.Forms.Timer _modTimer
    {
        get
        {
            if (_modTimerO == null)
            {
                _modTimerO = new System.Windows.Forms.Timer { Interval = 25 };
                _modTimerO.Tick += (_, _) => PollModMute();
            }
            return _modTimerO;
        }
    }
    bool _modMicDown, _modOutDown;

    void PollModMute()
    {
        bool mic = IsModKey(_s.MuteMicKey & 0xFFFF) && (GetAsyncKeyState(_s.MuteMicKey & 0xFFFF) & 0x8000) != 0;
        bool outp = IsModKey(_s.MuteOutKey & 0xFFFF) && (GetAsyncKeyState(_s.MuteOutKey & 0xFFFF) & 0x8000) != 0;
        if (mic && !_modMicDown) _micMute.Checked = !_micMute.Checked;
        if (outp && !_modOutDown) _spkMute.Checked = !_spkMute.Checked;
        _modMicDown = mic; _modOutDown = outp;
        if (!IsModKey(_s.MuteMicKey & 0xFFFF) && !IsModKey(_s.MuteOutKey & 0xFFFF)) _modTimer.Stop();
    }

    void RegisterMute(int id, int packed, bool what)
    {
        if (packed == 0) return;
        if (IsModKey(packed & 0xFFFF)) { _modTimer.Start(); return; }   // un solo modificatore (Alt Gr, Ctrl destro...): non registrabile, lo controllo a intervalli
        if (!RegisterHotKey(Handle, id, ((packed >> 16) & 7) | 0x4000, packed & 0xFFFF))
            AppendChat("Concilium", what ? LF("Il tasto {0} per il muto del microfono è già usato da un altro programma: scegline un altro nei «Settaggi».", KeyNames.Hot(packed)) : LF("Il tasto {0} per il muto delle cuffie è già usato da un altro programma: scegline un altro nei «Settaggi».", KeyNames.Hot(packed)), false);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312 && m.WParam.ToInt32() == MuteMicHotkeyId) { _micMute.Checked = !_micMute.Checked; return; }
        if (m.Msg == 0x0312 && m.WParam.ToInt32() == MuteOutHotkeyId) { _spkMute.Checked = !_spkMute.Checked; return; }
        if (m.Msg == 0x0312 && m.WParam.ToInt32() == HotkeyId)
        {
            // scorciatoia: se stai condividendo ferma subito, altrimenti apre la finestra di condivisione
            if (_shareForm != null && _shareForm.Sharing) _shareForm.Stop(); else OpenShare();
            return;
        }
        if (m.Msg == 0x0312 && m.WParam.ToInt32() == RevokeHotkeyId)
        {
            _shareForm?.RevokeControl();
            return;
        }
        base.WndProc(ref m);
    }

    /// <summary>Libera ogni cattura del mouse rimasta.</summary>
    void ReleaseMouseGrab()
    {
        try { ReleaseCapture(); Capture = false; } catch { }
    }

    Size _minLogical;                   // dimensione minima a 96 dpi (non cambia mai)
    int _minDpi; Rectangle _minArea;    // per quale scala e per quale schermo è stato calcolato il minimo attuale
    bool _inApplyMin;
    System.Windows.Forms.Timer? _boundsTimer;

    /// <summary>Il minimo della home per lo schermo dove si trova adesso: misura logica per la scala di quello schermo, mai più grande dello schermo.</summary>
    void ApplyMin()
    {
        if (_inApplyMin || _minLogical.IsEmpty || !IsHandleCreated) return;
        _inApplyMin = true;
        try
        {
            var wa = Screen.FromControl(this).WorkingArea;
            float k = DeviceDpi / 96f;
            var mn = new Size(Math.Min((int)Math.Round(_minLogical.Width * k), wa.Width), Math.Min((int)Math.Round(_minLogical.Height * k), wa.Height));
            _minDpi = DeviceDpi; _minArea = wa;
            if (MinimumSize != mn) MinimumSize = mn;
        }
        catch { }
        finally { _inApplyMin = false; }
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e) { base.OnDpiChanged(e); ApplyMin(); }

    // spostata con Win+freccia (o in altro modo) su un altro schermo: il minimo si ricalcola, e la posizione si ricorda poco dopo (non c'è «fine ridimensionamento»)
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (WindowState == FormWindowState.Normal && IsHandleCreated && (_minDpi != DeviceDpi || _minArea != Screen.FromControl(this).WorkingArea)) ApplyMin();
        RememberBoundsSoon();
    }

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        RememberBoundsSoon();
    }

    void RememberBoundsSoon()
    {
        if (!IsHandleCreated) return;
        _boundsTimer ??= new System.Windows.Forms.Timer { Interval = 700 };
        _boundsTimer.Tick -= BoundsTimerTick;
        _boundsTimer.Tick += BoundsTimerTick;
        _boundsTimer.Stop(); _boundsTimer.Start();
    }

    void BoundsTimerTick(object? s, EventArgs e) { _boundsTimer?.Stop(); try { CaptureHomeBounds(); } catch { } }

    /// <summary>Rimette i limiti di dimensione della home in uno stato valido.</summary>
    void SanitizeSizeLimits()
    {
        try
        {
            if (WindowState != FormWindowState.Normal) return;
            if (MaximumSize != Size.Empty) MaximumSize = Size.Empty;
            if (FormBorderStyle != FormBorderStyle.Sizable) FormBorderStyle = FormBorderStyle.Sizable;
            if (!MaximizeBox) MaximizeBox = true;
            ApplyMin();
        }
        catch { }
    }

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, int mods, int vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);

    void UpdateTray()
    {
        bool muted = _micMute.Checked || _spkMute.Checked;
        bool cam = _cam?.CameraOn == true;
        int dot = cam ? 2 : (!muted && _audio?.SelfSpeaking == true) ? 1 : 0;   // rosso: webcam accesa; verde: parli
        int mutes = (_micMute.Checked ? 1 : 0) + (_spkMute.Checked ? 2 : 0);     // barra «/» microfono, «\» cuffie, X entrambi
        int st = _net == null ? 0 : 1 + dot * 4 + mutes;
        int iconKey = st + (_alert ? 100 : 0);
        if (iconKey != _iconState)
        {
            _iconState = iconKey;
            if (!_alert) _tray.Icon = _icons[st];
            else
            {
                if (!_alertIcons.TryGetValue(st, out var ai)) _alertIcons[st] = ai = AppIcon.Tray(st, true);
                _tray.Icon = ai;
            }
        }

        string text = "Concilium · " + (_roomName != null ? _roomName + " · " : "");
        if (_net == null) text += L("non connesso");
        else
        {
            int n = _net.GetState().Count;
            text += n == 1 ? L("connesso") : LN("{0} persona", "{0} persone", n);
            if (_micMute.Checked) text += " · " + L("microfono muto");
            if (_spkMute.Checked) text += " · " + L("audio muto");
            if (_cam?.CameraOn == true) text += " · " + L("webcam accesa");
        }
        if (text != _trayText)
        {
            _trayText = text;
            _tray.Text = text;
        }
    }

    static Icon MakeIcon(int state) => AppIcon.Tray(state);

    // ---------------------------------------------------------------- notifiche (un solo sistema per tutte)

    enum NotifyKind { Chat, Screen, Cam, Board, File, Vote }

    bool _alert;                                   // icona arancione: c'è un avviso che non hai ancora visto
    readonly Dictionary<int, Icon> _alertIcons = new();

    [DllImport("user32.dll")] static extern bool FlashWindowEx(ref FLASHWINFO f);
    [StructLayout(LayoutKind.Sequential)] struct FLASHWINFO { public uint cbSize; public IntPtr hwnd; public uint flags; public uint count; public uint timeout; }

    void SetAlert(bool on)
    {
        if (_alert == on) return;
        _alert = on;
        // grande (barra delle applicazioni, anteprima, Alt+Tab) e piccola (barra del titolo) si impostano sempre tutte e due, in entrambi i sensi:
        // rimettendo solo la proprietà Icon la piccola poteva restare arancione
        var big = on ? AppIcon.WindowAlert(SystemInformation.IconSize) : AppIcon.WindowNormal(SystemInformation.IconSize);
        var small = on ? AppIcon.WindowAlert(SystemInformation.SmallIconSize) : AppIcon.WindowNormal(SystemInformation.SmallIconSize);
        Icon = on ? (big ?? AppIcon.Window ?? _icons[1]) : (AppIcon.Window ?? _icons[1]);
        if (IsHandleCreated)
        {
            try
            {
                if (big != null) SendMessage(Handle, 0x0080, (IntPtr)1, big.Handle);      // WM_SETICON, ICON_BIG
                if (small != null) SendMessage(Handle, 0x0080, IntPtr.Zero, small.Handle); // ICON_SMALL
            }
            catch { }
        }
        if (!on) FlashTaskbar(false);
        _iconState = -1;   // l'icona accanto all'orologio viene rifatta di sicuro
        UpdateTray();
    }

    /// <summary>Il pulsante nella barra delle applicazioni lampeggia finché non porti Concilium in primo piano.</summary>
    void FlashTaskbar(bool on)
    {
        if (!IsHandleCreated) return;
        try
        {
            var f = new FLASHWINFO { cbSize = (uint)Marshal.SizeOf<FLASHWINFO>(), hwnd = Handle, flags = on ? 0x0000000Eu : 0u, count = uint.MaxValue };   // TRAY | TIMERNOFG ; 0 = smetti
            FlashWindowEx(ref f);
        }
        catch { }
    }

    /// <summary>La home di Concilium è visibile (non ridotta a icona né nascosta).</summary>
    bool HomeOpen => Visible && WindowState != FormWindowState.Minimized;

    /// <summary>Stai guardando la home: è visibile ed è la finestra attiva. Visibile ma coperta da altre finestre non conta.</summary>
    bool Attended => HomeOpen && ActiveForm == this;

    /// <summary>La sezione dell'avviso è già davanti a te (scheda scelta nella home attiva, o sua finestra staccata attiva).</summary>
    bool SectionInFront(string? tabKey) =>
        tabKey != null && ((Attended && _tabSel == tabKey) || TabInFront(tabKey));

    bool SoundEnabled(NotifyKind k) => k switch
    {
        NotifyKind.Chat => _s.NotifyChat,
        NotifyKind.Screen => _s.NotifyScreen,
        NotifyKind.Cam => _s.NotifyCam,
        NotifyKind.Board => _s.NotifyBoard,
        NotifyKind.File => _s.NotifyFile,
        NotifyKind.Vote => _s.NotifyVote,
        _ => _s.NotifyVote,
    };

    /// <summary>Chat e votazioni non hanno un pop-up (la votazione ha già il suo riquadro).</summary>
    bool PopupEnabled(NotifyKind k) => _s.NotifyPopups && k switch
    {
        NotifyKind.Screen => _s.PopScreen,
        NotifyKind.Cam => _s.PopCam,
        NotifyKind.Board => _s.PopBoard,
        NotifyKind.File => _s.PopFile,
        _ => false,
    };

    /// <summary>Tutti gli avvisi passano da qui.
    /// Pallino sulla scheda: sempre, se non la stai guardando. Suono (uno solo per tutti, volume unico): chat, webcam e file solo se la loro scheda non è davanti a te;
    /// schermo, lavagna e votazioni sempre; l'ingresso lo suona l'audio. Cuffie silenziate: niente suono.
    /// Se non stai guardando la home (ridotta, nascosta o coperta) l'icona diventa arancione e il pulsante nella barra delle applicazioni lampeggia.
    /// Pop-up (se attivo): nella home compare in alto a destra, altrimenti in basso a destra per 5 secondi; un clic apre la sezione che riguarda.</summary>
    bool Notify(NotifyKind kind, string text, string? tabKey, Action open, string? dedup = null, bool sound = true)
    {
        bool front = SectionInFront(tabKey);
        if (!front && tabKey != null && _tabSel != tabKey && _tabs.Has(tabKey)) _tabs.SetBadge(tabKey, true);   // pallino sulla scheda, anche se eri altrove
        bool wantSound = sound && SoundEnabled(kind) && (!front || kind is NotifyKind.Screen or NotifyKind.Board or NotifyKind.Vote);
        if (wantSound && !_spkMute.Checked && !SoundThrottled(kind + (dedup ?? "")))
            try { _audio?.PlayNotify(); } catch { }
        if (front) return false;                                                                                  // la sezione è già davanti a te
        bool away = !Attended;
        if (away) { SetAlert(true); FlashTaskbar(true); }
        if (!PopupEnabled(kind) || Throttled(dedup)) return false;
        if (!away)
        {
            _toasts ??= new ToastStack(this, () => { try { return PointToClient(_tabs.PointToScreen(new Point(0, _tabs.Height))).Y; } catch { return 0; } });
            _toasts.Add(text, open);
            return true;
        }
        NoticePopup.Popup(text, () =>
        {
            SetAlert(false);
            bool floating = tabKey != null && _docks.TryGetValue(tabKey, out var d) && !d.Docked && !d.Form.IsDisposed && d.Form.Visible;
            if (!floating)
            {
                Show();
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                Activate();
            }
            open();
        });
        return true;
    }

    /// <summary>Lo stesso segnale non si ripete più di una volta ogni secondo e mezzo.</summary>
    bool SoundThrottled(string key)
    {
        long now = Environment.TickCount64;
        if (_soundAt.TryGetValue(key, out long last) && now - last < 1500) return true;
        _soundAt[key] = now;
        return false;
    }

    /// <summary>Webcam accesa o spenta: si vede dal pallino rosso sull'icona di Concilium.</summary>
    void UpdateCamTray() => UpdateTray();

    void UpdateStatus()
    {
        var net = _net;
        if (net == null) return;
        var s = net.GetState();
        if (s.Searching) SetStatus(L("Ricerca della stanza…"), false);
        else if (s.Count == 1) SetStatus(L("Stanza creata · in attesa di altre persone"), false);
        else SetStatus(L("Connesso"), false);
    }

    /// <summary>Solo gli errori restano visibili (qualche secondo, sotto l'elenco dei presenti); le informazioni normali non occupano spazio.</summary>
    void SetStatus(string text, bool error)
    {
        _status.Text = error ? text : "";
        _status.ForeColor = Theme.Danger;
        _status.Visible = error && text.Length > 0;
        _statusUntil = Environment.TickCount64 + 9000;
    }

    /// <summary>Errore di connessione: si vede nella schermata di accesso, sotto il pulsante Entra.</summary>
    void ConnectError(string text)
    {
        _loginErr.Text = text;
        _loginErr.Visible = text.Length > 0;
    }

    /// <summary>Due schermate: i dati di connessione (non connesso) e la home (connesso).</summary>
    /// <summary>Accesso (nome e IP) oppure home: l'elenco delle stanze con le persone, tu in una di esse o in nessuna.</summary>
    void ShowView(bool home)
    {
        if (_loginView == null || _homeView == null) return;
        _homeView.Visible = home;
        _loginView.Visible = !home;
        if (!home) _name.Focus();
    }

    void ReportError(string? err)
    {
        if (err != null) SetStatus(err, true);
        else UpdateStatus();
    }

    /// <summary>Come l'ultima volta (posizione, monitor, dimensioni); prima apertura o dati mancanti: altezza minima e larghezza doppia dell'altezza minima.</summary>
    void ApplyHomeBounds()
    {
        ApplyMin();
        var wa = (Screen.PrimaryScreen ?? Screen.FromControl(this)).WorkingArea;
        if (_s.HomeW > 0 && _s.HomeH > 0 && _s.HomeDpi > 0)   // dati vecchi (senza scala) e già ingranditi: si riparte dalla prima apertura
        {
            float k = DeviceDpi / (float)_s.HomeDpi;   // le misure salvate sono in pixel della scala di allora
            var r = new Rectangle(_s.HomeX, _s.HomeY, Math.Max((int)Math.Round(_s.HomeW * k), MinimumSize.Width), Math.Max((int)Math.Round(_s.HomeH * k), MinimumSize.Height));
            bool visible = Screen.AllScreens.Any(sc => { var i = Rectangle.Intersect(sc.WorkingArea, r); return i.Width >= 150 && i.Height >= 60; });
            if (visible)
            {
                StartPosition = FormStartPosition.Manual;
                Bounds = r;
                if (_s.HomeMax) WindowState = FormWindowState.Maximized;
                return;
            }
        }
        int h = Math.Min(MinimumSize.Height, wa.Height);
        int w = Math.Min(Math.Max(MinimumSize.Width, 2 * MinimumSize.Height), wa.Width);
        Bounds = new Rectangle(wa.Left + (wa.Width - w) / 2, wa.Top + (wa.Height - h) / 2, w, h);
    }

    /// <summary>Ricorda dove si trova la home (da ridotta o massimizzata vale la posizione «normale»).</summary>
    void CaptureHomeBounds()
    {
        if (!IsHandleCreated || WindowState == FormWindowState.Minimized && RestoreBounds.Width <= 0) return;
        var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        if (b.Width < 200 || b.Height < 150) return;
        _s.HomeX = b.X; _s.HomeY = b.Y; _s.HomeW = b.Width; _s.HomeH = b.Height;
        _s.HomeDpi = DeviceDpi;
        _s.HomeMax = WindowState == FormWindowState.Maximized;
    }

    void SaveSettings()
    {
        CaptureHomeBounds();
        _s.Name = _name.Text.Trim();
        _s.Mic = _mic.SelectedIndex >= 0 ? _ins[_mic.SelectedIndex].Name : "";
        _s.Output = _spk.SelectedIndex >= 0 ? _outs[_spk.SelectedIndex].Name : "";
        _s.MicVol = _micVol.Value;
        _s.OutVol = _spkVol.Value;
        _s.NoiseCancel = _nc.Checked;
        _s.Save();
        if (_net != null) _net.AcceptWhispers = _s.AllowWhispers;
        RegisterMuteKeys();
    }
}
