# FPVChaseAndTagTelemetry IPC v2

The UE4SS module reads the locally controlled drone on the game thread and
writes a bounded local file from its asynchronous loop. Protocol v2 adds local
pitch/yaw/roll, fields used by older producers for a selected-drone identity,
and at most seven process-local observations of other player-controlled drone
Pawns. The module is read-only and uses no network sockets.

The installer records
`Mods\FPVChaseAndTagTelemetry\Scripts\uncrashed-v2.bin` and whether it
created the file. Two 512-byte slots alternate. Each frame carries `FCT2`,
version and size, sequence, flags,
session/Pawn generations, position, optional velocity, rotation, bounded map
and drone strings, bounded remote records, CRC32, repeated sequence and
`END2`. The receiver can use the intact slot during a torn write. It waits
when two valid slots have different session epochs, conflicting contents at
the same sequence or a sequence difference of exactly half the counter range.

The reader still accepts the former 256-byte `uncrashed-v1.bin` when an exact
legacy install manifest records it. A current installation always writes v2.
Mixed slot sizes in one file and every other file length are rejected.

## Discovery and startup

`tools/diagnose.ps1` checks the Steam root and its declared local libraries.
It accepts numbered legacy entries and current `path` entries, ignores nested
app sizes and skips stale manifests without a nonempty shipping executable.
It requires app ID `1682970` and one safe installation directory name. If
several installations remain, the diagnostic reports no selection and emits
a warning. The default report omits paths, account identifiers and free-form
Steam metadata. A build ID alone cannot establish compatibility.

The reader accepts a schema-1 installation manifest of at most 1 MiB, with
unique JSON properties and matching application, output path, protocol and
file size. Legacy v1 permits omitted protocol and size fields. On missing
or invalid metadata it retains the app-local v2 fallback. It checks the local
directory chain and file for reparse points on each open. Reads neither
initialize IPC nor repair installation state.

The Lua loop requests a sample every 33 ms. It keeps at most one outstanding
game-thread callback and one pending frame. A closed handle is retried every
30 pending frames. Only an existing 1,024-byte file opened for binary update
can receive writes. Size, seek and write failures close the handle and discard
the pending sample. Runtime errors use fixed messages without file paths.
These are scheduling targets. They do not establish a measured frame rate.

## Coordinate and identity semantics

- Position is Unreal world centimetres on the world X/Y plane with Z up,
  normalized to metres by the managed provider. The IPC preserves Unreal's
  world axes and raw actor rotation. The HUD applies its own heading offset
  when placing direction markers.
- Rotation is the actor rotator normalized independently to `[-180, 180)` in
  degrees and ordered `Pitch, Yaw, Roll`.
- Source time remains diagnostic and process-local. Receiver monotonic time
  controls freshness. Timestamps from different PCs are never compared.
- Telemetry 0.8.10 leaves the selected-drone fields zero and observes the
  locally controlled Pawn. While a local PlayerController remains valid but
  has no drone, the module checks possession directly and waits 90 ticks
  between global searches. Without a cached controller the delay is 15 ticks.
  Lua inspects at most 64 candidates in each controller or remote Pawn search.
  UE4SS may still enumerate more objects internally.
- A remote actor token is a process-local counter. A change of local Pawn
  clears the cached remote observations and tokens. These records cannot
  identify lobby participants or be matched across PCs.

The managed companion reads the audited game's versioned `Current.drone`
profile and matching `Thumbnail.jpg` through a separate read-only path. It
uses the displayed name and supported model and appearance fields to derive a
stable variant key. The reader requires one unambiguous account directory,
save version 1, a profile up to 64 KiB and repeatable reads. The optional
JPEG must be at most 1 MiB, square, 32 to 2,048 pixels per side and written
between zero and three seconds before the configuration. The first coherent
observation reserves that image for its model. A second identical read
allows display. A configuration change alone cannot relabel pending artwork.
The companion crops the JPEG and stores bounded, metadata-free PNGs in the
cache. It can use a fresh legacy v2 identity and an unambiguous
cached thumbnail before a saved profile is first confirmed. The authenticated
direct profile exchange uses the same names and bounded PNGs.

## Continuity

The managed provider polls every 16 ms by default. Each subscription starts
with independent continuity state. At startup, after a failed read or on a
new producer epoch, the first accepted frame establishes a baseline. The
provider emits a sample only after a newer sequence in that epoch. Sequence
wrap from `uint.MaxValue` to zero is valid. An unchanged file cannot keep a
stream alive.

A new session, Pawn generation, map change including loss or recovery of map
identity, either edge of position validity, a receiver gap over 250 ms,
non-advancing receiver time, a missing sequence or an implausible spatial
step creates a boundary. A map change takes precedence over a simultaneous
respawn. Orientation, profile changes and diagnostic remote observations do
not join or split the authoritative local position trajectory.

## 512-byte v2 frame

