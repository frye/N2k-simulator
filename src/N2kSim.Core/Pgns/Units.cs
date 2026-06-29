namespace N2kSim.Core.Pgns;

/// <summary>Unit conversions from Expedition (sailing-instrument) units to NMEA 2000 SI units.</summary>
public static class Units
{
    public const double KnotsToMs = 0.514444;

    public static double KnotsToMetersPerSecond(double knots) => knots * KnotsToMs;

    public static double DegreesToRadians(double degrees) => degrees * Math.PI / 180.0;

    public static double DegPerSecToRadPerSec(double degPerSec) => degPerSec * Math.PI / 180.0;

    public static double CelsiusToKelvin(double celsius) => celsius + 273.15;

    /// <summary>
    /// Converts a signed wind angle in degrees (Expedition: + = starboard, − = port) into the
    /// NMEA 2000 range <c>[0, 2π)</c> radians used by PGN 130306.
    /// </summary>
    public static double WindAngleToRadians(double signedDegrees)
    {
        var degrees = signedDegrees % 360.0;
        if (degrees < 0)
            degrees += 360.0;
        return degrees * Math.PI / 180.0;
    }
}
