using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using N2kSim.Core.Instruments;
using N2kSim.Core.Pgns;

namespace N2kSim.Core.Transport;

/// <summary>Converts the simulator's instrument PGNs to checksummed NMEA 0183 sentences.</summary>
public sealed class Nmea0183FrameEncoder : IFrameEncoder
{
    public byte[] Encode(N2kMessage message) => Encode(message, DateTime.UtcNow);

    public byte[] Encode(N2kMessage message, DateTime utc)
    {
        utc = RoundUtc(utc);
        var minimumLength = message.Pgn == Pgn127257Attitude.Pgn ? 7 : 8;
        if (message.Data.Length < minimumLength || message.Data.Length > 8)
            throw new InvalidDataException($"PGN {message.Pgn} has an invalid payload length for NMEA 0183 conversion.");

        var values = PgnDecoder.Decode(message, utc)
            .Where(reading => reading.Value is not null)
            .ToDictionary(reading => reading.Key, reading => reading.Value!.Value);

        double Required(InstrumentDefinition definition)
        {
            if (!values.TryGetValue(definition.Key, out var value) || !double.IsFinite(value))
                throw new InvalidDataException($"PGN {message.Pgn} has no valid {definition.Key} for NMEA 0183 conversion.");
            return value;
        }

        string body;
        switch (message.Pgn)
        {
            case Pgn126992SystemTime.Pgn:
                var time = RoundUtc(PgnDecoder.DecodeSystemTimeUtc(message.Data)
                    ?? throw new InvalidDataException("PGN 126992 has no valid UTC date/time."));
                body = $"GPZDA,{Time(time)},{time.ToString("dd,MM,yyyy", CultureInfo.InvariantCulture)},00,00";
                break;
            case Pgn128259Speed.Pgn:
                var speed = Required(InstrumentCatalog.BoatSpeed);
                body = $"IIVHW,,T,,M,{Number(speed)},N,{Number(speed * 1.852)},K";
                break;
            case Pgn127250Heading.Pgn:
                if ((message.Data[7] & 3) != 0)
                    throw new NotSupportedException("NMEA 0183 heading conversion requires a true-referenced PGN 127250.");
                body = $"IIHDT,{Angle(Required(InstrumentCatalog.Heading))},T";
                break;
            case Pgn129025Position.Pgn:
                var latitude = Required(InstrumentCatalog.Latitude);
                var longitude = Required(InstrumentCatalog.Longitude);
                body = $"GPGLL,{Coordinate(latitude, true)},{(latitude < 0 ? "S" : "N")}," +
                    $"{Coordinate(longitude, false)},{(longitude < 0 ? "W" : "E")},{Time(utc)},A,A";
                break;
            case Pgn129026CogSog.Pgn:
                if ((message.Data[1] & 3) != 0)
                    throw new NotSupportedException("NMEA 0183 course conversion requires a true-referenced PGN 129026.");
                var sog = Required(InstrumentCatalog.Sog);
                body = $"GPVTG,{Angle(Required(InstrumentCatalog.Cog))},T,,M,{Number(sog)},N,{Number(sog * 1.852)},K,A";
                break;
            case Pgn130306Wind.Pgn:
                var reference = (WindReference)(message.Data[5] & 7);
                var apparent = reference == WindReference.Apparent;
                if (!apparent && reference != WindReference.TrueBoatReferenced)
                    throw new NotSupportedException($"NMEA 0183 MWV conversion does not support wind reference {reference}.");
                var windSpeed = Required(apparent ? InstrumentCatalog.ApparentWindSpeed : InstrumentCatalog.TrueWindSpeed);
                var windAngle = Required(apparent ? InstrumentCatalog.ApparentWindAngle : InstrumentCatalog.TrueWindAngle);
                body = $"IIMWV,{Angle(windAngle)},{(apparent ? "R" : "T")},{Number(windSpeed)},N,A";
                break;
            case Pgn128267Depth.Pgn:
                var rawOffset = BinaryPrimitives.ReadInt16LittleEndian(message.Data.AsSpan(5, 2));
                var offset = rawOffset == short.MaxValue ? string.Empty : Number(rawOffset * 0.001, "0.000");
                body = $"IIDPT,{Number(Required(InstrumentCatalog.Depth))},{offset}";
                break;
            case Pgn127257Attitude.Pgn:
                var transducers = new List<string>(2);
                if (values.TryGetValue(InstrumentCatalog.Trim.Key, out var pitch))
                    transducers.Add($"A,{Number(pitch)},D,PITCH");
                if (values.TryGetValue(InstrumentCatalog.Heel.Key, out var roll))
                    transducers.Add($"A,{Number(roll)},D,ROLL");
                if (transducers.Count == 0)
                    throw new InvalidDataException("PGN 127257 has no valid pitch or roll.");
                body = $"IIXDR,{string.Join(",", transducers)}";
                break;
            case Pgn127245Rudder.Pgn:
                if (message.Data[0] != 0)
                    throw new NotSupportedException("NMEA 0183 RSA conversion currently supports rudder instance 0 only.");
                body = $"IIRSA,{Number(Required(InstrumentCatalog.Rudder))},A,,V";
                break;
            case Pgn127251RateOfTurn.Pgn:
                body = $"IIROT,{Number(Required(InstrumentCatalog.RateOfTurn) * 60)},A";
                break;
            case Pgn130316Temperature.Pgn:
                if (message.Data[2] != Pgn130316Temperature.SeaTemperatureSource)
                    throw new NotSupportedException("NMEA 0183 MTW conversion requires a sea-temperature source.");
                body = $"IIMTW,{Number(Required(InstrumentCatalog.SeaTemperature))},C";
                break;
            default:
                throw new NotSupportedException($"PGN {message.Pgn} has no NMEA 0183 conversion.");
        }

        byte checksum = 0;
        foreach (var character in body)
            checksum ^= (byte)character;
        var frame = Encoding.ASCII.GetBytes($"${body}*{checksum:X2}\r\n");
        if (frame.Length > 82)
            throw new InvalidDataException($"PGN {message.Pgn} produced a sentence longer than the NMEA 0183 limit of 82 bytes.");
        return frame;
    }

