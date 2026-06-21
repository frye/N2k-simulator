namespace N2kSim.Core.Logs;

/// <summary>
/// A single Expedition data record: the record timestamp (channel 0, OLE date) plus the
/// sparse set of <c>channel → value</c> pairs present in that record.
/// </summary>
public sealed class LogRecord
{
    public LogRecord(double utcRaw, IReadOnlyDictionary<int, double> values)
    {
        UtcRaw = utcRaw;
        Utc = OleDate.ToUtc(utcRaw);
        Values = values;
    }

    /// <summary>Raw channel-0 value (OLE Automation date, days).</summary>
    public double UtcRaw { get; }

    /// <summary>Record timestamp in UTC, derived from <see cref="UtcRaw"/>.</summary>
    public DateTime Utc { get; }

    public IReadOnlyDictionary<int, double> Values { get; }

    public bool TryGet(int channel, out double value) => Values.TryGetValue(channel, out value);
}
