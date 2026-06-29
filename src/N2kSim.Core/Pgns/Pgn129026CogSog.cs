namespace N2kSim.Core.Pgns;

/// <summary>PGN 129026 — COG &amp; SOG, Rapid Update. SID(8) · COG Ref(2)+res(6) · COG(16,0.0001 rad) · SOG(16,0.01 m/s) · reserved(16). Channels 50 COG / 51 SOG.</summary>
public static class Pgn129026CogSog
{
    public const int Pgn = 129026;
    public const byte DefaultPriority = 2;

    public static byte[] PackData(double cogTrueDegrees, double sogKnots, byte sid = 0xFF)
    {
        var cog = N2kScale.ToU16(Units.DegreesToRadians(cogTrueDegrees), 0.0001);
        var sog = N2kScale.ToU16(Units.KnotsToMetersPerSecond(sogKnots), 0.01);
        return new byte[]
        {
            sid,
            0xFC,                   // COG Reference = 0 (true) | reserved bits
            (byte)(cog & 0xFF), (byte)(cog >> 8),
            (byte)(sog & 0xFF), (byte)(sog >> 8),
            0xFF, 0xFF,             // reserved
        };
    }

    public static N2kMessage Create(double cogTrueDegrees, double sogKnots, byte sid = 0xFF, byte priority = DefaultPriority)
        => new(priority, Pgn, N2kMessage.Broadcast, PackData(cogTrueDegrees, sogKnots, sid));
}
