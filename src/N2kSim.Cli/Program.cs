using System.CommandLine;
using System.CommandLine.Invocation;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using N2kSim.Cli;
using N2kSim.Core.Devices;
using N2kSim.Core.Logs;
using N2kSim.Core.Pgns;
using N2kSim.Core.Playback;
using N2kSim.Core.Transport;

var fileArgument = new Argument<FileInfo?>("logfile", "Path to the Expedition log file to play back.")
{
    Arity = ArgumentArity.ZeroOrOne,
};
var fileOption = new Option<FileInfo?>(new[] { "--file", "-f" }, "Path to the Expedition log file (alternative to the positional arg).");
var portOption = new Option<string?>(new[] { "--port", "-p" }, "Serial port (e.g. COM5). If omitted, auto-detect the Actisense NGX-1-USB.");
var speedOption = new Option<double>(new[] { "--speed", "-s" }, () => 1.0, "Playback speed multiplier (>1 faster, <1 slower, 0 = as fast as possible).");
var startOption = new Option<string?>(new[] { "--start", "-t" }, "Begin at this time: local 'HH:mm[:ss]' (combined with the log's date) or a full date/time. Earlier records pre-roll state without emitting.");
var asciiOption = new Option<bool>("--ascii", "Use Actisense N2K ASCII transport instead of BST binary (bring-up/debug).");
var loopOption = new Option<bool>("--loop", "Repeat the log when it reaches the end.");
var systemTimeOption = new Option<bool>("--system-time", "Emit PGN 126992 System Time from the log timestamp.");
var priorityOption = new Option<int?>("--priority", "Override N2K priority (0-7) for all emitted PGNs.");
var dryRunOption = new Option<bool>("--dry-run", "Encode and print frames as hex; do not open a serial port.");
var gatewayOption = new Option<string?>("--gateway", "Send BST frames to a simulated gateway at host:port instead of a serial device.");
var networkOption = new Option<string?>("--network",
    parseArgument: result => result.Tokens.Count == 0 ? "udp" : result.Tokens[0].Value,
    description: "Also transmit native N2K to UDP (default) or a TCP listener: --network [udp|tcp].")
{
    Arity = ArgumentArity.ZeroOrOne,
};
var networkOnlyOption = new Option<bool>("--network-only", "Transmit only to the network, without serial hardware (default UDP).");
var networkFormatOption = new Option<string?>("--network-format", "n2k (default, Actisense ASCII RAW), or nmea0183 to add NMEA 0183 alongside N2K on a separate port.");
var networkAddressOption = new Option<string?>("--network-address", "IPv4 UDP destination (default 255.255.255.255) or TCP bind address (default 0.0.0.0).");
var networkPortOption = new Option<int?>("--network-port", "N2K UDP destination or TCP listening port (default 10110).");
var nmea0183PortOption = new Option<int?>("--nmea0183-port", "Additional NMEA 0183 UDP destination or TCP listening port (default 10111). Requires --network-format nmea0183.");
var networkInterfaceOption = new Option<string?>("--network-interface", "Local IPv4 interface for the UDP sender (default OS routing).");
var waitOption = new Option<bool>("--wait", "With --network tcp, wait for the first client before playback. Disconnects do not pause playback.");
var listPortsOption = new Option<bool>("--list-ports", "List serial ports and likely Actisense devices, then exit.");
var verboseOption = new Option<bool>(new[] { "--verbose", "-v" }, "Print each emitted PGN to stderr.");

var root = new RootCommand("Replays an Expedition log over an Actisense NGX-1-USB as NMEA 2000.")
{
    fileArgument, fileOption, portOption, speedOption, startOption, asciiOption, loopOption,
    systemTimeOption, priorityOption, dryRunOption, gatewayOption, listPortsOption, verboseOption,
    networkOption, networkOnlyOption, networkFormatOption, networkAddressOption, networkPortOption, nmea0183PortOption, networkInterfaceOption, waitOption,
};

