namespace N2kSim.Core.Instruments;

public sealed record InstrumentDefinition(string Key, string Label, string Unit, int Precision);

public sealed record InstrumentReading(
    string Key,
    string Label,
    string Unit,
    int Precision,
    double? Value,
    string? Text,
    DateTime UpdatedAtUtc);

public static class InstrumentCatalog
{
    public static readonly InstrumentDefinition SystemTime = new("systemTime", "UTC", string.Empty, 0);
    public static readonly InstrumentDefinition BoatSpeed = new("boatSpeed", "BOAT SPEED", "kn", 1);
    public static readonly InstrumentDefinition Heading = new("heading", "HEADING", "°T", 0);
    public static readonly InstrumentDefinition Latitude = new("latitude", "LATITUDE", "°", 5);
    public static readonly InstrumentDefinition Longitude = new("longitude", "LONGITUDE", "°", 5);
    public static readonly InstrumentDefinition Cog = new("cog", "COG", "°T", 0);
    public static readonly InstrumentDefinition Sog = new("sog", "SOG", "kn", 1);
    public static readonly InstrumentDefinition ApparentWindSpeed = new("apparentWindSpeed", "APP WIND", "kn", 1);
    public static readonly InstrumentDefinition ApparentWindAngle = new("apparentWindAngle", "APP ANGLE", "°", 0);
    public static readonly InstrumentDefinition TrueWindSpeed = new("trueWindSpeed", "TRUE WIND", "kn", 1);
    public static readonly InstrumentDefinition TrueWindAngle = new("trueWindAngle", "TRUE ANGLE", "°", 0);
    public static readonly InstrumentDefinition Depth = new("depth", "DEPTH", "m", 1);
    public static readonly InstrumentDefinition Heel = new("heel", "HEEL", "°", 1);
    public static readonly InstrumentDefinition Trim = new("trim", "TRIM", "°", 1);
    public static readonly InstrumentDefinition Rudder = new("rudder", "RUDDER", "°", 1);
    public static readonly InstrumentDefinition RateOfTurn = new("rateOfTurn", "RATE OF TURN", "°/s", 1);
    public static readonly InstrumentDefinition SeaTemperature = new("seaTemperature", "SEA TEMP", "°C", 1);

    public static IReadOnlyList<InstrumentDefinition> All { get; } =
    [
        SystemTime, BoatSpeed, Heading, Latitude, Longitude, Cog, Sog,
        ApparentWindSpeed, ApparentWindAngle, TrueWindSpeed, TrueWindAngle,
        Depth, Heel, Trim, Rudder, RateOfTurn, SeaTemperature,
    ];
}
