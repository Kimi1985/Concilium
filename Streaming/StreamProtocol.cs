// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
using System.Text;

namespace Concilium;

/// <summary>Descrizione di uno streaming, annunciata a chi può vederlo.</summary>
/// <summary>Tipo di streaming annunciato.</summary>
public static class StreamKind { public const int Screen = 0, Cam = 1, Board = 2, Notes = 3; }

public sealed record StreamInfo(uint Id, int Width, int Height, int Fps, bool HasAudio, int Port, string Title, int Kind = 0)
{
    public byte[] ToBytes()
    {
        var t = Encoding.UTF8.GetBytes(Title.Length > 40 ? Title[..40] : Title);
        var b = new byte[4 + 2 + 2 + 1 + 1 + 2 + 1 + t.Length];
        BitConverter.TryWriteBytes(new Span<byte>(b, 0, 4), Id);
        BitConverter.TryWriteBytes(new Span<byte>(b, 4, 2), (ushort)Width);
        BitConverter.TryWriteBytes(new Span<byte>(b, 6, 2), (ushort)Height);
        b[8] = (byte)Fps;
        b[9] = (byte)((HasAudio ? 1 : 0) | ((Kind & 3) << 1));
        BitConverter.TryWriteBytes(new Span<byte>(b, 10, 2), (ushort)Port);
        b[12] = (byte)t.Length;
        Buffer.BlockCopy(t, 0, b, 13, t.Length);
        return b;
    }

    public static StreamInfo? FromBytes(byte[] b, int offset, int end)
    {
        if (end - offset < 13) return null;
        int tl = b[offset + 12];
        if (offset + 13 + tl > end) return null;
        return new StreamInfo(
            BitConverter.ToUInt32(b, offset),
            BitConverter.ToUInt16(b, offset + 4),
            BitConverter.ToUInt16(b, offset + 6),
            b[offset + 8],
            (b[offset + 9] & 1) != 0,
            BitConverter.ToUInt16(b, offset + 10),
            Encoding.UTF8.GetString(b, offset + 13, tl),
            (b[offset + 9] >> 1) & 3);
    }
}

/// <summary>Formato dei dati sul collegamento TCP tra chi trasmette e chi guarda.</summary>
public static class Wire
{
    public const byte FrameVideo = 1;        // quadro H.264 non chiave
    public const byte FrameAudio = 2;        // pacchetto Opus stereo 20 ms
    public const byte FrameKeyRequest = 3;   // da chi guarda a chi trasmette: "mandami un quadro chiave"
    public const byte FrameVideoKey = 4;     // quadro H.264 chiave (con SPS/PPS)
    public const byte FrameFormat = 5;       // cambio di risoluzione in corso di trasmissione: larghezza(2) altezza(2), poi arriva un quadro chiave
    public const byte FrameInput = 6;        // da chi guarda a chi trasmette: evento di mouse o tastiera (solo se gli è stato dato il controllo)
    public const byte FrameControl = 7;      // da chi trasmette a chi guarda: 1 = hai il controllo, 0 = non più
    public const byte FrameClip = 8;         // appunti (testo UTF-8, al massimo 64 kB), nei due sensi, solo mentre c'è il controllo remoto
    public const byte FramePause = 9;        // da chi trasmette a chi guarda: 1 = condivisione in pausa, 0 = ripresa
    public const byte Version = 1;
    public const int HeaderLen = 9;          // tipo(1) lunghezza(4) tempo in ms(4)

    // risposte alla richiesta di collegamento
    public const byte StatusOk = 0, StatusDenied = 1, StatusNoStream = 2, StatusFull = 3;

    public static byte[] Frame(byte type, byte[] data, int len, uint ts)
    {
        var f = new byte[HeaderLen + len];
        f[0] = type;
        BitConverter.TryWriteBytes(new Span<byte>(f, 1, 4), len);
        BitConverter.TryWriteBytes(new Span<byte>(f, 5, 4), ts);
        if (len > 0) Buffer.BlockCopy(data, 0, f, HeaderLen, len);
        return f;
    }

    public static async Task<bool> ReadExact(Stream s, byte[] buf, int count, CancellationToken ct)
    {
        int got = 0;
        while (got < count)
        {
            int n = await s.ReadAsync(buf.AsMemory(got, count - got), ct);
            if (n <= 0) return false;
            got += n;
        }
        return true;
    }

    public static string DescribeStatus(byte status) => status switch
    {
        StatusDenied => L("Non hai il permesso di vedere questo schermo."),
        StatusNoStream => L("La condivisione non è più attiva."),
        StatusFull => L("Troppi spettatori collegati."),
        _ => L("Collegamento rifiutato.")
    };
}