root.SetHandler(async ctx =>
{
    var file = ctx.ParseResult.GetValueForArgument(fileArgument) ?? ctx.ParseResult.GetValueForOption(fileOption);
    var port = ctx.ParseResult.GetValueForOption(portOption);
    var speed = ctx.ParseResult.GetValueForOption(speedOption);
    var start = ctx.ParseResult.GetValueForOption(startOption);
    var ascii = ctx.ParseResult.GetValueForOption(asciiOption);
    var loop = ctx.ParseResult.GetValueForOption(loopOption);
    var systemTime = ctx.ParseResult.GetValueForOption(systemTimeOption);
    var priority = ctx.ParseResult.GetValueForOption(priorityOption);
    var dryRun = ctx.ParseResult.GetValueForOption(dryRunOption);
    var gateway = ctx.ParseResult.GetValueForOption(gatewayOption);
    var listPorts = ctx.ParseResult.GetValueForOption(listPortsOption);
    var verbose = ctx.ParseResult.GetValueForOption(verboseOption);
    var network = ctx.ParseResult.FindResultFor(networkOption) is not null
        ? ctx.ParseResult.GetValueForOption(networkOption) : null;
    var networkOnly = ctx.ParseResult.GetValueForOption(networkOnlyOption);
    if (!NetworkOptions.TryCreate(network, networkOnly,
        ctx.ParseResult.GetValueForOption(networkAddressOption),
        ctx.ParseResult.GetValueForOption(networkPortOption),
        ctx.ParseResult.GetValueForOption(networkInterfaceOption),
        ctx.ParseResult.GetValueForOption(waitOption), out var networkSettings, out var networkError,
        ctx.ParseResult.GetValueForOption(networkFormatOption),
        ctx.ParseResult.GetValueForOption(nmea0183PortOption)))
    {
        Console.Error.WriteLine($"error: {networkError}");
        ctx.ExitCode = 2;
        return;
    }
    ctx.ExitCode = await Run(file, port, speed, start, ascii, loop, systemTime, priority, dryRun, gateway,
        listPorts, verbose, networkOnly, networkSettings, ctx.GetCancellationToken());
});

return await root.InvokeAsync(args);

