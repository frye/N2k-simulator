namespace N2kSim.Core.Pgns;

/// <summary>Helpers for scaling physical values into NMEA 2000 fixed-resolution integer fields.</summary>
internal static class N2kScale
{
    /// <summary>
    /// Scales <paramref name="value"/> by <paramref name="resolution"/> into an unsigned 16-bit
    /// field, rounding away from zero and clamping to <c>[0, 0xFFFE]</c> (0xFFFF reserved for N/A).
    /// </summary>
    public static ushort ToU16(double value, double resolution)
    {
        var raw = (long)Math.Round(value / resolution, MidpointRounding.AwayFromZero);
        if (raw < 0)
            raw = 0;
        if (raw > 0xFFFE)
            raw = 0xFFFE;
        return (ushort)raw;
    }
}
