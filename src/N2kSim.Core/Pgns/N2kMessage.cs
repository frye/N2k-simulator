namespace N2kSim.Core.Pgns;

/// <summary>
/// A fully-formed NMEA 2000 message ready to hand to the Actisense gateway. Produces the
/// <c>N2K_MSG_SEND</c> (0x94) data payload: <c>priority | PGN(3, little-endian) | destination | length | data</c>.
/// </summary>
public sealed record N2kMessage(byte Priority, int Pgn, byte Destination, byte[] Data)
{
    public const byte Broadcast = 0xFF;

    public byte[] ToActisenseSendPayload()
    {
        var payload = new byte[6 + Data.Length];
        payload[0] = Priority;
        payload[1] = (byte)(Pgn & 0xFF);
        payload[2] = (byte)((Pgn >> 8) & 0xFF);
        payload[3] = (byte)((Pgn >> 16) & 0xFF);
        payload[4] = Destination;
        payload[5] = (byte)Data.Length;
        Array.Copy(Data, 0, payload, 6, Data.Length);
        return payload;
    }

    public static N2kMessage FromActisenseSendPayload(ReadOnlySpan<byte> payload)
    {
        if (!TryFromActisenseSendPayload(payload, out var message))
            throw new FormatException("Invalid Actisense N2K_MSG_SEND payload.");
        return message;
    }

    public static bool TryFromActisenseSendPayload(ReadOnlySpan<byte> payload, out N2kMessage message)
    {
        message = null!;
        if (payload.Length < 6)
            return false;

        var priority = payload[0];
        var pgn = payload[1] | (payload[2] << 8) | (payload[3] << 16);
        var dataLength = payload[5];
        if (priority > 7 || pgn > 0x3FFFF || dataLength != payload.Length - 6)
            return false;

        message = new N2kMessage(priority, pgn, payload[4], payload[6..].ToArray());
        return true;
    }
}
