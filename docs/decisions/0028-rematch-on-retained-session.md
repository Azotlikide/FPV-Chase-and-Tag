# ADR 0028 — Rematch on the retained authenticated session

Date: 30 October 2026

Status: accepted

## Context

ADR 0014 separated match completion from connection lifetime, so both peers remain authenticated after `Finished`. The application nevertheless treated `Finished` as a terminal UI state: Start stayed disabled, settings stayed locked and the only practical way to play again was to abandon the connected lobby.

Recreating the transport or issuing a new invitation would add avoidable rendezvous work and could turn a healthy direct peer connection into a new connection failure. Recreating the rules engine with its counters reset to zero would also violate the client's monotonic state-version guard.

## Decision

- Only the participant host can request **Play again**.
- The host resets the authoritative engine from `Finished` to `Lobby` while retaining the match identity, authenticated transport, clock synchronization and monotonic state/event sequences.
- Scores, roles, timers, attempts, protections, positions and per-match event history are cleared. Both explicit Ready states and all pending Start/Finish intentions are cleared.
- Buffered positions are discarded while telemetry sequence guards remain intact. Both peers must provide fresh telemetry, become ready again and satisfy the normal same-map/start gates.
- The existing authoritative state channel carries the transition; no rematch control message is accepted from the guest.
- The result overlay disappears when the higher-version Lobby state arrives. Host settings unlock; the guest remains read-only and displays **Waiting for host**.

## Consequences

- Multiple matches can run over one healthy connection without recycling the Cloudflare room or exposing another invitation.
- A delayed packet or a previous Start/Finish request cannot silently affect the next match.
- Deterministic tests cover the engine reset, monotonic replication, host runtime reset and host-only UI action. A new real two-PC rematch still requires recorded validation before it is claimed as real-game evidence.
