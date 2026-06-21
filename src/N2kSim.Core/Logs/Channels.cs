namespace N2kSim.Core.Logs;

/// <summary>Stable Expedition channel numbers used by the MVP.</summary>
public static class Channels
{
    public const int Utc = 0;
    public const int Bsp = 1;    // boat speed (through water)
    public const int Awa = 2;
    public const int Aws = 3;
    public const int Twa = 4;    // true wind angle (boat referenced)
    public const int Tws = 5;    // true wind speed
    public const int Twd = 6;
    public const int GpsTime = 146;
}