async Task<int> Run(FileInfo? file, string? port, double speed, string? start, bool ascii, bool loop,
    bool systemTime, int? priority, bool dryRun, string? gateway, bool listPorts, bool verbose,
    bool networkOnly, NetworkOptions? networkSettings, CancellationToken token)
{
    IPortEnumerator enumerator = new WmiPortEnumerator();

    if (listPorts)
    {
        ListPorts(enumerator);
        return 0;
    }

    if (file is null)
    {
        Console.Error.WriteLine("error: a <logfile> argument is required (or use --list-ports).");
        return 2;
    }
    if (!file.Exists)
    {
        Console.Error.WriteLine($"error: log file not found: {file.FullName}");
        return 2;
    }
    if (networkOnly && (port is not null || gateway is not null || ascii))
    {
        Console.Error.WriteLine("error: --network-only cannot be used with --port, --gateway or --ascii.");
        return 2;
    }
    if (networkSettings is not null && dryRun)
    {
        Console.Error.WriteLine("error: network output cannot be used with --dry-run (which does not perform network I/O).");
        return 2;
    }
    if (gateway is not null && port is not null)
    {
        Console.Error.WriteLine("error: --gateway and --port cannot be used together.");
        return 2;
    }
    if (gateway is not null && dryRun)
    {
        Console.Error.WriteLine("error: --gateway and --dry-run cannot be used together.");
        return 2;
    }
    if (gateway is not null && ascii)
    {
        Console.Error.WriteLine("error: the simulated gateway accepts BST binary frames; remove --ascii.");
        return 2;
    }

    DateTime? startUtc = null;
    if (!string.IsNullOrWhiteSpace(start))
    {
        if (!TryResolveStartUtc(file.FullName, start, out var resolved))
        {
            Console.Error.WriteLine($"error: could not parse --start value '{start}'. Use 'HH:mm', 'HH:mm:ss' or a full date/time.");
            return 2;
        }
        startUtc = resolved;
        Console.Error.WriteLine($"Starting at {resolved.ToLocalTime():yyyy-MM-dd HH:mm:ss} local ({resolved:HH:mm:ss} UTC).");
    }

    var firstClientSignal = networkSettings is { Protocol: "tcp", Wait: true, Nmea0183Port: not null }
        ? new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) : null;
    using var networkTransport = networkSettings?.CreateTransport(
        message => Console.Error.WriteLine($"N2K: {message}"), firstClientSignal);
    using var nmea0183Transport = networkSettings?.CreateNmea0183Transport(
        message => Console.Error.WriteLine($"NMEA 0183: {message}"), firstClientSignal);
    var transport = networkOnly ? networkTransport : ResolveTransport(enumerator, port, gateway, dryRun);
    if (transport is null)
        return 2;

    var options = new PlaybackOptions
    {
        SpeedFactor = speed,
        Loop = loop,
        IncludeSystemTime = systemTime,
        StartUtc = startUtc,
        PriorityOverride = priority is { } pr ? (byte)Math.Clamp(pr, 0, 7) : null,
    };
    IFrameEncoder encoder = networkOnly && networkSettings is not null ? networkSettings.CreateEncoder()
        : ascii ? new AsciiFrameEncoder() : new BstFrameEncoder();
    var additionalOutputs = new List<PlaybackOutput>();
    if (!networkOnly && networkTransport is not null && networkSettings is not null)
        additionalOutputs.Add(new PlaybackOutput(networkTransport, networkSettings.CreateEncoder()));
    if (nmea0183Transport is not null)
        additionalOutputs.Add(new PlaybackOutput(nmea0183Transport, new Nmea0183FrameEncoder()));
    var controller = !Console.IsInputRedirected && !Console.IsErrorRedirected ? new PlaybackController() : null;
    var engine = new PlaybackEngine(transport, new SystemClock(), options, encoder, additionalOutputs, controller);

    var count = 0;
    engine.MessageSent += message =>
    {
        count++;
        if (verbose)
            Console.Error.WriteLine($"  PGN {message.Pgn,-6} {DryRunTransport.ToHex(message.Data)}");
    };

    var records = LogReader.ReadRecords(File.ReadLines(file.FullName));
    try
    {
        if (networkSettings is not null)
        {
            ReportNetworkEndpoint(networkSettings, "N2K (Actisense ASCII RAW)", networkSettings.Port);
            if (networkSettings.Nmea0183Port is { } nmea0183Port)
                ReportNetworkEndpoint(networkSettings, "NMEA 0183", nmea0183Port);
            if (networkSettings.Protocol == "tcp")
            {
                var addresses = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up &&
                        adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
                    .Where(address => address.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(address => address.Address.ToString()).Distinct();
                Console.Error.WriteLine($"Laptop IPv4 addresses: {string.Join(", ", addresses)}. Use the appropriate LAN address in OpenCPN.");
                if (networkSettings.Wait)
                    Console.Error.WriteLine(networkSettings.Nmea0183Port is not null
                        ? "Waiting for the first TCP client on either N2K or NMEA 0183 port before playback; Ctrl+C cancels."
                        : "Waiting for the first TCP client before playback; Ctrl+C cancels.");
            }
        }
        using (transport)
        {
            if (controller is not null)
                await new PlaybackConsoleControls(controller, Console.Error).RunAsync(engine, records, token);
            else
                await engine.RunAsync(records, token);
        }
        Console.Error.WriteLine(networkSettings is null
            ? $"Playback complete ({count} messages sent)."
            : $"Playback complete ({count} PGNs emitted).");
        if (networkTransport is TcpBroadcastTransport tcp)
            Console.Error.WriteLine($"N2K TCP delivered {tcp.DeliveredFrames} frames across clients; clients receive only records after connecting.");
        if (nmea0183Transport is TcpBroadcastTransport nmeaTcp)
            Console.Error.WriteLine($"NMEA 0183 TCP delivered {nmeaTcp.DeliveredFrames} sentences across clients; clients receive only records after connecting.");
        return 0;
    }
    catch (OperationCanceledException)
    {
        Console.Error.WriteLine(networkSettings is null
            ? $"Playback cancelled ({count} messages sent)."
            : $"Playback cancelled ({count} PGNs emitted).");
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"error: {ex.Message}");
        return 1;
    }

    void ReportNetworkEndpoint(NetworkOptions settings, string formatLabel, int networkPort)
    {
        Console.Error.WriteLine(settings.Protocol == "udp"
            ? $"{formatLabel}: UDP destination {settings.Address}:{networkPort}, interface {settings.LocalInterface?.ToString() ?? "OS routing"}."
            : $"{formatLabel}: TCP listener {settings.Address}:{networkPort}.");
    }
}

