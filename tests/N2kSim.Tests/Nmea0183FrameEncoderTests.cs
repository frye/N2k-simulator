using System.Globalization;
using System.Text;
using N2kSim.Core.Pgns;
using N2kSim.Core.Transport;

namespace N2kSim.Tests;

public class Nmea0183FrameEncoderTests
{
    private static readonly DateTime Utc = new(2026, 6, 7, 7, 0, 0, 125, DateTimeKind.Utc);

    [Fact]
    public void Converts_All_Current_Pgns_To_Checksummed_Sentences()
    {
        var encoder = new Nmea0183FrameEncoder();
        var types = CanAsciiFrameEncoderTests.FullMessages()
            .Select(message => Fields(encoder.Encode(message, Utc))[0]).ToArray();
        Assert.Equal(new[]
        {
            "GPZDA", "IIVHW", "IIHDT", "GPGLL", "GPVTG", "IIMWV", "IIMWV",
            "IIDPT", "IIXDR", "IIRSA", "IIROT", "IIMTW",
        }, types);
    }

    [Theory]
    [InlineData(47.5, -122.4, "4730.0000", "N", "12224.0000", "W")]
    [InlineData(-47.5, 122.4, "4730.0000", "S", "12224.0000", "E")]
    [InlineData(89.9999999, -179.9999999, "9000.0000", "N", "18000.0000", "W")]
    public void Gll_Uses_Degree_Minute_Coordinates_And_Log_Utc(double lat, double lon,
        string expectedLat, string ns, string expectedLon, string ew)
    {
        var fields = Fields(new Nmea0183FrameEncoder().Encode(Pgn129025Position.Create(lat, lon), Utc));
        Assert.Equal(new[] { "GPGLL", expectedLat, ns, expectedLon, ew, "070000.125", "A", "A" }, fields);
    }

    [Theory]
    [InlineData(WindReference.Apparent, "R")]
    [InlineData(WindReference.TrueBoatReferenced, "T")]
    public void Mwv_Preserves_Wind_Reference_And_Normalizes_Signed_Angles(WindReference reference, string expected)
    {
        var fields = Fields(new Nmea0183FrameEncoder().Encode(Pgn130306Wind.Create(12, -30, reference), Utc));
        Assert.Equal("IIMWV", fields[0]);
        Assert.Equal("330.00", fields[1]);
        Assert.Equal(expected, fields[2]);
        Assert.InRange(Parse(fields[3]), 11.98, 12.02);
        Assert.Equal(new[] { "N", "A" }, fields[4..]);
    }

    [Fact]
    public void Vhw_And_Vtg_Convert_Speed_Units_Without_Inventing_Magnetic_Heading()
    {
        var encoder = new Nmea0183FrameEncoder();
        var vhw = Fields(encoder.Encode(Pgn128259Speed.Create(5), Utc));
        Assert.Equal(new[] { "IIVHW", "", "T", "", "M", "5.00", "N", "9.25", "K" }, vhw);
        var vtg = Fields(encoder.Encode(Pgn129026CogSog.Create(90, 5), Utc));
        Assert.Equal(new[] { "GPVTG", "90.00", "T", "", "M", "5.00", "N", "9.25", "K", "A" }, vtg);
    }

    [Fact]
    public void Converts_Depth_Rudder_Rate_Of_Turn_And_Sea_Temperature()
    {
        var encoder = new Nmea0183FrameEncoder();
        Assert.Equal(new[] { "IIDPT", "18.25", "0.000" }, Fields(encoder.Encode(Pgn128267Depth.Create(18.25), Utc)));
        var rudder = Fields(encoder.Encode(Pgn127245Rudder.Create(-12.3), Utc));
        Assert.InRange(Parse(rudder[1]), -12.31, -12.29);
        Assert.Equal(new[] { "A", "", "V" }, rudder[2..]);
        var rot = Fields(encoder.Encode(Pgn127251RateOfTurn.Create(-2.5), Utc));
        Assert.Equal("IIROT", rot[0]);
        Assert.InRange(Parse(rot[1]), -150.01, -149.99);
        Assert.Equal("A", rot[2]);
        Assert.Equal(new[] { "IIMTW", "18.70", "C" }, Fields(encoder.Encode(Pgn130316Temperature.Create(18.7), Utc)));
    }

    [Fact]
    public void Xdr_Handles_Partial_Attitude_Without_Filling_In_Unknown_Pitch()
    {
        var fields = Fields(new Nmea0183FrameEncoder().Encode(Pgn127257Attitude.Create(null, -8.4), Utc));
        Assert.Equal(new[] { "IIXDR", "A", "-8.40", "D", "ROLL" }, fields);
    }

    [Fact]
    public void Uses_Invariant_Numbers_And_Gregorian_System_Date()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
            var encoder = new Nmea0183FrameEncoder();
            var fields = Fields(encoder.Encode(Pgn126992SystemTime.Create(Utc), Utc.AddYears(1)));
            Assert.Equal(new[] { "GPZDA", "070000.125", "07", "06", "2026", "00", "00" }, fields);
            Assert.Equal("18.70", Fields(encoder.Encode(Pgn130316Temperature.Create(18.7), Utc))[1]);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Unknown_Depth_Offset_Is_Not_Replaced_With_Zero()
    {
        var message = Pgn128267Depth.Create(18.25);
        message.Data[5] = 0xFF;
        message.Data[6] = 0x7F;
        Assert.Equal("", Fields(new Nmea0183FrameEncoder().Encode(message, Utc))[2]);
    }

    [Fact]
    public void Zda_Rounds_Date_And_Time_Together_Across_Midnight()
    {
        var utc = new DateTime(2026, 6, 7, 23, 59, 59, DateTimeKind.Utc).AddTicks(9999 * 1000);
        var fields = Fields(new Nmea0183FrameEncoder().Encode(Pgn126992SystemTime.Create(utc), utc));
        Assert.Equal(new[] { "GPZDA", "000000.000", "08", "06", "2026", "00", "00" }, fields);
    }

    [Fact]
    public void Rejects_Invalid_Unknown_And_Unavailable_Data()
    {
        var encoder = new Nmea0183FrameEncoder();
        Assert.Throws<InvalidDataException>(() => encoder.Encode(new N2kMessage(2, 128259, 255, [0]), Utc));
        Assert.Throws<InvalidDataException>(() => encoder.Encode(new N2kMessage(2, 128259, 255, Enumerable.Repeat((byte)0xFF, 8).ToArray()), Utc));
        Assert.Throws<InvalidDataException>(() => encoder.Encode(Pgn129025Position.Create(91, 0), Utc));
        Assert.Throws<NotSupportedException>(() => encoder.Encode(new N2kMessage(2, 59904, 255, new byte[8]), Utc));
        Assert.Throws<NotSupportedException>(() => encoder.Encode(Pgn130306Wind.Create(10, 20, WindReference.TrueGroundReferencedToNorth), Utc));
    }

    internal static string[] Fields(byte[] frame)
    {
        Assert.InRange(frame.Length, 7, 82);
        var text = Encoding.ASCII.GetString(frame);
        Assert.StartsWith("$", text);
        Assert.EndsWith("\r\n", text);
        var marker = text.IndexOf('*');
        Assert.Equal(text.Length - 5, marker);
        var body = text[1..marker];
        var checksum = body.Aggregate(0, (value, ch) => value ^ ch);
        Assert.Equal(checksum, int.Parse(text.Substring(marker + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        return body.Split(',');
    }

    private static double Parse(string value) => double.Parse(value, CultureInfo.InvariantCulture);
}
