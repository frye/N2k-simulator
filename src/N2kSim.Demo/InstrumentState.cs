using N2kSim.Core.Instruments;

namespace N2kSim.Demo;

public sealed class InstrumentState
{
    private readonly object _gate = new();
    private readonly Dictionary<string, InstrumentReading> _readings = new(StringComparer.Ordinal);

    public void Apply(IEnumerable<InstrumentReading> readings)
    {
        lock (_gate)
        {
            foreach (var reading in readings)
                _readings[reading.Key] = reading;
        }
    }

    public IReadOnlyList<InstrumentReading> Snapshot()
    {
        lock (_gate)
        {
            return InstrumentCatalog.All
                .Select(definition => _readings.GetValueOrDefault(definition.Key))
                .Where(reading => reading is not null)
                .Cast<InstrumentReading>()
                .ToArray();
        }
    }
}
