using System.Globalization;

namespace N2kSim.Core.Logs;

/// <summary>
/// Parses the Expedition log format: a name/number header pair followed by sparse,
/// channel-keyed data records. Lines beginning with <c>!</c> and blank lines are skipped.
/// </summary>
public static class LogReader
{
    /// <summary>Builds the channel registry from the header lines (the two <c>!Boat</c>/<c>!boat</c> rows).</summary>
    public static ChannelRegistry ParseHeader(IReadOnlyList<string> headerLines)
    {
        string? nameLine = null;
        string? numberLine = null;

        foreach (var line in headerLines)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;
            if (line.StartsWith("!Boat", StringComparison.Ordinal))
                nameLine = line;
            else if (line.StartsWith("!boat", StringComparison.Ordinal))
                numberLine = line;
        }

        if (nameLine is null || numberLine is null)
            throw new FormatException("Header must contain a '!Boat' name line and a '!boat' number line.");

        return ChannelRegistry.Parse(nameLine, numberLine);
    }

    /// <summary>
    /// Attempts to parse a single data record. Returns <c>false</c> for header/metadata lines
    /// (leading <c>!</c>), blank lines, malformed records (odd token count, non-numeric tokens),
    /// or records lacking the channel-0 timestamp.
    /// </summary>
    public static bool TryParseRecord(string line, out LogRecord record)
    {
        record = null!;

        if (string.IsNullOrWhiteSpace(line) || line[0] == '!')
            return false;

        var tokens = line.Split(',');
        if (tokens.Length == 0 || tokens.Length % 2 != 0)
            return false;

        var values = new Dictionary<int, double>(tokens.Length / 2);
        for (var i = 0; i < tokens.Length; i += 2)
        {
            if (!int.TryParse(tokens[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var channel))
                return false;
            if (!double.TryParse(tokens[i + 1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                return false;
            values[channel] = value;
        }

        if (!values.TryGetValue(Channels.Utc, out var utcRaw))
            return false;

        record = new LogRecord(utcRaw, values);
        return true;
    }

    /// <summary>Streams parsed data records from raw log lines, skipping all non-data lines.</summary>
    public static IEnumerable<LogRecord> ReadRecords(IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            if (TryParseRecord(line, out var record))
                yield return record;
        }
    }
}
