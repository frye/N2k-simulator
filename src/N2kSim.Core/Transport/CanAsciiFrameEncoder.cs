using System.Globalization;
using System.Text;
using N2kSim.Core.Pgns;

namespace N2kSim.Core.Transport;

/// <summary>Actisense ASCII RAW received CAN frames, also accepted as Yacht Devices RAW by OpenCPN.</summary>
public sealed class CanAsciiFrameEncoder : IFrameEncoder
{
    private readonly byte _source;
    private readonly Func<DateTime> _utcNow;

    public CanAsciiFrameEncoder(byte source = 0x00, Func<DateTime>? utcNow = null)
    {
        _source = source;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
    }

    public byte[] Encode(N2kMessage message)
    {
        if (message.Priority > 7 || message.Pgn is < 0 or > 0x3FFFF)
            throw new ArgumentException("Invalid NMEA 2000 priority or PGN.", nameof(message));
        if (message.Data.Length is < 1 or > 8)
            throw new ArgumentException("ASCII RAW output currently supports only single-frame PGNs (1-8 bytes).", nameof(message));

        var pduFormat = (message.Pgn >> 8) & 0xFF;
        if (pduFormat < 240 && (message.Pgn & 0xFF) != 0)
            throw new ArgumentException("A destination-specific PGN must have a zero low byte.", nameof(message));
        if (pduFormat >= 240 && message.Destination != N2kMessage.Broadcast)
            throw new ArgumentException("A broadcast PGN cannot specify a destination.", nameof(message));

        var canId = ((uint)message.Priority << 26) | ((uint)message.Pgn << 8) | _source;
        if (pduFormat < 240)
            canId |= (uint)message.Destination << 8;

        var timestamp = _utcNow().ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
        var data = string.Join(" ", message.Data.Select(value => value.ToString("X2", CultureInfo.InvariantCulture)));
        return Encoding.ASCII.GetBytes($"{timestamp} R {canId:X8} {data}\r\n");
    }
}
