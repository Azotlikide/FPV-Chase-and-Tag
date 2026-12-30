# ADR 0070 — Require a live producer after an IPC interruption

Date: 28 December 2026

Status: accepted for isolated validation. Physical verification remains open.

## Context

Uncrashed can leave two complete IPC slots behind when it exits. At the next
launch, the first write can sit beside a higher sequence from the previous
process. An intact frame proves that its bytes agree. It cannot prove that
its producer is still running. A similar timing problem exists when a drone
selection changes between two observations of a saved thumbnail.

The Steam diagnostic also stopped at the first manifest even when that copy
had moved to another library. Free-form metadata could enter a redacted
report. The installer remains responsible for authorizing the audited build.

## Decision

- Keep the v2 frame layout, v1 migration path and game fingerprint from
  [ADR 0013](0013-game-build-compatibility-gate.md). Reject mismatched file
  names and sizes, conflicting or unordered slots, and nonzero position or
  velocity without the corresponding validity bit. A torn slot still allows
  the other valid slot to be read.
- Bound manifest reads to 1 MiB. Reject duplicate JSON keys, malformed
  records, redirects and noncanonical output paths. Recheck parent directories
  at each open, including after a provider caches a path.
- Keep a distinct continuity tracker per subscription. Require progress in
  the same epoch after startup, a read failure or a producer restart. The
  next delivered frame still passes through the receiver's monotonic gap,
  sequence, map and generation checks.
- Restrict Lua 0.8.10 to binary updates of an existing exact-size IPC file.
  Discard a pending frame if its write cannot proceed. Log fixed failure
  messages. Clear remote references when the possessed Pawn changes, limit
  Lua inspection of controller candidates, and set the map flag only for a
  nonempty encoded identifier. Preserve the game-thread callback and the
  [ban on LoadMap hooks](0060-avoid-ue4ss-loadmap-hooks.md).
- Keep profile discovery in the companion as specified in
  [ADR 0063](0063-keep-profile-discovery-outside-the-game.md). Reserve a
  matching image for its observed variant on the first stable pairing. Wait
  for a second matching read before returning the thumbnail.
- Parse bounded Steam metadata in the diagnostic. Require a unique usable
  local installation and prevent nested app data or free-form strings from
  becoming report fields. Leave executable approval, setup, repair and
  removal to Installation. [ADR 0071](0071-separate-ue4ss-download.md)
  governs retrieval of the pinned loader.

## Consequences

Recovery can cost an extra producer frame after an interruption. A damaged
file can require explicit repair with the game closed. An ambiguous profile
can retain its name without artwork. Local path checks reduce accidental
redirection but cannot exclude changes between validation and open.

The test-only Lua 5.4 fixture in
[`TelemetryModule.fixture.lua`](../../tests/FPVChaseAndTag.Telemetry.Tests/TelemetryModule.fixture.lua)
loads the production script with synthetic callbacks and an in-memory file.
It exercises acquisition, possession changes, idle frames, oversized map
identities, write recovery and log redaction. The [protocol](../telemetry-protocol.md)
lists the separate solo prerequisites and evidence limits.
