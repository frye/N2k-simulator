namespace N2kSim.Core.Pgns;

/// <summary>PGN 129025 — Position, Rapid Update. Latitude(32,1e-7 deg) · Longitude(32,1e-7 deg). Channels 48 Lat / 49 Lon.</summary>
public static class Pgn129025Position
{
    public const int Pgn = 129025;
    public const byte DefaultPriority = 2;

    public static byte[] PackData(double latitudeDegrees, double longitudeDegrees)
    {
        var lat = N2kScale.ToI32(latitudeDegrees, 1e-7);
        var lon = N2kScale.ToI32(longitudeDegrees, 1e-7);
        var data = new byte[8];
        BitConverter.GetBytes(lat).CopyTo(data, 0);
        BitConverter.GetBytes(lon).CopyTo(data, 4);
        return data;
    }

    public static N2kMessage Create(double latitudeDegrees, double longitudeDegrees, byte priority = DefaultPriority)
        => new(priority, Pgn, N2kMessage.Broadcast, PackData(latitudeDegrees, longitudeDegrees));
}
