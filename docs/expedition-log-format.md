# Expedition Log File Format Specification

Status: **Draft v0.1** — initial spec derived from analysis of three recorded sessions
(`log-2026Jun04.csv`, `log-2026Jun07.csv`, `log-2026Jun11.csv`). The goal of this
document is to describe the on-disk format precisely enough to read a log back and
re-emit the data as **NMEA 2000** messages for playback.

> Scope note: This spec documents what was observed in the sample files plus the
> channel registry the files declare. Items that could not be confirmed from the data
> alone (notably some physical **units**) are explicitly flagged **[VERIFY]**. They must
> be confirmed against the recording boat's Expedition configuration before they are
> trusted for N2K scaling.

---

## 1. Overview

Expedition (by Expedition Marine) records instrument data to a flat CSV-style text file.
A log is a stream of timestamped samples. Most numeric instrument "channels" are
identified by a **stable integer channel number**, not by column position. Each data
record is a **sparse list of `(channel, value)` pairs**, so only channels that have a
fresh value at that instant are written.

Key properties relevant to playback:

- **Line-oriented, comma-separated**, UTF-8/ASCII text, one record per line.
- The first lines are **headers** (channel registry + version); the remainder are **data records**.
- Records are written in **time order** (monotonic non-decreasing timestamp).
- Sampling is roughly **1 Hz per record type**, with two interleaved record types giving
  an aggregate of ~2 records/second (see §4).
- Values are **decimal text** (e.g. `4.451`, `-122.4881779`); fields are sparse and
  channel-keyed, so a robust reader must key by channel number, never by position.

---

## 2. File structure

A file consists of exactly **three header lines** followed by N data lines:

```
Line 1: <name header>      names of channels, human readable
Line 2: <number header>    channel numbers, 1:1 aligned with line 1
Line 3: <version header>   software/format version
Line 4..N: <data records>  sparse (channel,value) pairs
```

### 2.1 Line 1 — Name header
Comma-separated **display names**, e.g.:

```
!Boat,Utc,BSP,AWA,AWS,TWA,TWS,TWD,RudderFwd,Leeway,Set,Drift,HDG,AirTemp,SeaTemp,...
```

- The first token is the literal `!Boat`.
- These are friendly labels only; they may contain spaces (e.g. `GPS time`, `Load S`,
  `User 0`) and symbols (e.g. `TWD+90`, `Burn%`, `FStay+Tack`).

### 2.2 Line 2 — Number header
Comma-separated **channel numbers**, positionally aligned 1:1 with Line 1, e.g.:

```
!boat,0,1,2,3,4,5,6,7,10,11,12,13,14,15,16,17,...
```

