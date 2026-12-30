# 0047 — Telemetry v2 drone profile, orientation and bounded actor observations

## Status

Accepted for implementation on 7 November 2026. Real-game validation is
pending.

## Context

IPC v1 exposes only the local position, optional velocity and map identity.
The isolated profile probe later established that the visible **Current
settings** card can expose the selected model label, but reflected
`ExportTexture2D` returned only a zero-dimension Radiance header on the audited
build. A private-Lab harness independently recovered the pixels actually
rendered in that card by locating its white square in the visible game window.
That historical observation covered one model and two resolutions; it is not
validation of this product change.

The application also needs local orientation for a compass and a bounded way
to inspect replicated drone Pawns without confusing one of them with the
locally controlled Pawn.

## Decision

- Move the module-owned IPC to protocol v2 with two 512-byte slots in
  `uncrashed-v2.bin`; keep strict read compatibility with a manifest-owned v1
  file so an existing installation can be recognized and upgraded.
- Read `K2_GetActorRotation` only on the game thread and publish finite,
  normalized Pitch/Yaw/Roll beside the existing local position.
- Discover the selected profile slowly and independently from the 30 Hz
  motion path. Require the exact `Current settings` anchor, bounded queues and
  bounded ancestor/subtree traversal. Publish a bounded label and canonical
  hash key; retain the last valid profile when the panel closes.
- Observe at most seven other player-controlled drone Pawns. Exclude the local
  native address, inspect at most 64 candidates per refresh and expose only
  ephemeral process-local tokens, positions and rotations. Never expose native
  addresses, player names or account identifiers.
- Treat every telemetry session epoch and source sequence as scoped to its
  producing participant. Validate continuity per authenticated source; never
  require epoch or sequence equality between different PCs when presenting
  their relative direction.
- Treat those local replicated-Pawn records as diagnostic/presentation input,
  not authoritative participant identity. Gameplay networking associates a
  participant only with telemetry that participant sends over the existing
  authenticated direct game channel. Signaling carries no trajectories or
  scores.
- Keep image acquisition outside the injected module and the fast IPC. With
  explicit local consent, a Windows service may capture exactly one visible
  audited Uncrashed client, fail closed unless the Current-settings white card
  has one unambiguous plausible thumbnail, retain only the crop in a bounded
  local cache keyed by the canonical ID, and discard the full frame.
- Captured game pixels remain outside this injected module and its fast IPC.
  They are not bundled, committed, logged or placed in diagnostics. An
  automatically coordinated, normalized thumbnail may be sent to authenticated
  match peers only under the separate bounded direct-channel contract in
  [ADR 0048](0048-user-triggered-drone-thumbnail-and-direct-profile.md), with
  capture orchestration replaced by
  [ADR 0051](0051-automatic-selected-drone-thumbnail.md).

## Consequences

- Pitch, yaw and roll have a versioned, hostile-input-checked managed contract.
- A fresh selected-drone identity automatically loads its saved thumbnail or
  makes one bounded attempt, plus one card-not-visible retry. Neither the image
  nor successful capture is claimed before observation succeeds. Optional peer
  presentation is governed by ADRs 0048 and 0051 and never enters signaling.
- A changed game layout, localization, build or rendering path can fail closed.
  No implementation can truthfully promise a successful crop for every future
  build without new evidence.
- Remote observations can help a local diagnostic or presentation, but lack a
  stable mapping to lobby participants and cannot replace each peer's own
  authenticated telemetry.
- The telemetry installer component advances to `0.8.0`; the old module hash,
  v1 path and 256-byte file remain recognized only as an updateable legacy
  installation.

## Evidence required

Before claiming real-game support, record a consented run proving the exact
installed module hash, v2 frame rate, local orientation across all axes,
profile changes after opening the panel, bounded crop/cache behavior and safe
recovery after the card closes. Remote-Pawn behavior requires a separate
authorized multiplayer run and must not be inferred from deterministic tests.
