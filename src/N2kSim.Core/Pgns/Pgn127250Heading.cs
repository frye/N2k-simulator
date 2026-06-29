namespace N2kSim.Core.Pgns;

/// <summary>PGN 127250 — Vessel Heading. SID(8) · Heading(16,0.0001 rad) · Deviation(16) · Variation(16) · Reference(2)+reserved(6). Channel 13 HDG (true).</summary>
public static class Pgn127250Heading
{
    public const int Pgn = 127250;
    public const byte DefaultPriority = 2;

    public static byte[] PackData(double headingTrueDegrees, byte sid = 0xFF)
    {
        var h = N2kScale.ToU16(Units.DegreesToRadians(headingTrueDegrees), 0.0001);
        return new byte[]
        {
            sid,
            (byte)(h & 0xFF), (byte)(h >> 8),
            0xFF, 0x7F,             // Deviation = N/A
            0xFF, 0x7F,             // Variation = N/A
            0xFC,                   // Reference = 0 (true) | reserved bits
        };
    }

    public static N2kMessage Create(double headingTrueDegrees, byte sid = 0xFF, byte priority = DefaultPriority)
        => new(priority, Pgn, N2kMessage.Broadcast, PackData(headingTrueDegrees, sid));
}
