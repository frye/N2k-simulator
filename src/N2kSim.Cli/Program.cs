using System.CommandLine;
using System.CommandLine.Invocation;
using System.Globalization;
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
var listPortsOption = new Option<bool>("--list-ports", "List serial ports and likely Actisense devices, then exit.");
var verboseOption = new Option<bool>(new[] { "--verbose", "-v" }, "Print each emitted PGN to stderr.");

var root = new RootCommand("Replays an Expedition log over an Actisense NGX-1-USB as NMEA 2000.")
{
    fileArgument, fileOption, portOption, speedOption, startOption, asciiOption, loopOption,
    systemTimeOption, priorityOption, dryRunOption, gatewayOption, listPortsOption, verboseOption,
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
    ctx.ExitCode = await Run(file, port, speed, start, ascii, loop, systemTime, priority, dryRun, gateway, listPorts, verbose, ctx.GetCancellationToken());
});

return await root.InvokeAsync(args);

async Task<int> Run(FileInfo? file, string? port, double speed, string? start, bool ascii, bool loop,
    bool systemTime, int? priority, bool dryRun, string? gateway, bool listPorts, bool verbose, CancellationToken token)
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

    var transport = ResolveTransport(enumerator, port, gateway, dryRun);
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
    IFrameEncoder encoder = ascii ? new AsciiFrameEncoder() : new BstFrameEncoder();
    var engine = new PlaybackEngine(transport, new SystemClock(), options, encoder);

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
        using (transport)
            await engine.RunAsync(records, token);
        Console.Error.WriteLine($"Playback complete ({count} messages sent).");
        return 0;
    }
    catch (OperationCanceledException)
    {
        Console.Error.WriteLine($"Playback cancelled ({count} messages sent).");
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"error: {ex.Message}");
        return 1;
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
