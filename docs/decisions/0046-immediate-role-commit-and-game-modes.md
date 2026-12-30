# ADR 0046 — Immediate authoritative roles and configurable game modes

## Status

Accepted for the deterministic rules/runtime implementation on 7 November
2026. It supersedes the delayed reveal and one-second scoring-resume behavior
of ADR 0043 in the production host runtime. It does not record real-game or
multiplayer validation.

## Decision

A capture changes the authoritative roles at the exact first proven contact
timestamp. The host continues scoring the remainder of the same telemetry
interval and publishes the new state through the normal reliable state-update
path. Its acknowledgement is delivery/recovery evidence only: it does not
block the role mutation, add a 500 ms reveal floor, or freeze scoring for one
second.

`ChaseAndTagRules` now selects one of two deterministic modes:

- `Classic`: the hunter and captured evader exchange roles.
- `Infection`: the hunter keeps the role and the captured evader becomes an
  additional hunter. Captures with the same earliest host timestamp are
  applied as one externally indivisible batch. One stable player-id tie break
  selects a hunter if several hunters reach the same evader simultaneously.
  The round finishes when no evader remains.

The minimum capture radius can be overridden per evader. `EasyHunter` may
increase that minimum linearly toward one bounded maximum over the current
hunter tenure. Tenure advances only while authoritative scoring advances and
resets when that participant becomes a hunter. It never changes flight physics
or controls a drone.

The contact solver treats both relative position and the capture radius as
linear over the telemetry interval. It solves their quadratic boundary for the
first inclusive contact, while retaining the participant-neutral clock-
uncertainty margin. This makes the result deterministic and independent of how
the same straight trajectory is partitioned into frames.

## Bounds and hostile input

- every radius is finite and between 0.1 m and 25 m;
- the Easy Hunter ramp is between one second and one hour;
- the rearm distance must exceed the greatest reachable capture radius;
- at most one override exists for each known participant;
- replicated hunter lists must be unique and exactly match player roles;
- rules become immutable after countdown begins.

## Consequences

Healthy peers see a role change after ordinary reliable state propagation,
without a deliberate presentation delay. Network transit and rendering still
take non-zero time and cannot be promised as zero latency. The old scheduled
messages remain decodable for protocol hardening and recovery tests, but the
current host runtime no longer creates a scheduled role-transition pause.

The rules engine, direct group transport and desktop coordinator now represent
multiple hunters and up to eight players. Their deterministic coverage is not
evidence that a real three-to-eight-PC session has completed.
