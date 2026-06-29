# Implementation Plan — N2k-simulator (Expedition log → Actisense NGX-1-USB playback)

## 1. Problem & approach

Build a **Windows-only command-line utility** that reads an Expedition log file and
"replays" the recorded session in real time (or scaled), translating each logged sample
into the appropriate **NMEA 2000** PGNs and transmitting them onto a live N2K bus through
a USB-connected **Actisense NGX-1-USB** gateway (BST binary protocol).

Design priorities:
- Faithful playback paced from the log's own `Utc` channel (channel 0, OLE date).
- A clean **core engine** with **no UI/console coupling**, so a GUI can be added later
  that reuses the exact same playback core.
- Sensible CLI ergonomics: log file, COM port, playback speed and start time are all
  optional flags; if the port is omitted, **auto-detect** the Actisense device; if start
  time is omitted, **default to the beginning of the log**.

Source specs (already in `docs/`):
- `expedition-log-format.md` — log structure, channel registry, `(channel,value)` sparse
  encoding, OLE-date time base, channel→PGN mapping, unit scaling.
- `ngx-1-usb-protocol.md` — BST binary framing (DLE/STX/ETX, checksum, escaping),
  `N2K_MSG_SEND` (0x94) payload layout, serial settings (115200 8N1), ASCII alternative.
