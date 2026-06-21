namespace N2kSim.Core.Pgns;

/// <summary>NMEA 2000 Wind Reference enumeration (PGN 130306, 3-bit field).</summary>
public enum WindReference : byte
{
    TrueGroundReferencedToNorth = 0,
    MagneticGroundReferencedToNorth = 1,
    Apparent = 2,
    TrueBoatReferenced = 3,
    TrueWaterReferenced = 4,
}
