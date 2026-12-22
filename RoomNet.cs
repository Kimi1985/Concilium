// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace Concilium;

public sealed record RoomState(bool Searching, int Count, string HostName, bool SelfIsHost);

/// <summary>
/// Rete peer-to-peer senza server. Ogni client:
///  - cerca la stanza inviando un HELLO a tutti gli indirizzi della sottorete VPN (solo se è solo);
///  - risponde ai nuovi arrivati e si scambia con loro l'elenco dei partecipanti (così si forma la mesh completa);
///  - invia l'audio direttamente a ogni partecipante (tutti con tutti);
///  - considera "host" il partecipante con l'IP più basso: se sparisce, l'host passa al successivo da solo,
///    senza che nessuno debba riconnettersi.
/// </summary>
public sealed class RoomNet : IDisposable
{
    public const int Port = 47800;
    const byte TypeHello = 1, TypeAudio = 2, TypeBye = 3, TypeChat = 4, TypePing = 5, TypePong = 6, TypeStream = 7, TypeWhisper = 8, TypeSelfie = 9, TypeVote = 10, TypeDice = 11;
    const int HeaderLen = 7;
    static readonly TimeSpan PeerTimeout = TimeSpan.FromSeconds(5);

    sealed class Peer
    {
        public required IPAddress Ip;
        public required IPEndPoint Ep;
        public string Name = "";
        public DateTime LastSeen;
        public string Version = "";   // vuoto = versione senza numerazione (vecchia)
        public double Rtt = -1;   // ms, -1 = non ancora misurato
        public StreamInfo?[] Streams = new StreamInfo?[4];      // [0] schermo, [1] webcam, [2] lavagna, [3] annotazioni sullo schermo (se resi visibili a me)
        public DateTime[] StreamSeen = new DateTime[4];
        public byte Flags;   // bit 0: microfono muto, bit 1: audio muto (annunciati nel saluto)
        public DateTime Since = DateTime.UtcNow;                    // da quando lo conosco
        public HashSet<uint> Sees = new();                          // chi vede lui (dal suo ultimo saluto)
        public Dictionary<uint, string> SeenNames = new();          // e come si chiamano (versioni nuove)
        public bool HelloList;                                      // ho ricevuto almeno un suo elenco
        double _tokens = 12; long _tokT = Environment.TickCount64;
        /// <summary>Limite ai messaggi di chat/dadi: rete di sicurezza contro versioni modificate (raffica di 12, poi uno al secondo). Chi usa Concilium normale è già frenato in invio.</summary>
        public bool AllowChat()
        {
            long now = Environment.TickCount64;
            _tokens = Math.Min(12, _tokens + (now - _tokT) / 1000.0);
            _tokT = now;
            if (_tokens < 1) return false;
            _tokens -= 1;
            return true;
        }
    }

    readonly IPAddress _self;
    readonly string _name;
    readonly uint _room;
    readonly Dictionary<uint, Peer> _peers = new();
    readonly object _lock = new();
    readonly CancellationTokenSource _cts = new();
    public const int DiscPort = 47801;   // porta di ascolto per i saluti in broadcast (ricerca della stanza)
    UdpClient? _udp;
    UdpClient? _disc;
    uint _mask = 0xFFFFFF00;
    bool _maskKnown;
    /// <summary>Solo per i test: forza la maschera di rete.</summary>
    public uint? MaskOverride;
    IPEndPoint[] _targets = Array.Empty<IPEndPoint>();
    List<IPEndPoint> _scan = new();
    IPEndPoint[] _broadcasts = Array.Empty<IPEndPoint>();
    volatile bool _searching = true;
    bool _disposed;

    public event Action<uint>? PeerJoined;                         // chiave = IP come uint
    public event Action<uint>? PeerLeft;
    /// <summary>Se falso i sussurri che arrivano a te vengono scartati.</summary>
    public volatile bool AcceptWhispers = true;
    public event Action<uint>? WhisperReceived;                      // arriva voce a te soltanto
    public event Action<uint, byte[], int, int>? AudioReceived;    // chiave, buffer, offset, lunghezza
    public event Action? StateChanged;
    public event Action? StreamsChanged;   // qualcuno ha iniziato/finito di condividere
    public event Action<uint, string, bool, string>? ChatReceived;   // chiave, nome, privato?, testo
    public event Action<uint, string, bool, string>? DiceReceived;   // lancio di dadi: chiave, nome, privato?, risultato (arriva solo da qui, mai dal testo della chat)
    public event Action<uint, byte, uint, string>? VoteReceived;     // chi scrive, azione (1 indetta, 2 voto), numero della votazione, testo (tema; per il voto "1" sì / "0" no)
    public event Action<uint, byte, uint>? SelfieReceived;           // chiave di chi scrive, azione (1 adesione, 2 via, 3 annullato), numero della richiesta

