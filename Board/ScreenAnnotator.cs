// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
namespace Concilium;

/// <summary>
/// Annotazioni a mano libera sullo schermo che stai condividendo: uno strato di disegno trasparente sopra lo schermo e,
/// a destra, la colonna degli strumenti. I tratti stanno sullo schermo, quindi chi guarda li vede nella condivisione;
/// la colonna no. Chiuso, resta la sola condivisione.
/// </summary>
sealed class ScreenAnnotator : IDisposable
{
    readonly BoardSession _s;                                // la sessione dei tratti: solo tua, oppure condivisa con chi guarda
    readonly BoardCanvas _canvas;                            // non si vede: tiene penna, colore, figure e immagini
    readonly ToolTip _tip = new() { ShowAlways = true, InitialDelay = 350, ReshowDelay = 100 };
    readonly BoardTools _tools;
    readonly BoardToolset _kit;
    readonly BoardOverlay _overlay;
    readonly ToolIcon _modeDraw, _modeUse;
    readonly Func<Rectangle?> _hud;
    readonly System.Windows.Forms.Timer _top = new() { Interval = 1000 };
    bool _syncing, _disposed;
    // in rete (chi condivide): chi può annotare insieme a te
    readonly RoomNet? _net;
    readonly Func<uint, bool>? _canView;
    readonly NotePerms? _perms;
    Flyout? _permFly;

    /// <summary>«Fine annotazione» (o la condivisione è finita): chi ha creato l'annotazione la chiude.</summary>
    public event Action? Ended;

    /// <summary>Chi condivide: le annotazioni sono sue, e chi guarda può scrivere solo se spuntato in «Permessi».</summary>
    /// <param name="source">L'area dello schermo condivisa.</param>
    /// <param name="sourceRect">Dove sta l'area condivisa adesso (può spostarsi, se è una finestra).</param>
    /// <param name="hud">Dove sta la barra della condivisione: i suoi tasti restano utilizzabili con la penna in mano.</param>
    /// <param name="net">La stanza (null = annotazioni solo tue).</param>
    /// <param name="canView">Chi può vedere la condivisione: solo loro possono essere abilitati a scrivere.</param>
    /// <param name="perms">Chi è abilitato a scrivere (resta valido per tutta la condivisione).</param>
    public ScreenAnnotator(Rectangle source, Func<Rectangle?> sourceRect, Func<Rectangle?> hud, RoomNet? net, Func<uint, bool>? canView, NotePerms? perms)
        : this(HostSession(net, canView, perms), source, sourceRect, hud, net)
    {
        if (_s.ListenPort == 0 || net == null || canView == null || perms == null) return;
        _net = net; _canView = canView; _perms = perms;
        // l'annuncio arriva solo a chi può scrivere: per gli altri l'icona «Annota» non compare
        net.SetMyStream(StreamKind.Notes, new StreamInfo((uint)Random.Shared.Next(1, int.MaxValue), BoardSession.BoardW, BoardSession.BoardH, 0, false, _s.ListenPort, "Annotazioni"), Can);
    }

    bool Can(uint k) => _canView != null && _perms != null && _canView(k) && _perms.Can(k);

    static BoardSession HostSession(RoomNet? net, Func<uint, bool>? canView, NotePerms? perms)
    {
        if (net == null || canView == null || perms == null) return BoardSession.CreateLocal();   // una lavagna solo tua, senza rete
        bool Ok(uint k) => canView(k) && perms.Can(k);
        var h = BoardSession.CreateHost(net.SelfIp, RoomNet.Key(net.SelfIp), net.RoomHash,
            a => { uint k = RoomNet.Key(a); return net.IsPeer(k) ? k : (uint?)null; }, Ok, Ok);
        if (h.Start()) return h;
        h.Dispose();
        return BoardSession.CreateLocal();
    }

    ScreenAnnotator(BoardSession session, Rectangle source, Func<Rectangle?> sourceRect, Func<Rectangle?> hud, RoomNet? net)
    {
        _s = session;
        _hud = hud;
        _canvas = new BoardCanvas(_s);
        _s.ImagesChanged += () => _canvas.LoadImages();
        _tools = new BoardTools(source);
        _tip.Popup += (_, _) => _tools.BeginInvoke(new Action(ShareBadge.ExcludePopups));   // i suggerimenti non finiscono nel video
        _kit = new BoardToolset(_s, _canvas, _tools, _tools, _tip, () => _tools);

        _modeDraw = BoardToolset.Ico(_tip, Glyphs.Pen, L("Disegna") + " · " + L("Esc = torna a usare il PC"), radio: true);
        _modeUse = BoardToolset.Ico(_tip, Glyphs.Cursor, L("Usa il PC"), radio: true);
        foreach (var rb in new[] { _modeDraw, _modeUse })
            rb.CheckedChanged += (o, _) => { if (!_syncing && o is ToolIcon r && r.Checked) SetDraw(r == _modeDraw); };
        var end = BoardToolset.Ico(_tip, Glyphs.Stop, L("Fine annotazione"), danger: true);
        end.Click += (_, _) => Ended?.Invoke();

        var items = new List<Control> { BoardToolset.Group(_modeDraw, _modeUse), new ToolSep(), _kit.Pens, new ToolSep(), _kit.Colors, new ToolSep(), _kit.Actions, new ToolSep() };
        if (_s.ListenPort > 0) { items.Add(PermissionsIcon()); items.Add(new ToolSep()); }   // solo chi condivide, e solo in una stanza
        items.Add(BoardToolset.Group(end));
        _tools.Add(items);
        _tools.SetRoom(_kit.FlyoutWidth + (int)(8 * _tools.DeviceDpi / 96f));   // lo spazio per i menu è fisso: aprendoli la colonna non si ridisegna
        _tools.ToggleKey += () => SetDraw(!_modeDraw.Checked);
        _tools.EscKey += () => SetDraw(false);
        _tools.UndoKey += () => _s.UndoMine();

        _overlay = new BoardOverlay(_s, _canvas, source, sourceRect, PassThrough, null, null,
            k => net?.GetMembers().FirstOrDefault(m => m.Key == k).Name ?? "");
        _overlay.Show();
        _tools.Show();
        SetDraw(true);
        _top.Tick += (_, _) => _tools.KeepOnTop();
        _top.Start();
    }

