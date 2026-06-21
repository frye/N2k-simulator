using System.IO.Ports;
using System.Management;
using System.Text.RegularExpressions;

namespace N2kSim.Core.Devices;

/// <summary>
/// Enumerates serial ports on Windows, enriching each with its friendly name and USB VID/PID
/// from WMI (<c>Win32_PnPEntity</c>) so the Actisense can be identified.
/// </summary>
public sealed partial class WmiPortEnumerator : IPortEnumerator
{
    public IReadOnlyList<SerialPortInfo> Enumerate()
    {
        var byName = new Dictionary<string, SerialPortInfo>(StringComparer.OrdinalIgnoreCase);

        foreach (var name in SerialPort.GetPortNames())
            byName[name] = new SerialPortInfo(name, null, null, null);

        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Caption, PNPDeviceID FROM Win32_PnPEntity WHERE Caption LIKE '%(COM%'");

            foreach (var device in searcher.Get().OfType<ManagementObject>())
            {
                var caption = device["Caption"]?.ToString();
                if (string.IsNullOrEmpty(caption))
                    continue;

                var portMatch = PortNameRegex().Match(caption);
                if (!portMatch.Success)
                    continue;

                var portName = portMatch.Groups[1].Value;
                var pnpId = device["PNPDeviceID"]?.ToString();
                ushort? vid = null, pid = null;

                if (!string.IsNullOrEmpty(pnpId))
                {
                    var vidMatch = VidRegex().Match(pnpId);
                    var pidMatch = PidRegex().Match(pnpId);
                    if (vidMatch.Success)
                        vid = Convert.ToUInt16(vidMatch.Groups[1].Value, 16);
                    if (pidMatch.Success)
                        pid = Convert.ToUInt16(pidMatch.Groups[1].Value, 16);
                }

                byName[portName] = new SerialPortInfo(portName, caption, vid, pid);
            }
        }
        catch
        {
            // WMI unavailable or access denied: fall back to bare port names already collected.
        }

        return byName.Values.OrderBy(p => p.PortName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    [GeneratedRegex(@"\((COM\d+)\)")]
    private static partial Regex PortNameRegex();

    [GeneratedRegex(@"VID_([0-9A-Fa-f]{4})")]
    private static partial Regex VidRegex();

    [GeneratedRegex(@"PID_([0-9A-Fa-f]{4})")]
    private static partial Regex PidRegex();
}
