namespace N2kSim.Core.Pgns;

/// <summary>
/// Encoder for PGN 130306 — Wind Data. Field layout (CANboat):
/// SID(8) · Wind Speed(16, 0.01 m/s) · Wind Angle(16, 0.0001 rad) · Reference(3) · Reserved(21).
/// The MVP carries Expedition true wind: TWS as Wind Speed, TWA as Wind Angle, reference =
/// <see cref="WindReference.TrueBoatReferenced"/>.
/// </summary>
public static class Pgn130306Wind
{
    public const int Pgn = 130306;
    public const byte DefaultPriority = 2;

    public static byte[] PackData(double windSpeedKnots, double windAngleSignedDegrees, WindReference reference, byte sid = 0xFF)
    {
        var speed = N2kScale.ToU16(Units.KnotsToMetersPerSecond(windSpeedKnots), 0.01);
        var angle = N2kScale.ToU16(Units.WindAngleToRadians(windAngleSignedDegrees), 0.0001);

        return new byte[]
        {
            sid,
            (byte)(speed & 0xFF),
            (byte)(speed >> 8),
            (byte)(angle & 0xFF),
            (byte)(angle >> 8),
            (byte)(((byte)reference & 0x07) | 0xF8), // reference (3 bits) | reserved bits (1)
            0xFF,                                    // reserved
            0xFF,                                    // reserved
        };
    }

    public static N2kMessage Create(double windSpeedKnots, double windAngleSignedDegrees, WindReference reference, byte sid = 0xFF, byte priority = DefaultPriority)
        => new(priority, Pgn, N2kMessage.Broadcast, PackData(windSpeedKnots, windAngleSignedDegrees, reference, sid));
}
