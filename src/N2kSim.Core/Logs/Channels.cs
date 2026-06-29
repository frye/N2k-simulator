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
    public const int Twd = 6;    // true wind direction (deg true)
    public const int Hdg = 13;   // heading (true)
    public const int SeaTemp = 15;
    public const int Depth = 17;
    public const int Heel = 18;  // roll
    public const int Trim = 19;  // pitch
    public const int Rudder = 20;
    public const int Rot = 32;   // rate of turn (deg/s)
    public const int Lat = 48;
    public const int Lon = 49;
    public const int Cog = 50;   // deg true
    public const int Sog = 51;
    public const int GpsTime = 146;
}
