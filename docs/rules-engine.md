# Deterministic rules engine

Milestone 3 runs every game decision in `FPVChaseAndTag.Core`, outside the Uncrashed process. Isolated deterministic tests feed synthetic positions to the engine; they neither install nor load UE4SS and are not shipped as product modes.

## Settings and state machine

Core defaults are a 1.5 m capture radius, 2 s recapture protection, 2 m rearm distance, 5 s countdown, 5 minute match and at most 8 players. A `null` duration means unlimited. The desktop host configures a 3 s countdown and sets rearm distance to the larger of 2 m or 1 m beyond the largest enabled radius. Settings are an immutable record included in every snapshot, with no mutation path after start.

Authoritative states are `Lobby → Ready → Countdown → Running ↔ Paused → Finished`. `Ready` requires at least two participants and every configured participant ready. Starting additionally requires one finite, bounded, valid same-map position per participant. A finished match rejects telemetry. The host may explicitly request a rematch, which performs the authoritative transition `Finished → Lobby` on the existing authenticated connections. That transition preserves the match identity, clocks and monotonic protocol sequences, but clears scores, roles, attempts, timers, positions, event history and buffered frames; every participant must become ready again and supply fresh telemetry before another start.

Host departure finishes without migration and preserves the final snapshot. Permanent abandonment by another participant also ends the match: that participant's active attempt is recorded as interrupted, while other attempts are closed and marked `ActiveAttemptAtFinish`. This avoids silently changing roster composition and fairness during a match. A time limit may also finish exactly within a frame interval. Escape time from an attempt active at finish is included in the official cumulative total up to the exact finish instant.

## High-speed capture

The engine consumes frames aligned to the host monotonic clock. Between frames it creates one same-time-interval segment for the hunter and each evader. The detector also accepts asynchronous segments and first restricts both to their shared interval.

For that interval it computes relative linear motion and the first entry into
the capture radius, rather than assigning the event to the later
closest-approach instant. The complete piecewise-linear interval is evaluated;
combined timing uncertainty is paid once through a conservative symmetric
spatial margin. If uncertainty covers the interval, a wide separation can
still prove a miss. A possible contact in that short interval is ambiguous.
A provable entry is accepted, a provable separation is rejected, and an
indeterminate contact pauses scoring. Tests prove that endpoint exchange over
100 ms captures despite distant endpoints, while paths crossing at different
times do not.

Classic resolves the earliest tie by ordinal evader ID. Infection converts
each distinct evader at the same earliest instant in one atomic batch.
Ordinal hunter ID breaks a tie for the same evader. After applying the
batch, the engine interpolates exact contact positions and re-evaluates the
unconsumed portion of the same common frame. The loop is bounded to 64 batches;
ambiguity, the time limit, or a legacy synchronized-transition request stops the
remainder safely. Every event carries deterministic `<match>:<sequence>`
identity and a strictly increasing state version.

## Roles, protection and clocks

In Classic, the caught evader becomes hunter and the old hunter becomes an
evader; other evaders keep their role and current attempt. Infection converts
caught evaders into additional hunters. **Easy Hunter — time in role** applies
the configured continuous tenure ramp. Independently, **Easy Hunter — score
gap** compares the host-authoritative `TotalActiveEscape` of each hunter/target
pair: a hunter who is tied or ahead gets no bonus, while a hunter 120 seconds
behind reaches the configured 4 m default maximum through a linear ramp. When
both modes are enabled, the engine uses the maximum of the target's base radius,
the tenure result and the score-gap result; it never adds bonuses. Every
participant may have an individual bounded base radius. Both pair scores and
the radius are evaluated at each segment endpoint so capture time is independent
of telemetry partitioning. Production commits each proven batch at its exact contact timestamp and
continues scoring the remaining interval under the new roles. Reliable state
acknowledgement is recovery evidence only and introduces no reveal or resume
delay. Protocol-V5 scheduled-transition messages remain decodable solely for
compatibility and hostile-input testing.