- `ngx-1-implementation-plan.md` — prior language-agnostic plan (to be updated to C#).

## 2. Recommended language & runtime: **C# / .NET 8**

Rationale (supersedes the Python recommendation in the existing doc):
- **Windows-first:** Expedition only runs on Windows, so the simulator is Windows-only.
  .NET has first-class Windows serial I/O (`System.IO.Ports.SerialPort`).
- **Device auto-detection:** COM-port enumeration plus **WMI** (`Win32_PnPEntity` /
  `Win32_SerialPort`) gives device descriptions and **VID/PID**, so we can positively
  identify the FTDI-based Actisense (VID `0x0403`, description contains "Actisense"/"NGX").
- **GUI later, same core:** a `Core` class library can be shared unchanged by a future
  **WPF / WinUI 3 / Avalonia** front-end. The engine exposes async + events, never writes
  to the console directly.
- **Deployment:** `dotnet publish` produces a **single self-contained .exe** (no runtime
  install needed on the target boat PC).
- **Binary packing:** `Span<byte>` / `BinaryPrimitives` give precise, allocation-free
  little-endian PGN encoding and BST framing.

Trade-off vs Python: slightly more ceremony for v1, but far better Windows + GUI +
single-exe deployment story, which matches this product's constraints.

## 3. Solution structure

A single .NET solution `N2kSim.sln` with these projects:

```
N2kSim.sln
├─ src/
│  ├─ N2kSim.Core/        class library — all engine logic, no UI, no Console
│  │   ├─ Logs/           Expedition log parsing + channel registry + state model
│  │   ├─ Pgns/           PGN field packers + N2K unit scaling
│  │   ├─ Transport/      BST framer, serial transport abstraction, ASCII transport
│  │   ├─ Devices/        COM-port enumeration + Actisense auto-detection
│  │   └─ Playback/       scheduler/clock, PlaybackEngine, progress + events
│  └─ N2kSim.Cli/         console app (System.CommandLine) — thin shell over Core
└─ tests/
   └─ N2kSim.Tests/       xUnit unit tests (framer, packers, parser, detection, seek)
```

Future `src/N2kSim.Gui/` (WPF/WinUI/Avalonia) will reference `N2kSim.Core` only.

**GUI-readiness contract (critical):** `Core` must not call `Console.*`. The
`PlaybackEngine` exposes:
- `Task RunAsync(PlaybackOptions, CancellationToken)`
- events / `IProgress<PlaybackProgress>` (current log time, % complete, last PGN sent,
  messages/sec, errors).
- an `ISerialTransport` interface (real Windows impl + a `DryRun`/in-memory impl for
  tests and `--dry-run`).
The CLI subscribes to these and renders text; a GUI will subscribe and render widgets.

## 4. CLI design (`N2kSim.Cli`)

Built with **`System.CommandLine`**. Usage:

```
n2ksim <logfile> [options]
```

| Option | Alias | Default | Meaning |
|---|---|---|---|
| `<logfile>` (arg) / `--file` | `-f` | — (required) | Path to the Expedition log file. |
| `--port` | `-p` | auto-detect | Serial port, e.g. `COM5`. If omitted, auto-detect the Actisense. |
| `--speed` | `-s` | `1.0` | Playback speed multiplier. `>1` faster, `<1` slower; `0`/`max` = as fast as possible. |
| `--start` | `-t` | start of log | Where to begin: local `HH:mm[:ss]` (combined with the log's date) or a full date/time. Earlier records pre-roll state without emitting. |
| `--ascii` | | off | Use Actisense **N2K ASCII** transport instead of BST binary (debug/bring-up). |
| `--dry-run` | | off | Encode + print frames as hex; do **not** open a port. |
| `--list-ports` | | — | List COM ports with descriptions + which look like an Actisense, then exit. |
| `--loop` | | off | Repeat the log when it reaches the end. |
| `--system-time` | | off | Emit PGN 126992 System Time from each record's timestamp. |
| `--no-derived` | | on (skipped) | Derived channels are never emitted; flag documents/forces it. |
| `--priority` | | per-PGN | Override N2K priority (advanced). |
| `--verbose` / `-v` | | off | Per-message logging. |

Behavioral rules:
- **No port given →** run auto-detection (§7). Exactly one candidate ⇒ use it; multiple ⇒
  error listing them and ask the user to pass `--port`; none ⇒ error with setup guidance.
- **No start given →** begin at the first data record (log start).
- **No speed given →** real time (`1.0`).
- Validate the log file exists and parses before opening the port.
- `Ctrl+C` ⇒ cancel the `CancellationToken`, flush, close port, exit cleanly.

## 5. Architecture & module responsibilities

```
 logfile → LogReader → record stream ─┐
                                      ▼
                          PlaybackEngine (clock + current-state) 
                                      │ resolves changed channels → PGN tuples
                                      ▼
                            PgnMapper → PgnEncoder (scale + little-endian pack)
                                      ▼
                  ITransport ──► BstFramer (0x94, DLE/STX/ETX, checksum, escape)
                                      ▼
                         WindowsSerialTransport (SerialPort, 115200 8N1)
```

1. **`LogReader`** — parse 3 header lines into a `channel#→name` registry; stream data
   records as `IEnumerable`/`IAsyncEnumerable` of `LogRecord { Utc, IReadOnlyDictionary<int,double> }`.
   Skip `!`/blank lines; key strictly by channel number; tolerate unknown channels.
2. **`OleDate`** — convert channel 0/146 OLE Automation date ⇄ `DateTime` (UTC).
3. **`ChannelState`** — last-known value per channel (sparse encoding ⇒ retain state).
4. **`PgnMapper`** — translate current `ChannelState` into the set of PGNs to emit, applying
   the §6 channel→PGN mapping (incl. multi-message Wind Data 130306).
5. **`PgnEncoder`** + per-PGN packers — build N2K data bytes with correct SI scaling,
   resolution, little-endian order, and NA/reserved bit patterns (seed from CANboat).
6. **`BstFramer`** — pure `Frame(cmd, payload)` and `Feed(bytes)` parser; DLE doubling +
   checksum exactly per protocol §3.
7. **`ISerialTransport`** — `Open/Write/Read/Close`; `WindowsSerialTransport`,
   `AsciiTransport`, and `DryRunTransport` implementations.
8. **`DeviceDiscovery`** — enumerate ports, score Actisense candidates (§7).
9. **`PlaybackEngine`** — orchestrates: seek to start, pre-roll state, pace from `Utc`
   deltas (÷ speed), enforce per-PGN min intervals, emit, raise progress/events.

## 6. PGN scope (from active channels in the log)

Core set for v1 (all have active data in the sample logs):

| PGN | Name | Source channel(s) | Scaling |
|---|---|---|---|
| 127250 | Vessel Heading | 13 HDG (true) | deg→rad |
| 128259 | Speed, Water Referenced | 1 BSP | kn→m/s |
| 128267 | Water Depth | 17 Depth | metres (as-is) |
| 129025 | Position, Rapid Update | 48 Lat, 49 Lon | deg (1e-7 res) |
| 129026 | COG & SOG, Rapid Update | 50 COG, 51 SOG | deg→rad, kn→m/s |
| 130306 | Wind Data ×multiple | 2/3 AWA/AWS (apparent), 4/5 TWA/TWS (true boat), 6 TWD | deg→rad, kn→m/s |
| 127257 | Attitude | 18 Heel→roll, 19 Trim→pitch | deg→rad |
| 127245 | Rudder | 20 Rudder | deg→rad |
| 127251 | Rate of Turn | 32 ROT | deg/s→rad/s |
| 130316 | Temperature, Extended | 15 SeaTemp | °C→K |
| 126992 | System Time | 0 Utc | OLE→date+time |

Extended (Phase 5, GNSS detail): 129029 GNSS Position Data, 129539 GNSS DOPs (41 PDOP /
167 HPE), 129540 Satellites in View (43 GpsNum), using 39/46/47.

**Never emitted:** derived 147/148/272/373, 45 Altitude, 256 GPS tOffset.

Each PGN gets a dedicated packer with a known-good byte-vector unit test.

## 7. Actisense auto-detection (`DeviceDiscovery`)

1. Enumerate serial ports (`SerialPort.GetPortNames()`).
2. Enrich via **WMI** (`Win32_PnPEntity`/`Win32_SerialPort`) to obtain each port's
   friendly name, manufacturer, and **VID/PID**.
3. Score candidates: strong match if description/manufacturer contains "Actisense" or
   "NGX"/"NGT", or VID `0x0403` (FTDI) with a known Actisense PID; weak match for generic
   FTDI/USB-serial.
4. Resolution: exactly one strong candidate ⇒ select it; multiple ⇒ list and require
   `--port`; none ⇒ actionable error (install VCP driver / set BST mode / check cable).
5. `--list-ports` surfaces this table for the user without starting playback.

## 8. Playback engine algorithm

1. Parse headers + stream records (don't load whole file into memory; allow streaming).
2. Resolve **start index** from `--start` (offset from first `Utc`, or absolute UTC).
   Default = first record.
3. **Pre-roll:** apply every record *before* the start index to `ChannelState` **without
   sleeping or emitting**, so the first emitted PGNs reflect a complete, current snapshot.
4. From the start index, for each record:
   - `delay = (Utc[i] − Utc[i−1]) / speed`; await with cancellation (skip when speed = max).
   - update `ChannelState`; ask `PgnMapper` for PGNs whose inputs changed / are due,
     respecting each PGN's minimum transmit interval.
   - encode → frame → `ITransport.Write`; raise progress/events.
5. On end: stop, or restart if `--loop`.
6. Apply unit conversions centrally: kn→m/s ×0.514444, deg→rad ×π/180, °C→K +273.15,
   OLE date per spec §5.

## 9. Phased delivery

- **Phase 0 — Solution scaffold:** create `N2kSim.sln`, the three projects, CI-friendly
  `dotnet build`/`dotnet test`. No behavior yet.
- **Phase 1 — BST framer (pure):** `BstFramer.Frame/Feed`; unit-test against protocol
  §3.4 worked example `10 02 94 0E 02 12 F1 01 FF 08 FF×8 59 10 03`; escaping + round-trip
  tests.
- **Phase 2 — Log reader + OLE date:** parse headers + sparse records; OLE-date conversion
  tests; sparse/unknown-channel tolerance tests.
- **Phase 3 — PGN encoder + packers:** `N2K_MSG_SEND` payload builder + per-PGN packers
  for the §6 core set; byte-vector unit tests with correct scaling/endianness.
- **Phase 4 — Transport + discovery:** `WindowsSerialTransport` (115200 8N1),
  `DryRunTransport`, `DeviceDiscovery` (WMI + VID/PID). Hardware milestone: send one
  hard-coded PGN and confirm on an independent N2K display.
- **Phase 5 — Playback engine + CLI:** seek/pre-roll/pacing engine; wire `System.CommandLine`
  with all flags (file, port, speed, start, dry-run, ascii, list-ports, loop, verbose);
  end-to-end log playback on the bus.
- **Phase 6 — Robustness & polish:** rate limiting, reconnect/retry, clear errors for
  "wrong mode"/"Tx disabled", optional Rx loop-back verification, optional ASCII transport,
  graceful shutdown, structured logging.
- **Phase 7 — Documentation update:** migrate `docs/ngx-1-implementation-plan.md` and
  `README.md` off Python → C#/.NET 8 (see §11).

(GUI is explicitly **future work**: a `N2kSim.Gui` project referencing `N2kSim.Core`,
enabled by the §3 GUI-readiness contract. Not built in this effort.)

## 10. Testing strategy

- **Unit (no hardware):** framer checksum/escaping/round-trip; each PGN packer vs known
  byte vectors; log parser incl. OLE date + sparse handling; start-time seek/pre-roll;
  auto-detection scoring against mocked port/WMI data.
- **Dry-run:** `--dry-run` prints frames as hex for visual/diff verification with no bus.
- **Loop-back (with hardware):** read the gateway Rx (0x93) stream; assert PGN/data
  round-trips.
- **Hardware-in-the-loop:** confirm PGNs + plausible rates on an independent display.

## 11. Documentation update task (off Python → C#)

Update `docs/ngx-1-implementation-plan.md`:
- §2 "Recommended technology choice": replace the Python-v1 recommendation; make
  **C#/.NET 8** the primary choice, re-rank the table (.NET top) and explain the
  Windows-only + GUI-later + auto-detect + single-exe rationale.
- §3 Architecture: rename modules to the C# project/namespace layout in this plan
  (`N2kSim.Core` with `Logs`/`Pgns`/`Transport`/`Devices`/`Playback`), note the
  Core/CLI/GUI split and the no-Console contract.
- Phase tooling references: `pyserial`→`System.IO.Ports.SerialPort`, `struct`→
  `Span<byte>`/`BinaryPrimitives`; add CLI-flags + auto-detection bullets.
- §9 next actions: language is decided (C#); drop "choose language".
- Add the CLI parameter table and auto-detection behavior (this plan §4/§7).
Also update `README.md` doc links/blurb if it implies a different stack (it currently
doesn't name Python, so likely just add a one-line "Built with .NET 8 (Windows)" note).

## 12. Risks & mitigations

| Risk | Mitigation |
|---|---|
| Gateway in wrong output mode / Tx disabled | Document Toolkit setup; clear error hints; optional Rx loop-back self-test. |
| Wrong field scaling/endianness | Byte-vector unit tests per packer; validate on a real display. |
| Auto-detect picks wrong FTDI device | Require strong match; on ambiguity, list and demand `--port`. |
| Over-fast transmit floods bus | Per-PGN min-interval rate limiting; pace from log timestamps. |
| DLE-escaping bug corrupts frames | Dedicated escaping unit tests incl. `0x10` payloads. |
| Single gateway source address | Accept for v1; document (cannot simulate multi-device sources). |
