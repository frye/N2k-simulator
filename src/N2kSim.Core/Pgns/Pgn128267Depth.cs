namespace N2kSim.Core.Pgns;

/// <summary>PGN 128267 — Water Depth. SID(8) · Depth(32,0.01 m) · Offset(16,0.001 m) · Range(8). Channel 17 Depth (metres).</summary>
public static class Pgn128267Depth
{
    public const int Pgn = 128267;
    public const byte DefaultPriority = 3;

    public static byte[] PackData(double depthMetres, byte sid = 0xFF)
    {
        var d = N2kScale.ToU32(depthMetres, 0.01);
        return new byte[]
        {
            sid,
            (byte)(d & 0xFF), (byte)((d >> 8) & 0xFF), (byte)((d >> 16) & 0xFF), (byte)((d >> 24) & 0xFF),
            0x00, 0x00,             // Offset = 0
            0xFF,                   // Range = N/A
        };
    }

    public static N2kMessage Create(double depthMetres, byte sid = 0xFF, byte priority = DefaultPriority)
        => new(priority, Pgn, N2kMessage.Broadcast, PackData(depthMetres, sid));
}