    readonly string _version;

    public RoomNet(IPAddress selfIp, string roomName, string displayName, string version)
    {
        _self = selfIp;
        _version = version.Length > 20 ? version[..20] : version;
        _name = displayName.Length > 24 ? displayName[..24] : displayName;
        _room = Fnv(roomName);
    }

    public static uint Key(IPAddress ip)
    {
        var b = ip.GetAddressBytes();
        return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
    }

    static uint Fnv(string s)
    {
        uint h = 2166136261;
        foreach (byte b in Encoding.UTF8.GetBytes(s)) { h ^= b; h *= 16777619; }
        return h;
    }

    public void Start()
    {
        if (_self.AddressFamily != AddressFamily.InterNetwork)
            throw new InvalidOperationException(L("Serve un indirizzo IPv4."));

        (_mask, _maskKnown) = FindMask(_self);
        if (MaskOverride.HasValue) { _mask = MaskOverride.Value; _maskKnown = true; }
        _scan = BuildScanList(_self, _mask);
        _broadcasts = BuildBroadcastList(_self, _mask);

        try
        {
            _udp = new UdpClient(new IPEndPoint(_self, Port));
        }
        catch (SocketException)
        {
            throw new InvalidOperationException(LF("L'indirizzo IP non risulta su questo PC (LAN/VPN spenta?) oppure la porta {0} è già in uso.", Port));
        }
        try { _udp.EnableBroadcast = true; } catch { }
        try { _udp.Client.IOControl((IOControlCode)(-1744830452), new byte[4], null); } catch { /* solo Windows */ }

        // Ascolto dei saluti in broadcast: i broadcast arrivano solo a un socket in ascolto su "qualsiasi indirizzo".
        // Se la porta è occupata si prosegue senza (resta la ricerca diretta).
        try
        {
            var d = new UdpClient(AddressFamily.InterNetwork);
            d.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            d.Client.Bind(new IPEndPoint(IPAddress.Any, DiscPort));
            try { d.Client.IOControl((IOControlCode)(-1744830452), new byte[4], null); } catch { }
            _disc = d;
            _ = Task.Run(() => ReceiveLoop(d, true, _cts.Token));
        }
        catch { _disc = null; }

        _ = Task.Run(() => ReceiveLoop(_udp, false, _cts.Token));
        _ = Task.Run(() => MaintenanceLoop(_cts.Token));
    }

    public bool HasPeers => _targets.Length > 0;

    public uint RoomHash => _room;
    public IPAddress SelfIp => _self;

    // ---------------------------------------------------------------- condivisione schermo: annunci

    readonly StreamInfo?[] _myStreams = new StreamInfo?[4];
    readonly Func<uint, bool>?[] _myAllows = new Func<uint, bool>?[4];

    /// <summary>Annuncia (solo a chi può vederla) la propria condivisione dello schermo; con info = null la termina.</summary>
    public void SetMyStream(StreamInfo? info, Func<uint, bool>? allow) => SetMyStream(StreamKind.Screen, info, allow);

    /// <summary>Come sopra, per un tipo di streaming (schermo o webcam).</summary>
    public void SetMyStream(int kind, StreamInfo? info, Func<uint, bool>? allow)
    {
        var prev = _myStreams[kind];
        if (info == null && prev != null)
        {
            var off = BuildStreamPacket(false, prev with { Kind = kind });
            foreach (var ep in _targets) Send(off, ep);
        }
        _myStreams[kind] = info == null ? null : info with { Kind = kind };
        _myAllows[kind] = allow;
        if (info != null) AnnounceStream();
    }

    /// <summary>Rimanda gli annunci: a chi può vedere "attivo", a tutti gli altri "terminato" (così sparisce subito dai loro elenchi).</summary>
    public void AnnounceStream()
    {
        List<(uint Key, IPEndPoint Ep)>? ps = null;
        for (int kind = 0; kind < 4; kind++)
        {
            var info = _myStreams[kind];
            var allow = _myAllows[kind];
            if (info == null || allow == null) continue;
            var on = BuildStreamPacket(true, info);
            var off = BuildStreamPacket(false, info);
            if (ps == null) lock (_lock) ps = _peers.Select(kv => (kv.Key, kv.Value.Ep)).ToList();
            foreach (var (k, ep) in ps) Send(allow(k) ? on : off, ep);
        }
    }

