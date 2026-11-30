using System.Diagnostics;
using System.Threading.Channels;

namespace N2kSim.Core.Playback;

/// <summary>Thread-safe elapsed-time commands for an interactive playback run.</summary>
public sealed class PlaybackController
{
    private readonly object _sync = new();
    private readonly Channel<PlaybackCommand> _commands = Channel.CreateUnbounded<PlaybackCommand>(
        new UnboundedChannelOptions { SingleReader = true, AllowSynchronousContinuations = false });
    private TimeSpan _position;
    private TimeSpan _duration;
    private long _started;
    private double _speed;

    public TimeSpan Duration { get { lock (_sync) return _duration; } }

    public TimeSpan Position
    {
        get
        {
            lock (_sync)
            {
                if (_speed <= 0)
                    return _position;
                var elapsed = Stopwatch.GetElapsedTime(_started).TotalSeconds * _speed;
                if (elapsed >= (_duration - _position).TotalSeconds)
                    return _duration;
                return _position + TimeSpan.FromSeconds(elapsed);
            }
        }
    }

    public event Action<TimeSpan>? SeekCompleted;

    public void Seek(TimeSpan elapsed) => Enqueue(new(PlaybackCommandKind.Seek, elapsed));
    public void SeekRelative(TimeSpan delta) => Enqueue(new(PlaybackCommandKind.SeekRelative, delta));
    public void Pause() => Enqueue(new(PlaybackCommandKind.Pause));
    public void Resume() => Enqueue(new(PlaybackCommandKind.Resume));

    internal Task<bool> WaitForCommandAsync(CancellationToken token) => _commands.Reader.WaitToReadAsync(token).AsTask();
    internal bool TryRead(out PlaybackCommand command) => _commands.Reader.TryRead(out command);
    internal bool HasCommands => _commands.Reader.TryPeek(out _);

    internal void Initialize(TimeSpan duration)
    {
        lock (_sync) _duration = duration;
        SetPosition(TimeSpan.Zero);
    }

    internal void SetPosition(TimeSpan position, double speed = 0)
    {
        lock (_sync)
        {
            _position = position;
            _started = Stopwatch.GetTimestamp();
            _speed = speed;
        }
    }

    internal void ReportSeek(TimeSpan position) => SeekCompleted?.Invoke(position);

    private void Enqueue(PlaybackCommand command)
    {
        if (!_commands.Writer.TryWrite(command))
            throw new InvalidOperationException("Playback controls are closed.");
    }
}

internal enum PlaybackCommandKind { Seek, SeekRelative, Pause, Resume }
internal readonly record struct PlaybackCommand(PlaybackCommandKind Kind, TimeSpan Value = default);