    private static string Number(double value, string format = "0.00")
        => value.ToString(format, CultureInfo.InvariantCulture);

    private static string Angle(double degrees)
    {
        var normalized = (degrees % 360 + 360) % 360;
        return Number(Math.Round(normalized, 2, MidpointRounding.AwayFromZero) % 360);
    }

    private static string Time(DateTime utc)
        => utc.ToString("HHmmss.fff", CultureInfo.InvariantCulture);

    private static DateTime RoundUtc(DateTime utc)
    {
        var ticks = utc.ToUniversalTime().Ticks;
        var rounded = (ticks + TimeSpan.TicksPerMillisecond / 2) / TimeSpan.TicksPerMillisecond;
        return new DateTime(rounded * TimeSpan.TicksPerMillisecond, DateTimeKind.Utc);
    }

    private static string Coordinate(double degrees, bool latitude)
    {
        var absolute = Math.Abs(degrees);
        if (!double.IsFinite(degrees) || absolute > (latitude ? 90 : 180))
            throw new InvalidDataException($"Invalid {(latitude ? "latitude" : "longitude")} for NMEA 0183 conversion.");
        var wholeDegrees = (int)absolute;
        var minutes = Math.Round((absolute - wholeDegrees) * 60, 4, MidpointRounding.AwayFromZero);
        if (minutes >= 60)
        {
            wholeDegrees++;
            minutes = 0;
        }
        return wholeDegrees.ToString(latitude ? "00" : "000", CultureInfo.InvariantCulture) +
            minutes.ToString("00.0000", CultureInfo.InvariantCulture);
    }
}