    /// <summary>L'icona «Permessi»: apre l'elenco di chi guarda, da spuntare per farlo scrivere.</summary>
    Control PermissionsIcon()
    {
        var perm = BoardToolset.Ico(_tip, Glyphs.Users, L("Permessi: chi può annotare con te"));
        perm.Click += (_, _) => ShowPermissions(perm);
        var wipe = BoardToolset.Ico(_tip, Glyphs.Wipe, L("Cancella i tratti di tutti"), danger: true);
        wipe.Click += (_, _) =>
        {
            if (Msg.Show(_tools, L("Cancellare tutti i tratti sullo schermo, anche quelli degli altri?"), "Concilium",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes) _s.Clear();
        };
        return BoardToolset.Group(perm, wipe);
    }

    void ShowPermissions(ToolIcon anchor)
    {
        if (_net == null || _perms == null || _canView == null) return;
        if (_permFly != null && _permFly.Visible) { _permFly.Dismiss(); return; }
        _permFly?.Dispose();
        var fly = _permFly = new Flyout(anchor, _tools, _tools);
        fly.AddRow(new Label { Text = L("Chi sta guardando può annotare lo schermo:"), AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 0, 0, 4) });
        var people = _net.GetMembers().Where(m => !m.IsSelf && _canView(m.Key)).ToList();
        if (people.Count == 0) fly.AddRow(new Label { Text = L("Nessuno sta guardando la condivisione."), AutoSize = true, ForeColor = Theme.Text });
        foreach (var m in people)
        {
            uint key = m.Key;
            var cb = new CheckBox { Text = m.Name.Length > 24 ? m.Name[..24] + "…" : m.Name, AutoSize = true, Checked = _perms.Can(key), ForeColor = Theme.Text, BackColor = Theme.Surface, Margin = new Padding(0, 2, 0, 2) };
            cb.CheckedChanged += (_, _) =>
            {
                _perms.Set(key, cb.Checked);
                _s.RefreshPermissions();                     // chi non può più scrivere viene scollegato
                try { _net.AnnounceStream(); } catch { }     // e l'icona «Annota» compare o sparisce da chi guarda
            };
            fly.AddRow(cb);
        }
        fly.Show();
    }

    /// <summary>Le zone dove i clic non disegnano: la colonna degli strumenti e la barra della condivisione.</summary>
    Rectangle[] PassThrough()
    {
        var l = new List<Rectangle>(_tools.HitRects());
        if (_hud() is Rectangle h) l.Add(h);
        return l.ToArray();
    }

    /// <summary>«Disegna» o «Usa il PC». Con «Usa il PC» gli strumenti sono grigi e i clic attraversano lo strato.</summary>
    void SetDraw(bool draw)
    {
        if (_disposed) return;
        _syncing = true;
        _modeDraw.Checked = draw;
        _modeUse.Checked = !draw;
        _syncing = false;
        _overlay.DrawMode = draw;
        _kit.Pens.Enabled = _kit.Colors.Enabled = _kit.Actions.Enabled = draw;
        _tools.SetEsc(draw);
        _tools.KeepOnTop();
    }

    /// <summary>È cambiato chi può vedere la condivisione: chi non vede più non può più annotare.</summary>
    public void RefreshPermissions()
    {
        if (_disposed || _net == null) return;
        _s.RefreshPermissions();
        try { _net.AnnounceStream(); } catch { }
    }

    /// <summary>La condivisione è passata a un altro monitor.</summary>
    public void MoveToScreen(Rectangle bounds) => _tools.MoveToScreen(bounds);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _top.Dispose();
        Flyout.CloseOpen();
        _permFly?.Dispose();
        if (_net != null) { try { _net.SetMyStream(StreamKind.Notes, null, null); } catch { } }
        _tools.SetEsc(false);
        try { _overlay.Dispose(); } catch { }
        try { _tools.Close(); _tools.Dispose(); } catch { }
        _canvas.Dispose();
        _s.Dispose();
        _tip.Dispose();
    }
}

/// <summary>Chi, tra chi guarda la condivisione, può annotare lo schermo (di partenza nessuno).</summary>
sealed class NotePerms
{
    readonly object _l = new();
    readonly HashSet<uint> _yes = new();
    public bool Can(uint k) { lock (_l) return _yes.Contains(k); }
    public void Set(uint k, bool on) { lock (_l) { if (on) _yes.Add(k); else _yes.Remove(k); } }
}
