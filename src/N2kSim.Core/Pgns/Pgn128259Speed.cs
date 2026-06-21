namespace N2kSim.Core.Pgns;

/// <summary>
/// Encoder for PGN 128259 — Speed, Water Referenced. Field layout (CANboat):
/// SID(8) · Speed Water Referenced(16, 0.01 m/s) · Speed Ground Referenced(16, 0.01 m/s) ·
/// Speed Water Referenced Type(8) · Speed Direction(4) · Reserved(12).
/// </summary>
public static class Pgn128259Speed
{
    public const int Pgn = 128259;
    public const byte DefaultPriority = 2;

    /// <summary>Speed Water Referenced Type = 0 (Paddle wheel) — a reasonable default for log-based STW.</summary>
    private const byte WaterReferenceType = 0x00;

    public static byte[] PackData(double boatSpeedKnots, byte sid = 0xFF)
    {
        var water = N2kScale.ToU16(Units.KnotsToMetersPerSecond(boatSpeedKnots), 0.01);

        return new byte[]
        {
            sid,
            (byte)(water & 0xFF),
            (byte)(water >> 8),
            0xFF,                 // Speed Ground Referenced low  = N/A
            0xFF,                 // Speed Ground Referenced high = N/A
            WaterReferenceType,
            0xF0,                 // Speed Direction (0) | reserved bits (1)
            0xFF,                 // reserved
        };
    }

    public static N2kMessage Create(double boatSpeedKnots, byte sid = 0xFF, byte priority = DefaultPriority)
        => new(priority, Pgn, N2kMessage.Broadcast, PackData(boatSpeedKnots, sid));
}
