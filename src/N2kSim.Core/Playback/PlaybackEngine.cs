using N2kSim.Core.Logs;
using N2kSim.Core.Pgns;
using N2kSim.Core.Transport;

namespace N2kSim.Core.Playback;

/// <summary>
/// Drives playback: streams log records, maintains sparse channel state, paces from the
/// channel-0 (<c>Utc</c>) deltas, and emits the mapped NMEA 2000 PGNs as BST frames through an
/// <see cref="ISerialTransport"/>. Records before <see cref="PlaybackOptions.StartUtc"/> are
/// pre-rolled into state without sleeping or emitting. Contains no console/UI coupling so a GUI
/// can reuse it.
/// </summary>
public sealed class PlaybackEngine
{
    private readonly ISerialTransport _transport;
    private readonly IClock _clock;
    private readonly PlaybackOptions _options;
    private readonly IFrameEncoder _encoder;

    public PlaybackEngine(ISerialTransport transport, IClock clock, PlaybackOptions? options = null, IFrameEncoder? encoder = null)
    {
        _transport = transport;
        _clock = clock;
        _options = options ?? new PlaybackOptions();
        _encoder = encoder ?? new BstFrameEncoder();
    }

    /// <summary>Raised after each message is framed and written.</summary>
    public event Action<N2kMessage>? MessageSent;

    public async Task RunAsync(IEnumerable<LogRecord> records, CancellationToken cancellationToken = default)
    {
        // Loop needs random restarts, so buffer; otherwise stream the source as-is (e.g. File.ReadLines).
        var source = _options.Loop ? records as IReadOnlyList<LogRecord> ?? records.ToList() : records;

        _transport.Open();
        try
        {
            do
            {
                await PlayOnce(source, cancellationToken).ConfigureAwait(false);
            }
            while (_options.Loop && !cancellationToken.IsCancellationRequested);
        }
        finally
        {
            _transport.Close();
        }
    }

    private async Task PlayOnce(IEnumerable<LogRecord> records, CancellationToken cancellationToken)
    {
        var state = new ChannelState();
        DateTime? previousUtc = null;

        foreach (var record in records)
        {
            cancellationToken.ThrowIfCancellationRequested();
            state.Apply(record);

            // Pre-roll: build state up to the start instant without pacing or emitting.
            if (_options.StartUtc is { } start && record.Utc < start)
                continue;

            if (previousUtc is { } prev)
            {
                var delay = ScaleDelay(record.Utc - prev);
                if (delay > TimeSpan.Zero)
                    await _clock.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
            previousUtc = record.Utc;

            foreach (var message in PgnMapper.Map(record, state, _options.Sid, _options.IncludeSystemTime))
                Send(message);
        }
    }

    private TimeSpan ScaleDelay(TimeSpan elapsed)
    {
        if (_options.SpeedFactor <= 0 || elapsed <= TimeSpan.Zero)
            return TimeSpan.Zero;
        return TimeSpan.FromTicks((long)(elapsed.Ticks / _options.SpeedFactor));
    }

    private void Send(N2kMessage message)
    {
        if (_options.PriorityOverride is { } p)
            message = message with { Priority = p };
        var frame = _encoder.Encode(message);
        _transport.Write(frame);
        MessageSent?.Invoke(message);
    }
}
