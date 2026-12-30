# ADR 0060: Representative fictional HUD editor preview

Date: 16 November 2026

## Status

Accepted. Supersedes the neutral-skeleton preview portion of ADR 0059.

## Context

Geometry-only bars and rings preserved widget dimensions but did not explain
what the widgets showed. A user could not distinguish a player name from a
time, understand role colors, recognize an avatar list, or judge the complete
result and countdown states. Content options also lacked a meaningful visual
response.

The editor must remain useful before a match exists without copying live
participants or introducing a product simulation mode. Fictional values must
never be mistaken for evidence of a real game, telemetry stream or network
session.

## Decision

Edit mode reuses the seven production widget bodies and temporarily assigns
them one internal `OverlayEditPreviewViewModel`.

- The model contains eight fixed fictional aliases, locally generated vector
  portraits, one Hunter, seven Evaders, bounded scores, attempts, readiness
  states, five direction samples and one countdown value.
- Leaderboard, timer, player-list and result options update the representative
  content immediately. Existing role and direction options continue to update
  the production controls.
- The detached editor labels the canvas values as fictional and gives each
  selected widget a localized purpose description.
- Widget bodies are noninteractive during editing so whole-card dragging
  remains authoritative. They resume normal input behavior afterward.
- Entering edit mode assigns the representative data context directly to each
  body. Exiting clears those local values, restoring inherited authoritative
  runtime data. No synthetic `PrivateMatchStateSnapshot`, telemetry packet,
  network message, command-line entry point or persisted sample state exists.
- Avatars are deterministic local vector drawings. No external image, account
  identity or personal data is used.

## Consequences

The editor now previews the same typography, spacing, imagery, colors and
option behavior that the live HUD uses, so placement decisions are based on
recognizable content rather than loading-style geometry. The preview model is
small, deterministic and testable, but it must stay shape-compatible with the
production view model bindings.

Release rendering must cover Game, Result and Transitions. Deterministic tests
must verify eight unique fictional identities, avatars, role diversity, times,
gaps, readiness, distances and option reactions, plus the removal of preview
data contexts outside edit mode. These renders prove presentation only and do
not validate Uncrashed, multiplayer, telemetry or physical multi-monitor use.
