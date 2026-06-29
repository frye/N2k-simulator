namespace N2kSim.Core.Pgns;

/// <summary>PGN 126992 — System Time. SID(8) · Source(4)+res(4) · Date(16, days since 1970-01-01) · Time(32, 0.0001 s past midnight). Channel 0 Utc.</summary>
public static class Pgn126992SystemTime
{
    public const int Pgn = 126992;
    public const byte DefaultPriority = 3;
    private static readonly DateTime Epoch = new(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public static byte[] PackData(DateTime utc, byte sid = 0xFF)
    {
        var u = utc.ToUniversalTime();
        var days = (ushort)(u.Date - Epoch).Days;
        var time = (uint)Math.Round(u.TimeOfDay.TotalSeconds / 0.0001, MidpointRounding.AwayFromZero);
        var data = new byte[8];
        data[0] = sid;
        data[1] = 0xF0;                 // Source = 0 (GPS) | reserved
        data[2] = (byte)(days & 0xFF);
        data[3] = (byte)(days >> 8);
        BitConverter.GetBytes(time).CopyTo(data, 4);
        return data;
    }

    public static N2kMessage Create(DateTime utc, byte sid = 0xFF, byte priority = DefaultPriority)
        => new(priority, Pgn, N2kMessage.Broadcast, PackData(utc, sid));
}