    byte[] BuildStreamPacket(bool active, StreamInfo info)
    {
        var body = info.ToBytes();
        var pkt = new byte[HeaderLen + 1 + body.Length];
        WriteHeader(pkt, TypeStream);
        pkt[HeaderLen] = (byte)(active ? 1 : 0);
        Buffer.BlockCopy(body, 0, pkt, HeaderLen + 1, body.Length);
        return pkt;
    }

    public StreamInfo? GetStream(uint key, int kind = StreamKind.Screen)
    {
        lock (_lock) return _peers.TryGetValue(key, out var p) ? p.Streams[kind] : null;
    }

    public List<(uint Key, string Name, StreamInfo Info)> GetStreams(int kind = StreamKind.Screen)
    {
        lock (_lock)
            return _peers.Where(kv => kv.Value.Streams[kind] != null).Select(kv => (kv.Key, kv.Value.Name, kv.Value.Streams[kind]!)).ToList();
    }

    public bool IsPeer(uint key)
    {
        lock (_lock) return _peers.ContainsKey(key);
    }

    public string? NameOf(uint key)
    {
        lock (_lock) return _peers.TryGetValue(key, out var p) ? p.Name : null;
    }

    public IPAddress? AddressOf(uint key)
    {
        lock (_lock) return _peers.TryGetValue(key, out var p) ? p.Ip : null;
    }

    /// <summary>Partecipanti (te compreso) ordinati per IP: il primo è l'host.</summary>
    public List<(uint Key, string Name, bool IsSelf, int PingMs, string Version)> GetMembers()
    {
        lock (_lock)
        {
            var l = new List<(uint, string, bool, int, string)> { (Key(_self), _name, true, 0, _version) };
            foreach (var (k, p) in _peers) l.Add((k, p.Name, false, p.Rtt < 0 ? -1 : (int)Math.Round(p.Rtt), p.Version));
            l.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            return l;
        }
    }

    /// <summary>Persone che altri vedono ma tu no (probabilmente su un'altra sottorete): chiave, nome (se noto), chi te le segnala.</summary>
    public List<(uint Key, string Name, string Via)> GetUnreachable()
    {
        lock (_lock)
        {
            uint self = Key(_self);
            var res = new Dictionary<uint, (string, string)>();
            foreach (var p in _peers.Values)
                foreach (var c in p.Sees)
                    if (c != self && !_peers.ContainsKey(c) && !res.ContainsKey(c))
                        res[c] = (p.SeenNames.TryGetValue(c, out var n) ? n : "", p.Name);
            return res.Select(kv => (kv.Key, kv.Value.Item1, kv.Value.Item2)).OrderBy(x => x.Key).ToList();
        }
    }

    /// <summary>Coppie di persone che vedi entrambe ma che non si vedono tra loro: tu fai da ponte senza inoltrare nulla.</summary>
    public List<(string A, string B)> GetBlindPairs()
    {
        lock (_lock)
        {
            var now = DateTime.UtcNow;
            var ready = _peers.Where(kv => kv.Value.HelloList && now - kv.Value.Since > TimeSpan.FromSeconds(10)).ToList();
            var res = new List<(string, string)>();
            for (int i = 0; i < ready.Count; i++)
                for (int j = i + 1; j < ready.Count; j++)
                    if (!ready[i].Value.Sees.Contains(ready[j].Key) && !ready[j].Value.Sees.Contains(ready[i].Key))
                        res.Add((ready[i].Value.Name, ready[j].Value.Name));
            return res;
        }
    }

    // ---------------------------------------------------------------- stato

    public RoomState GetState()
    {
        lock (_lock)
        {
            uint hostKey = Key(_self);
            string hostName = _name;
            foreach (var (k, p) in _peers)
                if (k < hostKey) { hostKey = k; hostName = p.Name; }
            return new RoomState(_searching, _peers.Count + 1, hostName, hostKey == Key(_self));
        }
    }

    // ---------------------------------------------------------------- invio

