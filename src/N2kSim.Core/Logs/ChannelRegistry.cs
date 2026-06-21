using System.Globalization;

namespace N2kSim.Core.Logs;

/// <summary>
/// The <c>channel number → display name</c> registry declared by an Expedition log's two
/// header lines (line 1 = names, line 2 = numbers, positionally aligned).
/// </summary>
public sealed class ChannelRegistry
{
    private readonly IReadOnlyDictionary<int, string> _names;

    public ChannelRegistry(IReadOnlyDictionary<int, string> names) => _names = names;

    public IReadOnlyDictionary<int, string> Names => _names;

    public string? NameFor(int channel) => _names.TryGetValue(channel, out var name) ? name : null;

    public static ChannelRegistry Parse(string nameLine, string numberLine)
    {
        var names = nameLine.Split(',');
        var numbers = numberLine.Split(',');
        var map = new Dictionary<int, string>();

        var count = Math.Min(names.Length, numbers.Length);
        for (var i = 0; i < count; i++)
        {
            if (int.TryParse(numbers[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var channel))
                map[channel] = names[i].Trim();
        }

        return new ChannelRegistry(map);
    }
}
