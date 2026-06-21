namespace N2kSim.Core.Devices;

public enum DiscoveryStatus
{
    Found,
    Ambiguous,
    NotFound,
}

/// <summary>Outcome of auto-detection: the chosen port (if unambiguous) and all candidates.</summary>
public sealed record DiscoveryResult(
    DiscoveryStatus Status,
    SerialPortInfo? Selected,
    IReadOnlyList<SerialPortInfo> Candidates);

/// <summary>Identifies the Actisense NGX-1-USB among available serial ports.</summary>
public static class DeviceDiscovery
{
    /// <summary>FTDI USB vendor id; the NGX-1-USB is FTDI-based.</summary>
    public const ushort FtdiVid = 0x0403;

    private static readonly string[] Keywords = { "actisense", "ngx", "ngt" };

    public static bool IsLikelyActisense(SerialPortInfo port)
    {
        if (string.IsNullOrEmpty(port.Description))
            return false;

        var description = port.Description.ToLowerInvariant();
        foreach (var keyword in Keywords)
        {
            if (description.Contains(keyword))
                return true;
        }

        return false;
    }

    public static DiscoveryResult Detect(IReadOnlyList<SerialPortInfo> ports)
    {
        var candidates = ports.Where(IsLikelyActisense).ToList();

        return candidates.Count switch
        {
            1 => new DiscoveryResult(DiscoveryStatus.Found, candidates[0], candidates),
            > 1 => new DiscoveryResult(DiscoveryStatus.Ambiguous, null, candidates),
            _ => new DiscoveryResult(DiscoveryStatus.NotFound, null, candidates),
        };
    }
}
