# N2k-simulator
Reads expedition log files and transmits live over USB n2K interface

## Documentation
- [NGX-1-USB Protocol / Developer Reference](docs/ngx-1-usb-protocol.md) — how to frame and transmit NMEA 2000 messages through the Actisense NGX-1-USB gateway.
- [Expedition Log File Format](docs/expedition-log-format.md) — on-disk log format, channel registry, and channel → NMEA 2000 PGN mapping.
- [N2k-simulator Implementation Plan](docs/n2k-simulator-implementation-plan.md) — comprehensive plan for the Windows C#/.NET 8 CLI that replays logs over the NGX-1-USB (CLI design, auto-detection, playback engine, phases).
- [NGX-1-USB Implementation Plan](docs/ngx-1-implementation-plan.md) — earlier language-agnostic phased plan for the USB transmit interface.

