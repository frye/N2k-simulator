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
- **OpenCPN network output** over UDP (default) or TCP, alongside the gateway or in
  network-only mode without hardware. Native NMEA 2000 is the default; optional NMEA 0183
  conversion runs alongside N2K on a separate port for other navigation apps.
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
| `--network [udp\|tcp]` | | off; UDP when enabled | Also transmit native N2K to the network. |
| `--network-only` | | off | Network output without serial hardware or the demo gateway; defaults to UDP unless `--network tcp` is supplied. |
| `--network-format` | | `n2k` | `n2k` for Actisense ASCII RAW only, or `nmea0183` to add converted NMEA 0183 alongside N2K on a separate port. Requires network output. |
| `--network-address` | | UDP: `255.255.255.255`; TCP: `0.0.0.0` | IPv4 UDP destination or TCP listening address. |
| `--network-port` | | `10110` | N2K UDP destination port or TCP listening port, from 1 to 65535. |
| `--nmea0183-port` | | `10111` | Additional NMEA 0183 UDP destination or TCP listening port. Requires `--network-format nmea0183`; must differ from `--network-port`. |
| `--network-interface` | | OS routing | Local IPv4 address to bind the UDP sender to, useful with multiple adapters or a VPN. UDP only. |
| `--wait` | | off | TCP only: wait for the first client on either enabled network port before starting playback. Later disconnections do not pause playback. |
| `--list-ports` | | — | List serial ports + likely Actisense devices, then exit. |
| `--verbose` | `-v` | off | Print each emitted PGN to stderr. |

Behavior: a missing `--port` and `--gateway` triggers auto-detection (one candidate is used; multiple ⇒ error
listing them; none ⇒ guidance to install the VCP driver / set BST mode); a missing `--start`
begins at the first record; the file is validated before the port is opened; `Ctrl+C` cancels,
flushes and closes the port cleanly.

## Interactive playback seeking

When running in a terminal, use **Right** to move forward 5 seconds, **Down** forward
60 seconds, **Left** back 5 seconds, and **Up** back 60 seconds. These are recording
seconds, independent of the playback speed multiplier.

Press **T** to pause playback and enter a time elapsed from the **start of the
recording**, not from `--start` or the current wall clock. Enter `HH:MM:SS`, `MM:SS`,
or a number of seconds (fractional seconds are accepted), then press **Enter** to
seek and resume. **Esc** cancels the input and resumes without seeking. Invalid
input keeps playback paused and displays an error.

Seeks are clamped to the recording's start and end. The application displays the
resulting elapsed position, rebuilds sparse instrument state from earlier records,
and sends the known snapshot to every enabled gateway/N2K/NMEA 0183 output before
continuing. TCP connections and UDP endpoints remain open across seeks. Reaching
the end completes playback, or restarts it with `--loop`.

Interactive playback buffers the recording in memory so it can seek backwards.
Keyboard controls are disabled when standard input or standard error is redirected;
non-interactive playback remains streaming unless `--loop` is enabled.

## OpenCPN on the local network

**No NMEA 0183 conversion is needed.** OpenCPN 5.10+ receives native NMEA 2000 over UDP
and TCP in supported Actisense formats. Network output defaults to **Actisense ASCII RAW**
(also called Yacht Devices RAW), not the BST transmit commands sent to the USB gateway.
The existing serial `--ascii` option is independent of the network format.

Broadcast to the LAN without hardware:

```powershell
dotnet run --project src\N2kSim.Cli -- samples\sample-log.csv --network-only --loop --system-time
```

Add UDP output to a real Actisense replay:

```powershell
dotnet run --project src\N2kSim.Cli -- log.csv --port COM5 --network udp
```

UDP sends one complete CRLF-terminated CAN record per datagram. Its default destination
is `255.255.255.255:10110`; the OS selects the outgoing interface. For a specific LAN,
use its subnet broadcast address and the laptop's local IPv4 address, or send directly to
the computer running OpenCPN:

```powershell
dotnet run --project src\N2kSim.Cli -- log.csv --network-only --network udp --network-address 192.168.1.255 --network-interface 192.168.1.42
```

For TCP, OpenCPN connects to the simulator's listener:

```powershell
dotnet run --project src\N2kSim.Cli -- samples\sample-log.csv --network-only --network tcp --wait --loop --system-time
```

The TCP listener binds to `0.0.0.0:10110` by default, accepting clients on all IPv4
interfaces. In OpenCPN, use the laptop's **actual LAN IP**, not `0.0.0.0`. Use
`--network-address` to restrict the listener to a particular interface. Without `--wait`,
playback starts immediately even with no clients. With `--wait`, it starts on the first
connection; Ctrl+C cancels the wait. Late or reconnected clients receive only subsequent
records, and client disconnects never pause playback. Multiple TCP clients are supported.
Slow clients are disconnected with a warning if writes time out or their 256-record queue
fills, rather than delaying other outputs. Finite playback drains queued TCP records on
shutdown, with a bounded wait and a warning for undelivered records.

In **OpenCPN > Options > Connections**, add a **Network** connection:

1. Select **UDP** or **TCP** and port **10110** (or the configured port).
2. For UDP broadcast, enter the broadcast destination used by the simulator (default
   `255.255.255.255`); OpenCPN's UDP input listens on the selected port on all local
   interfaces. For TCP, enter the simulator laptop's LAN address.
3. Select **NMEA 2000** as the data protocol and enable input. Leave output disabled.
   The Actisense RAW format is detected automatically.
4. Use the NMEA debug window to inspect reception. Enable the Dashboard plugin for
   instrument fields that are not displayed by OpenCPN core.

