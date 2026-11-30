namespace N2kSim.Core.Logs;

/// <summary>
/// Maintains the last-known value per channel. Expedition encoding is sparse, so a channel
/// is only present in a record when it has a fresh value; this accumulates a current-state
/// snapshot across records.
/// </summary>
public sealed class ChannelState
{
    private readonly Dictionary<int, double> _values = new();

    public DateTime? Utc { get; private set; }

    public void Apply(LogRecord record)
    {
        Utc = record.Utc;
        foreach (var pair in record.Values)
            _values[pair.Key] = pair.Value;
    }

    public bool TryGet(int channel, out double value) => _values.TryGetValue(channel, out value);

    public double? Get(int channel) => _values.TryGetValue(channel, out var value) ? value : null;

    internal LogRecord Snapshot(DateTime utc)
    {
        var raw = utc.ToOADate();
        return new LogRecord(raw, new Dictionary<int, double>(_values) { [Channels.Utc] = raw });
    }
}
