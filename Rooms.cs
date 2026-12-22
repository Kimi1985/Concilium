// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Concilium;

/// <summary>Una stanza vista in rete: nome, se ha la password (e la sua impronta per controllarla senza entrare), quante persone.</summary>
public sealed record RoomInfo(string Name, bool Locked, byte[] Check, List<(uint Key, string Name)> Members)
{
    public int Count => Members.Count;
}

/// <summary>
/// Elenco delle stanze della propria rete, senza server: chi sta in una stanza la annuncia ogni pochi secondi
/// (broadcast) e risponde a chi la cerca; chi è nell'atrio (o in un'altra stanza) interroga la rete.
/// Una stanza esiste finché c'è almeno una persona dentro.
/// </summary>
public sealed class RoomDirectory : IDisposable
{
    public const int Port = 47803;
    public const int MaxName = 32;
    static readonly TimeSpan Expire = TimeSpan.FromSeconds(7);

    readonly IPAddress _self;
    readonly uint _mask;
    readonly bool _maskKnown;
    readonly UdpClient _tx;
    UdpClient? _rx;
    readonly IPEndPoint[] _bc;
    readonly List<IPEndPoint> _scan;
    sealed class Entry { public bool Locked; public byte[] Check = new byte[8]; public Dictionary<uint, (string Name, DateTime Seen)> Members = new(); }
    readonly Dictionary<string, Entry> _rooms = new(StringComparer.OrdinalIgnoreCase);
    readonly object _lock = new();
    readonly CancellationTokenSource _cts = new();
    string _sig = "";
    bool _disposed;

    /// <summary>La stanza in cui sono (null nell'atrio): serve a annunciarla e a rispondere a chi la cerca.</summary>
    public Func<RoomInfo?>? Current;
    public event Action? Changed;

    public RoomDirectory(IPAddress self)
    {
        _self = self;
        (_mask, _maskKnown) = RoomNet.FindMask(self);
        _bc = RoomNet.BuildBroadcastList(self, _mask, Port);
        _scan = RoomNet.BuildScanList(self, _mask, Port);
        try { _tx = new UdpClient(new IPEndPoint(self, 0)); }
        catch (SocketException) { throw new InvalidOperationException(L("L'indirizzo IP non risulta su questo PC (LAN/VPN spenta?).")); }
        try { _tx.EnableBroadcast = true; } catch { }
    }

    public void Start()
    {
        try
        {
            var d = new UdpClient(AddressFamily.InterNetwork);
            d.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            d.Client.Bind(new IPEndPoint(IPAddress.Any, Port));
            try { d.Client.IOControl((IOControlCode)(-1744830452), new byte[4], null); } catch { }
            _rx = d;
            _ = Task.Run(() => ReceiveLoop(d, _cts.Token));
        }
        catch { _rx = null; }   // senza ascolto in broadcast restano le risposte dirette alle interrogazioni
        // anche le risposte dirette arrivano sulla porta fissa: se è occupata si ascolta almeno sul socket di invio
        if (_rx == null) _ = Task.Run(() => ReceiveLoop(_tx, _cts.Token));
        _ = Task.Run(() => Loop(_cts.Token));
    }