- The first token is the literal `!boat` (sentinel; not a numeric channel).
- Every subsequent token is the integer channel number for the same column in Line 1.
- This pair of header lines **defines the name⇄number registry** for the file. The full
  declared registry observed in the samples is reproduced in [Appendix A](#appendix-a--declared-channel-registry).
- The channel numbers are **not contiguous** (gaps exist, e.g. 7 → 10, 30 → 32). Always
  parse the mapping from the header rather than assuming a fixed numbering.

### 2.3 Line 3 — Version
A single token of the form `!v<version>`, e.g.:

```
!v12.7.16
```

Observed values: `!v12.7.16` and `!v12.7.11`. This is the Expedition version that wrote
the file; the data layout was identical across these versions. A reader should record it
but not depend on a specific value.

### 2.4 Lines 4..N — Data records
See §3.

### 2.5 Lexical rules
- Field separator: `,` (comma). No quoting or escaping was observed.
- Any line whose first character is `!` is a **header/metadata line**, not data.
- A robust reader should **skip blank lines** and any line beginning with `!`.
- Decimal point is `.`; no thousands separators; no scientific notation observed
  (very small values appear in plain decimal, e.g. `0.000034`).

---

## 3. Data record encoding

Each data record is a flat, even-length list of tokens interpreted as **`(channel, value)`
pairs**:

```
ch0,val0,ch1,val1,ch2,val2, ... ,chK,valK
```

Example (full instrument record):

```
0,46177.291671,1,0.000,2,131.1,3,14.03,4,131.1,5,14.03,6,209.2,13,78.1,15,15.85,17,5.25,18,-1.44,19,-0.10,20,0.96,32,-0.03,...
```

Parsing rules:

1. Split the line on commas.
2. The token count is **always even**; iterate in steps of two.
3. The first token of each pair is the **integer channel number**; the second is the
   **value** for that channel (decimal text).
4. The **first pair is always channel `0` (`Utc`)** — the record timestamp (§5).
5. Channels are **sparse**: a channel is present in a record only when it has a value to
   report at that time. Absence ≠ zero. A reader must retain last-known values per channel
   if it needs a "current state" snapshot (important for N2K, see §7).
6. Channel order within a record follows ascending channel number in the samples, but a
   reader should **not** rely on ordering — key strictly by channel number.

There is no explicit record terminator other than the newline, and no checksum.

---

## 4. Record types (cadence)

Two record "shapes" dominate the samples. Both are valid data records under §3; they
differ only in which channels they carry. Recognizing them is useful for playback timing
but is **not required** for correctness — a channel-keyed reader handles both transparently.

| Type | Channels present | Approx share | Cadence |
|------|------------------|--------------|---------|
| **A — Full instrument record** | `0` plus the full active set (BSP, AWA, AWS, TWA, TWS, TWD, HDG, SeaTemp, Depth, Heel, Trim, Rudder, ROT, GPS group, Lat/Lon, COG/SOG, …) | ~21% | ~1 Hz |
| **B — Derived-wind record** | exactly `0,147,148,272,373` (`Utc`, `TWD+90`, `TWD-90`, `TWDTwisted`, `TWSGradient`) | ~76% | ~1 Hz |

Notes:
- Records A and B **interleave**, each at ~1.04 s median spacing, so the file advances at
  ~2 records/s overall.
- Minor variants of A occur where individual channels drop out for a sample (e.g. `Depth`
  or a GPS quality field momentarily missing). This is the normal consequence of sparse
  encoding — handle it generically.
- Type B carries only **Expedition-derived** quantities (laylines / twist / gradient).
  These have **no native NMEA 2000 PGN** and are normally **not** replayed onto the bus
  (see §6 and §7.3).

---

## 5. Time encoding (`Utc`, channel 0)

- Channel `0` (`Utc`) and channel `146` (`GPS time`) are **OLE Automation dates**:
  floating-point **days since 1899-12-30 00:00:00**, in **UTC**.
- Conversion: `timestamp_utc = epoch_1899_12_30 + timedelta(days=value)`.
  - Example: `46177.291671` → `2026-06-04 07:00:00.37 UTC`.
- Resolution is sub-second; the fractional part encodes time of day.
- `Utc` (0) is the record/log clock; `GPS time` (146) is the GNSS-reported time and may
  differ slightly. Channel `256` (`GPS tOffset`) is the small offset between them
  (≈ `Utc - GPS time`, units = days).
- For playback timing, **drive the schedule from channel `0`**: compute the delta between
  consecutive records' `Utc` values and sleep that long (optionally scaled by a
  playback-speed factor) before emitting the next record's messages.

---

## 6. Active channels (observed) and NMEA 2000 mapping

These are the channels that actually carried data in the sample logs, with observed
ranges and the recommended NMEA 2000 PGN for playback. Unit columns marked **[VERIFY]**
must be confirmed against the boat config before scaling into N2K (which uses strict SI
units).

Conventions assumed for Expedition values (sailing-instrument norms):
- Speeds in **knots**; angles-relative in **degrees, signed** (`+` = starboard, `−` = port);
  directions in **degrees true, 0–360**; temperatures in **°C**; lat/lon in **decimal
  degrees** (`+` = N / E).

