using N2kSim.Core.Logs;
using N2kSim.Core.Pgns;
using N2kSim.Core.Transport;

namespace N2kSim.Core.Playback;

/// <summary>
/// Drives playback: streams log records, maintains sparse channel state, paces from the
/// channel-0 (<c>Utc</c>) deltas, and emits mapped NMEA 2000 PGNs through independently encoded
/// <see cref="ITransport"/> outputs (BST by default). Records before <see cref="PlaybackOptions.StartUtc"/> are
/// pre-rolled into state without sleeping or emitting. Contains no console/UI coupling so a GUI
/// can reuse it.
/// </summary>
public sealed class PlaybackEngine
{
    private readonly IClock _clock;
    private readonly PlaybackOptions _options;
    private readonly IReadOnlyList<PlaybackOutput> _outputs;
    private readonly PlaybackController? _controller;

    public PlaybackEngine(ITransport transport, IClock clock, PlaybackOptions? options = null, IFrameEncoder? encoder = null,
        IEnumerable<PlaybackOutput>? additionalOutputs = null, PlaybackController? controller = null)
    {
        _clock = clock;
        _options = options ?? new PlaybackOptions();
        _controller = controller;
        _outputs = new[] { new PlaybackOutput(transport, encoder ?? new BstFrameEncoder()) }
            .Concat(additionalOutputs ?? []).ToArray();
    }

    /// <summary>Raised after each message is written or queued to all outputs; not a receiver acknowledgement.</summary>
    public event Action<N2kMessage>? MessageSent;

    public async Task RunAsync(IEnumerable<LogRecord> records, CancellationToken cancellationToken = default)
    {
        // Interactive seeking and looping need random restarts; ordinary playback stays streaming.
        var source = _options.Loop || _controller is not null
            ? records as IReadOnlyList<LogRecord> ?? Buffer(records, cancellationToken) : records;

        var opened = new List<ITransport>();
        try
        {
            foreach (var output in _outputs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                opened.Add(output.Transport);
                output.Transport.Open();
            }
            foreach (var output in _outputs)
                await output.Transport.WaitForReadyAsync(cancellationToken).ConfigureAwait(false);

            do
            {
                if (_controller is not null)
                    await PlayInteractive((IReadOnlyList<LogRecord>)source, _controller, cancellationToken).ConfigureAwait(false);
                else
                    await PlayOnce(source, cancellationToken).ConfigureAwait(false);
            }
            while (_options.Loop && !cancellationToken.IsCancellationRequested);
        }
        finally
        {
            var closeErrors = new List<Exception>();
            for (var i = opened.Count - 1; i >= 0; i--)
            {
                try { opened[i].Close(); }
                catch (Exception ex) { closeErrors.Add(ex); }
            }
            if (closeErrors.Count > 0)
                throw new AggregateException("Failed to close playback outputs.", closeErrors);
        }
    }

    private static IReadOnlyList<LogRecord> Buffer(IEnumerable<LogRecord> records, CancellationToken token)
    {
        var result = new List<LogRecord>();
        foreach (var record in records)
        {
            token.ThrowIfCancellationRequested();
            result.Add(record);
        }
        return result;
    }

    private async Task PlayInteractive(IReadOnlyList<LogRecord> records, PlaybackController controller,
        CancellationToken cancellationToken)
    {
        if (records.Count == 0)
            return;
        var origin = records[0].Utc;
        var duration = records[^1].Utc - origin;
        if (duration < TimeSpan.Zero)
            throw new ArgumentException("Interactive playback requires chronological recording timestamps.", nameof(records));
        controller.Initialize(duration);
        var state = new ChannelState();
        var index = 0;
        while (index < records.Count && _options.StartUtc is { } start && records[index].Utc < start)
        {
            cancellationToken.ThrowIfCancellationRequested();
            state.Apply(records[index++]);
        }
        var position = index < records.Count ? records[index].Utc - origin : duration;
        controller.SetPosition(position);
        var paused = false;
        using var commandsShutdown = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var nextCommand = controller.WaitForCommandAsync(commandsShutdown.Token);
        try
        {
            while (index < records.Count || paused)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (controller.TryRead(out var command))
                {
                    nextCommand = controller.WaitForCommandAsync(commandsShutdown.Token);
                    position = controller.Position;
                    controller.SetPosition(position);
                    switch (command.Kind)
                    {
                        case PlaybackCommandKind.Pause:
                            paused = true;
                            break;
                        case PlaybackCommandKind.Resume:
                            paused = false;
                            break;
                        case PlaybackCommandKind.Seek:
                        case PlaybackCommandKind.SeekRelative:
                            var ticks = command.Kind == PlaybackCommandKind.Seek
                                ? (decimal)command.Value.Ticks : (decimal)position.Ticks + command.Value.Ticks;
                            position = TimeSpan.FromTicks((long)Math.Clamp(ticks, 0, duration.Ticks));
                            var targetUtc = origin + position;
                            state = new ChannelState();
                            index = 0;
                            while (index < records.Count && records[index].Utc <= targetUtc)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                state.Apply(records[index++]);
                            }
                            // Re-emit the complete known snapshot, not just the next record's fresh channels.
                            var snapshot = state.Snapshot(targetUtc);
                            state.Apply(snapshot);
                            foreach (var message in PgnMapper.Map(snapshot, state, _options.Sid, _options.IncludeSystemTime))
                                Send(message, targetUtc);
                            controller.SetPosition(position);
                            controller.ReportSeek(position);
                            break;
                    }
                    continue;
                }
                if (paused)
                {
                    await nextCommand.ConfigureAwait(false);
                    continue;
                }

                var record = records[index];
                var recordPosition = record.Utc - origin;
                var delay = ScaleDelay(recordPosition - position);
                if (delay > TimeSpan.Zero)
                {
                    using var delayShutdown = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    controller.SetPosition(position, _options.SpeedFactor);
                    var delayTask = _clock.Delay(delay, delayShutdown.Token);
                    var completed = await Task.WhenAny(delayTask, nextCommand).ConfigureAwait(false);
                    if (completed == nextCommand)
                    {
                        delayShutdown.Cancel();
                        try { await delayTask.ConfigureAwait(false); }
                        catch (OperationCanceledException) when (delayShutdown.IsCancellationRequested) { }
                        continue;
                    }
                    await delayTask.ConfigureAwait(false);
                }
                position = recordPosition;
                controller.SetPosition(position);
                if (controller.HasCommands)
                    continue;
                state.Apply(record);
                foreach (var message in PgnMapper.Map(record, state, _options.Sid, _options.IncludeSystemTime))
                    Send(message, record.Utc);
                index++;
            }
        }
        finally
        {
            controller.SetPosition(controller.Position);
            commandsShutdown.Cancel();
            try { await nextCommand.ConfigureAwait(false); }
            catch (OperationCanceledException) when (commandsShutdown.IsCancellationRequested) { }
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
                Send(message, record.Utc);
        }
    }

    private TimeSpan ScaleDelay(TimeSpan elapsed)
    {
        if (_options.SpeedFactor <= 0 || elapsed <= TimeSpan.Zero)
            return TimeSpan.Zero;
        return TimeSpan.FromTicks((long)(elapsed.Ticks / _options.SpeedFactor));
    }

    private void Send(N2kMessage message, DateTime utc)
    {
        if (_options.PriorityOverride is { } p)
            message = message with { Priority = p };
        foreach (var output in _outputs)
            output.Transport.Write(output.Encoder.Encode(message, utc));
        MessageSent?.Invoke(message);
    }
}
