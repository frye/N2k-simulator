using N2kSim.Core.Logs;
using N2kSim.Core.Pgns;
using N2kSim.Core.Transport;

namespace N2kSim.Core.Playback;

/// <summary>
/// Drives playback: streams log records, maintains sparse channel state, paces from the
/// channel-0 (<c>Utc</c>) deltas, and emits PGN 128259 (boat speed) and 130306 (true wind)
/// as BST frames through an <see cref="ISerialTransport"/>. Contains no console/UI coupling
/// so a GUI can reuse it.
/// </summary>
public sealed class PlaybackEngine
{
    private readonly ISerialTransport _transport;
    private readonly IClock _clock;
    private readonly PlaybackOptions _options;

    public PlaybackEngine(ISerialTransport transport, IClock clock, PlaybackOptions? options = null)
    {
        _transport = transport;
        _clock = clock;
        _options = options ?? new PlaybackOptions();
    }

    /// <summary>Raised after each message is framed and written.</summary>
    public event Action<N2kMessage>? MessageSent;

    public async Task RunAsync(IEnumerable<LogRecord> records, CancellationToken cancellationToken = default)
    {
        var state = new ChannelState();
        DateTime? previousUtc = null;

        _transport.Open();
        try
        {
            foreach (var record in records)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (previousUtc is { } prev)
                {
                    var delay = ScaleDelay(record.Utc - prev);
                    if (delay > TimeSpan.Zero)
                        await _clock.Delay(delay, cancellationToken).ConfigureAwait(false);
                }
                previousUtc = record.Utc;

                state.Apply(record);
                EmitForRecord(record, state);
            }
        }
        finally
        {
            _transport.Close();
        }
    }

    private TimeSpan ScaleDelay(TimeSpan elapsed)
    {
        if (_options.SpeedFactor <= 0)
            return TimeSpan.Zero;
        if (elapsed <= TimeSpan.Zero)
            return TimeSpan.Zero;
        return TimeSpan.FromTicks((long)(elapsed.Ticks / _options.SpeedFactor));
    }

    private void EmitForRecord(LogRecord record, ChannelState state)
    {
        if (record.Values.ContainsKey(Channels.Bsp) && state.TryGet(Channels.Bsp, out var bsp))
            Send(Pgn128259Speed.Create(bsp, _options.Sid, _options.Priority));

        var windFresh = record.Values.ContainsKey(Channels.Twa) || record.Values.ContainsKey(Channels.Tws);
        if (windFresh && state.TryGet(Channels.Twa, out var twa) && state.TryGet(Channels.Tws, out var tws))
            Send(Pgn130306Wind.Create(tws, twa, WindReference.TrueBoatReferenced, _options.Sid, _options.Priority));
    }

    private void Send(N2kMessage message)
    {
        var frame = BstFramer.Frame(BstFramer.N2kMsgSend, message.ToActisenseSendPayload());
        _transport.Write(frame);
        MessageSent?.Invoke(message);
    }
}