Protection applies only to the pair that exchanged roles. Mutual recapture
requires both elapsed cooldown and an observed separation at least equal to
rearm distance. Cooldown starts at the exact contact on the running match
clock. A five-second outage spends none of a two-second cooldown. Separation
may happen before expiry. Rearming takes effect only at an observed boundary
and never validates a prior capture. An evader continues to accrue escape
time during active play while protected.

The same separation condition is used as an initial gate, without adding a fake cooldown: at start and after a trajectory discontinuity, every pair remains disarmed until separation at least equal to rearm distance has been observed. Spawn overlap, a first sample at the origin or post-gap recovery therefore cannot immediately become a capture. Continuous high-speed detection starts only between two clean frames in the same trajectory.

Snapshots expose current escape, best capture-completed escape for diagnostics, official cumulative escape, hunter time, captures made/suffered, completed/interrupted attempts and active-at-finish status. Every interval in the evader role increments both the current attempt and the cumulative total; capture closes the current attempt without resetting that total. Countdown and pauses add no time. Official ranking uses cumulative escape only; stable ID is only a deterministic presentation tie-breaker. Equal cumulative totals are displayed as a draw.

## Invalid data and boundaries

Incomplete, non-finite, out-of-range or mapless frames pause the match. This covers transient telemetry loss, a temporarily disconnected client, or entering a menu: no time is awarded during the outage. A clean resume in the same epoch keeps the attempt and excludes only paused time; a boundary reported on return interrupts it under the rule below. Declared permanent abandonment follows the match-ending rule above. Different maps produce `MapMismatch`. `SessionChanged`, `Respawn`, `MapChanged`, `Gap` and `SpatialJump` prohibit interpolation with prior history.

An evader boundary interrupts that evader's attempt. A hunter boundary or map mismatch interrupts every escape attempt because the whole pursuit is incomparable. Pause freezes all scoring clocks. Even if a reliable outage reaches the host first, a delayed boundary can still interrupt an active attempt once. An older frame cannot rewind the clock, add time, restore a position or resume play. Resume requires a complete boundary-free baseline so no contact can bridge the gap.

The integration also carries a monotonic trajectory generation in every
telemetry message. A boundary can therefore still be inferred when the
unreliable datagram that first carried it is lost. Ordinary source and transport
sequence holes also become `Gap`. The synchronized buffer coalesces pending
boundaries before permitting later scoring. If a participant's 64-sample
queue overflows, the first surviving common frame carries a gap or its
existing explicit boundary. It refuses a clean interpolation chord longer
than 100 ms.

The scored grid is the ordered union of all participant source timestamps up
to the common watermark and is drained in bounded batches. A locally sampled
endpoint, a remote endpoint or one slower stream therefore cannot alone choose
every scored interval. Reliable client-unavailable status closes the gate
immediately; a positive status is advisory until matching telemetry is
accepted. This is deliberately conservative: the real `preview.9` run
demonstrated false role changes, but its summary report cannot establish their
exact cause. A paired real run with the host assignment reversed would require
separate approval. The current module authorization is solo only.

## Internal deterministic tests

The Core test suite feeds bounded synthetic positions through countdown, high-speed capture, role exchange, rearming, `SpatialJump`, pause/resume, and ranking. The [offline group exercise](networking.md#offline-group-timing-exercise) adds host and hunter permutations, ties, clock drift, reordering, loss and rematches. [ADR 0067](decisions/0067-host-authority-and-group-timing.md) explains why the authority remains fixed. These fixtures run only in the development and test pipeline, read no Uncrashed data, and do not constitute multiplayer validation.

## Milestone 3 limitations

- Proximity has no line-of-sight test, so a thin wall can permit a logical capture.
- Inputs carry bounded host-timeline uncertainty from the networking layer;
  stale, critical or ambiguous mappings pause rather than silently award time.
- Same-frame capture chains are bounded to 64 atomic batches; ambiguity stops
  the unresolved remainder rather than guessing.
- The engine is in memory; SQLite and CSV/JSON exports belong to a later milestone.
- Eight players are covered by invariants and the enforced limit, but no eight-process network session has been tested.
- Synthetic engine fixtures are not Uncrashed multiplayer validation.
