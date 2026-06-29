using N2kSim.Core.Pgns;

namespace N2kSim.Tests;

public class PgnExtraTests
{
    [Fact]
    public void Heading_Encodes_True_Reference_And_NA_Dev_Var()
    {
        var d = Pgn127250Heading.PackData(90.0, sid: 0xFF);
        Assert.Equal(8, d.Length);
        Assert.Equal((byte)0xFC, d[7]);            // reference true + reserved
        Assert.Equal(new byte[] { 0xFF, 0x7F }, d[3..5]); // deviation N/A
        Assert.Equal(new byte[] { 0xFF, 0x7F }, d[5..7]); // variation N/A
        var raw = d[1] | (d[2] << 8);
        Assert.Equal(15708, raw);                  // 90deg -> 1.5708 rad / 0.0001
    }

    [Fact]
    public void Depth_Encodes_U32_Centimetres()
    {
        var d = Pgn128267Depth.PackData(10.0);
        Assert.Equal(8, d.Length);
        var depth = d[1] | d[2] << 8 | d[3] << 16 | d[4] << 24;
        Assert.Equal(1000, depth);                 // 10.00 m / 0.01
        Assert.Equal((byte)0xFF, d[7]);            // range N/A
    }

    [Fact]
    public void Position_Encodes_Lat_Lon_1e7()
    {
        var d = Pgn129025Position.PackData(47.5, -122.4);
        Assert.Equal(8, d.Length);
        Assert.Equal(475000000, BitConverter.ToInt32(d, 0));
        Assert.Equal(-1224000000, BitConverter.ToInt32(d, 4));
    }

    [Fact]
    public void CogSog_Encodes_Rad_And_Ms()
    {
        var d = Pgn129026CogSog.PackData(90.0, 5.0, sid: 0xFF);
        Assert.Equal((byte)0xFC, d[1]);            // cog reference true
        Assert.Equal(15708, d[2] | d[3] << 8);     // 90deg
        Assert.Equal(257, d[4] | d[5] << 8);       // 5kn -> 2.572 m/s / 0.01
    }

    [Fact]
    public void Attitude_Has_NA_Yaw_Signed_Pitch_Roll()
    {
        var d = Pgn127257Attitude.PackData(5.0, -10.0);
        Assert.Equal(7, d.Length);
        Assert.Equal(new byte[] { 0xFF, 0x7F }, d[1..3]);   // yaw N/A
        Assert.Equal(873, (short)(d[3] | d[4] << 8));        // +5 deg
        Assert.Equal(-1745, (short)(d[5] | d[6] << 8));      // -10 deg
    }

    [Fact]
    public void Attitude_Encodes_Missing_Axis_As_NA()
    {
        var d = Pgn127257Attitude.PackData(null, -10.0);
        Assert.Equal(0x7FFF, (short)(d[3] | d[4] << 8));     // pitch N/A
        Assert.Equal(-1745, (short)(d[5] | d[6] << 8));      // roll = -10 deg
    }

    [Fact]
    public void Rudder_Encodes_Signed_Position()
    {
        var d = Pgn127245Rudder.PackData(-5.0);
        Assert.Equal(8, d.Length);
        Assert.Equal(-873, (short)(d[4] | d[5] << 8));
    }

    [Fact]
    public void RateOfTurn_Encodes_Signed_I32()
    {
        var d = Pgn127251RateOfTurn.PackData(6.0);
        Assert.Equal(8, d.Length);
        var expected = (int)Math.Round(Units.DegPerSecToRadPerSec(6.0) / 3.125e-8, MidpointRounding.AwayFromZero);
        Assert.Equal(expected, BitConverter.ToInt32(d, 1));
    }

    [Fact]
    public void Temperature_Encodes_Kelvin_U24()
    {
        var d = Pgn130316Temperature.PackData(20.0);
        var t = d[3] | d[4] << 8 | d[5] << 16;
        Assert.Equal(293150, t);                   // 20C -> 293.15K / 0.001
        Assert.Equal((byte)0x00, d[2]);            // sea temperature source
    }

    [Fact]
    public void SystemTime_Encodes_Date_And_TimeOfDay()
    {
        var utc = new DateTime(2026, 6, 12, 0, 58, 0, DateTimeKind.Utc);
        var d = Pgn126992SystemTime.PackData(utc);
        var days = d[2] | d[3] << 8;
        var time = BitConverter.ToUInt32(d, 4);
        Assert.Equal((utc.Date - new DateTime(1970, 1, 1)).Days, days);
        Assert.Equal((uint)(58 * 60 / 0.0001), time);
    }
}
