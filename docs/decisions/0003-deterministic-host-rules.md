# ADR-0003 — Deterministic host-authoritative rules engine

- Status: accepted
- Date: 19 October 2026

Capture geometry and uncertain-timing behavior are amended by
[ADR 0042](0042-participant-neutral-capture-envelope.md). The historical
protocol-V5 presentation pause in [ADR 0043](0043-scheduled-role-transition-protocol-v5.md)
is superseded for production by [ADR 0046](0046-immediate-role-commit-and-game-modes.md),
which also adds bounded same-frame capture batches and game modes.

## Decision

The rules engine remains in `FPVChaseAndTag.Core` and does not depend on UE4SS, networking, or the interface. It receives position frames in meters aligned to the host's monotonic clock. The Telemetry project adapter explicitly converts milestone 2 boundaries into the Core contract.

Capture uses the first provable entry into the configured radius over a shared
time interval. The integration supplies timing uncertainty; the detector pays
that uncertainty once through the temporal-overlap gate and a conservative
spatial margin, and indeterminate contact freezes scoring. Equal-time contacts
form one numbered and versioned atomic batch; ties use the ordinal identifier.
The engine then re-evaluates the remaining interval in a bounded loop.
Trajectory breaks pause and invalidate the affected attempts. In-memory events
are bounded to 2,048.

The anti-ping-pong cooldown protects a pair. Both the delay and observed separation are required. Protected, paused, and countdown time does not contribute to ranking.

## Consequences

The same inputs, host timestamps, and settings produce the same roles, events, and statistics. Future networking must authenticate participants and align their positions before calling the engine; it must not reimplement the rules. Durable storage and the interface remain separate.

Proximity does not prove line of sight. Same-frame chains are bounded and stop
at ambiguity instead of guessing. These limitations remain visible in the
documentation. No synthetic preview mode is delivered in public packages.
