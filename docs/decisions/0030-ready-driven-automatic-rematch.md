# ADR 0030 — Ready-driven automatic rematch

Date: 2 November 2026

Status: accepted

## Context

ADR 0028 retained the authenticated peer connection between rounds, but the result was still dismissed by a host-only **Play again** action. That forced both players back to the lobby at the same time and gave the guest no way to express rematch intent from the win/loss result.

The result must instead remain a local presentation choice. A player may stay on it, dismiss it manually, or let it close after a host-configured delay, while both result and lobby Ready actions continue to represent the same authoritative session intent.

## Decision

- After observing the authoritative transition to `Finished`, the participant host requests the existing manifest-free engine reset to `Lobby` automatically. The authenticated transport, match identity, synchronized clock and monotonic state/event sequences remain retained as specified by ADR 0028.
- Each application caches only its own completed-result presentation. **Back to lobby** and its automatic timer dismiss that local presentation without sending a match, score or trajectory message and without changing the other player's screen.
- The result lists each participant as **Ready** or **Not ready**. Its central **Rematch** action toggles the same bounded Ready intent already used by the lobby and changes to **Ready for rematch** while selected. A player who dismissed the result can therefore use the normal lobby Ready control while the peer remains on the result.
- The result also exposes disabled **Match details** with a **Coming Soon** tooltip. It has no V1 command or data surface.
- The result starts a local monotonic automatic-return timer. Its host-controlled duration is carried in `MatchConfigurationMessage`, defaults to 10 seconds and is bounded to 5–30 seconds at settings, integration and protocol boundaries. Selecting Rematch stops the local return timer; reaching the deadline behaves exactly like local **Back to lobby**.
- While a rematch round is pending, the host requests Start automatically only after the authoritative state reports both Ready intents and all existing telemetry, common-map and clock gates as valid. The normal host Start action remains available from the lobby.
- Every start uses the authoritative engine's three-second countdown. Both peers display `3`, `2`, `1`, then a short `GO!` overlay; the cached result is cleared when Countdown arrives.
- Signaling remains rendezvous-only. It carries neither Ready state, trajectories nor scores. Existing encrypted peer/session channels and host-authoritative rules remain unchanged.

## Consequences

- The two players can choose result or lobby independently without creating a second session or invitation.
- A completely hands-off result returns locally after the configured delay, while unanimous Ready intent starts the next round as soon as the normal authoritative gates permit.
- A guest cannot start, reset, score or configure the match. Host settings remain read-only for the guest and the protocol rejects timer values outside 5–30 seconds.
- This supersedes ADR 0028 only for its host-only manual **Play again** UI and immediate result dismissal. The retained-session reset and fresh telemetry/readiness requirements remain in force.
- Deterministic tests and native WPF renders validate the local state machine and visuals. A new real two-PC Uncrashed rematch is still required before real-game, multiplayer or Internet behavior is claimed.
