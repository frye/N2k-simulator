using N2kSim.Core.Logs;

namespace N2kSim.Tests;

public class OleDateTests
{
    [Fact]
    public void Epoch_Is_1899_12_30()
    {
        var dt = OleDate.ToUtc(0.0);
        Assert.Equal(new DateTime(1899, 12, 30, 0, 0, 0, DateTimeKind.Utc), dt);
        Assert.Equal(DateTimeKind.Utc, dt.Kind);
    }

    [Fact]
    public void TwoDays_Is_1900_01_01()
    {
        Assert.Equal(new DateTime(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc), OleDate.ToUtc(2.0));
    }

    [Fact]
    public void SpecExample_Converts_To_Expected_Instant()
    {
        // 46177.291671 -> 2026-06-04 07:00:00.37 UTC (spec §5)
        var dt = OleDate.ToUtc(46177.291671);
        Assert.Equal(2026, dt.Year);
        Assert.Equal(6, dt.Month);
        Assert.Equal(4, dt.Day);
        Assert.Equal(7, dt.Hour);
        Assert.Equal(0, dt.Minute);

        var fractionalSeconds = (dt - new DateTime(2026, 6, 4, 7, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        Assert.InRange(fractionalSeconds, 0.36, 0.39);
    }

    [Fact]
    public void RoundTrips_Through_FromUtc()
    {
        const double ole = 46177.291671;
        var back = OleDate.FromUtc(OleDate.ToUtc(ole));
        Assert.InRange(Math.Abs(back - ole), 0.0, 1e-7);
    }
}