    /// <summary>Le stanze viste di recente, in ordine alfabetico.</summary>
    public List<RoomInfo> Snapshot()
    {
        lock (_lock)
        {
            var limit = DateTime.UtcNow - Expire;
            var res = new List<RoomInfo>();
            List<string>? gone = null;
            foreach (var (name, e) in _rooms)
            {
                foreach (var k in e.Members.Where(m => m.Value.Seen < limit).Select(m => m.Key).ToList()) e.Members.Remove(k);   // via chi non si fa più sentire
                if (e.Members.Count == 0) { (gone ??= new()).Add(name); continue; }
                res.Add(new RoomInfo(name, e.Locked, e.Check, e.Members.OrderBy(m => m.Key).Select(m => (m.Key, m.Value.Name)).ToList()));
            }
            if (gone != null) foreach (var n in gone) _rooms.Remove(n);
            return res.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }

    public bool Exists(string name) => Snapshot().Any(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    static byte[] Build(byte type, RoomInfo? r)
    {
        var nb = r == null ? Array.Empty<byte>() : Encoding.UTF8.GetBytes(r.Name);
        if (nb.Length > 120) nb = nb[..120];
        var ms = (r?.Members ?? new()).Take(30).Select(m => (m.Key, Nb: Encoding.UTF8.GetBytes(m.Name.Length > 24 ? m.Name[..24] : m.Name))).ToList();
        var p = new byte[2 + 1 + 1 + 1 + 8 + 1 + nb.Length + 1 + ms.Sum(m => 5 + m.Nb.Length)];
        p[0] = (byte)'V'; p[1] = (byte)'D'; p[2] = type;
        p[3] = (byte)(r?.Locked == true ? 1 : 0);
        p[4] = (byte)Math.Min(250, r?.Count ?? 0);
        if (r?.Check is { Length: 8 } c) Buffer.BlockCopy(c, 0, p, 5, 8);
        p[13] = (byte)nb.Length;
        Buffer.BlockCopy(nb, 0, p, 14, nb.Length);
        int o = 14 + nb.Length;
        p[o++] = (byte)ms.Count;
        foreach (var (k, mn) in ms)
        {
            p[o++] = (byte)(k >> 24); p[o++] = (byte)(k >> 16); p[o++] = (byte)(k >> 8); p[o++] = (byte)k;
            p[o++] = (byte)mn.Length;
            Buffer.BlockCopy(mn, 0, p, o, mn.Length); o += mn.Length;
        }
        return p;
    }

    void SendTo(byte[] p, IPEndPoint ep) { try { _tx.Send(p, p.Length, ep); } catch { } }

    async Task ReceiveLoop(UdpClient udp, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            UdpReceiveResult r;
            try { r = await udp.ReceiveAsync(ct); }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (SocketException) { continue; }
            try { Handle(r.Buffer, r.RemoteEndPoint); } catch { }
        }
    }

    void Handle(byte[] b, IPEndPoint from)
    {
        if (b.Length < 14 || b[0] != 'V' || b[1] != 'D') return;
        if (_maskKnown && (RoomNet.Key(from.Address) & _mask) != (RoomNet.Key(_self) & _mask)) return;   // solo la mia rete
        int nl = b[13];
        if (14 + nl > b.Length) return;
        if (b[2] == 2)
        {
            // qualcuno cerca le stanze: se sono in una, gli rispondo direttamente
            if (Current?.Invoke() is { } cur) SendTo(Build(1, cur), new IPEndPoint(from.Address, Port));
            return;
        }
        if ((b[2] != 1 && b[2] != 3) || nl == 0 || nl > 120) return;
        string name = Encoding.UTF8.GetString(b, 14, nl).Trim();
        if (name.Length == 0 || name.Length > MaxName) return;
        var check = new byte[8];
        Buffer.BlockCopy(b, 5, check, 0, 8);
        var members = new List<(uint, string)>();
        int o = 14 + nl;
        if (o < b.Length)
        {
            int cnt = b[o++];
            for (int i = 0; i < cnt && o + 5 <= b.Length; i++)
            {
                uint k = ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3];
                int ln = b[o + 4];
                o += 5;
                if (o + ln > b.Length) break;
                members.Add((k, Encoding.UTF8.GetString(b, o, ln)));
                o += ln;
            }
        }
        if (members.Count == 0) return;
        if (b[2] == 3) { RemoveMembers(name, members.Select(m => m.Item1)); return; }   // «me ne vado»: si toglie subito, senza aspettare la scadenza
        lock (_lock)
        {
            // più annunci della stessa stanza (uno per persona, anche da sottoreti diverse): si uniscono le persone viste di recente
            if (!_rooms.TryGetValue(name, out var e))
            {
                if (_rooms.Count >= 200) return;   // tetto: un annuncio falso a raffica non deve far crescere la memoria
                _rooms[name] = e = new Entry();
            }
            if (e.Members.Count >= 200 && !members.All(m => e.Members.ContainsKey(m.Item1))) return;
            e.Locked = (b[3] & 1) != 0;
            e.Check = check;
            var now = DateTime.UtcNow;
            foreach (var (k, mn) in members) e.Members[k] = (mn, now);
        }
        Notify();
    }

    void RemoveMembers(string room, IEnumerable<uint> keys)
    {
        lock (_lock)
        {
            if (!_rooms.TryGetValue(room, out var e)) return;
            foreach (var k in keys) e.Members.Remove(k);
            if (e.Members.Count == 0) _rooms.Remove(room);
        }
        Notify();
    }

    /// <summary>Chi esce da una stanza lo annuncia: gli altri tolgono subito la sua voce (e la stanza, se resta vuota) invece di aspettare qualche secondo.</summary>
    public void Goodbye(string room, uint key, string name)
    {
        var info = new RoomInfo(room, false, new byte[8], new() { (key, name) });
        var p = Build(3, info);
        for (int i = 0; i < 2; i++) foreach (var ep in _bc) SendTo(p, ep);   // due volte: è UDP
        RemoveMembers(room, new[] { key });
    }

