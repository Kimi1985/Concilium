// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Security.Cryptography;
using System.Text;

namespace Concilium;

/// <summary>
/// Password della stanza. Senza password tutto funziona come prima. Con la password:
/// - la chiave si ricava dalla password (PBKDF2) e non viaggia mai in rete;
/// - ogni pacchetto UDP (voce, chat, ping, annunci…) è cifrato e autenticato (AES-GCM) e i pacchetti ripetuti sono scartati;
/// - ogni collegamento TCP (schermo, file, lavagna) è cifrato e autenticato, con chiavi nuove a ogni collegamento.
/// Chi ha una password diversa (o nessuna) non riesce a entrare né a leggere nulla.
/// </summary>
public static class RoomSecurity
{
    public const int UdpHeader = 7;
    const byte EncryptedFlag = 0x80;

    static byte[]? _udpKey, _tcpKey;
    static AesGcm? _udpGcm;
    static readonly object _udpLock = new();
    static readonly uint _session = (uint)RandomNumberGenerator.GetInt32(int.MaxValue);
    static long _counter;
    static readonly Dictionary<ulong, Window> _windows = new();

    sealed class Window { public ulong Max; public ulong Bits; }

    public static bool Enabled => _udpKey != null;

    /// <summary>Impronta di 8 byte della password di una stanza: chi la annuncia la mette nel suo annuncio, così chi vuole entrare può controllare la password senza provare a entrare.</summary>
    public static byte[] Check(string password, string roomName)
    {
        if (string.IsNullOrEmpty(password)) return new byte[8];
        var master = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), Encoding.UTF8.GetBytes("Concilium-stanza-v1|" + roomName), 150_000, HashAlgorithmName.SHA256, 32);
        return HMACSHA256.HashData(master, Encoding.ASCII.GetBytes("check"))[..8];
    }

    /// <summary>Imposta (o toglie, con password vuota) la password della stanza.</summary>
    public static void Configure(string? password, string roomName)
    {
        lock (_udpLock)
        {
            _udpGcm?.Dispose();
            _udpGcm = null;
            _windows.Clear();
            if (string.IsNullOrEmpty(password)) { _udpKey = _tcpKey = null; return; }
            var master = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), Encoding.UTF8.GetBytes("Concilium-stanza-v1|" + roomName), 150_000, HashAlgorithmName.SHA256, 32);
            _udpKey = HMACSHA256.HashData(master, Encoding.ASCII.GetBytes("udp"));
            _tcpKey = HMACSHA256.HashData(master, Encoding.ASCII.GetBytes("tcp"));
            _udpGcm = new AesGcm(_udpKey, 16);
        }
    }

    // ---------------------------------------------------------------- UDP

    /// <summary>Cifra un pacchetto: l'intestazione (7 byte) resta in chiaro ma autenticata.</summary>
    public static byte[] SealUdp(byte[] pkt)
    {
        if (_udpGcm == null || pkt.Length < UdpHeader) return pkt;
        int bodyLen = pkt.Length - UdpHeader;
        var o = new byte[UdpHeader + 12 + bodyLen + 16];
        Buffer.BlockCopy(pkt, 0, o, 0, UdpHeader);
        o[2] |= EncryptedFlag;
        BitConverter.TryWriteBytes(new Span<byte>(o, UdpHeader, 4), _session);
        BitConverter.TryWriteBytes(new Span<byte>(o, UdpHeader + 4, 8), Interlocked.Increment(ref _counter));
        lock (_udpLock)
        {
            if (_udpGcm == null) return pkt;
            _udpGcm.Encrypt(new ReadOnlySpan<byte>(o, UdpHeader, 12), new ReadOnlySpan<byte>(pkt, UdpHeader, bodyLen),
                new Span<byte>(o, UdpHeader + 12, bodyLen), new Span<byte>(o, UdpHeader + 12 + bodyLen, 16), new ReadOnlySpan<byte>(o, 0, UdpHeader));
        }
        return o;
    }

    public enum OpenResult { Ok, NotEncrypted, Encrypted, Bad }

    /// <summary>Se la stanza ha password: decifra e verifica. Restituisce il pacchetto in chiaro (con l'intestazione originale).</summary>
    public static byte[]? OpenUdp(byte[] buf, uint sender, out OpenResult result)
    {
        bool flagged = buf.Length > 2 && (buf[2] & EncryptedFlag) != 0;
        if (_udpGcm == null)
        {
            result = flagged ? OpenResult.Encrypted : OpenResult.Ok;   // io non ho password ma l'altro sì
            return flagged ? null : buf;
        }
        if (!flagged) { result = OpenResult.NotEncrypted; return null; }       // io ho la password, l'altro no
        if (buf.Length < UdpHeader + 12 + 16) { result = OpenResult.Bad; return null; }

        int bodyLen = buf.Length - UdpHeader - 12 - 16;
        var plain = new byte[UdpHeader + bodyLen];
        Buffer.BlockCopy(buf, 0, plain, 0, UdpHeader);
        plain[2] &= unchecked((byte)~EncryptedFlag);
        uint sess = BitConverter.ToUInt32(buf, UdpHeader);
        ulong ctr = BitConverter.ToUInt64(buf, UdpHeader + 4);
        lock (_udpLock)
        {
            if (_udpGcm == null) { result = OpenResult.Bad; return null; }
            try
            {
                _udpGcm.Decrypt(new ReadOnlySpan<byte>(buf, UdpHeader, 12), new ReadOnlySpan<byte>(buf, UdpHeader + 12, bodyLen),
                    new ReadOnlySpan<byte>(buf, UdpHeader + 12 + bodyLen, 16), new Span<byte>(plain, UdpHeader, bodyLen), new ReadOnlySpan<byte>(buf, 0, UdpHeader));
            }
            catch (CryptographicException) { result = OpenResult.Encrypted; return null; }   // password diversa o pacchetto alterato

            // pacchetti ripetuti: finestra di 64 per ogni (mittente, sessione)
            ulong id = ((ulong)sender << 32) | sess;
            if (!_windows.TryGetValue(id, out var w))
            {
                if (_windows.Count > 512) _windows.Clear();
                _windows[id] = w = new Window { Max = ctr, Bits = 1 };
            }
            else if (ctr > w.Max)
            {
                ulong shift = ctr - w.Max;
                w.Bits = shift >= 64 ? 1 : (w.Bits << (int)shift) | 1;
                w.Max = ctr;
            }
            else
            {
                ulong diff = w.Max - ctr;
                if (diff >= 64 || (w.Bits & (1UL << (int)diff)) != 0) { result = OpenResult.Bad; return null; }
                w.Bits |= 1UL << (int)diff;
            }
        }
        result = OpenResult.Ok;
        return plain;
    }

    // ---------------------------------------------------------------- TCP

    /// <summary>Chi si collega: se la stanza ha password apre il canale cifrato, altrimenti restituisce il flusso com'è.</summary>
    public static async Task<Stream> ClientAsync(Stream s, CancellationToken ct)
    {
        var key = _tcpKey;
        if (key == null) return s;
        var cr = RandomNumberGenerator.GetBytes(16);
        var hello = new byte[18];
        hello[0] = (byte)'S'; hello[1] = (byte)'E';
        Buffer.BlockCopy(cr, 0, hello, 2, 16);
        await s.WriteAsync(hello, ct);
        var sr = new byte[16];
        await ReadFully(s, sr, ct);
        var secure = new SecureStream(s, Derive(key, "s2c", cr, sr), Derive(key, "c2s", cr, sr));
        await secure.WriteAsync(Encoding.ASCII.GetBytes("HI"), ct);
        var ok = new byte[2];
        try { await ReadFully(secure, ok, ct); }
        catch (Exception) { throw new IOException(L("Password della stanza diversa o collegamento rifiutato.")); }
        if (ok[0] != 'O' || ok[1] != 'K') throw new IOException(L("Password della stanza diversa."));
        return secure;
    }

    /// <summary>Chi accetta: se la stanza ha password pretende il canale cifrato e verifica la password; restituisce null se non è valido.</summary>
    public static async Task<Stream?> ServerAsync(Stream s, CancellationToken ct)
    {
        var key = _tcpKey;
        if (key == null) return s;
        try
        {
            var hello = new byte[18];
            await ReadFully(s, hello, ct);
            if (hello[0] != 'S' || hello[1] != 'E') return null;
            var cr = hello.AsSpan(2, 16).ToArray();
            var sr = RandomNumberGenerator.GetBytes(16);
            await s.WriteAsync(sr, ct);
            var secure = new SecureStream(s, Derive(key, "c2s", cr, sr), Derive(key, "s2c", cr, sr));
            var hi = new byte[2];
            await ReadFully(secure, hi, ct);
            if (hi[0] != 'H' || hi[1] != 'I') return null;
            await secure.WriteAsync(Encoding.ASCII.GetBytes("OK"), ct);
            return secure;
        }
        catch { return null; }
    }

    static byte[] Derive(byte[] key, string label, byte[] a, byte[] b)
    {
        var data = new byte[3 + 32];
        Encoding.ASCII.GetBytes(label, 0, 3, data, 0);
        Buffer.BlockCopy(a, 0, data, 3, 16);
        Buffer.BlockCopy(b, 0, data, 19, 16);
        return HMACSHA256.HashData(key, data);
    }

    static async Task ReadFully(Stream s, byte[] buf, CancellationToken ct)
    {
        int got = 0;
        while (got < buf.Length)
        {
            int n = await s.ReadAsync(buf.AsMemory(got), ct);
            if (n <= 0) throw new EndOfStreamException();
            got += n;
        }
    }
}