    /// <summary>whisperTo = null → voce a tutta la stanza; altrimenti sussurro: solo a quel partecipante.</summary>
    public void SendAudio(byte[] opus, int len, uint? whisperTo = null)
    {
        var udp = _udp;
        if (udp == null) return;
        IPEndPoint[] targets;
        if (whisperTo is uint w)
        {
            IPEndPoint? ep;
            lock (_lock) ep = _peers.TryGetValue(w, out var p) ? p.Ep : null;
            if (ep == null) return;
            targets = new[] { ep };
        }
        else targets = _targets;
        if (targets.Length == 0) return;

        var pkt = new byte[HeaderLen + len];
        WriteHeader(pkt, whisperTo != null ? TypeWhisper : TypeAudio);
        Buffer.BlockCopy(opus, 0, pkt, HeaderLen, len);
        pkt = RoomSecurity.SealUdp(pkt);
        foreach (var ep in targets)
        {
            try { udp.Send(pkt, pkt.Length, ep); } catch { }
        }
    }

    /// <summary>toKey = null → messaggio a tutta la stanza; altrimenti privato a quel partecipante. Nessuna cronologia.</summary>
    public void SendChat(string text, uint? toKey)
    {
        if (text.Length > 300) text = text[..300];
        var tb = Encoding.UTF8.GetBytes(text);
        var pkt = new byte[HeaderLen + 1 + tb.Length];
        WriteHeader(pkt, TypeChat);
        pkt[HeaderLen] = (byte)(toKey.HasValue ? 1 : 0);
        Buffer.BlockCopy(tb, 0, pkt, HeaderLen + 1, tb.Length);

        if (toKey.HasValue)
        {
            IPEndPoint? ep = null;
            lock (_lock) { if (_peers.TryGetValue(toKey.Value, out var p)) ep = p.Ep; }
            if (ep != null) Send(pkt, ep);
        }
        else
        {
            foreach (var ep in _targets) Send(pkt, ep);
        }
    }

    /// <summary>Lancio di dadi: tipo di messaggio a parte, così in chat nessuno può farne passare uno scritto a mano per un lancio vero.</summary>
    public void SendDice(string text, uint? toKey)
    {
        if (text.Length > 600) text = text[..600];
        var tb = Encoding.UTF8.GetBytes(text);
        var pkt = new byte[HeaderLen + 1 + tb.Length];
        WriteHeader(pkt, TypeDice);
        pkt[HeaderLen] = (byte)(toKey.HasValue ? 1 : 0);
        Buffer.BlockCopy(tb, 0, pkt, HeaderLen + 1, tb.Length);
        if (toKey.HasValue)
        {
            IPEndPoint? ep = null;
            lock (_lock) { if (_peers.TryGetValue(toKey.Value, out var p)) ep = p.Ep; }
            if (ep != null) Send(pkt, ep);
        }
        else
        {
            foreach (var ep in _targets) Send(pkt, ep);
        }
    }

    /// <summary>Selfie di gruppo: op 1 = adesione (la prima apre la richiesta), 2 = via al conto alla rovescia, 3 = annullato.</summary>
    public void SendSelfie(byte op, uint id)
    {
        var pkt = new byte[HeaderLen + 5];
        WriteHeader(pkt, TypeSelfie);
        pkt[HeaderLen] = op;
        BitConverter.TryWriteBytes(new Span<byte>(pkt, HeaderLen + 1, 4), id);
        for (int i = 0; i < 2; i++)   // due copie: un pacchetto perso non deve far fallire il selfie (le azioni sono idempotenti)
            foreach (var ep in _targets) Send(pkt, ep);
    }

    /// <summary>Votazione: op 1 = indetta (testo = tema), op 2 = voto (testo "1" sì, "0" no). Due copie: le azioni sono idempotenti.</summary>
    public void SendVote(byte op, uint id, string text)
    {
        var tb = Encoding.UTF8.GetBytes(text.Length > 600 ? text[..600] : text);
        var pkt = new byte[HeaderLen + 5 + tb.Length];
        WriteHeader(pkt, TypeVote);
        pkt[HeaderLen] = op;
        BitConverter.TryWriteBytes(new Span<byte>(pkt, HeaderLen + 1, 4), id);
        Buffer.BlockCopy(tb, 0, pkt, HeaderLen + 5, tb.Length);
        for (int i = 0; i < 2; i++)
            foreach (var ep in _targets) Send(pkt, ep);
    }