| Ch | Name | Meaning | Unit (assumed) | Observed range | N2K PGN (playback target) | N2K field / notes |
|----|------|---------|----------------|----------------|---------------------------|-------------------|
| 0  | Utc | Record timestamp | OLE date (days, UTC) | 46177.29–46185.19 | 126992 *System Time*; also stamps every PGN | Drives playback clock (§5) |
| 1  | BSP | Boat speed (through water) | knots | 0–9.45 | **128259** *Speed, Water Referenced* | Speed Water Referenced (m/s) |
| 2  | AWA | Apparent wind angle | deg, signed | −179.8–179.9 | **130306** *Wind Data* | Wind Angle (rad), Reference = `Apparent` (2) |
| 3  | AWS | Apparent wind speed | knots | 0–25.95 | **130306** *Wind Data* | Wind Speed (m/s), Reference = `Apparent` |
| 4  | TWA | True wind angle (boat-referenced) | deg, signed | −179.8–179.7 | **130306** *Wind Data* | Reference = `True (boat referenced)` (3) — see §7.2 |
| 5  | TWS | True wind speed | knots | 0–25.89 | **130306** *Wind Data* | Wind Speed (m/s) |
| 6  | TWD | True wind direction | deg true, 0–360 | 0–360 | **130306** *Wind Data* | Reference = `True (ground referenced)` — see §7.2 |
| 13 | HDG | Heading | deg **true** (confirmed) | 0–359.9 | **127250** *Vessel Heading* | Heading (rad); Reference = `True`. Confirmed true: mean(HDG−COG) ≈ 1.5° on straight legs (a magnetic heading would offset ~15.5° from true COG). |
| 15 | SeaTemp | Sea/water temperature | °C | 12.37–16.09 | **130316** *Temperature, Extended* (or 130312) | Temperature (K); Source = `Sea Temperature` |
| 17 | Depth | Water depth | **metres** (confirmed) | 2.38–258.04 | **128267** *Water Depth* | Depth (m); offset field separate. Confirmed metres: global max 258 ⇒ ~78 m if feet, far too shallow for these basins (real soundings exceed 600 ft / 180 m). |
| 18 | Heel | Heel / roll | deg, signed | −44.03–35.27 | **127257** *Attitude* | Roll (rad) |
| 19 | Trim | Fore/aft trim / pitch | deg, signed | −4.82–1.94 | **127257** *Attitude* | Pitch (rad) |
| 20 | Rudder | Rudder angle | deg, signed | −45.54–45.72 | **127245** *Rudder* | Position (rad) |
| 32 | ROT | Rate of turn | **deg/s** (confirmed) | −17.04–18.44 | **127251** *Rate of Turn* | Rate (rad/s). Confirmed deg/s: matches numerically-differentiated HDG ~1:1 during turns. |
| 39 | GpsMethod | GNSS fix method/quality | enum | 1 | **129029** *GNSS Position Data* | Method/Type of system field |
| 41 | PDOP | Position dilution of precision | ratio | 0.39–1.48 | **129539** *GNSS DOPs* | PDOP (and/or HDOP) |
| 43 | GpsNum | Satellites in use | count | 13–20 | **129029** / **129540** | # of SVs |
| 45 | Altitude | GNSS antenna altitude (masthead) | m, datum-offset | −59.21–−26.97 | — | **Ignore for playback.** Antenna is at the masthead (~65 ft / ~20 m above waterline); value carries a datum offset and is not meaningful for sailing. Do not emit. |
| 46 | GeoSep | Geoidal separation | m | −18.53–0 | **129029** *GNSS Position Data* | Geoidal Separation (m) |
| 47 | GpsMode | GNSS mode (2D/3D) | enum | 3 | **129029** | Mode/integrity field |
| 48 | Lat | Latitude | decimal deg, +N | 47.527–47.713 | **129025** *Position Rapid Update* + **129029** | Latitude |
| 49 | Lon | Longitude | decimal deg, +E | −122.512–−122.348 | **129025** + **129029** | Longitude |
| 50 | COG | Course over ground | deg **true** (confirmed) | 0–360 | **129026** *COG & SOG, Rapid Update* | COG (rad); COG Reference = `True` (GPS COG is true by definition) |
| 51 | SOG | Speed over ground | knots | 0–9.06 | **129026** *COG & SOG, Rapid Update* | SOG (m/s) |
| 146 | GPS time | GNSS UTC time | OLE date (days, UTC) | as Utc | **126992** / **129029** | GNSS time reference |
| 167 | HPE | Horizontal position error | m | 5.41–9.33 | **129539** *GNSS DOPs* (approx) | No exact field; map to HDOP-derived or omit |
| 256 | GPS tOffset | Utc − GPS time | days | ~0–0.0002 | — | Derived; not emitted |
| 147 | TWD+90 | Derived layline (TWD+90°) | deg | 0–360 | — | **Derived; do not emit** (§7.3) |
| 148 | TWD−90 | Derived layline (TWD−90°) | deg | 0–360 | — | **Derived; do not emit** |
| 272 | TWDTwisted | Twisted TWD | deg | 0–360 | — | **Derived; do not emit** |
| 373 | TWSGradient | Gradient TWS | knots | 0–25.89 | — | **Derived; do not emit** |

