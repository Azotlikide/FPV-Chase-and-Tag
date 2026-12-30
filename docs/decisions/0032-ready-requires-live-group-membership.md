# ADR 0032 — Ready requires live group membership

Date: 3 November 2026

Status: accepted

## Context

The desktop lobby previously allowed the local participant to select Ready as
soon as a session control existed, including while a host was alone. A stale
Ready intent could also survive until session replacement after the peer left.
Ready is an explicit commitment to the current group, not a preference that can
be carried into a later connection.

## Decision

- The Ready action is available only while an authenticated connection is live,
  at least two participants are present and the match phase permits readiness.
- Losing the peer for any reason clears the local session intent, lobby state,
  overlay/rematch intent and any scheduled start. A later participant must
  explicitly select Ready again.
- Authenticated direct state, telemetry and latency traffic already provide
  continuous session liveness. When that transport task terminates, the lobby
  immediately projects one connected local participant, replaces every remote
  row with the neutral waiting placeholder and clears its stale latency,
  readiness, role, avatar and session-only drone profile. A preserved finished
  overlay never keeps a remote player looking live behind it.
- Only a normally completed runtime may preserve its final result for a
  retained-session rematch. A terminal transport or protocol failure after a
  Finished snapshot clears the result and rematch state, restores the
  create/join path and cannot leave `Preparing rematch` visible.
- The host clears both authoritative readiness values before recording a lobby
  participant abandonment. Active-match abandonment keeps its existing finish
  behavior; readiness is cleared locally before any subsequent lobby.
- Telemetry validity and map/clock synchronization remain separate start gates.
  This decision changes no network message or signaling responsibility.

## Consequences

- A solo lobby always displays a disabled gray `Not ready` action.
- Transient and explicit disconnects deliberately have the same fail-closed
  readiness behavior.
- Retained-session rematches continue to work while the authenticated peer is
  present, but no Ready state is restored after a peer replacement.