ITransport? ResolveTransport(IPortEnumerator enumerator, string? port, string? gateway, bool dryRun)
{
    if (dryRun)
    {
        Console.Error.WriteLine("[dry-run] not opening a serial port; printing frames as hex.");
        return new DryRunTransport(Console.Out);
    }
    if (gateway is not null)
    {
        if (!TryParseGateway(gateway, out var host, out var gatewayPort))
        {
            Console.Error.WriteLine($"error: invalid --gateway value '{gateway}'. Use host:port, for example 127.0.0.1:2597.");
            return null;
        }

        Console.Error.WriteLine($"Connecting to simulated gateway at {host}:{gatewayPort}.");
        return new TcpTransport(host, gatewayPort);
    }

    var resolvedPort = port;
    if (resolvedPort is null)
    {
        var result = DeviceDiscovery.Detect(enumerator.Enumerate());
        switch (result.Status)
        {
            case DiscoveryStatus.Found:
                resolvedPort = result.Selected!.PortName;
                Console.Error.WriteLine($"Auto-detected Actisense on {resolvedPort} ({result.Selected!.Description}).");
                break;
            case DiscoveryStatus.Ambiguous:
                Console.Error.WriteLine("error: multiple Actisense-like devices found; choose one with --port:");
                foreach (var candidate in result.Candidates)
                    Console.Error.WriteLine($"  {candidate.PortName}  {candidate.Description}");
                return null;
            default:
                Console.Error.WriteLine(
                    "error: no Actisense device auto-detected. Install the Actisense VCP driver, " +
                    "confirm the gateway is in BST mode, or pass --port COMx (see --list-ports).");
                return null;
        }
    }

    return new WindowsSerialTransport(resolvedPort);
}

bool TryParseGateway(string value, out string host, out int port)
{
    host = string.Empty;
    port = 0;
    var candidate = value.Contains("://", StringComparison.Ordinal) ? value : $"tcp://{value}";
    if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) ||
        uri.Scheme != "tcp" ||
        string.IsNullOrWhiteSpace(uri.Host) ||
        uri.Port is < 1 or > 65535 ||
        uri.UserInfo.Length > 0 ||
        uri.Query.Length > 0 ||
        uri.Fragment.Length > 0 ||
        (uri.AbsolutePath != "/" && uri.AbsolutePath.Length > 0))
        return false;

    host = uri.Host;
    port = uri.Port;
    return true;
}

void ListPorts(IPortEnumerator enumerator)
{
    var ports = enumerator.Enumerate();
    if (ports.Count == 0)
    {
        Console.WriteLine("No serial ports found.");
        return;
    }

    Console.WriteLine("Serial ports:");
    foreach (var p in ports)
    {
        var usb = p.Vid is null ? string.Empty : $" [VID_{p.Vid:X4}&PID_{p.Pid:X4}]";
        var tag = DeviceDiscovery.IsLikelyActisense(p) ? "  <- likely Actisense" : string.Empty;
        Console.WriteLine($"  {p.PortName,-6} {p.Description}{usb}{tag}");
    }
}

bool TryResolveStartUtc(string logPath, string start, out DateTime startUtc)
{
    startUtc = default;

    // Time-of-day (e.g. "17:58") is combined with the log's first record date; a full
    // date/time is honored directly. Both are interpreted in local time.
    if (TimeSpan.TryParse(start, CultureInfo.InvariantCulture, out var timeOfDay))
    {
        var first = LogReader.ReadRecords(File.ReadLines(logPath)).FirstOrDefault();
        if (first is null)
            return false;

        var localDate = first.Utc.ToLocalTime().Date;
        startUtc = (localDate + timeOfDay).ToUniversalTime();
        return true;
    }

    if (DateTime.TryParse(start, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var local))
    {
        startUtc = local.ToUniversalTime();
        return true;
    }

    return false;
}
