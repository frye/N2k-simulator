namespace N2kSim.Core.Playback;

/// <summary>Abstraction over time so playback pacing can be unit-tested without sleeping.</summary>
public interface IClock
{
    Task Delay(TimeSpan duration, CancellationToken cancellationToken);
}

/// <summary>Real wall-clock delay backed by <see cref="Task.Delay(TimeSpan, CancellationToken)"/>.</summary>
public sealed class SystemClock : IClock
{
    public Task Delay(TimeSpan duration, CancellationToken cancellationToken)
        => duration <= TimeSpan.Zero ? Task.CompletedTask : Task.Delay(duration, cancellationToken);
}
