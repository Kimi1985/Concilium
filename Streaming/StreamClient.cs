// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Concilium;

public sealed class StreamDeniedException : Exception
{
    public byte Status { get; }
    public StreamDeniedException(byte status) : base(Wire.DescribeStatus(status)) => Status = status;
}

/// <summary>Chi guarda: si collega a chi trasmette e riceve quadri video e audio.</summary>
public sealed class StreamClient : IDisposable
{
    readonly TcpClient _tcp;
    readonly CancellationTokenSource _cts = new();
    readonly object _writeLock = new();
    Stream? _stream;
    long _bytes;
    bool _disposed;

    StreamClient(IPAddress? localIp)
    {
        // si esce con il proprio IP della VPN: chi trasmette riconosce chi guarda da quell'indirizzo
        _tcp = localIp == null ? new TcpClient() : new TcpClient(new IPEndPoint(localIp, 0));
    }

    public int Width { get; private set; }
    public int Height { get; private set; }
    public int Fps { get; private set; }
    public bool HasAudio { get; private set; }
    public long BytesReceived => Interlocked.Read(ref _bytes);

    /// <summary>dati, lunghezza, quadro chiave?, tempo in ms. Chiamato sul thread di lettura.</summary>
    public event Action<byte[], int, bool, uint>? Video;
    public event Action<byte[], int, uint>? Audio;
    /// <summary>Cambio di risoluzione in corso di trasmissione (arriva prima del quadro chiave nuovo).</summary>
    public event Action<int, int>? Format;
    public event Action? Closed;
    /// <summary>Chi trasmette ti ha dato (true) o tolto (false) il controllo.</summary>
    public event Action<bool>? ControlChanged;
    public event Action<bool>? PauseChanged;
    public event Action<byte[]>? ClipReceived;

    public static async Task<StreamClient> ConnectAsync(IPAddress ip, int port, IPAddress? localIp, uint room, uint streamId, string myName, CancellationToken ct)
    {
        var c = new StreamClient(localIp);
        try
        {
            c._tcp.NoDelay = true;
            using var to = CancellationTokenSource.CreateLinkedTokenSource(ct);
            to.CancelAfter(6000);
            await c._tcp.ConnectAsync(ip, port, to.Token);
            var st = await RoomSecurity.ClientAsync(c._tcp.GetStream(), to.Token);
            c._stream = st;

            var nm = Encoding.UTF8.GetBytes(myName.Length > 24 ? myName[..24] : myName);
            var hello = new byte[14 + nm.Length];
            hello[0] = (byte)'C'; hello[1] = (byte)'S'; hello[2] = (byte)'T'; hello[3] = (byte)'R';
            hello[4] = Wire.Version;
            BitConverter.TryWriteBytes(new Span<byte>(hello, 5, 4), room);
            BitConverter.TryWriteBytes(new Span<byte>(hello, 9, 4), streamId);
            hello[13] = (byte)nm.Length;
            Buffer.BlockCopy(nm, 0, hello, 14, nm.Length);
            await st.WriteAsync(hello, to.Token);

            var status = new byte[1];
            if (!await Wire.ReadExact(st, status, 1, to.Token)) throw new IOException(L("Collegamento chiuso dallo schermo condiviso."));
            if (status[0] != Wire.StatusOk) throw new StreamDeniedException(status[0]);

            var rest = new byte[6];
            if (!await Wire.ReadExact(st, rest, rest.Length, to.Token)) throw new IOException(L("Collegamento chiuso dallo schermo condiviso."));
            c.Width = BitConverter.ToUInt16(rest, 0);
            c.Height = BitConverter.ToUInt16(rest, 2);
            c.Fps = rest[4];
            c.HasAudio = rest[5] != 0;

            _ = Task.Run(c.ReadLoop);
            return c;
        }
        catch
        {
            c.Dispose();
            throw;
        }
    }

    async Task ReadLoop()
    {
        var hdr = new byte[Wire.HeaderLen];
        var st = _stream!;
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                if (!await Wire.ReadExact(st, hdr, hdr.Length, _cts.Token)) break;
                byte type = hdr[0];
                int len = BitConverter.ToInt32(hdr, 1);
                uint ts = BitConverter.ToUInt32(hdr, 5);
                if (len < 0 || len > 16_000_000) break;
                var data = new byte[len];
                if (len > 0 && !await Wire.ReadExact(st, data, len, _cts.Token)) break;
                Interlocked.Add(ref _bytes, Wire.HeaderLen + len);

                if (type == Wire.FrameVideo || type == Wire.FrameVideoKey) Video?.Invoke(data, len, type == Wire.FrameVideoKey, ts);
                else if (type == Wire.FrameAudio) Audio?.Invoke(data, len, ts);
                else if (type == Wire.FrameControl && len >= 1) ControlChanged?.Invoke(data[0] == 1);
                else if (type == Wire.FramePause && len >= 1) PauseChanged?.Invoke(data[0] == 1);
                else if (type == Wire.FrameClip && len > 0 && len <= 65536) ClipReceived?.Invoke(data);
                else if (type == Wire.FrameFormat && len >= 4)
                {
                    Width = BitConverter.ToUInt16(data, 0);
                    Height = BitConverter.ToUInt16(data, 2);
                    Format?.Invoke(Width, Height);
                }
            }
        }
        catch { }
        if (!_disposed) Closed?.Invoke();
    }

    /// <summary>Chiede a chi trasmette un nuovo quadro chiave (dopo un errore di decodifica).</summary>
    public void RequestKeyFrame()
    {
        try
        {
            var f = Wire.Frame(Wire.FrameKeyRequest, Array.Empty<byte>(), 0, 0);
            lock (_writeLock) _stream?.Write(f, 0, f.Length);
        }
        catch { }
    }

    /// <summary>Manda un evento di mouse/tastiera (conta solo se chi trasmette ti ha dato il controllo).</summary>
    public void SendInput(byte[] data)
    {
        try
        {
            var f = Wire.Frame(Wire.FrameInput, data, data.Length, 0);
            lock (_writeLock) _stream?.Write(f, 0, f.Length);
        }
        catch { }
    }

    /// <summary>Manda del testo (appunti) a chi trasmette: conta solo se hai il controllo.</summary>
    public void SendClip(byte[] utf8)
    {
        if (utf8.Length == 0 || utf8.Length > 65536) return;
        try
        {
            var f = Wire.Frame(Wire.FrameClip, utf8, utf8.Length, 0);
            lock (_writeLock) _stream?.Write(f, 0, f.Length);
        }
        catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _cts.Cancel(); } catch { }
        try { _tcp.Close(); } catch { }
    }
}