| Offset | Size | Field |
|---:|---:|---|
| 0 | 4 | ASCII `FCT2` |
| 4 | 2 | version `2`, little-endian |
| 6 | 2 | size `512` |
| 8 | 4 | `uint32` sequence |
| 12 | 4 | telemetry flags |
| 16 | 4 | session epoch |
| 20 | 4 | local Pawn generation |
| 24 | 8 | diagnostic source timestamp, microseconds |
| 32 | 12 | X/Y/Z position, centimetres |
| 44 | 12 | X/Y/Z velocity, centimetres per second |
| 56 | 12 | Pitch/Yaw/Roll, degrees |
| 68 | 2 | map UTF-8 byte length, maximum 32 |
| 70 | 2 | drone-ID UTF-8 byte length, maximum 48 |
| 72 | 2 | drone-name UTF-8 byte length, maximum 64 |
| 74 | 1 | remote actor count, maximum 7 |
| 75 | 1 | reserved zero |
| 76 | 4 | selected-profile generation |
| 80 | 32 | zero-padded map UTF-8 |
| 112 | 48 | zero-padded canonical drone ID |
| 160 | 64 | zero-padded drone display label |
| 224 | 224 | seven fixed 32-byte remote records |
| 448 | 52 | reserved zero |
| 500 | 4 | IEEE CRC32 of bytes 0–499 |
| 504 | 4 | repeated sequence |
| 508 | 4 | ASCII `END2` |

Bits 0–3 are `PositionValid`, `VelocityValid`, `MapKnown` and `InFlightWorld`.
The corresponding position and velocity vectors must be zero when invalid.
Protocol v2 adds bit 4 `OrientationValid`, bit 5
`DroneIdentityKnown`, and bit 6 `RemoteActorsObserved`. Identity fields are
strictly all-or-none. Unknown flags, unsafe UTF-8, non-zero padding, non-finite
numbers and partial identity payloads are rejected.

Each remote record is `token:uint32`, `flags:uint32`, position `float32[3]`,
and Pitch/Yaw/Roll `float32[3]`. Actor flags are position valid, orientation
valid and player controlled. Tokens must be non-zero and unique within a
frame. Unused records must be entirely zero.

## Solo validation prerequisites

Only the coordinator may plan the physical check. The [distribution and play scope](decisions/0008-real-two-player-integration-boundary.md#distribution-and-play)
is recorded separately. This procedure covers solo tests only. It does not
establish shared-lobby compatibility or authorize public or multiplayer tests.

1. Confirm the user's consent for the exact operation and a private solo run.
   Use Windows x64, one identified Steam installation and a Release build
   with a tested removal path. Close Uncrashed and UE4SS before any file
   change. Inventory existing mods, registry entries, graphics modifications
   and recovery material privately. Stop on ownership or path ambiguity.
2. Use the default redacted diagnostic with hashing enabled. Require the
   audited Steam build `26145167` and the exact shipping executable SHA-256
   `7ADECB40BA7D89829B5B280343C8BE0BBD27C29F6C6249EEE39975D14060A38C`.
   An unknown fingerprint requires a new review under
   [ADR 0013](decisions/0013-game-build-compatibility-gate.md).
3. Confirm telemetry 0.8.10 against the 24,426-byte module, SHA-256
   `C025B47BBA7ECB7BCA652FCF84223474734AF330C03D0ABB22D1BC36A058E889`.
   For a fresh install or full repair, verify the staged UE4SS 3.0.1 archive
   or allow the consented GitHub download described by
   [ADR 0071](decisions/0071-separate-ue4ss-download.md). A module-only
   update uses the verified existing core. Verify the active manifest,
   enabled module, IPC ownership and size before launch.
4. Have the pilot operate the game. Capture separate bounded observations
   for menu idle, flight, orientation, map change, reset or reacquisition,
   profile changes, exit and restart. Check for advancing sequences, new
   boundaries, steady sample rate, stale data, stalls or crashes. Stop on a
   fault. Use `tools/probe-telemetry.ps1 -Quiet` only for an authorized
   observation. Its default duration is 30 seconds. Each run creates
   `artifacts/test-results/telemetry-probe-<UTC>.json`. A custom report
   must be a new JSON file under `artifacts/`. Keep trajectory data private.
5. With the game closed, use authorized manifest-driven removal and compare
   the result with the inventory. Check the owned module, mutable IPC,
   registry entry, owned loader files and empty owned directories. Confirm
   that a second removal is harmless. Preserve third-party content, unknown
   or modified files, and review warnings. Archived manifests, backups,
   staged downloads and local caches are separate from the active install.
   Record any remainder. Never assume a residue-free machine.

Record only observed, redacted results in `docs/test-results.md`. The
deterministic .NET, PowerShell and isolated Lua fixtures exercise file and
protocol behavior. They cannot establish UE4SS startup, real sampling rates,
game save timing, a physical removal or multiplayer compatibility. See
[ADR 0070](decisions/0070-telemetry-restart-and-discovery.md).
