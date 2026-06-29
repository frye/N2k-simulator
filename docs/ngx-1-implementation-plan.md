# Implementation Plan — NGX-1-USB Transmit Interface for N2k-simulator

**Goal:** Build a utility/component that reads Expedition log files and transmits the
corresponding NMEA 2000 messages onto a live N2K bus through an **Actisense NGX-1-USB**
gateway over its USB virtual COM port.

This plan is intentionally language-agnostic (language not yet chosen) and is paired with
the protocol reference in [`ngx-1-usb-protocol.md`](./ngx-1-usb-protocol.md).

---

## 1. Scope & assumptions

In scope:
- Open the NGX-1-USB virtual serial port.
- Encode N2K messages into the Actisense **BST binary** frames (`N2K_MSG_SEND` / 0x94).
- Transmit selected PGNs onto the bus, paced to realistic timing.
- Read an Expedition log file and map its fields → N2K PGNs.
- Optional: read back the gateway's Rx stream to verify transmission.

Out of scope (initially):
- Acting as multiple simulated source devices (the gateway exposes one source address).
- Full bidirectional N2K stack / address-claim management (handled by the gateway).
- A GUI (CLI/service first).

Key assumptions:
- The NGX-1 is configured (via Actisense Toolkit) to **BST/N2K binary** output and has
  **transmit enabled** for the target PGNs. (Confirm before coding — see protocol §2/§6.)
- Bus is powered and terminated.

---

## 2. Recommended technology choice

**Decided: C# / .NET 8 (Windows-only).** Expedition is Windows-only, so the simulator is
too; .NET has first-class Windows serial I/O, WMI device enumeration for auto-detect, a
shared `Core` library for a future GUI, and single-exe `dotnet publish`. Alternatives kept
for reference:

| Option | Serial lib | Why |
|---|---|---|
| **C# / .NET 8 (chosen)** | `System.IO.Ports.SerialPort` | Windows-first; WMI VID/PID auto-detect; GUI-ready Core; single self-contained .exe; `Span<byte>` packing. |
| Python | `pyserial` | Fastest to prototype; `struct` packing; weaker single-exe/Windows-GUI story. |
| Node.js / TypeScript | `serialport` | Good if a web UI is likely. |
| Go | `go.bug.st/serial` | Single static binary. |
| C/C++ | termios / Win32 COM | Only to reuse CANboat directly. |

**Recommendation:** C#/.NET 8 — see `docs/n2k-simulator-implementation-plan.md` for the
full Core/CLI/GUI split, auto-detection, and phased delivery; `struct`→`Span<byte>` and
`pyserial`→`System.IO.Ports.SerialPort`.


You can also crib directly from CANboat's `actisense-serial.c` (`writeMessage`) — it is
Apache-2.0 licensed.

---

## 3. Architecture

```
 Expedition log file
        │
        ▼
 ┌──────────────┐   parsed records   ┌──────────────┐   N2K field tuples   ┌──────────────┐
 │  Log Reader  │ ─────────────────► │ PGN Mapper / │ ───────────────────► │  N2K Encoder │
 │ (CSV parse)  │                    │  Scheduler   │                      │ (PGN payload)│
 └──────────────┘                    └──────────────┘                      └──────┬───────┘
                                                                                  │ payload bytes
                                                                                  ▼
                                                                        ┌──────────────────┐
                                                                        │  BST Framer      │  DLE/STX/ETX,
                                                                        │  (0x94 frame)    │  len, checksum,
                                                                        └────────┬─────────┘  DLE-escaping
                                                                                 │ frame bytes
                                                                                 ▼
                                                                        ┌──────────────────┐
                                                                        │ Serial Transport │  open/write/read
                                                                        │ (USB COM port)   │  115200 8N1
                                                                        └──────────────────┘
```

Proposed modules (names indicative):

1. **`serial_transport`** — open/configure/close the COM port; raw read/write; port
   discovery (find the Actisense by-id path).
2. **`bst_framer`** — pure functions: `frame(command, payload) -> bytes` and a stream
   parser `feed(bytes) -> [(command, payload), ...]`. Implements DLE escaping + checksum.
   *No I/O here* so it is unit-testable.
3. **`n2k_encoder`** — build the `N2K_MSG_SEND` payload `prio|pgn(LE)|dst|len|data`, plus
   per-PGN field packers (start with the PGNs the simulator actually needs).
4. **`pgn_definitions`** — table/registry of supported PGNs and their field layouts
   (seed from the CANboat database; only implement the ones in scope).
5. **`log_reader`** — parse Expedition log format into timestamped channel/value records.
6. **`scheduler`** — map log records to PGNs and emit them paced by log timestamps (real
   time or accelerated), respecting per-PGN max rates.
7. **`cli` / `app`** — wire it together; config (port, speed, PGN selection, playback
   speed, dry-run).

---

## 4. PGN scope (decide early)

Define the *minimum* set of PGNs the simulator must transmit from Expedition data.
Typical sailing/marine instrument PGNs:

| PGN | Name | Typical data from Expedition |
|---|---|---|
| 127250 | Vessel Heading | Heading |
| 128259 | Speed (water referenced) | Boat speed (STW) |
| 128267 | Water Depth | Depth |
| 129025 | Position, Rapid Update | Lat/Lon |
| 129026 | COG & SOG, Rapid Update | COG/SOG |
| 130306 | Wind Data | AWA/AWS (and/or TWA/TWS) |
| 128275 | Distance Log | Trip/total log |
| 130310/130311 | Environmental (temp, pressure) | Sea/air temp |

> **Action:** confirm which channels exist in the target Expedition logs and finalise this
> table. Each PGN here needs a field-packer in `n2k_encoder` (units, scaling, byte order
> per the CANboat definition).

---

## 5. Phased delivery

### Phase 0 — Discovery & setup (no code)
- [ ] Install Actisense VCP driver + Toolkit; identify the COM port.
- [ ] In Toolkit: set output mode to **BST/N2K binary**, enable **Tx** for target PGNs.
- [ ] Capture a short sample with NMEA Reader / CANboat to learn the real byte traffic.
- [ ] Obtain a representative Expedition log file and document its exact format/columns.

### Phase 1 — Framing core (pure, offline)
- [ ] Implement `bst_framer.frame()` (DLE/STX/ETX, len, checksum, DLE-doubling).
- [ ] Unit test against the worked example in protocol §3.4 →
      `10 02 94 0E 02 12 F1 01 FF 08 FF×8 59 10 03`.
- [ ] Implement `bst_framer.feed()` parser; round-trip test (frame→feed→equal).
- [ ] Add an escaping test with a payload containing `0x10` bytes.

### Phase 2 — Transport bring-up
- [ ] Implement `serial_transport` (open 115200 8N1, write, read, discovery).
- [ ] Send one hard-coded PGN (e.g. 127250) and confirm on the bus via a second tool
      (NMEA Reader / CANboat / a chartplotter). **This is the key integration milestone.**
- [ ] Add a `--dry-run` mode that prints frames as hex instead of writing.

### Phase 3 — N2K encoder + PGN packers
- [ ] Implement `n2k_encoder` send-payload builder.
- [ ] Implement field packers for the Phase-4 PGN subset (scaling, little-endian,
      reserved/NA bit patterns per CANboat).
- [ ] Unit test each packer against known-good byte vectors.

### Phase 4 — Log reader + scheduler
- [ ] Parse the Expedition log into timestamped records.
- [ ] Map records → PGNs; build `scheduler` with real-time and accelerated playback and
      per-PGN rate limiting.
- [ ] End-to-end: play a log file and watch live PGNs appear on the bus.

### Phase 5 — Robustness & polish
- [ ] Optional: parse the gateway Rx stream for loop-back verification.
- [ ] Optional: NGT startup/keep-alive (`0xA1`) if needed for your config.
- [ ] Reconnect/retry on port drop; clear error messages for "wrong mode"/"Tx disabled".
- [ ] Config file / CLI flags; logging; graceful shutdown.
- [ ] Optional: Actisense **N2K ASCII** transport as an alternative/debug backend.

---

## 6. Testing strategy

- **Unit (no hardware):** framer (checksum/escaping), each PGN packer (byte vectors),
  log parser. These give the most confidence and need no bus.
- **Loopback:** transmit and read back via the gateway's Rx stream; assert the PGN/data
  round-trips.
- **Hardware-in-the-loop:** confirm transmitted PGNs on an independent N2K display
  (chartplotter or NMEA Reader). Verify timing/rates look sane on the bus.
- **Soak:** play a long log; watch for buffer backups, drift, or dropped frames.

---

## 7. Risks & mitigations

| Risk | Impact | Mitigation |
|---|---|---|
| Gateway in wrong output mode | "Nothing happens" | Document Toolkit setup in Phase 0; detect/parse a known Rx frame to confirm mode. |
| Tx disabled / PGN not in Tx list | Silent no-op | Verify in Toolkit; add a self-test PGN and loop-back check. |
| Wrong field scaling/endianness | Garbage on displays | Test packers against CANboat byte vectors; validate on a real display. |
| Over-fast transmit | Bus errors/throttling | Rate-limit per PGN; pace from log timestamps. |
| DLE-escaping bug | Corrupt frames | Dedicated escaping unit tests incl. `0x10` payloads. |
| Single source address limitation | Can't simulate multi-device net | Accept for v1; document; revisit if multi-gateway needed. |

---

## 8. Definition of done (v1)

- A log file plays back and the expected PGNs are observed live on the N2K bus on an
  independent display, with correct values and plausible update rates.
- Framer and PGN packers covered by passing unit tests.
- Clear setup docs (driver, Toolkit mode, Tx enable) and CLI usage.

---

## 9. Immediate next actions

1. Confirm the PGN subset (§4) against a real Expedition log.
2. Language is decided: **C#/.NET 8** (see §2).
3. Implement & unit-test the BST framer against the worked example (Phase 1) — this can
   start before hardware is in hand.
