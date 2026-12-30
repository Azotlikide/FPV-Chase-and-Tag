# ADR 0050 — Authoritative Infection rotation series

Date: 10 November 2026

Status: accepted for the deterministic rules, runtime and direct protocol;
external multiplayer and real-game validation remain pending

## Context

A single Infection round systematically favors the evader selected against the
first hunter and cannot produce a fair series ranking. Declaring a winner after
that round also conflicts with the mode's fixed hunter role: every participant
must begin as hunter before cumulative survival time can be compared.

The existing private session already provides host-authoritative scoring,
authenticated direct state, synchronized starts and retained connections. The
series must reuse those boundaries without carrying score or trajectories over
signaling and without retaining an unbounded history of completed rounds.

## Decision

- Infection rules carry `InfectionRotationCount`, bounded to one through three
  and defaulting to one. Infection always requires a finite round duration.
  A series contains `roster count × rotations` rounds.
- The selected first hunter starts one stable lobby-order cycle. Random selects
  one complete cryptographic roster permutation once. Later rotations repeat
  the same order; they do not reshuffle between rounds.
- A bounded `InfectionSeries` owns only the immutable hunter order, current and
  completed round indices, status, current-round scores and cumulative scores.
  It retains no per-round history. The initial hunter scores zero, captured
  evaders retain their frozen round time, and remaining evaders receive their
  authoritative time when all players are infected or the limit expires.
- An ordinary intermediate round ends in the existing `Finished` phase with an
  `InProgress` series. It commits exactly once, displays an intermission and is
  not a win, loss or draw. Only the final `Finished` state is `Complete` and
  ranks the highest cumulative survival time; a shared maximum remains a draw.
- The host advances the intermission from its injected monotonic clock. At the
  deadline it preserves ready intent, resets round-only state and invalidates
  telemetry availability, common frames and pending start acknowledgements.
  The next round still requires fresh accepted telemetry, a fresh synchronized
  start handshake and the ordinary countdown. Clients cannot accelerate it.
- The preparing `Finished → Ready` state projects every round-only score as
  zero while retaining committed cumulative totals. This matches the engine
  reset and is the only accepted same-round score decrease; a client replica
  rejects every other rollback.
- Rules and the fixed roster cannot change while a series is active. Host
  departure, participant abandonment or manual termination changes the series
  to `Aborted`, does not commit the incomplete round and produces no winner.
- Direct authenticated state carries the bounded series projection and each
  player's current-round and cumulative score. Protocol and replica validation
  reject invalid rotations, orders, membership, round progression, decreasing
  totals, incoherent intermission timing and stale progression. Invitations
  move incompatibly to `MATCH7`. Signaling remains rendezvous-only.
- The Infection HUD uses round time remaining and current-round ranking during
  play, opposite-role direction targets, a neutral cumulative intermission with
  an authoritative noninteractive Continue fill, and the existing final result
  presentation only after completion. A fresh capture emits exactly one local
  capture cue even when the listener's role did not change; an ordinary role
  transition cue satisfies the same event without double playback. Classic
  scoring and presentation retain their existing behavior.

## Consequences

The host can determine a fair series result with bounded memory and the same
authenticated synchronization gates used for an ordinary match. Intermediate
results cannot emit winner audio or expose rematch/final-result actions.

`MATCH6` and older invitations are intentionally incompatible. A retained
connection can continue the series, but a participant or host loss aborts it
rather than silently changing the roster.

Local deterministic tests and Release WPF renders cover the state machine,
hostile protocol inputs, direct/group automatic continuation and UI states.
They are not evidence of a real Uncrashed session, a physical multi-PC match,
Internet/NAT reachability or relay behavior.
