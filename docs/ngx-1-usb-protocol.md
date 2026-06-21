# Actisense NGX-1-USB — Developer / Protocol Reference

This document is the technical reference for talking to an **Actisense NGX-1-USB**
gateway from a host application in order to **transmit NMEA 2000 (N2K) messages onto
the bus**. It focuses on the *send* direction (host → gateway → N2K bus), which is what
the N2k-simulator needs, but also documents the receive direction for completeness.

> The NGX-1-USB is the successor to the well-known NGT-1-USB and is wire-compatible
> with the NGT-1 "BST" binary protocol when configured for it. Everything below is
> derived from the Actisense *NGT-1 / NMEA 2000 PC Interface Developer's Guide* and
> from the open-source [CANboat](https://github.com/canboat/canboat) reference
> implementation (`actisense-serial`), which has interoperated with these gateways for
> years.

---

## 1. Official documentation & resources

Primary sources (request the developer pack from Actisense if links rotate):

| Resource | Where | Notes |
|---|---|---|
| NGX-1 Product / Downloads page | https://actisense.com/products/nmea-2000-gateway-ngx-1/ | User manual, drivers, Toolkit |
| NGX-1 User Manual (PDF) | https://actisense.com/ → Downloads | Install, modes, LED behaviour |
| NGX-1 Toolkit Manual (PDF) | https://actisense.com/wp-content/uploads/2024/01/NGX-1-Toolkit-Manual-issue-1.0.pdf | Configures output mode, Tx/Rx PGN lists |
| NGT-1 Developer's Guide (PDF) | Actisense developer pack (request via support) | The authoritative BST protocol spec |
| CANboat `actisense-serial` | https://github.com/canboat/canboat/tree/master/actisense-serial | Working C reference for framing & send |
| CANboat PGN database | https://github.com/canboat/canboat/blob/master/docs/canboat.json | Open PGN field definitions (encoding) |

> **Licensing note:** The full NMEA 2000 PGN field definitions are owned by the NMEA
> and are technically license-restricted. The CANboat database is the de-facto open
> reference and is sufficient for development. For commercial shipping you should hold
> the appropriate NMEA 2000 license.

---

## 2. Physical / OS layer

- The NGX-1-USB enumerates as a **USB-serial (virtual COM port)** device (FTDI-based).
  - Windows: `COMx` (install the Actisense/FTDI VCP driver first).
  - Linux: `/dev/ttyUSB0` (or a stable `/dev/serial/by-id/...usb-Actisense...` path).
  - macOS: `/dev/tty.usbserial-*`.
- **Baud rate:** open the port at **115200 8N1** (CANboat's default for these gateways).
  The NGX-1 also supports higher rates (230400+) configurable in Toolkit; 115200 is the
  safe default. Over a true USB-CDC link the line rate is largely nominal, but set it
  anyway.
- No hardware flow control is required.

### Device output mode (IMPORTANT)
The NGX-1 can output in several formats selectable with the **Actisense Toolkit**:
- **Actisense BST / N2K binary** (a.k.a. "NGT compatible") ← *use this for the binary
  protocol described in §3.*
- **Actisense N2K ASCII** (human-readable text) ← *simpler alternative, see §5.*
- (Receive-only NMEA 0183 conversion modes — not relevant for N2K Tx.)

Before writing code, connect the unit to Toolkit once and confirm it is in the desired
mode and that the **Tx PGN list / "allow transmit"** permits the PGNs you intend to send.

---

## 3. BST binary protocol (the NGT-1 protocol)

### 3.1 Frame structure

Every message to/from the gateway is wrapped in a DLE-delimited frame:

```
DLE STX <command> <len> [<data> ...] <checksum> DLE ETX
```

Control bytes:

| Name | Value | Meaning |
|---|---|---|
| DLE  | `0x10` | Data Link Escape (frame delimiter / escape) |
| STX  | `0x02` | Start of frame (follows DLE) |
| ETX  | `0x03` | End of frame (follows DLE) |

Rules:
- `<command>` — message type (see §3.2).
- `<len>` — number of **unescaped** payload bytes (the real data length).
- `<data>` — the payload (`<len>` bytes before escaping).
- **DLE escaping / byte-stuffing:** any byte equal to `DLE (0x10)` that appears in
  `<len>`, `<data>`, or `<checksum>` must be **doubled** (`0x10 0x10`) on the wire so the
  receiver never mistakes it for a frame delimiter. The `DLE STX` / `DLE ETX` delimiters
  themselves are *not* doubled.
- **Checksum:** a single byte such that
  `(command + len + Σ data_bytes + checksum) mod 256 == 0`.
  Equivalently `checksum = (256 − ((command + len + Σ data) mod 256)) mod 256`.
  The checksum is computed over the **unescaped** bytes.

### 3.2 Command bytes

| Command | Value | Direction | Meaning |
|---|---|---|---|
| `N2K_MSG_RECEIVED` | `0x93` | gateway → host | An N2K message received from the bus |
| `N2K_MSG_SEND`     | `0x94` | host → gateway | Transmit an N2K message onto the bus |
| `NGT_MSG_RECEIVED` | `0xA0` | gateway → host | NGT/NGX-specific message |
| `NGT_MSG_SEND`     | `0xA1` | host → gateway | NGT/NGX-specific command (e.g. startup) |

### 3.3 Payload for `N2K_MSG_SEND` (0x94) — *this is what we transmit*

The data payload (before framing/escaping) is:

| Offset | Field | Size | Notes |
|---|---|---|---|
| 0 | Priority | 1 | N2K priority 0–7 (typ. 2, 3, or 6) |
| 1 | PGN (low byte)  | 1 | PGN, 3 bytes **little-endian** |
| 2 | PGN (mid byte)  | 1 | |
| 3 | PGN (high byte) | 1 | |
| 4 | Destination | 1 | `0xFF` (255) = broadcast; or a specific node address |
| 5 | Data length | 1 | number of N2K data bytes that follow (0–223) |
| 6… | Data | `len` | the PGN payload, packed per the PGN definition |

Notes:
- **There is no source-address field in the send payload.** The gateway transmits using
  its *own* NMEA 2000 source address (assigned via address-claim). You do not (and
  cannot) spoof an arbitrary source from a single gateway.
- **Fast-packet handling is automatic.** For PGNs whose payload exceeds 8 bytes, pass the
  *entire* assembled payload (up to 223 bytes). The gateway performs the NMEA 2000
  fast-packet fragmentation onto the CAN bus for you.
- Destination `0xFF` produces a broadcast (PDU2 / global) transmission, which is what
  most periodic data PGNs use.

### 3.4 Worked send example

Goal: broadcast **PGN 127250 (Vessel Heading)**, priority 2, 8 data bytes
`FF FF FF FF FF FF FF FF` (placeholder) to all nodes.

1. PGN 127250 = `0x01F112` → little-endian bytes `12 F1 01`.
2. Build the unescaped payload (`N2K_MSG_SEND` data):

   ```
   02            ; priority = 2
   12 F1 01      ; PGN 127250, little-endian
   FF            ; destination = broadcast
   08            ; data length = 8
   FF FF FF FF FF FF FF FF   ; 8 data bytes
   ```
   Payload length `len = 14` (0x0E).

3. Checksum so the unescaped frame sums to 0 mod 256:
   `command(0x94) + len(0x0E) + Σdata`.
   Σdata = 0x02+0x12+0xF1+0x01+0xFF+0x08 + (8×0xFF) = 525 + 2040 = 2565.
   Total = 148 + 14 + 2565 = 2727 → mod 256 = 167 (0xA7).
   checksum = (256 − 167) & 0xFF = `0x59`.

4. Final frame on the wire (no 0x10 bytes present, so no escaping needed):

   ```
   10 02 94 0E 02 12 F1 01 FF 08 FF FF FF FF FF FF FF FF 59 10 03
   └DLE STX┘ │  │  └payload (14 bytes, len=0x0E)──────────────┘ │ └DLE ETX┘
            cmd len                                            cksum
   ```

> Reference encoder: CANboat `actisense-serial.c` → `writeMessage()` builds exactly this
> frame; `parseAndWriteIn()` builds the `N2K_MSG_SEND` payload above.

### 3.5 Startup / keep-alive (NGT-1 behaviour)

On a *raw serial* NGT-1, CANboat sends an `NGT_MSG_SEND (0xA1)` "startup / receive all
PGNs" sequence at open and re-pings every ~20 s. For the **USB** gateway in BST mode this
is generally **not required for transmitting** (it matters for telling the device which
PGNs to *forward to the host*). For a pure transmitter you can usually skip it; keep it on
the implementation backlog as an optional robustness step and configure Rx/Tx filtering in
Toolkit instead.

---

## 4. Receiving (for monitoring / verification)

When the gateway forwards a bus message it sends command `0x93` with payload:

| Field | Size | Notes |
|---|---|---|
| Priority | 1 | |
| PGN | 3 | little-endian |
| Destination | 1 | |
| Source | 1 | (present on Rx, absent on Tx) |
| Timestamp | 4 | ms since device start, little-endian |
| Data length | 1 | |
| Data | n | |

Parsing the Rx stream is useful to confirm your transmitted PGNs actually appear on the
bus (loop-back verification) and to read the gateway's own address claim.

---

## 5. Simpler alternative: Actisense N2K ASCII mode

If implementing the binary framing is undesirable, switch the NGX-1 (via Toolkit) to
**Actisense N2K ASCII** output. In this mode messages are newline-terminated ASCII,
which is far easier to generate/parse and debug, at the cost of a little bandwidth.

Send-direction line format (per the Actisense N2K ASCII application note):

```
A<DDHHMMSS.mmm> <src><dst><P> <PGN> <data-hex>\r\n
```

- The leading `A` marks an Actisense N2K ASCII record.
- `<src><dst><P>` packs source, destination and priority.
- `<PGN>` and `<data-hex>` are hexadecimal.

Pros: trivial to emit and log; great for early bring-up.
Cons: vendor-specific text format; binary BST is the more widely documented path and is
what CANboat / most libraries speak. **Recommendation:** pick *one* mode and standardise;
binary BST (§3) is the default recommendation for a production transmitter, ASCII is a
great bring-up/debug aid.

---

## 6. Gotchas & operational notes

- **Set the device mode first.** Code that speaks BST to a unit configured for ASCII (or
  vice-versa) will appear "dead". Verify mode in Toolkit.
- **Tx must be permitted.** The gateway has a configurable transmit-enable / Tx PGN list.
  If transmits silently do nothing, check this in Toolkit.
- **Respect N2K transmit rates.** Most periodic PGNs have a defined interval (e.g. heading
  ~10 Hz, position ~1 Hz). Flooding the bus faster than spec can cause problems and may be
  throttled. Pace your sends from the log timestamps.
- **One source address.** All your messages leave the bus under the gateway's single
  source address. You cannot reproduce a multi-device network's distinct sources from one
  NGX-1.
- **Bus power & termination.** The NGX-1 must be on a properly powered, terminated N2K
  backbone to transmit; an unpowered/unterminated bus will fail silently.
- **Little-endian everywhere** for PGN and multi-byte numeric fields.
- **DLE doubling is mandatory** — a payload byte of `0x10` that is not doubled corrupts
  the frame.

---

## 7. Quick reference card

```
Frame:     DLE STX  CMD  LEN  [DATA...]  CKSUM  DLE ETX
DLE=0x10 STX=0x02 ETX=0x03   (double any 0x10 in LEN/DATA/CKSUM)
Send cmd:  0x94 (N2K_MSG_SEND)
Send data: PRIO | PGN(3, little-endian) | DST | LEN | DATA[LEN]
Checksum:  (CMD + LEN + ΣDATA + CKSUM) mod 256 == 0
Source:    chosen by gateway (not in payload)
Broadcast: DST = 0xFF
Port:      USB virtual COM, 115200 8N1
```
