# ADR 0012 — Persist trajectory boundaries and require separation before capture

## Status

Accepted on 20 October 2026. Automated component coverage is complete; real two-PC confirmation remains pending.

## Context

The first real `0.6.0-preview.9` match reached `Finished` over authenticated and encrypted `DirectInternet`, but players reported multiple role exchanges while far apart. Its summary report counted 19 capture events and no `SpatialJump` or pause, without retaining the positions or per-capture decisions required to identify the cause.

Telemetry is intentionally sent unreliably. A discontinuity marked on only one datagram can therefore disappear in transit, leaving the host able to connect a pre-boundary position to a post-boundary position. A valid/invalid transition and the first frame after match start also require conservative capture gating. Rejecting `(0, 0, 0)` by value is not acceptable because the world origin can be a legitimate position.

## Decision

Private-match telemetry protocol v2 carries a strictly positive monotonic trajectory generation plus its current boundary in every telemetry message. A client increments the generation whenever local continuity breaks. The host rejects generation rollback and synthesizes `Gap` when it observes a generation increase without a usable boundary.

The synchronized buffer retains pending boundaries independently from ordinary position interpolation and emits them once before a later frame can be scored. The local continuity tracker emits `Gap` on both edges of a valid/invalid-position transition. At match start and after invalid/boundary handling, every player pair remains capture-disarmed until observed separation reaches the configured rearm distance. High-speed continuous-segment capture remains unchanged once a clean trajectory is armed.

An optional, bounded, in-memory diagnostic trace records normalized positions, protocol direction and sequence, trajectory generation, clock mapping, synchronized-frame decisions and capture accept/reject evidence. It contains no display name, Steam identifier, invitation, IP address, personal path or raw map identifier. It writes nothing until explicit user export, but exact coordinates and timing remain sensitive and must be shared privately.

## Consequences

- Both peers must run the same protocol-v2 application; `preview.9` is not compatible with the diagnostic run.
- Losing the first datagram after a reset or gap no longer hides that trajectory change.
- Spawn overlap and recovery from invalid telemetry cannot immediately create a capture; observed separation is required first.
- The fix is conservative and may delay capture arming after a discontinuity, but it does not reduce identity, encryption or input validation.
- The historical report cannot prove which mechanism caused the observed false captures. A new paired trace and real two-PC test are required before milestone 6 capture behavior can pass.
