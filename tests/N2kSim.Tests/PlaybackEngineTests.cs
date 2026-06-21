using N2kSim.Core.Logs;
using N2kSim.Core.Pgns;
using N2kSim.Core.Playback;
using N2kSim.Core.Transport;

namespace N2kSim.Tests;

public class PlaybackEngineTests
{
    private const double OneSecondInOleDays = 1.0 / 86400.0;

    private static LogRecord Record(double utcRaw, params (int Channel, double Value)[] values)
    {
        var dict = new Dictionary<int, double> { [0] = utcRaw };
        foreach (var (channel, value) in values)
            dict[channel] = value;
        return new LogRecord(utcRaw, dict);
    }

    private static byte[] ExpectedSpeedFrame(double bspKnots) =>
        BstFramer.Frame(BstFramer.N2kMsgSend, Pgn128259Speed.Create(bspKnots).ToActisenseSendPayload());

    private static byte[] ExpectedWindFrame(double twsKnots, double twaDeg) =>
        BstFramer.Frame(BstFramer.N2kMsgSend,
            Pgn130306Wind.Create(twsKnots, twaDeg, WindReference.TrueBoatReferenced).ToActisenseSendPayload());

    [Fact]
    public async Task Emits_Speed_And_Wind_Per_Record_Using_Sparse_State()
    {
        double u1 = 46177.0;
        double u2 = u1 + OneSecondInOleDays;
        double u3 = u2 + OneSecondInOleDays;

        var records = new[]
        {
            Record(u1, (1, 5.00), (4, -30.0), (5, 12.00)),   // BSP + TWA + TWS
            Record(u2, (1, 4.00), (5, 11.00)),               // BSP + TWS (TWA retained)
            Record(u3, (147, 1.0), (148, 2.0)),              // derived only -> nothing
        };

        var transport = new FakeTransport();
        var clock = new FakeClock();
        var engine = new PlaybackEngine(transport, clock);

        await engine.RunAsync(records);

        Assert.Equal(4, transport.Frames.Count);
        Assert.Equal(ExpectedSpeedFrame(5.00), transport.Frames[0]);
        Assert.Equal(ExpectedWindFrame(12.00, -30.0), transport.Frames[1]);
        Assert.Equal(ExpectedSpeedFrame(4.00), transport.Frames[2]);
        Assert.Equal(ExpectedWindFrame(11.00, -30.0), transport.Frames[3]); // TWA retained
    }

    [Fact]
    public async Task Paces_From_Utc_Deltas()
    {
        double u1 = 46177.0;
        double u2 = u1 + OneSecondInOleDays;
        double u3 = u2 + OneSecondInOleDays;

        var records = new[]
        {
            Record(u1, (1, 5.00)),
            Record(u2, (1, 4.00)),
            Record(u3, (1, 3.00)),
        };

        var clock = new FakeClock();
        var engine = new PlaybackEngine(new FakeTransport(), clock);
        await engine.RunAsync(records);

        // No delay before the first record; one delay per subsequent record.
        Assert.Equal(2, clock.Delays.Count);
        Assert.InRange(clock.Delays[0].TotalSeconds, 0.99, 1.01);
        Assert.InRange(clock.Delays[1].TotalSeconds, 0.99, 1.01);
    }

    [Fact]
    public async Task Skips_Wind_Until_Both_Twa_And_Tws_Known()
    {
        double u1 = 46177.0;
        double u2 = u1 + OneSecondInOleDays;

        var records = new[]
        {
            Record(u1, (5, 12.00)),            // TWS only, no TWA yet -> no wind frame
            Record(u2, (4, -30.0), (5, 11.0)), // now both -> wind frame
        };

        var transport = new FakeTransport();
        var engine = new PlaybackEngine(transport, new FakeClock());
        await engine.RunAsync(records);

        Assert.Single(transport.Frames);
        Assert.Equal(ExpectedWindFrame(11.0, -30.0), transport.Frames[0]);
    }
}
