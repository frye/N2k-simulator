namespace N2kSim.Core.Pgns;

/// <summary>PGN 127245 — Rudder. Instance(8) · Direction(3)+res(5) · Angle Order(16) · Position(16,0.0001 rad) · reserved(16). Channel 20 Rudder.</summary>
public static class Pgn127245Rudder
{
    public const int Pgn = 127245;
    public const byte DefaultPriority = 2;

    public static byte[] PackData(double rudderDegrees, byte instance = 0x00)
    {
        var pos = N2kScale.ToI16(Units.DegreesToRadians(rudderDegrees), 0.0001);
        return new byte[]
        {
            instance,
            0xFF,                   // Direction Order = N/A | reserved bits
            0xFF, 0x7F,             // Angle Order = N/A
            (byte)(pos & 0xFF), (byte)((pos >> 8) & 0xFF),
            0xFF, 0xFF,             // reserved
        };
    }

    public static N2kMessage Create(double rudderDegrees, byte instance = 0x00, byte priority = DefaultPriority)
        => new(priority, Pgn, N2kMessage.Broadcast, PackData(rudderDegrees, instance));
}
