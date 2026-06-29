using System.CommandLine;
using System.Globalization;
using N2kSim.Core.Devices;
using N2kSim.Core.Logs;
using N2kSim.Core.Pgns;
using N2kSim.Core.Playback;
using N2kSim.Core.Transport;

var fileArgument = new Argument<FileInfo?>(
    name: "logfile",
    description: "Path to the Expedition log file to play back.")
{
    Arity = ArgumentArity.ZeroOrOne,
};

var portOption = new Option<string?>(
    aliases: new[] { "--port", "-p" },
    description: "Serial port (e.g. COM5). If omitted, auto-detect the Actisense NGX-1-USB.");

var speedOption = new Option<double>(
    aliases: new[] { "--speed", "-s" },
    getDefaultValue: () => 1.0,
    description: "Playback speed multiplier (>1 faster, <1 slower, 0 = as fast as possible).");

var dryRunOption = new Option<bool>(
    name: "--dry-run",
    description: "Encode and print frames as hex; do not open a serial port.");

var listPortsOption = new Option<bool>(
    name: "--list-ports",
    description: "List serial ports and likely Actisense devices, then exit.");

var startOption = new Option<string?>(
    aliases: new[] { "--start", "-t" },
    description: "Skip ahead to this start time before playing. Accepts local 'HH:mm[:ss]' " +
                 "(combined with the first record's date) or a full date/time. Local machine time zone.");

var verboseOption = new Option<bool>(
    aliases: new[] { "--verbose", "-v" },
    description: "Print each emitted PGN to stderr.");

var root = new RootCommand(
    "Replays an Expedition log over an Actisense NGX-1-USB as NMEA 2000 (MVP: boat speed + true wind).")
{
    fileArgument,
    portOption,
    speedOption,
    startOption,
    dryRunOption,
    listPortsOption,
    verboseOption,
};

var exitCode = 0;

root.SetHandler(
    (FileInfo? file, string? port, double speed, string? start, bool dryRun, bool listPorts, bool verbose) =>
        RunAsync(file, port, speed, start, dryRun, listPorts, verbose),
    fileArgument, portOption, speedOption, startOption, dryRunOption, listPortsOption, verboseOption);

var invokeResult = await root.InvokeAsync(args);
return invokeResult != 0 ? invokeResult : exitCode;

async Task RunAsync(FileInfo? file, string? port, double speed, string? start, bool dryRun, bool listPorts, bool verbose)
{
    IPortEnumerator enumerator = new WmiPortEnumerator();

    if (listPorts)
    {
        ListPorts(enumerator);
        return;
    }

    if (file is null)
    {
        Console.Error.WriteLine("error: a <logfile> argument is required (or use --list-ports).");
        exitCode = 2;
        return;
    }

    if (!file.Exists)
    {
        Console.Error.WriteLine($"error: log file not found: {file.FullName}");
        exitCode = 2;
        return;
    }

    ISerialTransport? transport = ResolveTransport(enumerator, port, dryRun);
    if (transport is null)
    {
        exitCode = 2;
        return;
    }

    var options = new PlaybackOptions { SpeedFactor = speed };
    var engine = new PlaybackEngine(transport, new SystemClock(), options);

    var count = 0;
    engine.MessageSent += message =>
    {
        count++;
        if (verbose)
            Console.Error.WriteLine($"  PGN {message.Pgn,-6} {DryRunTransport.ToHex(message.Data)}");
    };

    using var cts = new CancellationTokenSource();
    ConsoleCancelEventHandler onCancel = (_, e) =>
    {
        e.Cancel = true;
        cts.Cancel();
    };
    Console.CancelKeyPress += onCancel;

    var records = LogReader.ReadRecords(File.ReadLines(file.FullName));

    if (!string.IsNullOrWhiteSpace(start))
    {
        if (!TryResolveStartUtc(file.FullName, start, out var startUtc))
        {
            Console.Error.WriteLine($"error: could not parse --start value '{start}'. Use 'HH:mm', 'HH:mm:ss' or a full date/time.");
            exitCode = 2;
            return;
        }
        Console.Error.WriteLine($"Starting at {startUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss} local ({startUtc:HH:mm:ss} UTC).");
        records = records.Where(r => r.Utc >= startUtc);
    }

    try
    {
        using (transport)
        {
            await engine.RunAsync(records, cts.Token);
        }
        Console.Error.WriteLine($"Playback complete ({count} messages sent).");
    }
    catch (OperationCanceledException)
    {
        Console.Error.WriteLine($"Playback cancelled ({count} messages sent).");
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"error: {ex.Message}");
        exitCode = 1;
    }
    finally
    {
        Console.CancelKeyPress -= onCancel;
    }
}

ISerialTransport? ResolveTransport(IPortEnumerator enumerator, string? port, bool dryRun)
{
    if (dryRun)
    {
        Console.Error.WriteLine("[dry-run] not opening a serial port; printing frames as hex.");
        return new DryRunTransport(Console.Out);
    }

    var resolvedPort = port;
    if (resolvedPort is null)
    {
        var result = DeviceDiscovery.Detect(enumerator.Enumerate());
        switch (result.Status)
        {
            case DiscoveryStatus.Found:
                resolvedPort = result.Selected!.PortName;
                Console.Error.WriteLine(
                    $"Auto-detected Actisense on {resolvedPort} ({result.Selected!.Description}).");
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
