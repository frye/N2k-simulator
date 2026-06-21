namespace N2kSim.Core.Logs;

/// <summary>
/// Converts between Expedition's OLE Automation date values (floating-point days since
/// 1899-12-30, in UTC — log channels 0 and 146) and <see cref="DateTime"/>.
/// </summary>
public static class OleDate
{
    private static readonly DateTime Epoch = new(1899, 12, 30, 0, 0, 0, DateTimeKind.Utc);

    public static DateTime ToUtc(double oleDays) => Epoch.AddDays(oleDays);

    public static double FromUtc(DateTime utc) => (utc.ToUniversalTime() - Epoch).TotalDays;
}
