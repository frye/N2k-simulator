using N2kSim.Core.Logs;

namespace N2kSim.Tests;

public class ChannelStateTests
{
    private static LogRecord Record(double utcRaw, params (int Channel, double Value)[] values)
    {
        var dict = new Dictionary<int, double> { [0] = utcRaw };
        foreach (var (channel, value) in values)
            dict[channel] = value;
        return new LogRecord(utcRaw, dict);
    }

    [Fact]
    public void Retains_LastKnown_Value_When_Channel_Absent()
    {
        var state = new ChannelState();
        state.Apply(Record(46177.0, (4, -30.0), (5, 12.0)));
        state.Apply(Record(46177.1, (5, 11.0)));   // no TWA this record

        Assert.True(state.TryGet(4, out var twa));
        Assert.Equal(-30.0, twa, 6);               // retained
        Assert.Equal(11.0, state.Get(5));          // updated
    }

    [Fact]
    public void Apply_Overwrites_Prior_Value()
    {
        var state = new ChannelState();
        state.Apply(Record(46177.0, (1, 5.0)));
        state.Apply(Record(46177.1, (1, 6.5)));
        Assert.Equal(6.5, state.Get(1));
    }

    [Fact]
    public void Get_Returns_Null_For_Unknown_Channel()
    {
        var state = new ChannelState();
        Assert.Null(state.Get(42));
        Assert.False(state.TryGet(42, out _));
    }
}
