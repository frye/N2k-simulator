# N2k-simulator

Replays an [Expedition](https://www.expeditionmarine.com/) sailing-instrument log file over
a USB-connected **Actisense NGX-1-USB** gateway, re-transmitting the recorded session as live
**NMEA 2000** traffic. Point it at a `.csv` log and the recorded boat speed, wind, position,
heading and more reappear on the bus so chartplotters, mast displays and other N2K
instruments behave as if the boat were sailing the logged session again.

Built with **.NET 8 (Windows-only)** — Expedition is Windows-only, so the simulator is too.
A `N2kSim.Core` class library holds all engine logic (parsing, PGN packing, framing,
transport, playback) with **no console/UI coupling**, so a GUI can be added later that
reuses the same core; `N2kSim.Cli` is a thin command-line front end over it, and
`N2kSim.Demo` provides a local simulated gateway and browser instrument wall.

## Features

- **Faithful timeline replay** paced from the log's own UTC channel, with a speed multiplier
  (real time, faster, slower, or as-fast-as-possible).
- **Seek into the log** with `--start`, pre-rolling earlier records into channel state so the
  first emitted frames already reflect a complete, current snapshot.
- **Auto-detect** the Actisense gateway on USB (FTDI VID `0x0403`, "Actisense"/"NGX"/"NGT"
  descriptions), or pick a port explicitly; `--list-ports` shows what was found.
- **11 NMEA 2000 PGNs** packed with CANboat-correct scaling, units and byte order (see below).
- **BST binary** transport (default) or human-readable **N2K ASCII** for bring-up, plus a
  **dry-run** mode that prints frames as hex without opening a port.
- **Hardware-free local demo** with a loopback BST gateway and configurable GNX-inspired
  browser displays.
- **Loop** playback, optional **System Time** emission, and a global N2K **priority** override.
- Sparse channels are retained as last-known values; a PGN is emitted only when one of its
  source channels is fresh in the current record and all required inputs are known.

## Build & run
```
dotnet build N2kSim.sln
dotnet test N2kSim.sln
dotnet run --project src/N2kSim.Cli -- <logfile> [options]
```

Replay a log in real time, auto-detecting the gateway:
```
dotnet run --project src/N2kSim.Cli -- C:\ProgramData\Expedition\log\log-2026Jun11.csv -v
```
Preview frames as hex from 18:10 without hardware:
```
dotnet run --project src/N2kSim.Cli -- log.csv --start 18:10 --dry-run -v
```

## Local display demo

The demo stack uses the same BST frames as the real gateway, but carries them over loopback TCP.
Start the display host in one terminal:

```
dotnet run --project src/N2kSim.Demo
```

Open `http://127.0.0.1:5180`, then start sample playback in another terminal:

```
dotnet run --project src/N2kSim.Cli -- samples/sample-log.csv --gateway 127.0.0.1:2597 --loop --system-time
```

Use **Edit Displays** to add, remove, reorder and configure any number of instruments. Each
display supports a single-, dual- or triple-value layout and any data field decoded by the
simulator. The wall layout and day/night theme are saved in browser local storage.

The host listens on loopback only by default. Override the ports when needed:

```
dotnet run --project src/N2kSim.Demo -- --urls http://127.0.0.1:8080 --gateway-port 3597
dotnet run --project src/N2kSim.Cli -- samples/sample-log.csv --gateway 127.0.0.1:3597
```

This is a simulated Actisense transport boundary, not a kernel-level virtual USB device: it does
not appear in Device Manager and cannot be selected as a COM port by unrelated applications.

## CLI options

| Option | Alias | Default | Meaning |
|---|---|---|---|
| `<logfile>` (arg) / `--file` | `-f` | required | Expedition log file to replay. |
| `--port` | `-p` | auto-detect | Serial port (e.g. `COM7`). If omitted, auto-detect the Actisense. |
| `--speed` | `-s` | `1.0` | Speed multiplier: `>1` faster, `<1` slower, `0` = as fast as possible. |
| `--start` | `-t` | start of log | Begin at local `HH:mm[:ss]` (combined with the log's date) or a full date/time. Earlier records pre-roll state without emitting. |
| `--ascii` | | off | Use Actisense N2K ASCII transport instead of BST binary (debug/bring-up). |
| `--loop` | | off | Restart the log when it reaches the end. |
| `--system-time` | | off | Emit PGN 126992 System Time from each record's timestamp. |
| `--priority` | | per-PGN | Override N2K priority (0-7) on every emitted PGN. |
| `--dry-run` | | off | Encode and print frames as hex; do not open a port. |
| `--gateway` | | off | Send BST frames to a simulated gateway at `host:port`; mutually exclusive with `--port`, `--dry-run` and `--ascii`. |
| `--list-ports` | | — | List serial ports + likely Actisense devices, then exit. |
| `--verbose` | `-v` | off | Print each emitted PGN to stderr. |

Behavior: a missing `--port` and `--gateway` triggers auto-detection (one candidate is used; multiple ⇒ error
listing them; none ⇒ guidance to install the VCP driver / set BST mode); a missing `--start`
begins at the first record; the file is validated before the port is opened; `Ctrl+C` cancels,
flushes and closes the port cleanly.

## Supported PGNs

A PGN is produced only when at least one source channel is fresh in the record and all required
inputs are known. Emitted in this order each tick:

| PGN | Name | Source channel(s) | Scaling |
|---|---|---|---|
| 126992 | System Time (opt-in via `--system-time`) | 0 Utc | OLE date → days + 0.0001 s |
| 128259 | Speed, Water Referenced | 1 BSP | kn → m/s, 0.01 |
| 127250 | Vessel Heading (true) | 13 HDG | deg → rad, 0.0001 |
| 129025 | Position, Rapid Update | 48 Lat, 49 Lon | deg, 1e-7 |
| 129026 | COG & SOG, Rapid Update | 50 COG, 51 SOG | deg → rad / kn → m/s |
| 130306 | Wind Data (apparent) | 2 AWA, 3 AWS | reference = Apparent |
| 130306 | Wind Data (true, boat ref.) | 4 TWA, 5 TWS | reference = True (boat) |
| 128267 | Water Depth | 17 Depth | metres, 0.01 |
| 127257 | Attitude | 18 Heel → roll, 19 Trim → pitch | deg → rad, 0.0001 |
| 127245 | Rudder | 20 Rudder | deg → rad, 0.0001 |
| 127251 | Rate of Turn | 32 ROT | deg/s → rad/s, 3.125e-8 |
| 130316 | Temperature, Extended Range | 15 SeaTemp | C → K, 0.001 |

Speed and wind (128259, 130306) are hardware-validated; the rest are encoded per CANboat
definitions. Derived Expedition channels with no native PGN are never transmitted.

## Hardware setup

1. Install the Actisense VCP driver so the NGX-1-USB shows up as a COM port.
2. In Actisense Toolkit set output to **BST/N2K binary** and enable Tx for the target PGNs.
3. Power and terminate the N2K bus; connect the gateway. The port runs 115200 8N1.

## Documentation
- [NGX-1-USB Protocol / Developer Reference](docs/ngx-1-usb-protocol.md) — how to frame and transmit NMEA 2000 messages through the Actisense NGX-1-USB gateway.
- [Expedition Log File Format](docs/expedition-log-format.md) — on-disk log format, channel registry, and channel → NMEA 2000 PGN mapping.
- [N2k-simulator Implementation Plan](docs/n2k-simulator-implementation-plan.md) — comprehensive plan for the Windows C#/.NET 8 CLI that replays logs over the NGX-1-USB (CLI design, auto-detection, playback engine, phases).
- [NGX-1-USB Implementation Plan](docs/ngx-1-implementation-plan.md) — earlier language-agnostic phased plan for the USB transmit interface.
