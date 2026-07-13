using N2kSim.Core.Instruments;
using N2kSim.Core.Pgns;

namespace N2kSim.Tests;

public class PgnDecoderTests
{
    private static readonly DateTime Received = new(2026, 7, 13, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Decodes_System_Time()
    {
        var utc = new DateTime(2026, 6, 11, 18, 10, 5, DateTimeKind.Utc);

        var reading = Single(Pgn126992SystemTime.Create(utc));

        Assert.Equal("systemTime", reading.Key);
        Assert.Equal("18:10:05", reading.Text);
    }

    [Fact]
    public void Decodes_Heading()
        => AssertReading(Pgn127250Heading.Create(123.4), "heading", 123.4, 0.01);

    [Fact]
    public void Decodes_Rudder()
        => AssertReading(Pgn127245Rudder.Create(-12.3), "rudder", -12.3, 0.01);

    [Fact]
    public void Decodes_Rate_Of_Turn()
        => AssertReading(Pgn127251RateOfTurn.Create(2.5), "rateOfTurn", 2.5, 0.001);

    [Fact]
    public void Decodes_Attitude()
    {
        var readings = PgnDecoder.Decode(Pgn127257Attitude.Create(3.2, -8.4), Received);

        AssertReading(readings, "trim", 3.2, 0.01);
        AssertReading(readings, "heel", -8.4, 0.01);
    }

    [Fact]
    public void Decodes_Boat_Speed()
        => AssertReading(Pgn128259Speed.Create(7.4), "boatSpeed", 7.4, 0.02);

    [Fact]
    public void Decodes_Depth()
        => AssertReading(Pgn128267Depth.Create(18.25), "depth", 18.25, 0.01);

    [Fact]
    public void Decodes_Position()
    {
        var readings = PgnDecoder.Decode(Pgn129025Position.Create(44.1234567, -63.7654321), Received);

        AssertReading(readings, "latitude", 44.1234567, 1e-7);
        AssertReading(readings, "longitude", -63.7654321, 1e-7);
    }

    [Fact]
    public void Decodes_Cog_And_Sog()
    {
        var readings = PgnDecoder.Decode(Pgn129026CogSog.Create(287.4, 8.6), Received);

        AssertReading(readings, "cog", 287.4, 0.01);
        AssertReading(readings, "sog", 8.6, 0.02);
    }

    [Theory]
    [InlineData(WindReference.Apparent, "apparentWindSpeed", "apparentWindAngle")]
    [InlineData(WindReference.TrueBoatReferenced, "trueWindSpeed", "trueWindAngle")]
    public void Decodes_Supported_Wind_References(WindReference reference, string speedKey, string angleKey)
    {
        var readings = PgnDecoder.Decode(Pgn130306Wind.Create(16.2, -42.0, reference), Received);

        AssertReading(readings, speedKey, 16.2, 0.02);
        AssertReading(readings, angleKey, -42.0, 0.01);
    }

    [Fact]
    public void Ignores_Unsupported_Wind_Reference()
        => Assert.Empty(PgnDecoder.Decode(Pgn130306Wind.Create(10, 20, WindReference.TrueGroundReferencedToNorth), Received));

    [Fact]
    public void Decodes_Sea_Temperature()
        => AssertReading(Pgn130316Temperature.Create(18.7), "seaTemperature", 18.7, 0.002);

    [Fact]
    public void Ignores_Na_And_Truncated_Values()
    {
        Assert.Empty(PgnDecoder.Decode(new N2kMessage(2, Pgn128259Speed.Pgn, 255, [0xFF, 0xFF, 0xFF]), Received));
        Assert.Empty(PgnDecoder.Decode(new N2kMessage(2, Pgn129025Position.Pgn, 255, [1, 2, 3]), Received));
    }

    private static InstrumentReading Single(N2kMessage message)
        => Assert.Single(PgnDecoder.Decode(message, Received));

    private static void AssertReading(N2kMessage message, string key, double expected, double tolerance)
        => AssertReading(PgnDecoder.Decode(message, Received), key, expected, tolerance);

    private static void AssertReading(IReadOnlyList<InstrumentReading> readings, string key, double expected, double tolerance)
    {
        var reading = Assert.Single(readings, item => item.Key == key);
        Assert.NotNull(reading.Value);
        Assert.InRange(reading.Value!.Value, expected - tolerance, expected + tolerance);
        Assert.Equal(Received, reading.UpdatedAtUtc);
    }
}