/// <summary>Flusso cifrato: ogni scrittura diventa uno o più record AES-GCM (lunghezza + dati + etichetta); il contatore del record fa da nonce, quindi ripetizioni o riordini vengono scoperti.</summary>
public sealed class SecureStream : Stream
{
    const int MaxPlain = 16 * 1024, MaxRecord = MaxPlain + 16;
    readonly Stream _inner;
    readonly AesGcm _rx, _tx;
    ulong _rxCtr, _txCtr;
    byte[] _plain = Array.Empty<byte>();
    int _pos, _len;
    readonly SemaphoreSlim _wlock = new(1, 1);

    public SecureStream(Stream inner, byte[] rxKey, byte[] txKey)
    {
        _inner = inner;
        _rx = new AesGcm(rxKey, 16);
        _tx = new AesGcm(txKey, 16);
    }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() => _inner.Flush();
    public override Task FlushAsync(CancellationToken ct) => _inner.FlushAsync(ct);
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    static void Nonce(ulong ctr, Span<byte> n) { n.Clear(); BitConverter.TryWriteBytes(n.Slice(4, 8), ctr); }

    // ---- scrittura
    byte[] Encrypt(ReadOnlySpan<byte> data)
    {
        var rec = new byte[4 + data.Length + 16];
        BitConverter.TryWriteBytes(new Span<byte>(rec, 0, 4), data.Length + 16);
        Span<byte> n = stackalloc byte[12];
        Nonce(_txCtr++, n);
        _tx.Encrypt(n, data, new Span<byte>(rec, 4, data.Length), new Span<byte>(rec, 4 + data.Length, 16));
        return rec;
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(new ReadOnlySpan<byte>(buffer, offset, count));

    public override void Write(ReadOnlySpan<byte> data)
    {
        _wlock.Wait();
        try
        {
            while (data.Length > 0)
            {
                int n = Math.Min(data.Length, MaxPlain);
                _inner.Write(Encrypt(data[..n]));
                data = data[n..];
            }
        }
        finally { _wlock.Release(); }
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default)
    {
        await _wlock.WaitAsync(ct);
        try
        {
            while (data.Length > 0)
            {
                int n = Math.Min(data.Length, MaxPlain);
                var rec = Encrypt(data.Span[..n]);
                await _inner.WriteAsync(rec, ct);
                data = data[n..];
            }
        }
        finally { _wlock.Release(); }
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct) => WriteAsync(new ReadOnlyMemory<byte>(buffer, offset, count), ct).AsTask();

    // ---- lettura
    async Task<bool> FillAsync(CancellationToken ct)
    {
        var h = new byte[4];
        int got = 0;
        while (got < 4)
        {
            int r = await _inner.ReadAsync(h.AsMemory(got, 4 - got), ct);
            if (r <= 0) { if (got == 0) return false; throw new EndOfStreamException(); }
            got += r;
        }
        int len = BitConverter.ToInt32(h, 0);
        if (len < 16 || len > MaxRecord) throw new InvalidDataException("record non valido");
        var ct2 = new byte[len];
        got = 0;
        while (got < len)
        {
            int r = await _inner.ReadAsync(ct2.AsMemory(got, len - got), ct);
            if (r <= 0) throw new EndOfStreamException();
            got += r;
        }
        int pl = len - 16;
        var plain = new byte[pl];
        var n = new byte[12];
        Nonce(_rxCtr++, n);
        try { _rx.Decrypt(n, new ReadOnlySpan<byte>(ct2, 0, pl), new ReadOnlySpan<byte>(ct2, pl, 16), plain); }
        catch (CryptographicException) { throw new InvalidDataException("dati alterati o password diversa"); }
        _plain = plain; _pos = 0; _len = pl;
        return true;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
    {
        if (buffer.Length == 0) return 0;
        while (_pos >= _len)
            if (!await FillAsync(ct)) return 0;
        int n = Math.Min(buffer.Length, _len - _pos);
        _plain.AsMemory(_pos, n).CopyTo(buffer);
        _pos += n;
        return n;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) => ReadAsync(new Memory<byte>(buffer, offset, count), ct).AsTask();
    public override int Read(byte[] buffer, int offset, int count) => ReadAsync(new Memory<byte>(buffer, offset, count), CancellationToken.None).AsTask().GetAwaiter().GetResult();

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _rx.Dispose(); _tx.Dispose(); _inner.Dispose(); }
        base.Dispose(disposing);
    }
}
