using N2kSim.Core.Logs;
using N2kSim.Core.Pgns;
using N2kSim.Core.Playback;
using N2kSim.Core.Transport;

namespace N2kSim.Tests;

public class PlaybackExtraTests
{
    private const double Sec = 1.0 / 86400.0;

    private static LogRecord R(double u, double bsp) =>
        new(u, new Dictionary<int, double> { [0] = u, [1] = bsp });

    [Fact]
    public async Task PreRoll_Skips_Emit_Before_Start_But_Builds_State()
    {
        var u1 = 46177.0; var u2 = u1 + Sec; var u3 = u2 + Sec;
        var records = new[] { R(u1, 5), R(u2, 4), R(u3, 3) };
        var transport = new FakeTransport();
        var clock = new FakeClock();
        var options = new PlaybackOptions { StartUtc = records[1].Utc };
        var engine = new PlaybackEngine(transport, clock, options);

        await engine.RunAsync(records);

        // Only records 2 and 3 emit; one delay (between them), none before the first emitted.
        Assert.Equal(2, transport.Frames.Count);
        Assert.Single(clock.Delays);
    }

    [Fact]
    public void Ascii_Encoder_Produces_Text_Line()
    {
        var msg = Pgn128259Speed.Create(5.0);
        var bytes = new AsciiFrameEncoder().Encode(msg);
        var text = System.Text.Encoding.ASCII.GetString(bytes);
        Assert.StartsWith("A", text);
        Assert.EndsWith("\r\n", text);
        Assert.Contains("1F503", text);  // 128259 in hex
    }
}
