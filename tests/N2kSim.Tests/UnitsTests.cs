using N2kSim.Core.Pgns;

namespace N2kSim.Tests;

public class UnitsTests
{
    [Fact]
    public void Knot_Is_0_514444_Mps()
    {
        Assert.Equal(0.514444, Units.KnotsToMetersPerSecond(1.0), 9);
    }

    [Fact]
    public void TwelveKnots_Converts()
    {
        Assert.Equal(6.173328, Units.KnotsToMetersPerSecond(12.0), 6);
    }

    [Fact]
    public void Degrees_To_Radians()
    {
        Assert.Equal(Math.PI, Units.DegreesToRadians(180.0), 9);
    }

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(90.0, 1.5707963267948966)]
    [InlineData(-30.0, 5.759586531581287)]     // wraps to 330°
    [InlineData(-90.0, 4.71238898038469)]      // wraps to 270°
    public void Signed_WindAngle_Wraps_Into_Zero_To_TwoPi(double signedDegrees, double expectedRadians)
    {
        var actual = Units.WindAngleToRadians(signedDegrees);
        Assert.InRange(actual, 0.0, 2.0 * Math.PI);
        Assert.Equal(expectedRadians, actual, 6);
    }
}
