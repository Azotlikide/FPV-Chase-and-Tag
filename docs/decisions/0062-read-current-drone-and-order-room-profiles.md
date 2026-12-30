# ADR 0062 — Read the current drone and order profiles per room

Date: 21 November 2026

Status: accepted for the v0.9.15 release candidate

## Context

The audited Uncrashed installation has a version-1 `Current.drone` selection
and a sibling `Thumbnail.jpg` showing the rendered drone model. An observed
game write placed the JPEG on disk shortly before the profile JSON. Reading
either file without checking the pair can attach a new image to an old name.

The IPC producer also cleared the identity fields while continuing to encode
a nonzero profile generation. The receiver rejected the entire frame. At the
peer boundary, the same generation reset when the game restarted, so a peer
could keep the pre-restart drone indefinitely.

## Decision

- Use the managed telemetry reader for the bounded game-owned profile. Select
  an unambiguous account and accept stable reads of the allowlisted name and
  appearance fields. Keep the file paths and account metadata local.
- Prefer the saved thumbnail when its writes match the current selection.
  Use the approved game-window capture for the reflected fallback, and retain
  only metadata-free bounded PNGs. Store verified names in the bounded
  catalogue while images are unavailable.
- For saved JPEGs, locate the drone against the neutral background and crop
  before encoding both PNG sizes. Pad the longer subject dimension by roughly
  seven percent at each end. When the subject already fills the frame, keep
  the full image to retain edge-touching propellers.
- Keep IPC v2 and contain reflected reads on the game thread. Publish a zero
  profile generation when the identity flag is clear. Preserve the internal
  counter and the 0.8.7 reflected-text safeguards.
- Order profile changes with a generation scoped to the participant and
  companion room. Retain that generation for the first image enrichment and
  send a newer explicit clear when identity is lost. Use `MATCH8` to reject
  mixed invitation formats. Direct authenticated connections carry profiles.
- On room creation or join, seed the session control with the current local
  profile before the runtime starts. The current selection can then be sent
  when the roster authenticates without a new game save or thumbnail update.

## Validation

The owner confirmed immediate selected-drone display and switching in the
v0.9.14 solo candidate. The installed 0.8.8 module matched the approved
payload, and the saved IPC frame carried `DroneIdentityKnown` and a nonzero
profile generation. The crop has separate evidence using game-rendered files.
The two-process loopback scenario verifies the exchange of fixture profiles,
including removal and a simulated producer restart. The validation summary
records the scope of these observations.
