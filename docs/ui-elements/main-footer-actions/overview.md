# Main footer and primary actions — overview

## Purpose

The footer tells the user what prerequisite remains and exposes the next safe actions for launching the game, controlling a locally detected game process, declaring readiness, starting/stopping a match, or returning from a finished run.

## Layout and changing actions

The left side contains the concise status/guidance message. The middle group is reserved for game-process controls: normally a full-width Launch action, or separate Restart and Stop actions when a process is running. The rightmost button is the principal room/match action.

Its label follows state:

- `Ready` before the local participant is ready.
- `Not ready` for a ready guest who wants to withdraw readiness.
- `Start match` for a ready host when the room may start.
- `Stop match` during countdown, running, or paused play.
- `Waiting for host` for a finished guest.
- `Preparing rematch` while the host prepares the next run.

Unavailable actions remain visible where their presence helps explain the workflow, but are disabled. Status guidance proceeds from launching the game, to connecting a peer, to loading the same map and becoming ready, to starting the match.

## Safety boundary

These controls coordinate the companion and the user's own local process/session state. Their appearance does not prove that Uncrashed, telemetry, networking, or multiplayer was actually validated.
