using N2kSim.Core.Logs;
using N2kSim.Core.Pgns;
using N2kSim.Core.Playback;
using N2kSim.Core.Transport;
using System.Threading.Channels;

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

    [Fact]
    public async Task Additional_Output_Uses_Its_Own_Encoder_And_Respects_PreRoll_And_Priority()
    {
        var records = new[] { R(46177, 5), R(46177 + Sec, 4), R(46177 + 2 * Sec, 3) };
        var primary = new FakeTransport();
        var network = new FakeTransport();
        var clock = new FakeClock();
        var options = new PlaybackOptions { StartUtc = records[1].Utc, IncludeSystemTime = true, PriorityOverride = 2 };
        var engine = new PlaybackEngine(primary, clock, options, additionalOutputs:
            [new PlaybackOutput(network, new CanAsciiFrameEncoder())]);
        await engine.RunAsync(records);

        Assert.Equal(4, primary.Frames.Count);
        Assert.Equal(primary.Frames.Count, network.Frames.Count);
        Assert.Single(clock.Delays);
        for (var i = 0; i < network.Frames.Count; i++)
        {
            var message = CanAsciiFrameEncoderTests.Decode(network.Frames[i]);
            Assert.Equal(2, message.Priority);
            Assert.Equal(new BstFrameEncoder().Encode(message), primary.Frames[i]);
        }
        Assert.False(primary.IsOpen);
        Assert.False(network.IsOpen);
    }

    [Fact]
    public async Task Failed_Additional_Open_Closes_All_Attempted_Outputs()
    {
        var primary = new FakeTransport();
        using var failure = new FailingTransport();
        var engine = new PlaybackEngine(primary, new FakeClock(), additionalOutputs:
            [new PlaybackOutput(failure, new CanAsciiFrameEncoder())]);
        await Assert.ThrowsAsync<IOException>(() => engine.RunAsync([R(46177, 5)]));
        Assert.False(primary.IsOpen);
        Assert.True(failure.Closed);
        Assert.Empty(primary.Frames);
    }

    [Fact]
    public async Task Loop_And_Cancellation_Keep_Outputs_In_Sync()
    {
        var primary = new FakeTransport();
        var network = new FakeTransport();
        using var cancel = new CancellationTokenSource();
        var engine = new PlaybackEngine(primary, new FakeClock(), new PlaybackOptions { Loop = true },
            additionalOutputs: [new PlaybackOutput(network, new CanAsciiFrameEncoder())]);
        engine.MessageSent += _ =>
        {
            if (primary.Frames.Count == 3) cancel.Cancel();
        };
        await engine.RunAsync([R(46177, 5)], cancel.Token);
        Assert.Equal(3, primary.Frames.Count);
        Assert.Equal(3, network.Frames.Count);
        foreach (var frame in network.Frames)
            Assert.Equal(primary.Frames[0], new BstFrameEncoder().Encode(CanAsciiFrameEncoderTests.Decode(frame)));
        Assert.False(primary.IsOpen);
        Assert.False(network.IsOpen);
    }

    [Fact]
    public async Task Cancelled_Tcp_Wait_Does_Not_Emit_Or_Leave_Primary_Open()
    {
        var primary = new FakeTransport();
        using var network = new TcpBroadcastTransport(System.Net.IPAddress.Loopback, 0, _ => { }, waitForClient: true);
        using var cancel = new CancellationTokenSource();
        var engine = new PlaybackEngine(primary, new FakeClock(), additionalOutputs:
            [new PlaybackOutput(network, new CanAsciiFrameEncoder())]);
        var playback = engine.RunAsync([R(46177, 5)], cancel.Token);
        Assert.True(primary.IsOpen);
        Assert.Empty(primary.Frames);
        Assert.False(playback.IsCompleted);
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => playback);
        Assert.False(primary.IsOpen);
        Assert.Equal(0, network.ConnectedClients);
        Assert.Throws<InvalidOperationException>(() => network.Write([1]));
    }

    [Fact]
    public async Task Nmea0183_Uses_Record_Utc_And_Does_Not_Change_Gateway_Frames()
    {
        var primary = new FakeTransport();
        var network = new FakeTransport();
        var utc = new DateTime(2026, 6, 7, 7, 0, 0, DateTimeKind.Utc);
        var record = new LogRecord(utc.ToOADate(), new Dictionary<int, double>
        {
            [0] = utc.ToOADate(), [48] = 47.5, [49] = -122.4,
        });
        var engine = new PlaybackEngine(primary, new FakeClock(), additionalOutputs:
            [new PlaybackOutput(network, new Nmea0183FrameEncoder())]);
        await engine.RunAsync([record]);
        Assert.Equal("070000.000", Nmea0183FrameEncoderTests.Fields(Assert.Single(network.Frames))[5]);
        Assert.Equal(new BstFrameEncoder().Encode(Pgn129025Position.Create(47.5, -122.4)), Assert.Single(primary.Frames));
    }

    [Fact]
    public async Task Seeking_Interrupts_Delays_Rebuilds_Sparse_State_And_Updates_All_Outputs()
    {
        var records = new[]
        {
            new LogRecord(46177, new Dictionary<int, double>
                { [0] = 46177, [1] = 1, [4] = 10, [5] = 5, [48] = 47, [49] = -122 }),
            new LogRecord(46177 + 10 * Sec, new Dictionary<int, double> { [4] = 20, [49] = -123 }),
            new LogRecord(46177 + 20 * Sec, new Dictionary<int, double> { [1] = 2, [4] = 30 }),
            R(46177 + 100 * Sec, 3),
        };
        var primary = new FakeTransport();
        var n2k = new FakeTransport();
        var nmea = new FakeTransport();
        var controller = new PlaybackController();
        var seeks = Channel.CreateUnbounded<TimeSpan>();
        controller.SeekCompleted += position => seeks.Writer.TryWrite(position);
        var clock = new GateClock();
        using var cancel = new CancellationTokenSource();
        var engine = new PlaybackEngine(primary, clock, additionalOutputs:
            [new(n2k, new CanAsciiFrameEncoder()), new(nmea, new Nmea0183FrameEncoder())], controller: controller);
        var playback = engine.RunAsync(records, cancel.Token);
        try
        {
            Assert.Equal(records[1].Utc - records[0].Utc, await clock.NextDelay());
            controller.Seek(TimeSpan.FromSeconds(15));
            Assert.Equal(TimeSpan.FromSeconds(15), await seeks.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(records[2].Utc - records[0].Utc - TimeSpan.FromSeconds(15), await clock.NextDelay());
            Assert.Equal(Pgn130306Wind.Create(5, 20, WindReference.TrueBoatReferenced).Data,
                CanAsciiFrameEncoderTests.Decode(n2k.Frames[^1]).Data);
            var gll = nmea.Frames.Select(Nmea0183FrameEncoderTests.Fields).Last(fields => fields[0] == "GPGLL");
            Assert.Equal("000015.000", gll[5]);

            controller.Seek(TimeSpan.FromSeconds(5));
            Assert.Equal(TimeSpan.FromSeconds(5), await seeks.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(records[1].Utc - records[0].Utc - TimeSpan.FromSeconds(5), await clock.NextDelay());
            Assert.Equal(Pgn130306Wind.Create(5, 10, WindReference.TrueBoatReferenced).Data,
                CanAsciiFrameEncoderTests.Decode(n2k.Frames[^1]).Data);
            Assert.Equal(Pgn129025Position.Create(47, -122).Data,
                CanAsciiFrameEncoderTests.Decode(n2k.Frames[^2]).Data);
            Assert.Equal(primary.Frames.Count, n2k.Frames.Count);
            Assert.Equal(primary.Frames.Count, nmea.Frames.Count);
            for (var i = 0; i < n2k.Frames.Count; i++)
                Assert.Equal(primary.Frames[i], new BstFrameEncoder().Encode(CanAsciiFrameEncoderTests.Decode(n2k.Frames[i])));
            Assert.True(primary.IsOpen && n2k.IsOpen && nmea.IsOpen);
        }
        finally
        {
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => playback);
        }
        Assert.False(primary.IsOpen || n2k.IsOpen || nmea.IsOpen);
    }

    [Fact]
    public async Task Interactive_Initial_Start_Preserves_PreRoll_And_Pacing()
    {
        var records = new[] { R(46177, 5), R(46177 + 10 * Sec, 4), R(46177 + 20 * Sec, 3) };
        var options = new PlaybackOptions { StartUtc = records[1].Utc };
        var streaming = new FakeTransport();
        var streamingClock = new FakeClock();
        await new PlaybackEngine(streaming, streamingClock, options).RunAsync(records);
        var interactive = new FakeTransport();
        var interactiveClock = new FakeClock();
        var controller = new PlaybackController();
        await new PlaybackEngine(interactive, interactiveClock, options, controller: controller).RunAsync(records);
        Assert.Equal(streaming.Frames, interactive.Frames);
        Assert.Equal(streamingClock.Delays, interactiveClock.Delays);
        Assert.Equal(records[^1].Utc - records[0].Utc, controller.Position);
    }

    [Fact]
    public async Task Seeks_Clamp_To_Recording_Bounds_And_End_Completes_Playback()
    {
        var controller = new PlaybackController();
        var positions = new List<TimeSpan>();
        controller.Seek(TimeSpan.FromSeconds(-100));
        controller.SeekCompleted += position =>
        {
            positions.Add(position);
            if (positions.Count == 1)
                controller.Seek(TimeSpan.FromDays(1));
        };
        var transport = new FakeTransport();
        var records = new[] { R(46177, 1), R(46177 + 10 * Sec, 2) };
        await new PlaybackEngine(transport, new FakeClock(), controller: controller).RunAsync(records);
        Assert.Equal(new[] { TimeSpan.Zero, records[^1].Utc - records[0].Utc }, positions);
        Assert.Equal(2, transport.Frames.Count);
        Assert.Equal(new BstFrameEncoder().Encode(Pgn128259Speed.Create(2)), transport.Frames[^1]);
        Assert.False(transport.IsOpen);
    }

    [Fact]
    public async Task Paused_Seek_Does_Not_Advance_Until_Resumed_And_Speed_Scales_Only_Waiting()
    {
        var controller = new PlaybackController();
        var seeks = Channel.CreateUnbounded<TimeSpan>();
        controller.SeekCompleted += position => seeks.Writer.TryWrite(position);
        controller.Pause();
        var clock = new GateClock();
        using var cancel = new CancellationTokenSource();
        var engine = new PlaybackEngine(new FakeTransport(), clock,
            new PlaybackOptions { SpeedFactor = 2 }, controller: controller);
        var playback = engine.RunAsync([R(46177, 1), R(46177 + 100 * Sec, 2)], cancel.Token);
        try
        {
            controller.SeekRelative(TimeSpan.FromSeconds(60));
            Assert.Equal(TimeSpan.FromSeconds(60), await seeks.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(TimeSpan.FromSeconds(60), controller.Position);
            var nextDelay = clock.NextDelay();
            Assert.False(nextDelay.IsCompleted);
            controller.Resume();
            Assert.Equal(TimeSpan.FromSeconds(20), await nextDelay);
        }
        finally
        {
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => playback);
        }
    }

    [Fact]
    public async Task Relative_Seek_Uses_Elapsed_Playback_Time_Inside_A_Long_Record_Gap()
    {
        var controller = new PlaybackController();
        var seeked = new TaskCompletionSource<TimeSpan>(TaskCreationOptions.RunContinuationsAsynchronously);
        controller.SeekCompleted += position => seeked.TrySetResult(position);
        var clock = new GateClock();
        using var cancel = new CancellationTokenSource();
        var engine = new PlaybackEngine(new FakeTransport(), clock,
            new PlaybackOptions { SpeedFactor = 10 }, controller: controller);
        var playback = engine.RunAsync([R(46177, 1), R(46177 + 100 * Sec, 2)], cancel.Token);
        try
        {
            await clock.NextDelay();
            await Task.Delay(100);
            controller.SeekRelative(TimeSpan.FromSeconds(5));
            var position = await seeked.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(position.TotalSeconds >= 5.5, $"Seek ignored progress within the gap: {position}.");
            await clock.NextDelay();
        }
        finally
        {
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => playback);
        }
    }

    private sealed class GateClock : IClock
    {
        private readonly Channel<TimeSpan> _delays = Channel.CreateUnbounded<TimeSpan>();

        public Task Delay(TimeSpan duration, CancellationToken cancellationToken)
        {
            _delays.Writer.TryWrite(duration);
            return Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }

        public Task<TimeSpan> NextDelay() =>
            _delays.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
    }

    private sealed class FailingTransport : ITransport
    {
        public bool Closed { get; private set; }
        public void Open() => throw new IOException("Test open failure");
        public void Write(ReadOnlySpan<byte> bytes) => throw new InvalidOperationException();
        public void Close() => Closed = true;
        public void Dispose() => Close();
    }
}
