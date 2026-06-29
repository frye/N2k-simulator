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

    /// <summary>Scales into a signed 16-bit field; 0x7FFF reserved for N/A.</summary>
    public static short ToI16(double value, double resolution)
    {
        var raw = (long)Math.Round(value / resolution, MidpointRounding.AwayFromZero);
        if (raw < short.MinValue)
            raw = short.MinValue;
        if (raw > short.MaxValue - 1)
            raw = short.MaxValue - 1;
        return (short)raw;
    }

    /// <summary>Scales into a signed 32-bit field; 0x7FFFFFFF reserved for N/A.</summary>
    public static int ToI32(double value, double resolution)
    {
        var raw = (long)Math.Round(value / resolution, MidpointRounding.AwayFromZero);
        if (raw < int.MinValue)
            raw = int.MinValue;
        if (raw > int.MaxValue - 1)
            raw = int.MaxValue - 1;
        return (int)raw;
    }

    /// <summary>Scales into an unsigned 32-bit field, clamped to <c>[0, 0xFFFFFFFE]</c>.</summary>
    public static uint ToU32(double value, double resolution)
    {
        var raw = (long)Math.Round(value / resolution, MidpointRounding.AwayFromZero);
        if (raw < 0)
            raw = 0;
        if (raw > 0xFFFFFFFEL)
            raw = 0xFFFFFFFEL;
        return (uint)raw;
    }

    /// <summary>Scales into an unsigned 24-bit field, clamped to <c>[0, 0xFFFFFE]</c>.</summary>
    public static uint ToU24(double value, double resolution)
    {
        var raw = (long)Math.Round(value / resolution, MidpointRounding.AwayFromZero);
        if (raw < 0)
            raw = 0;
        if (raw > 0xFFFFFE)
            raw = 0xFFFFFE;
        return (uint)raw;
    }
}