    void WriteHeader(byte[] b, byte type)
    {
        b[0] = (byte)'V'; b[1] = (byte)'R'; b[2] = type;
        BitConverter.TryWriteBytes(new Span<byte>(b, 3, 4), _room);
    }

    /// <summary>Il mio stato (bit 0: microfono muto, bit 1: audio muto): viaggia in ogni saluto, quindi arriva a tutti entro un secondo.</summary>
    public volatile byte MyFlags;
    public void AnnounceFlags() { var hello = BuildHello(true); foreach (var ep in _targets) Send(hello, ep); }
    public byte FlagsOf(uint key) { lock (_lock) return _peers.TryGetValue(key, out var p) ? p.Flags : (byte)0; }

    byte[] BuildHello(bool withPeers)
    {
        var nameBytes = Encoding.UTF8.GetBytes(_name);
        List<uint> ips = new();
        var pnames = new List<byte[]>();
        if (withPeers)
            lock (_lock) { foreach (var (k, p) in _peers) { if (ips.Count < 40) { ips.Add(k); pnames.Add(ips.Count <= 30 ? Encoding.UTF8.GetBytes(p.Name) : Array.Empty<byte>()); } } }

        var verBytes = Encoding.UTF8.GetBytes(_version);
        int nameSec = 1 + pnames.Take(30).Sum(n => 1 + n.Length);   // in coda: i nomi di chi vedo (per segnalare chi non è raggiungibile da altri)
        var pkt = new byte[HeaderLen + 1 + nameBytes.Length + 1 + ips.Count * 4 + 1 + verBytes.Length + 1 + nameSec];
        WriteHeader(pkt, TypeHello);
        int o = HeaderLen;
        pkt[o++] = (byte)nameBytes.Length;
        Buffer.BlockCopy(nameBytes, 0, pkt, o, nameBytes.Length); o += nameBytes.Length;
        pkt[o++] = (byte)ips.Count;
        foreach (var k in ips)
        {
            pkt[o++] = (byte)(k >> 24); pkt[o++] = (byte)(k >> 16); pkt[o++] = (byte)(k >> 8); pkt[o++] = (byte)k;
        }
        pkt[o++] = (byte)verBytes.Length;   // in coda: le versioni vecchie la ignorano
        Buffer.BlockCopy(verBytes, 0, pkt, o, verBytes.Length); o += verBytes.Length;
        pkt[o++] = MyFlags;   // in coda: le versioni vecchie la ignorano
        int nc = Math.Min(30, pnames.Count);
        pkt[o++] = (byte)nc;
        for (int i = 0; i < nc; i++) { pkt[o++] = (byte)pnames[i].Length; Buffer.BlockCopy(pnames[i], 0, pkt, o, pnames[i].Length); o += pnames[i].Length; }
        return pkt;
    }

    void Send(byte[] pkt, IPEndPoint ep)
    {
        try { pkt = RoomSecurity.SealUdp(pkt); _udp?.Send(pkt, pkt.Length, ep); } catch { }
    }

    // ---------------------------------------------------------------- ricezione

