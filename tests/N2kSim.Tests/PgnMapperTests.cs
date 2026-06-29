using N2kSim.Core.Logs;
using N2kSim.Core.Pgns;

namespace N2kSim.Tests;

public class PgnMapperTests
{
    private static LogRecord Rec(params (int ch, double v)[] vals)
    {
        var d = new Dictionary<int, double> { [0] = 46177.0 };
        foreach (var (ch, v) in vals) d[ch] = v;
        return new LogRecord(46177.0, d);
    }

    [Fact]
    public void Maps_Full_Record_To_Ordered_Pgn_Set()
    {
        var rec = Rec((1, 5), (2, 30), (3, 14), (4, -30), (5, 12), (13, 90), (15, 18),
                      (17, 25), (18, -10), (19, 5), (20, 3), (32, 6), (48, 47.5), (49, -122.4), (50, 90), (51, 5));
        var state = new ChannelState();
        state.Apply(rec);

        var pgns = PgnMapper.Map(rec, state).Select(m => m.Pgn).ToArray();

        Assert.Equal(new[] { 128259, 127250, 129025, 129026, 130306, 130306, 128267, 127257, 127245, 127251, 130316 }, pgns);
    }

    [Fact]
    public void Emits_Apparent_And_True_Wind_With_Distinct_References()
    {
        var rec = Rec((2, 30), (3, 14), (4, -30), (5, 12));
        var state = new ChannelState();
        state.Apply(rec);
        var wind = PgnMapper.Map(rec, state).Where(m => m.Pgn == 130306).ToArray();
        Assert.Equal(2, wind.Length);
        Assert.Equal((byte)WindReference.Apparent, (byte)(wind[0].Data[5] & 0x07));
        Assert.Equal((byte)WindReference.TrueBoatReferenced, (byte)(wind[1].Data[5] & 0x07));
    }

    [Fact]
    public void Skips_Derived_Only_Record()
    {
        var rec = Rec((147, 1), (148, 2), (272, 3), (373, 4));
        var state = new ChannelState();
        state.Apply(rec);
        Assert.Empty(PgnMapper.Map(rec, state));
    }

    [Fact]
    public void System_Time_Is_Opt_In()
    {
        var rec = Rec((1, 5));
        var state = new ChannelState();
        state.Apply(rec);
        Assert.DoesNotContain(PgnMapper.Map(rec, state), m => m.Pgn == 126992);
        Assert.Contains(PgnMapper.Map(rec, state, includeSystemTime: true), m => m.Pgn == 126992);
    }
}