    void Notify()
    {
        string sig = string.Join("|", Snapshot().Select(r => r.Name + ":" + r.Locked + ":" + string.Join(",", r.Members.Select(m => m.Key + m.Name))));
        if (sig == _sig) return;
        _sig = sig;
        Changed?.Invoke();
    }

    async Task Loop(CancellationToken ct)
    {
        for (int tick = 0; !ct.IsCancellationRequested; tick++)
        {
            if (tick % 3 == 0)
            {
                if (Current?.Invoke() is { } cur) { var p = Build(1, cur); foreach (var ep in _bc) SendTo(p, ep); }
                var q = Build(2, null);
                foreach (var ep in _bc) SendTo(q, ep);
                if (tick % 6 == 0) foreach (var ep in _scan) SendTo(q, ep);   // se il broadcast non passa
            }
            lock (_lock)
            {
                var limit = DateTime.UtcNow - Expire;
                foreach (var (k, e) in _rooms.ToList())
                {
                    foreach (var mk in e.Members.Where(m => m.Value.Seen < limit).Select(m => m.Key).ToList()) e.Members.Remove(mk);
                    if (e.Members.Count == 0) _rooms.Remove(k);
                }
            }
            Notify();
            try { await Task.Delay(1000, ct); } catch (OperationCanceledException) { return; }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _cts.Cancel();
        try { _rx?.Dispose(); } catch { }
        try { _tx.Dispose(); } catch { }
    }
}

/// <summary>Creazione di una stanza: nome e password facoltativa.</summary>
sealed class RoomCreateForm : KitDialog
{
    readonly FieldBox _name = new() { MaxLength = RoomDirectory.MaxName };
    readonly FieldBox _pass = new() { MaxLength = 64, Password = true };
    readonly Func<string, bool> _exists;

    public string RoomNameText => _name.Text.Trim();
    public string Password => _pass.Text;

    public RoomCreateForm(Func<string, bool> exists) : base(L("Nuova stanza"))
    {
        _exists = exists;
        var body = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(22, 20, 22, 18), Margin = Padding.Empty };
        body.Controls.Add(new Label { Text = L("Nome della stanza"), AutoSize = true, Tag = "muted", Margin = new Padding(0, 0, 0, 4) });
        body.Controls.Add(_name);
        body.Controls.Add(new Label { Text = L("Password (facoltativa)"), AutoSize = true, Tag = "muted", Margin = new Padding(0, 12, 0, 4) });
        body.Controls.Add(_pass);
        var ok = new ToolIcon(-1) { Caption = L("Crea"), Primary = true };
        ok.Click += (_, _) => Go();
        var cancel = new ToolIcon(-1) { Caption = L("Annulla"), Result = DialogResult.Cancel };
        AcceptItem = ok; CancelItem = cancel;
        Build(body, Band(cancel, ok));
        Shown += (_, _) => _name.FocusInput();
    }

    void Go()
    {
        if (RoomNameText.Length == 0) { Msg.Show(this, L("Inserisci il nome della stanza."), "Concilium", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        if (_exists(RoomNameText)) { Msg.Show(this, L("Esiste già una stanza con questo nome: entra da quell'elenco."), "Concilium", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        DialogResult = DialogResult.OK;
    }
}

/// <summary>Chiede la password per entrare in una stanza protetta.</summary>
sealed class RoomPasswordForm : KitDialog
{
    readonly FieldBox _pass = new() { MaxLength = 64, Password = true };
    public string Password => _pass.Text;

    public RoomPasswordForm(string room) : base(LF("Entra nella stanza «{0}»", room))
    {
        var body = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(22, 20, 22, 18), Margin = Padding.Empty };
        body.Controls.Add(new Label { Text = L("Password della stanza"), AutoSize = true, Tag = "muted", Margin = new Padding(0, 0, 0, 4) });
        body.Controls.Add(_pass);
        var ok = new ToolIcon(-1) { Caption = L("Entra"), Primary = true, Result = DialogResult.OK };
        var cancel = new ToolIcon(-1) { Caption = L("Annulla"), Result = DialogResult.Cancel };
        AcceptItem = ok; CancelItem = cancel;
        Build(body, Band(cancel, ok));
        Shown += (_, _) => _pass.FocusInput();
    }
}