    async Task ReceiveLoop(UdpClient udp, bool discovery, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            UdpReceiveResult r;
            try { r = await udp.ReceiveAsync(ct); }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (SocketException) { continue; }

            var raw = r.Buffer;
            if (raw.Length < HeaderLen || raw[0] != 'V' || raw[1] != 'R') continue;
            if (BitConverter.ToUInt32(raw, 3) != _room) continue;

            // password della stanza: pacchetti cifrati e autenticati; se non tornano si segnala il problema (una volta ogni tanto)
            var buf = RoomSecurity.OpenUdp(raw, Key(r.RemoteEndPoint.Address), out var res);
            if (buf == null)
            {
                if ((res == RoomSecurity.OpenResult.NotEncrypted || res == RoomSecurity.OpenResult.Encrypted) && !r.RemoteEndPoint.Address.Equals(_self))
                    ReportMismatch();
                continue;
            }
            if (discovery)
            {
                // dal socket "aperto a tutti" accetto solo i saluti, e solo da chi sta nella mia stessa rete (non da altre schede di rete)
                if (buf[2] != TypeHello) continue;
                if (_maskKnown && (Key(r.RemoteEndPoint.Address) & _mask) != (Key(_self) & _mask)) continue;
            }
            try { Handle(buf, r.RemoteEndPoint); } catch { /* pacchetto malformato */ }
        }
    }

    long _lastMismatch;
    /// <summary>Qualcuno nella VPN sta usando questa stanza con una password diversa (o senza).</summary>
    public event Action? PasswordMismatch;

    void ReportMismatch()
    {
        long now = Environment.TickCount64;
        if (now - _lastMismatch < 15000) return;
        _lastMismatch = now;
        PasswordMismatch?.Invoke();
    }

    /// <summary>Testo di un pacchetto, con un tetto di lunghezza: un messaggio fuori misura non deve riempire la chat.</summary>
    static string Txt(byte[] b, int o) => Encoding.UTF8.GetString(b, o, Math.Min(b.Length - o, 2400));

    void Handle(byte[] buf, IPEndPoint from)
    {
        if (buf.Length < HeaderLen || buf[0] != 'V' || buf[1] != 'R') return;
        if (BitConverter.ToUInt32(buf, 3) != _room) return;
        if (from.Address.Equals(_self)) return;

        uint key = Key(from.Address);
        switch (buf[2])
        {
            case TypeHello:
            {
                int o = HeaderLen;
                int nl = buf[o++];
                string name = Encoding.UTF8.GetString(buf, o, nl); o += nl;
                int cnt = buf[o++];
                var cands = new List<uint>();
                for (int i = 0; i < cnt; i++, o += 4)
                    cands.Add(((uint)buf[o] << 24) | ((uint)buf[o + 1] << 16) | ((uint)buf[o + 2] << 8) | buf[o + 3]);

                string version = "";
                byte flags = 0;
                if (o < buf.Length)
                {
                    int vl = buf[o++];
                    if (o + vl <= buf.Length)
                    {
                        version = Encoding.UTF8.GetString(buf, o, vl);
                        o += vl;
                        if (o < buf.Length) flags = buf[o++];
                    }
                }
                var seenNames = new Dictionary<uint, string>();
                if (o < buf.Length)
                {
                    int nc = buf[o++];
                    for (int i = 0; i < nc && i < cands.Count && o < buf.Length; i++)
                    {
                        int ln = buf[o++];
                        if (o + ln > buf.Length) break;
                        if (ln > 0) seenNames[cands[i]] = Encoding.UTF8.GetString(buf, o, ln);
                        o += ln;
                    }
                }

                bool isNew = Touch(key, from.Address, name, version);
                bool flagsChanged = false;
                lock (_lock)
                    if (_peers.TryGetValue(key, out var pf))
                    {
                        if (pf.Flags != flags) { pf.Flags = flags; flagsChanged = true; }
                        pf.Sees = new HashSet<uint>(cands);
                        pf.SeenNames = seenNames;
                        pf.HelloList = true;
                    }
                if (flagsChanged) StateChanged?.Invoke();
                if (isNew) Send(BuildHello(true), new IPEndPoint(from.Address, Port));

                uint selfKey = Key(_self);
                foreach (var c in cands)
                {
                    if (c == selfKey) continue;
                    bool known;
                    lock (_lock) known = _peers.ContainsKey(c);
                    if (!known) Send(BuildHello(true), new IPEndPoint(ToIp(c), Port));
                }
                break;
            }
            case TypeAudio:
            case TypeWhisper:
            {
                bool known;
                lock (_lock)
                {
                    known = _peers.TryGetValue(key, out var p);
                    if (known) p!.LastSeen = DateTime.UtcNow;
                }
                if (known)
                {
                    if (buf[2] == TypeWhisper) { if (!AcceptWhispers) break; WhisperReceived?.Invoke(key); }
                    AudioReceived?.Invoke(key, buf, HeaderLen, buf.Length - HeaderLen);
                }
                else Send(BuildHello(true), new IPEndPoint(from.Address, Port));   // non lo conosco: presentati
                break;
            }
            case TypeStream:
            {
                if (buf.Length < HeaderLen + 1) break;
                bool active = buf[HeaderLen] == 1;
                var si = StreamInfo.FromBytes(buf, HeaderLen + 1, buf.Length);
                if (si == null || si.Kind > 3) break;
                int kind = si.Kind;
                bool changed = false;
                lock (_lock)
                {
                    if (!_peers.TryGetValue(key, out var p)) break;
                    p.LastSeen = DateTime.UtcNow;
                    if (active)
                    {
                        changed = !Equals(p.Streams[kind], si);
                        p.Streams[kind] = si;
                        p.StreamSeen[kind] = DateTime.UtcNow;
                    }
                    else if (p.Streams[kind] != null)
                    {
                        p.Streams[kind] = null;
                        changed = true;
                    }
                }
                if (changed) StreamsChanged?.Invoke();
                break;
            }
            case TypePing:
            {
                lock (_lock)
                {
                    if (!_peers.TryGetValue(key, out var p)) break;
                    p.LastSeen = DateTime.UtcNow;
                }
                var pong = (byte[])buf.Clone();
                pong[2] = TypePong;
                Send(pong, from);
                break;
            }
            case TypePong:
            {
                if (buf.Length < HeaderLen + 8) break;
                long ts = BitConverter.ToInt64(buf, HeaderLen);
                double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - ts) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                if (ms < 0 || ms > 10000) break;
                lock (_lock)
                {
                    if (_peers.TryGetValue(key, out var p))
                    {
                        p.LastSeen = DateTime.UtcNow;
                        p.Rtt = p.Rtt < 0 ? ms : p.Rtt * 0.6 + ms * 0.4;
                    }
                }
                break;
            }
            case TypeChat:
            {
                if (buf.Length < HeaderLen + 1) break;
                string name;
                lock (_lock)
                {
                    if (!_peers.TryGetValue(key, out var p)) break;   // sconosciuto: ignoro
                    p.LastSeen = DateTime.UtcNow;
                    name = p.Name;
                    if (!p.AllowChat()) break;   // troppi messaggi di fila: scarto
                }
                bool priv = buf[HeaderLen] == 1;
                string text = Txt(buf, HeaderLen + 1);
                ChatReceived?.Invoke(key, name, priv, text);
                break;
            }
            case TypeDice:
            {
                if (buf.Length < HeaderLen + 1) break;
                string name;
                lock (_lock)
                {
                    if (!_peers.TryGetValue(key, out var p)) break;
                    p.LastSeen = DateTime.UtcNow;
                    name = p.Name;
                    if (!p.AllowChat()) break;
                }
                DiceReceived?.Invoke(key, name, buf[HeaderLen] == 1, Txt(buf, HeaderLen + 1));
                break;
            }
            case TypeSelfie:
            {
                if (buf.Length < HeaderLen + 5) break;
                lock (_lock)
                {
                    if (!_peers.TryGetValue(key, out var p)) break;   // sconosciuto: ignoro
                    p.LastSeen = DateTime.UtcNow;
                }
                SelfieReceived?.Invoke(key, buf[HeaderLen], BitConverter.ToUInt32(buf, HeaderLen + 1));
                break;
            }
            case TypeVote:
            {
                if (buf.Length < HeaderLen + 5) break;
                lock (_lock)
                {
                    if (!_peers.TryGetValue(key, out var p)) break;   // sconosciuto: ignoro
                    p.LastSeen = DateTime.UtcNow;
                }
                VoteReceived?.Invoke(key, buf[HeaderLen], BitConverter.ToUInt32(buf, HeaderLen + 1), Txt(buf, HeaderLen + 5));
                break;
            }
            case TypeBye:
                Remove(key);
                break;
        }
    }

    static IPAddress ToIp(uint k) => new(new[] { (byte)(k >> 24), (byte)(k >> 16), (byte)(k >> 8), (byte)k });

    bool Touch(uint key, IPAddress ip, string name, string version)
    {
        bool isNew = false, changed = false;
        lock (_lock)
        {
            if (!_peers.TryGetValue(key, out var p))
            {
                p = new Peer { Ip = ip, Ep = new IPEndPoint(ip, Port), Name = name, Version = version };
                _peers[key] = p;
                isNew = true;
                RefreshTargets();
            }
            else if (p.Name != name || p.Version != version) { p.Name = name; p.Version = version; changed = true; }
            p.LastSeen = DateTime.UtcNow;
        }
        if (isNew) { PeerJoined?.Invoke(key); StateChanged?.Invoke(); AnnounceStream(); }
        else if (changed) StateChanged?.Invoke();
        return isNew;
    }

    void Remove(uint key)
    {
        bool removed, hadStream = false;
        lock (_lock)
        {
            if (_peers.TryGetValue(key, out var gone)) hadStream = gone.Streams.Any(x => x != null);
            removed = _peers.Remove(key);
            if (removed) RefreshTargets();
        }
        if (removed) { PeerLeft?.Invoke(key); StateChanged?.Invoke(); if (hadStream) StreamsChanged?.Invoke(); }
    }

    void RefreshTargets()   // chiamare con _lock preso
    {
        _targets = _peers.Values.Select(p => p.Ep).ToArray();
    }

    // ---------------------------------------------------------------- manutenzione

    async Task MaintenanceLoop(CancellationToken ct)
    {
        for (int tick = 0; !ct.IsCancellationRequested; tick++)
        {
            // 1) elimina chi è sparito (crash incluso)
            List<uint> stale;
            lock (_lock)
            {
                var limit = DateTime.UtcNow - PeerTimeout;
                stale = _peers.Where(kv => kv.Value.LastSeen < limit).Select(kv => kv.Key).ToList();
            }
            foreach (var k in stale) Remove(k);

            // 2) keepalive + elenco partecipanti
            if (tick % 2 == 0)
            {
                var hello = BuildHello(true);
                foreach (var ep in _targets) Send(hello, ep);
            }

            // 2a) condivisione schermo: annuncio periodico e scadenza di chi non annuncia più (es. crash)
            if (tick % 4 == 2) AnnounceStream();
            bool expired = false;
            lock (_lock)
            {
                var lim = DateTime.UtcNow - TimeSpan.FromSeconds(7);
                foreach (var p in _peers.Values)
                    for (int k = 0; k < 4; k++)
                        if (p.Streams[k] != null && p.StreamSeen[k] < lim) { p.Streams[k] = null; expired = true; }
            }
            if (expired) StreamsChanged?.Invoke();

            // 2b) misura della latenza verso ognuno (ogni 2 s)
            if (tick % 4 == 1)
            {
                var ping = new byte[HeaderLen + 8];
                WriteHeader(ping, TypePing);
                BitConverter.TryWriteBytes(new Span<byte>(ping, HeaderLen, 8), System.Diagnostics.Stopwatch.GetTimestamp());
                foreach (var ep in _targets) Send(ping, ep);
            }

            // 3) se sono solo, cerco la stanza su tutta la sottorete
            int peerCount;
            lock (_lock) peerCount = _peers.Count;
            if (peerCount == 0 && (tick < 3 || tick % 6 == 0))
            {
                var hello = BuildHello(false);
                foreach (var ep in _broadcasts) Send(hello, ep);   // reti grandi (es. Radmin /8): l'unica ricerca possibile
                foreach (var ep in _scan) Send(hello, ep);
            }

            if (_searching && tick >= 3)
            {
                _searching = false;
                StateChanged?.Invoke();
            }

            try { await Task.Delay(500, ct); } catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>Maschera di rete della scheda che ha questo IP (es. Radmin: 255.0.0.0).</summary>
    internal static (uint Mask, bool Known) FindMask(IPAddress self)
    {
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                foreach (var ua in nic.GetIPProperties().UnicastAddresses)
                    if (ua.Address.Equals(self) && ua.IPv4Mask != null)
                        return (Key(ua.IPv4Mask), true);
        }
        catch { }
        return (0xFFFFFF00, false);   // /24 predefinita
    }

    internal static IPEndPoint[] BuildBroadcastList(IPAddress self, uint mask, int port = DiscPort)
    {
        uint bc = (Key(self) & mask) | ~mask;   // broadcast della rete (es. 26.255.255.255)
        return new[]
        {
            new IPEndPoint(ToIp(bc), port),
            new IPEndPoint(IPAddress.Broadcast, port)
        };
    }

    internal static List<IPEndPoint> BuildScanList(IPAddress self, uint netMask, int port = Port)
    {
        // ricerca diretta: i 254 indirizzi attorno al tuo (utile se il broadcast non passa); reti molto grandi restano /24
        uint mask = netMask >= 0xFFFFFC00 ? netMask : 0xFFFFFF00;

        uint s = Key(self), net = s & mask, bc = net | ~mask;
        var list = new List<IPEndPoint>();
        for (uint a = net + 1; a < bc; a++)
            if (a != s) list.Add(new IPEndPoint(ToIp(a), port));
        return list;
    }

    // ---------------------------------------------------------------- chiusura

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try
        {
            var bye = new byte[HeaderLen];
            WriteHeader(bye, TypeBye);
            foreach (var ep in _targets) Send(bye, ep);
        }
        catch { }

        _cts.Cancel();
        try { _udp?.Close(); } catch { }
        try { _disc?.Close(); } catch { }
    }
}
