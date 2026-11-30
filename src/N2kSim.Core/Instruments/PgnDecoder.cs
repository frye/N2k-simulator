using System.Buffers.Binary;
using System.Globalization;
using N2kSim.Core.Pgns;

namespace N2kSim.Core.Instruments;

public static class PgnDecoder
{
    private static readonly DateTime UnixEpoch = new(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public static IReadOnlyList<InstrumentReading> Decode(N2kMessage message, DateTime receivedUtc)
    {
        var data = message.Data.AsSpan();
        return message.Pgn switch
        {
            Pgn126992SystemTime.Pgn => DecodeSystemTime(data, receivedUtc),
            Pgn127245Rudder.Pgn => DecodeRudder(data, receivedUtc),
            Pgn127250Heading.Pgn => DecodeHeading(data, receivedUtc),
            Pgn127251RateOfTurn.Pgn => DecodeRateOfTurn(data, receivedUtc),
            Pgn127257Attitude.Pgn => DecodeAttitude(data, receivedUtc),
            Pgn128259Speed.Pgn => DecodeBoatSpeed(data, receivedUtc),
            Pgn128267Depth.Pgn => DecodeDepth(data, receivedUtc),
            Pgn129025Position.Pgn => DecodePosition(data, receivedUtc),
            Pgn129026CogSog.Pgn => DecodeCogSog(data, receivedUtc),
            Pgn130306Wind.Pgn => DecodeWind(data, receivedUtc),
            Pgn130316Temperature.Pgn => DecodeTemperature(data, receivedUtc),
            _ => [],
        };
    }

    private static IReadOnlyList<InstrumentReading> DecodeSystemTime(ReadOnlySpan<byte> data, DateTime receivedUtc)
    {
        var utc = DecodeSystemTimeUtc(data);
        return utc is { } value
            ? [Reading(InstrumentCatalog.SystemTime, null, value.ToString("HH:mm:ss", CultureInfo.InvariantCulture), receivedUtc)]
            : [];
    }

    public static DateTime? DecodeSystemTimeUtc(ReadOnlySpan<byte> data)
    {
        if (data.Length < 8)
            return null;
        var days = BinaryPrimitives.ReadUInt16LittleEndian(data[2..4]);
        var tenThousandths = BinaryPrimitives.ReadUInt32LittleEndian(data[4..8]);
        if (days == ushort.MaxValue || tenThousandths == uint.MaxValue)
            return null;

        return UnixEpoch.AddDays(days).AddTicks(tenThousandths * TimeSpan.TicksPerMillisecond / 10);
    }

    private static IReadOnlyList<InstrumentReading> DecodeRudder(ReadOnlySpan<byte> data, DateTime receivedUtc)
    {
        if (!TryI16(data, 4, out var raw))
            return [];
        return [Reading(InstrumentCatalog.Rudder, RadiansToDegrees(raw * 0.0001), null, receivedUtc)];
    }

    private static IReadOnlyList<InstrumentReading> DecodeHeading(ReadOnlySpan<byte> data, DateTime receivedUtc)
    {
        if (!TryU16(data, 1, out var raw))
            return [];
        return [Reading(InstrumentCatalog.Heading, RadiansToDegrees(raw * 0.0001), null, receivedUtc)];
    }

    private static IReadOnlyList<InstrumentReading> DecodeRateOfTurn(ReadOnlySpan<byte> data, DateTime receivedUtc)
    {
        if (!TryI32(data, 1, out var raw))
            return [];
        return [Reading(InstrumentCatalog.RateOfTurn, RadiansToDegrees(raw * Pgn127251RateOfTurn.Resolution), null, receivedUtc)];
    }

    private static IReadOnlyList<InstrumentReading> DecodeAttitude(ReadOnlySpan<byte> data, DateTime receivedUtc)
    {
        var readings = new List<InstrumentReading>(2);
        if (TryI16(data, 3, out var pitch))
            readings.Add(Reading(InstrumentCatalog.Trim, RadiansToDegrees(pitch * 0.0001), null, receivedUtc));
        if (TryI16(data, 5, out var roll))
            readings.Add(Reading(InstrumentCatalog.Heel, RadiansToDegrees(roll * 0.0001), null, receivedUtc));
        return readings;
    }

    private static IReadOnlyList<InstrumentReading> DecodeBoatSpeed(ReadOnlySpan<byte> data, DateTime receivedUtc)
    {
        if (!TryU16(data, 1, out var raw))
            return [];
        return [Reading(InstrumentCatalog.BoatSpeed, MetersPerSecondToKnots(raw * 0.01), null, receivedUtc)];
    }

    private static IReadOnlyList<InstrumentReading> DecodeDepth(ReadOnlySpan<byte> data, DateTime receivedUtc)
    {
        if (!TryU32(data, 1, out var raw))
            return [];
        return [Reading(InstrumentCatalog.Depth, raw * 0.01, null, receivedUtc)];
    }

    private static IReadOnlyList<InstrumentReading> DecodePosition(ReadOnlySpan<byte> data, DateTime receivedUtc)
    {
        var readings = new List<InstrumentReading>(2);
        if (TryI32(data, 0, out var latitude))
            readings.Add(Reading(InstrumentCatalog.Latitude, latitude * 1e-7, null, receivedUtc));
        if (TryI32(data, 4, out var longitude))
            readings.Add(Reading(InstrumentCatalog.Longitude, longitude * 1e-7, null, receivedUtc));
        return readings;
    }

    private static IReadOnlyList<InstrumentReading> DecodeCogSog(ReadOnlySpan<byte> data, DateTime receivedUtc)
    {
        var readings = new List<InstrumentReading>(2);
        if (TryU16(data, 2, out var cog))
            readings.Add(Reading(InstrumentCatalog.Cog, RadiansToDegrees(cog * 0.0001), null, receivedUtc));
        if (TryU16(data, 4, out var sog))
            readings.Add(Reading(InstrumentCatalog.Sog, MetersPerSecondToKnots(sog * 0.01), null, receivedUtc));
        return readings;
    }

    private static IReadOnlyList<InstrumentReading> DecodeWind(ReadOnlySpan<byte> data, DateTime receivedUtc)
    {
        if (data.Length < 6 || !TryU16(data, 1, out var speed) || !TryU16(data, 3, out var angle))
            return [];

        var reference = (WindReference)(data[5] & 0x07);
        var speedDefinition = reference switch
        {
            WindReference.Apparent => InstrumentCatalog.ApparentWindSpeed,
            WindReference.TrueBoatReferenced => InstrumentCatalog.TrueWindSpeed,
            _ => null,
        };
        var angleDefinition = reference switch
        {
            WindReference.Apparent => InstrumentCatalog.ApparentWindAngle,
            WindReference.TrueBoatReferenced => InstrumentCatalog.TrueWindAngle,
            _ => null,
        };
        if (speedDefinition is null || angleDefinition is null)
            return [];

        var degrees = RadiansToDegrees(angle * 0.0001);
        if (degrees > 180)
            degrees -= 360;
        return
        [
            Reading(speedDefinition, MetersPerSecondToKnots(speed * 0.01), null, receivedUtc),
            Reading(angleDefinition, degrees, null, receivedUtc),
        ];
    }

    private static IReadOnlyList<InstrumentReading> DecodeTemperature(ReadOnlySpan<byte> data, DateTime receivedUtc)
    {
        if (data.Length < 6)
            return [];
        var raw = (uint)(data[3] | (data[4] << 8) | (data[5] << 16));
        if (raw == 0xFFFFFF)
            return [];
        return [Reading(InstrumentCatalog.SeaTemperature, raw * 0.001 - 273.15, null, receivedUtc)];
    }

    private static InstrumentReading Reading(
        InstrumentDefinition definition,
        double? value,
        string? text,
        DateTime updatedAtUtc)
        => new(definition.Key, definition.Label, definition.Unit, definition.Precision, value, text, updatedAtUtc);

    private static bool TryU16(ReadOnlySpan<byte> data, int offset, out ushort value)
    {
        value = 0;
        if (data.Length < offset + 2)
            return false;
        value = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(offset, 2));
        return value != ushort.MaxValue;
    }

    private static bool TryI16(ReadOnlySpan<byte> data, int offset, out short value)
    {
        value = 0;
        if (data.Length < offset + 2)
            return false;
        value = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(offset, 2));
        return value != short.MaxValue;
    }

    private static bool TryU32(ReadOnlySpan<byte> data, int offset, out uint value)
    {
        value = 0;
        if (data.Length < offset + 4)
            return false;
        value = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, 4));
        return value != uint.MaxValue;
    }

    private static bool TryI32(ReadOnlySpan<byte> data, int offset, out int value)
    {
        value = 0;
        if (data.Length < offset + 4)
            return false;
        value = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(offset, 4));
        return value != int.MaxValue;
    }

    private static double RadiansToDegrees(double radians) => radians * 180.0 / Math.PI;
    private static double MetersPerSecondToKnots(double metersPerSecond) => metersPerSecond / Units.KnotsToMs;
}
