# ADR-0002 — Local UE4SS telemetry and two-slot IPC

> Superseded for the current wire format by [ADR 0047](0047-telemetry-v2-drone-profile-and-orientation.md); retained as protocol-v1 history.

- Status: accepted for solo validation
- Date: 19 October 2026

## Context

Uncrashed does not expose a known external telemetry API. A community approach shows that the local `BP_FPVDrone_Pawn_C` pawn exposes its Unreal position to a UE4SS script, but its Linux/Wine transport, protocol, and write guarantees do not satisfy the Windows specification.

A fixed-size file can be read while it is being written. An interprocess lock would make the game thread depend on the companion, while a single unvalidated record could allow a torn frame to be accepted.

## Decision

- The Lua module reads only the local pawn, on the game thread through `ExecuteInGameThread`.
- Networking, rules, and normalization remain outside the game process.
- An asynchronous loop writes the latest available frame to a local 256-byte file owned by the installer under `Mods\FPVChaseAndTagTelemetry\Scripts`. The initial `%LOCALAPPDATA%` choice was abandoned after two reproducible `ENOENT` failures in the UE4SS Lua runtime even though the file existed and had the expected permissions. The user manifest gives the reader the exact module path, and the reader validates it before reading.
- Two 128-byte slots alternate. Each slot contains repeated sequence numbers, a CRC32, and start/end magic values; the reader selects the newest valid frame and falls back to the other slot when a write is torn.
- The wire format carries Unreal coordinates in centimeters. `UncrashedTelemetryProvider` converts them to meters without changing the axes: `X forward, Y right, Z up`.
- Source time is diagnostic only. Freshness and future gameplay durations use the receiver's monotonic clock.
- Epoch, pawn-generation, and map changes, plus interruptions longer than 250 ms, break trajectory continuity. A jump of at least 5 m with an apparent speed above 250 m/s also creates a `SpatialJump` boundary. This threshold is a tested safety guard, not semantic proof of a respawn.
- Stable UE4SS `3.0.1` is pinned by URL and SHA-256 for the audited Uncrashed build test. The archive is not presented as signed: its DLLs do not have Authenticode signatures.

## Consequences

The reader never waits for the module and rejects invalid sizes, versions, CRCs, UTF-8, non-finite numbers, and clearly implausible values. Speed is not invented by the module and remains invalid until it is supplied or derived after continuity breaks.

The mechanism limits torn reads but does not turn an injected DLL into a safe or officially authorized component. The test remains solo, reversible, and tied to the exact audited build fingerprint. Multiplayer use remains unvalidated.
