using System.Threading.Channels;
using N2kSim.Cli;
using N2kSim.Core.Logs;
using N2kSim.Core.Playback;

namespace N2kSim.Tests;

public class PlaybackConsoleControlsTests
{
    [Theory]
    [InlineData(ConsoleKey.RightArrow, 105)]
    [InlineData(ConsoleKey.DownArrow, 160)]
    [InlineData(ConsoleKey.LeftArrow, 95)]
    [InlineData(ConsoleKey.UpArrow, 40)]
    public async Task Arrow_Keys_Seek_By_Recording_Seconds(ConsoleKey key, int expectedSeconds)
    {
        var controller = new PlaybackController();
        controller.Pause();
        var ui = new PlaybackConsoleControls(controller, new StringWriter());
        ui.HandleKey(new ConsoleKeyInfo('\0', key, false, false, false));
        var reached = new TaskCompletionSource<TimeSpan>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancel = new CancellationTokenSource();
        controller.SeekCompleted += position => { reached.TrySetResult(position); cancel.Cancel(); };
        var records = Records();
        var engine = new PlaybackEngine(new FakeTransport(), new FakeClock(),
            new PlaybackOptions { StartUtc = records[1].Utc, SpeedFactor = 3 }, controller: controller);
        var playback = engine.RunAsync(records, cancel.Token);
        var initial = records[1].Utc - records[0].Utc;
        var expected = initial + TimeSpan.FromSeconds(expectedSeconds - 100);
        Assert.Equal(expected, await reached.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => playback);
    }

    [Fact]
    public async Task T_Input_Validates_Edits_Seeks_From_Recording_Origin_And_Escape_Resumes()
    {
        var controller = new PlaybackController();
        var output = new StringWriter();
        var ui = new PlaybackConsoleControls(controller, output);
        var seeks = Channel.CreateUnbounded<TimeSpan>();
        controller.SeekCompleted += position => seeks.Writer.TryWrite(position);
        var records = Records();
        var clock = new InputClock();
        using var cancel = new CancellationTokenSource();
        ui.HandleKey(Key(ConsoleKey.T, 't'));
        var engine = new PlaybackEngine(new FakeTransport(), clock,
            new PlaybackOptions { StartUtc = records[1].Utc }, controller: controller);
        var playback = engine.RunAsync(records, cancel.Token);
        try
        {
            Type(ui, "invalid");
            ui.HandleKey(Key(ConsoleKey.Enter, '\r'));
            Assert.Contains("error:", output.ToString());
            Assert.False(clock.Delayed.Task.IsCompleted);
            Type(ui, "00:00:159");
            ui.HandleKey(Key(ConsoleKey.Backspace, '\b'));
            ui.HandleKey(Key(ConsoleKey.Enter, '\r'));
            Assert.Equal(TimeSpan.FromSeconds(15), await seeks.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
            await clock.Delayed.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.InRange(controller.Position.TotalSeconds, 15, 17);

            ui.HandleKey(Key(ConsoleKey.T, 'T'));
            Type(ui, "00:03:00");
            ui.HandleKey(Key(ConsoleKey.Escape, '\u001b'));
            controller.SeekRelative(TimeSpan.Zero);
            var afterCancel = await seeks.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.InRange(afterCancel.TotalSeconds, 15, 18);
            Assert.Contains("Esc cancels", output.ToString());
        }
        finally
        {
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => playback);
        }
    }

    [Theory]
    [InlineData("90", 90)]
    [InlineData("1:30", 90)]
    [InlineData("01:02:03", 3723)]
    [InlineData("25:00:00", 90000)]
    [InlineData("0.5", 0.5)]
    [InlineData(" 00:00:05.25 ", 5.25)]
    public void Parses_Elapsed_Not_Wall_Clock_Time(string text, double seconds)
    {
        Assert.True(PlaybackConsoleControls.TryParseElapsed(text, out var elapsed));
        Assert.Equal(TimeSpan.FromSeconds(seconds), elapsed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("-1")]
    [InlineData("-01:00:00")]
    [InlineData("1:60")]
    [InlineData("1:60:00")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("999999999999999999999999")]
    [InlineData("01:02:03:04")]
    public void Rejects_Invalid_Elapsed_Input(string text)
    {
        Assert.False(PlaybackConsoleControls.TryParseElapsed(text, out _));
    }

    private static LogRecord[] Records() => [Record(0), Record(100), Record(200)];

    private static LogRecord Record(int seconds)
    {
        var raw = 46177 + seconds / 86400.0;
        return new LogRecord(raw, new Dictionary<int, double> { [0] = raw, [1] = 5 });
    }

    private static ConsoleKeyInfo Key(ConsoleKey key, char character) => new(character, key, false, false, false);

    private static void Type(PlaybackConsoleControls ui, string text)
    {
        foreach (var character in text)
            ui.HandleKey(Key(ConsoleKey.NoName, character));
    }

    private sealed class InputClock : IClock
    {
        public TaskCompletionSource Delayed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task Delay(TimeSpan duration, CancellationToken cancellationToken)
        {
            Delayed.TrySetResult();
            return Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }
    }
}
