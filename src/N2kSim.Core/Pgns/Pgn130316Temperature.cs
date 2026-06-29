namespace N2kSim.Core.Pgns;

/// <summary>PGN 130316 — Temperature, Extended Range. SID(8) · Instance(8) · Source(8) · Temp(24,0.001 K) · SetTemp(16). Channel 15 SeaTemp (°C).</summary>
public static class Pgn130316Temperature
{
    public const int Pgn = 130316;
    public const byte DefaultPriority = 5;
    public const byte SeaTemperatureSource = 0x00;

    public static byte[] PackData(double seaTempCelsius, byte sid = 0xFF, byte instance = 0x00)
    {
        var t = N2kScale.ToU24(Units.CelsiusToKelvin(seaTempCelsius), 0.001);
        return new byte[]
        {
            sid,
            instance,
            SeaTemperatureSource,
            (byte)(t & 0xFF), (byte)((t >> 8) & 0xFF), (byte)((t >> 16) & 0xFF),
            0xFF, 0xFF,             // Set Temperature = N/A
        };
    }

    public static N2kMessage Create(double seaTempCelsius, byte sid = 0xFF, byte instance = 0x00, byte priority = DefaultPriority)
        => new(priority, Pgn, N2kMessage.Broadcast, PackData(seaTempCelsius, sid, instance));
}
