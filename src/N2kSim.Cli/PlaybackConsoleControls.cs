using System.Globalization;
using System.Text;
using N2kSim.Core.Logs;
using N2kSim.Core.Playback;

namespace N2kSim.Cli;

public sealed class PlaybackConsoleControls(PlaybackController controller, TextWriter output)
{
    private readonly object _sync = new();
    private readonly StringBuilder _input = new();
    private bool _editing;

    public async Task RunAsync(PlaybackEngine engine, IEnumerable<LogRecord> records, CancellationToken token)
    {
        output.WriteLine("Playback keys: Right +5s, Down +60s, Left -5s, Up -60s; T seeks to elapsed time; Ctrl+C stops.");
        controller.SeekCompleted += ReportSeek;
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(token);
        try
        {
            var keys = ReadKeysAsync(shutdown.Token);
            var playback = engine.RunAsync(records, shutdown.Token);
            await Task.WhenAny(playback, keys).ConfigureAwait(false);
            shutdown.Cancel();
            await Task.WhenAll(playback, keys).ConfigureAwait(false);
        }
        finally
        {
            controller.SeekCompleted -= ReportSeek;
            if (_editing)
                output.WriteLine();
        }
    }

    public void HandleKey(ConsoleKeyInfo key)
    {
        lock (_sync)
        {
            if (_editing)
            {
                switch (key.Key)
                {
                    case ConsoleKey.Enter:
                        output.WriteLine();
                        if (!TryParseElapsed(_input.ToString(), out var elapsed))
                        {
                            output.WriteLine("error: enter a non-negative elapsed time as HH:MM:SS, MM:SS or seconds.");
                            BeginInput();
                            return;
                        }
                        _editing = false;
                        controller.Seek(elapsed);
                        controller.Resume();
                        return;
                    case ConsoleKey.Escape:
                        output.WriteLine();
                        _editing = false;
                        controller.Resume();
                        return;
                    case ConsoleKey.Backspace:
                        if (_input.Length > 0)
                        {
                            _input.Length--;
                            output.Write("\b \b");
                        }
                        return;
                    default:
                        if (!char.IsControl(key.KeyChar))
                        {
                            _input.Append(key.KeyChar);
                            output.Write(key.KeyChar);
                        }
                        return;
                }
            }

            switch (key.Key)
            {
                case ConsoleKey.RightArrow: controller.SeekRelative(TimeSpan.FromSeconds(5)); break;
                case ConsoleKey.DownArrow: controller.SeekRelative(TimeSpan.FromSeconds(60)); break;
                case ConsoleKey.LeftArrow: controller.SeekRelative(TimeSpan.FromSeconds(-5)); break;
                case ConsoleKey.UpArrow: controller.SeekRelative(TimeSpan.FromSeconds(-60)); break;
                case ConsoleKey.T:
                    controller.Pause();
                    BeginInput();
                    break;
            }
        }
    }

    public static bool TryParseElapsed(string text, out TimeSpan elapsed)
    {
        elapsed = default;
        var parts = text.Trim().Split(':');
        decimal seconds;
        if (parts.Length == 1)
        {
            if (!decimal.TryParse(parts[0], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out seconds))
                return false;
        }
        else if (parts.Length is 2 or 3)
        {
            if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var leading) ||
                !decimal.TryParse(parts[^1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var trailing) ||
                trailing is < 0 or >= 60)
                return false;
            var minutes = 0;
            if (parts.Length == 3 &&
                (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out minutes) || minutes >= 60))
                return false;
            seconds = parts.Length == 2 ? leading * 60m + trailing : leading * 3600m + minutes * 60m + trailing;
        }
        else
            return false;
        if (seconds < 0 || seconds > TimeSpan.MaxValue.Ticks / (decimal)TimeSpan.TicksPerSecond)
            return false;
        elapsed = TimeSpan.FromTicks((long)(seconds * TimeSpan.TicksPerSecond));
        return true;
    }

    public static string FormatElapsed(TimeSpan elapsed)
    {
        // OLE timestamps can fall a fraction of a millisecond below an exact second.
        var seconds = (long)(Math.Round(elapsed.TotalMilliseconds) / 1000);
        return $"{seconds / 3600:00}:{seconds / 60 % 60:00}:{seconds % 60:00}";
    }

    private void BeginInput()
    {
        _editing = true;
        _input.Clear();
        output.Write("Seek elapsed from recording start (HH:MM:SS or seconds; Enter applies, Esc cancels): ");
    }

    private void ReportSeek(TimeSpan elapsed)
    {
        lock (_sync)
            output.WriteLine($"Playback elapsed {FormatElapsed(elapsed)} / {FormatElapsed(controller.Duration)}.");
    }

    private async Task ReadKeysAsync(CancellationToken token)
    {
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (Console.KeyAvailable)
                    HandleKey(Console.ReadKey(intercept: true));
                else
                    await Task.Delay(25, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
    }
}
