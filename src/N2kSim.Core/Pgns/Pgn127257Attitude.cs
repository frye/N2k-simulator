namespace N2kSim.Core.Pgns;

/// <summary>PGN 127257 — Attitude. SID(8) · Yaw(16,0.0001 rad) · Pitch(16,0.0001 rad) · Roll(16,0.0001 rad). Channels 19 Trim→pitch / 18 Heel→roll (yaw N/A). A null axis is encoded as N/A (0x7FFF).</summary>
public static class Pgn127257Attitude
{
    public const int Pgn = 127257;
    public const byte DefaultPriority = 3;

    public static byte[] PackData(double? pitchDegrees, double? rollDegrees, byte sid = 0xFF)
    {
        var pitch = pitchDegrees is { } p ? N2kScale.ToI16(Units.DegreesToRadians(p), 0.0001) : (short)0x7FFF;
        var roll = rollDegrees is { } r ? N2kScale.ToI16(Units.DegreesToRadians(r), 0.0001) : (short)0x7FFF;
        return new byte[]
        {
            sid,
            0xFF, 0x7F,             // Yaw = N/A
            (byte)(pitch & 0xFF), (byte)((pitch >> 8) & 0xFF),
            (byte)(roll & 0xFF), (byte)((roll >> 8) & 0xFF),
        };
    }

    public static N2kMessage Create(double? pitchDegrees, double? rollDegrees, byte sid = 0xFF, byte priority = DefaultPriority)
        => new(priority, Pgn, N2kMessage.Broadcast, PackData(pitchDegrees, rollDegrees, sid));
}
