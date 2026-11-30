using System.Net;
using System.Net.Sockets;
using N2kSim.Core.Transport;

namespace N2kSim.Cli;

public sealed record NetworkOptions(string Protocol, IPAddress Address, int Port, IPAddress? LocalInterface, bool Wait,
    string Format = "n2k", int? Nmea0183Port = null)
{
    public static bool TryCreate(string? protocol, bool networkOnly, string? address, int? port,
        string? localInterface, bool wait, out NetworkOptions? options, out string? error, string? format = null,
        int? nmea0183Port = null)
    {
        options = null;
        error = null;
        if (protocol is null && !networkOnly)
        {
            if (address is not null || port is not null || localInterface is not null || wait || format is not null ||
                nmea0183Port is not null)
                error = "network options require --network or --network-only.";
            return error is null;
        }

        protocol = (protocol ?? "udp").ToLowerInvariant();
        format = (format ?? "n2k").ToLowerInvariant();
        if (protocol is not ("udp" or "tcp"))
            error = "--network must be udp or tcp.";
        else if (format is not ("n2k" or "nmea0183"))
            error = "--network-format must be n2k or nmea0183.";
        else if (port is < 1 or > 65535)
            error = "--network-port must be between 1 and 65535.";
        else if (nmea0183Port is < 1 or > 65535)
            error = "--nmea0183-port must be between 1 and 65535.";
        else if (nmea0183Port is not null && format != "nmea0183")
            error = "--nmea0183-port requires --network-format nmea0183.";
        else if (format == "nmea0183" && (port ?? 10110) == (nmea0183Port ?? 10111))
            error = "--network-port and --nmea0183-port must be different.";
        else if (wait && protocol != "tcp")
            error = "--wait requires --network tcp.";
        else if (localInterface is not null && protocol != "udp")
            error = "--network-interface is only valid with UDP.";
        if (error is not null)
            return false;

        address ??= protocol == "udp" ? "255.255.255.255" : "0.0.0.0";
        if (!IPAddress.TryParse(address, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork ||
            (protocol == "udp" && ip.Equals(IPAddress.Any)))
        {
            error = "--network-address must be an IPv4 address (UDP requires a destination, not 0.0.0.0).";
            return false;
        }
        IPAddress? localIp = null;
        if (localInterface is not null &&
            (!IPAddress.TryParse(localInterface, out localIp) || localIp.AddressFamily != AddressFamily.InterNetwork))
        {
            error = "--network-interface must be a local IPv4 address.";
            return false;
        }
        options = new NetworkOptions(protocol, ip, port ?? 10110, localIp, wait, format,
            format == "nmea0183" ? nmea0183Port ?? 10111 : null);
        return true;
    }

    public ITransport CreateTransport(Action<string> report, TaskCompletionSource? firstClientSignal = null) =>
        CreateTransport(Port, report, firstClientSignal);

    public ITransport? CreateNmea0183Transport(Action<string> report, TaskCompletionSource? firstClientSignal = null) =>
        Nmea0183Port is { } port ? CreateTransport(port, report, firstClientSignal) : null;

    private ITransport CreateTransport(int port, Action<string> report, TaskCompletionSource? firstClientSignal) =>
        Protocol == "tcp"
            ? new TcpBroadcastTransport(Address, port, report, Wait, firstClientSignal)
            : new UdpTransport(Address, port, LocalInterface);

    public IFrameEncoder CreateEncoder() => new CanAsciiFrameEncoder();
}
