# N2k-simulator
Reads expedition log files and transmits live over USB n2K interface

Built with **.NET 8 (Windows-only)**. A `N2kSim.Core` library holds all engine logic (no
console/UI), so a GUI can be added later; `N2kSim.Cli` is a thin command-line front end.

## Build & run
```
dotnet build N2kSim.sln
dotnet test N2kSim.sln
dotnet run --project src/N2kSim.Cli -- <logfile> [options]
```
Common options: `--port/-p COMx` (auto-detect Actisense if omitted), `--speed/-s`,
`--start/-t HH:mm`, `--dry-run`, `--ascii`, `--loop`, `--system-time`, `--list-ports`, `-v`.
Example: `dotnet run --project src/N2kSim.Cli -- log.csv --start 17:58 --dry-run -v`.

## Documentation
- [NGX-1-USB Protocol / Developer Reference](docs/ngx-1-usb-protocol.md) — how to frame and transmit NMEA 2000 messages through the Actisense NGX-1-USB gateway.
- [Expedition Log File Format](docs/expedition-log-format.md) — on-disk log format, channel registry, and channel → NMEA 2000 PGN mapping.
- [N2k-simulator Implementation Plan](docs/n2k-simulator-implementation-plan.md) — comprehensive plan for the Windows C#/.NET 8 CLI that replays logs over the NGX-1-USB (CLI design, auto-detection, playback engine, phases).
- [NGX-1-USB Implementation Plan](docs/ngx-1-implementation-plan.md) — earlier language-agnostic phased plan for the USB transmit interface.