> The remaining channels in [Appendix A](#appendix-a--declared-channel-registry) are
> declared by the file header but carried **no data** in the sample logs (e.g. engine,
> rigging loads, hydraulics, battery banks, user channels). A reader must still tolerate
> them appearing in future logs; map them as needed using the same approach.

---

## 7. Playback to NMEA 2000 — implementation guidance

### 7.1 Pipeline
1. **Parse headers** (lines 1–2) into a `channel_number → name` map; capture version (line 3).
2. **Stream data records**; for each, build a `{channel: value}` dict via §3.
3. **Maintain a "current state"** dictionary of last-known values per channel, updated on
   every record (because encoding is sparse).
4. **Schedule** using channel `0` deltas (§5); apply optional speed scaling / loop.
5. **Translate** state into PGNs (§6) and transmit on the bus.

### 7.2 Wind: collapsing four Expedition channels into PGN 130306
Expedition exposes apparent (AWA/AWS), boat-referenced true (TWA/TWS) and ground-referenced
true (TWD) wind separately. NMEA 2000 `130306` carries **one** angle+speed+reference per
message. Emit **multiple 130306 messages** with different `Wind Reference` codes:
- Apparent: `AWA`,`AWS`, reference = Apparent.
- True (boat referenced): `TWA`,`TWS`, reference = True (boat referenced).
- True (ground referenced / direction): derive angle from `TWD` (and heading) or emit
  `TWS` with True (ground referenced). Confirm which references your downstream consumers
  expect.

### 7.3 Derived channels
`147` (TWD+90), `148` (TWD−90), `272` (TWDTwisted), `373` (TWSGradient) are Expedition
**computed** quantities (laylines, twist, gradient). They have **no standard PGN** and
should **not** be put on the bus during playback; they can be recomputed by any consumer
from the primary wind data if needed.

### 7.4 Units & scaling (critical)
NMEA 2000 uses SI units with fixed scale factors. The reader/encoder must convert:
- knots → m/s: `× 0.514444`
- degrees → radians: `× π/180`
- °C → K: `+ 273.15`
- OLE date → POSIX/N2K date+time (days/seconds): see §5.
Resolve every **[VERIFY]** unit in §6 before shipping, because a wrong unit silently
produces plausible-but-wrong N2K data. **Resolved from data + boat config:** depth is
**metres** (ch 17), ROT is **deg/s** (ch 32), heading and COG are **true** (ch 13, 50),
and altitude (ch 45) is **ignored** for playback (masthead antenna, datum-offset value).

### 7.5 Robustness requirements
- Treat the file as channel-keyed; never assume column positions in data records.
- Tolerate unknown/extra channel numbers (forward-compatibility): skip or pass through.
- Tolerate channels dropping in/out between records (sparse).
- Skip any line starting with `!` or that is blank.
- Do not assume a fixed set of record shapes; §4 types are guidance, not a contract.

---

## 8. Open questions / to confirm

Resolved (from data analysis + boat config):
- **Depth units** (ch 17): **metres**. Across all logs the max is 258; in feet that would be
  ~78 m, far too shallow for these basins (real soundings exceed 600 ft / ~180 m).
- **ROT units** (ch 32): **deg/s** — matches numerically-differentiated heading ~1:1 in turns.
- **Heading / COG reference** (ch 13, 50): **true** — mean(HDG−COG) ≈ 1.5° on straight legs.
- **Altitude** (ch 45): GPS antenna is at the **masthead** (~65 ft / ~20 m above waterline);
  value carries a datum offset and is **not used for sailing playback** — ignore it.

Still open:
- Whether `!Boat`/`!boat` ever carries a non-zero **boat id** in multi-boat logs (samples
  showed the registry sentinel only; data records began at channel `0`).
- Behavior of optional/blank trailing fields if a value is ever empty (none observed).

---

## Appendix A — Declared channel registry

Full `channel number → display name` map as declared in the sample file headers (Line 1 ⇄
Line 2). Channels marked **(active)** carried data in the samples; all others were declared
but empty.

| Ch | Name |
|----|------|
| !boat | !Boat (sentinel) |
| 0 | Utc **(active)** |
| 1 | BSP **(active)** |
| 2 | AWA **(active)** |
| 3 | AWS **(active)** |
| 4 | TWA **(active)** |
| 5 | TWS **(active)** |
| 6 | TWD **(active)** |
| 7 | RudderFwd |
| 10 | Leeway |
| 11 | Set |
| 12 | Drift |
| 13 | HDG **(active)** |
| 14 | AirTemp |
| 15 | SeaTemp **(active)** |
| 16 | Baro |
| 17 | Depth **(active)** |
| 18 | Heel **(active)** |
| 19 | Trim **(active)** |
| 20 | Rudder **(active)** |
| 21 | Tab |
| 22 | Forestay |
| 23 | Downhaul |
| 24 | MastAng |
| 25 | FStayLen |
| 26 | MastButt |
| 27 | Load S |
| 28 | Load P |
| 29 | Rake |
| 30 | Volts |
| 32 | ROT **(active)** |
| 39 | GpsMethod **(active)** |
| 41 | PDOP **(active)** |
| 43 | GpsNum **(active)** |
| 44 | GpsAge |
| 45 | Altitude **(active)** |
| 46 | GeoSep **(active)** |
| 47 | GpsMode **(active)** |
| 48 | Lat **(active)** |
| 49 | Lon **(active)** |
| 50 | COG **(active)** |
| 51 | SOG **(active)** |
| 52 | DiffStn |
| 60 | Error |
| 61 | RunnerS |
| 62 | RunnerP |
| 67 | Vang |
| 68 | Trav |
| 69 | Main |
| 71 | KeelAng |
| 72 | KeelHt |
| 73 | Board |
| 74 | EngOilPres |
| 75 | RPM 1 |
| 76 | RPM 2 |
| 77 | Board P |
| 78 | Board S |
| 84 | DistToLn |
| 85 | RchTmToLn |
| 86 | RchDtToLn |
| 146 | GPS time **(active)** |
| 147 | TWD+90 **(active, derived)** |
| 148 | TWD-90 **(active, derived)** |
| 151 | Downhaul2 |
| 161 | Mk Lat |
| 162 | Mk Lon |
| 163 | Port lat |
| 164 | Port lon |
| 165 | Stbd lat |
| 166 | Stbd lon |
| 167 | HPE **(active)** |
| 168 | RH |
| 169 | Lead P |
| 170 | Lead S |
| 171 | BackStay |
| 172–203 | User 0 … User 31 |
| 204 | TmToGun |
| 205 | TmToLn |
| 206 | Burn |
| 207 | BelowLn |
| 208 | GunBlwLn |
| 252 | WvSigHt |
| 253 | WvSigPd |
| 254 | WvMaxHt |
| 255 | WvMaxPd |
| 256 | GPS tOffset **(active, derived)** |
| 257 | Heave |
| 258 | MWA |
| 259 | MWS |
| 260 | Boom |
| 268 | Twist |
| 272 | TWDTwisted **(active, derived)** |
| 273 | TackLossT |
| 274 | TackLossD |
| 277 | TrimRate |
| 278 | HeelRate |
| 281 | DeflectorP |
| 282 | RudderP |
| 283 | RudderS |
| 284 | RudderToe |
| 285 | BspTr |
| 286 | FStayInner |
| 291 | DeflectorS |
| 292 | Bobstay |
| 293 | Outhaul |
| 294 | D0 P |
| 295 | D0 S |
| 296 | D1 P |
| 297 | D1 S |
| 298 | V0 P |
| 299 | V0 S |
| 300 | V1 P |
| 301 | V1 S |
| 317 | BoomAng |
| 318 | Cunningham |
| 319 | FStayInHal |
| 320 | JibFurl |
| 321 | JibH |
| 322 | MastCant |
| 323 | J1 |
| 324 | J2 |
| 325 | J3 |
| 326 | J4 |
| 327 | Foil P |
| 328 | Foil S |
| 329 | Reacher |
| 330 | Blade |
| 331 | Staysail |
| 332 | Solent |
| 333 | Tack |
| 334 | TackP |
| 335 | TackS |
| 336 | DeflectU |
| 337 | DeflectL |
| 338 | WinchP |
| 339 | WinchS |
| 340 | SpinP |
| 341 | SpinS |
| 342 | MainH |
| 343 | Mast2 |
| 351 | DepthAft |
| 352 | Burn% |
| 354 | GunBspTarg% |
| 355 | GunBspPol% |
| 359 | EngTemp |
| 360 | EngOilTemp |
| 361 | TranOilTemp |
| 362 | TranOilPres |
| 363 | FuelLev |
| 364 | Current |
| 365 | Charge% |
| 368 | TWG |
| 369 | TWDG |
| 370 | DewPt |
| 371 | FStay+Tack |
| 372 | Gradient |
| 373 | TWSGradient **(active, derived)** |
| 374 | Rud Ptch P |
| 375 | Rud Ptch S |
| 379 | WaterLev |
| 380 | WaterLev2 |
| 381 | FuelLev2 |
| 382 | CANLoad% |
| 383 | FastPkErr |
| 389–392 | Volt 1 … Volt 4 |
| 393–396 | Current1 … Current4 |
| 397–400 | Charge1% … Charge4% |
| 401 | CalROT |
| 402 | CalBrake |
| 403 | CalAccel |
| 411 | TWDmin |
| 412 | TWDmax |
| 413 | PredSeaTemp |

---

## Appendix B — Worked parse example

Input record:
```
0,46177.291671,1,0.000,2,131.1,3,14.03,4,131.1,5,14.03,6,209.2,13,78.1,15,15.85,17,5.25,18,-1.44,19,-0.10,20,0.96,48,47.6293663,49,-122.3913160,50,347.5,51,0.000
```

Decoded:
| Channel | Name | Value | Interpretation |
|---------|------|-------|----------------|
| 0  | Utc | 46177.291671 | 2026-06-04 07:00:00.37 UTC |
| 1  | BSP | 0.000 | 0.0 kn boat speed |
| 2  | AWA | 131.1 | 131.1° apparent, starboard |
| 3  | AWS | 14.03 | 14.03 kn apparent wind |
| 4  | TWA | 131.1 | 131.1° true wind angle |
| 5  | TWS | 14.03 | 14.03 kn true wind |
| 6  | TWD | 209.2 | 209.2°T wind direction |
| 13 | HDG | 78.1 | 78.1°T heading |
| 15 | SeaTemp | 15.85 | 15.85 °C |
| 17 | Depth | 5.25 | 5.25 m water depth |
| 18 | Heel | −1.44 | 1.44° to port |
| 19 | Trim | −0.10 | −0.10° |
| 20 | Rudder | 0.96 | 0.96° |
| 48 | Lat | 47.6293663 | 47.6293663°N |
| 49 | Lon | −122.3913160 | 122.3913160°W |
| 50 | COG | 347.5 | 347.5°T |
| 51 | SOG | 0.000 | 0.0 kn over ground |
