namespace N2kSim.Core.Pgns;

/// <summary>PGN 127251 — Rate of Turn. SID(8) · Rate(32, 3.125e-8 rad/s) · reserved(16). Channel 32 ROT (deg/s).</summary>
public static class Pgn127251RateOfTurn
{
    public const int Pgn = 127251;
    public const byte DefaultPriority = 2;
    public const double Resolution = 3.125e-8;

    public static byte[] PackData(double rateDegPerSec, byte sid = 0xFF)
    {
        var rate = N2kScale.ToI32(Units.DegPerSecToRadPerSec(rateDegPerSec), Resolution);
        var data = new byte[8];
        data[0] = sid;
        BitConverter.GetBytes(rate).CopyTo(data, 1);
        data[5] = 0xFF;
        data[6] = 0xFF;
        data[7] = 0xFF;
        return data;
    }

    public static N2kMessage Create(double rateDegPerSec, byte sid = 0xFF, byte priority = DefaultPriority)
        => new(priority, Pgn, N2kMessage.Broadcast, PackData(rateDegPerSec, sid));
}