Allow incoming TCP on the simulator laptop and incoming UDP on the OpenCPN computer in
Windows Firewall as appropriate for your **private** network. No firewall rules are
changed by the simulator. Wi-Fi client isolation, VPN routing and blocked broadcasts can
prevent reception; use an explicit interface or unicast destination when needed. UDP
broadcast is not guaranteed across subnets. These streams are unencrypted and
unauthenticated: use a trusted LAN or restrict the bind address.

Every currently emitted PGN is transmitted, including both wind references and optional
system time. OpenCPN does **not** necessarily display every PGN: its documented list does
not include all simulator outputs, notably 126992, 127251 and 130316. Transmission does
not imply display support. The stream uses simulated source address `00`; it does not
represent the physical Actisense gateway's assigned bus address. All current messages fit
one CAN frame; future fast-packet PGNs require additional framing support.

`--network-only` cannot be combined with `--port`, `--gateway` or `--ascii`. Network
output cannot be combined with `--dry-run`, which remains free of serial and network I/O.
Network endpoint options require `--network` or `--network-only`.

References: [Actisense's OpenCPN setup guide](https://actisense.com/knowledge-base/nmea-2000/w2k-2-nmea-2000-to-wifi-gateway/using-opencpn-with-the-actisense-w2k-1-nmea-2000/),
[OpenCPN's supported PGNs](https://opencpn.org/wiki/dokuwiki/doku.php?id=opencpn:manual_basic:set_options:connections:nmea2000),
and the [Actisense ASCII RAW format](https://github.com/Actisense/SDK/blob/main/docs/DataFormats/Ascii/can-frame-ascii-A.md).
ASCII RAW is used because the N2K ASCII parser in OpenCPN 5.10.2 and 5.12.0 does not
retain partial lines across TCP receive events, whereas its RAW parser does.

## NMEA 0183 for mobile navigation apps

Use `--network-format nmea0183` to transmit NMEA 0183 **alongside** native N2K from the
same replay. N2K remains on port **10110** (`--network-port`); NMEA 0183 uses port
**10111** (`--nmea0183-port`). Both share the selected UDP/TCP transport, address and
UDP interface. The application prints both labeled endpoints at startup. Formats
are never mixed on one port, and equal port numbers are rejected.

Omitting this option, or selecting `--network-format n2k`, transmits only native N2K
on the network. An attached Actisense gateway always receives NMEA 2000.
For TCP, `--wait` delays both outputs until the first client connects to either port;
it does not require clients on both ports.

UDP broadcast with an Actisense gateway:

```powershell
dotnet run --project src\N2kSim.Cli -- log.csv --port COM7 --network udp --network-format nmea0183 --system-time
```

Hardware-free TCP for a phone or tablet:

```powershell
dotnet run --project src\N2kSim.Cli -- log.csv --network-only --network tcp --network-format nmea0183 --wait --system-time
```

Connect the mobile device to the same LAN. In its NMEA connection settings, select
**NMEA 0183**, the chosen transport, and port **10111** (or `--nmea0183-port`). OpenCPN
can simultaneously receive native N2K on port **10110** (or `--network-port`). TCP clients
connect to the laptop's LAN IP. UDP receivers listen on the destination port; use
`--network-address` for unicast to a particular device if broadcasts are blocked.
Disable client output to avoid sending commands back to this transmit-only simulator.

Each emitted PGN is converted into one ASCII sentence with an XOR checksum, CRLF ending,
and a maximum length of 82 bytes. UDP sends one sentence per datagram; TCP carries the
same sentences as a stream. Conversion reuses the PGN decoder, so rounding reflects the
already-encoded N2K values rather than bypassing PGN scaling.

| Source PGN | Sentence | Data |
|---|---|---|
| 126992 | ZDA | UTC date/time; emitted when `--system-time` is enabled. |
| 128259 | VHW | Water speed in knots and km/h; unknown headings left blank. |
| 127250 | HDT | True heading in degrees. |
| 129025 | GLL | Latitude/longitude in degrees and minutes, hemispheres, log UTC time. |
| 129026 | VTG | True course, speed over ground in knots and km/h. |
| 130306 | MWV | Apparent (`R`) or boat-referenced true (`T`) wind, angle 0-360 degrees, speed in knots. |
| 128267 | DPT | Depth and transducer offset in metres. |
| 127257 | XDR | Known pitch and roll angles in degrees, named `PITCH` and `ROLL`. |
| 127245 | RSA | Primary rudder angle in degrees; second rudder unavailable. |
| 127251 | ROT | Signed rate of turn in degrees per **minute**. |
| 130316 | MTW | Sea temperature in Celsius. |

Position is supplied through **GLL + VTG**, not an invented GNSS satellite/fix-quality
report. Timestamps follow the recorded session, including its date in ZDA, rather than
the current wall clock. Unknown magnetic headings and other unavailable fields are not
replaced with zero. Invalid values or unsupported conversions report an error rather than
silently emitting misleading sentences. NMEA 0183 does not preserve PGN IDs, priority,
source/destination addresses or every N2K field.

iNavX documents support for GLL, VTG, and the usual instrument sentences over TCP/UDP.
Navionics features, device-connection settings and accepted fields vary by app version
and platform; not every sentence above will be displayed. This simulator does not generate
AIS targets. Use `--system-time` when a receiver's depth-logging setup requires ZDA.
Device-side iNavX/Navionics reception still needs to be checked on the actual app.

References: [iNavX NMEA client settings and supported sentences](https://www.inavx.com/tcpip-nmea-client),
[Navionics NMEA depth/GPS sentence guidance](https://sonarserver.com/us/2015/03/30/nmea-sentences-received-by-navionics-app/),
and [Garmin's Navionics depth/Wi-Fi setup guidance](https://support.garmin.com/en-US/?faq=uciePcdwoa4f1XK8RqP1M9).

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
