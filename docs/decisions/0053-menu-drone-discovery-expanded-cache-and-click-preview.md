# ADR 0053 — Menu drone discovery, expanded cache and click preview

Date: 13 November 2026

Status: accepted; real menu discovery and Air 75 II capture validated on the
audited build; peer and multiplayer revalidation pending

## Context

ADR 0052 made automatic capture resilient and cropped the useful model content,
but three presentation gaps remained. Users could reasonably interpret the
initial identity delay as a map requirement, the sixteen-profile local cache
evicted legitimate selections too quickly, and the 32 × 32 participant image
could not be inspected at a useful size.

The telemetry module already produces identity-only frames before a pawn or map
is available. The remaining startup latency came from the bounded widget scan,
not from an in-flight requirement. The authenticated MATCH7 profile contract is
also intentionally limited to a 128 × 128, 11 KiB thumbnail, so improving local
inspection must not silently enlarge network traffic or route images through
signaling.

## Decision

- A newly constructed Current settings text widget wakes the bounded identity
  scan immediately. The launcher polls fresh telemetry at 250 ms and accepts a
  valid identity-only menu frame; position, pawn, map and in-flight state are
  not prerequisites.
- Internal state captions such as `Current loaded` are never eligible model
  names. Rejecting them makes the bounded anchor-parent walk continue to the
  ancestor that correlates a real model label with its artwork; when no real
  model is present, identity remains unknown instead of publishing a generic
  false positive.
- Automatic capture retains ADR 0052's unique visible approved-window rule,
  cancellation and stale-result checks. It never activates Uncrashed or sends
  input. An uncached image still requires the Current settings artwork to have
  been rendered visibly at least once because the launcher does not extract
  game assets or invent pixels.
- The persistent bank holds at most 128 canonical profiles and at most 32 MiB
  in total. A validated load refreshes recency, and count or byte pressure
  evicts the least recently used safe regular entries. Enumeration and envelope
  sizes remain bounded and reparse points remain rejected.
- Capture derives two images from the same confident content crop before the
  full frame is cleared: the existing wire thumbnail and a separately bounded
  local preview up to 256 × 256. Only the wire image can enter MATCH7. The local
  preview stays in the Windows profile cache; remote profiles remain
  session-only and use their authenticated wire image as a display fallback.
- Activating a participant's thumbnail opens one owned, non-modal preview
  window. It is keyboard accessible, closes with its standard close control or
  Escape, and reuses the same window when another participant is selected. The
  window remains bound to that participant, follows a fresh identity/image and
  closes immediately when a session-only profile is cleared. High-quality
  scaling is presentation-only and never controls the game.

## Consequences

Cached selections can appear immediately at the Uncrashed menu, and newly
rendered selections are discovered without entering a map. The larger bounded
bank substantially reduces recapture while retaining hostile-cache safety.
Local previews contain genuinely more source detail; remote previews can be
shown five times larger than the row thumbnail but cannot contain detail that
was not sent by the unchanged bounded protocol.

Deterministic tests cover identity-only menu frames, immediate scan wake-up,
generic-label rejection and parent continuation, dual-resolution extraction,
schema migration and corruption fallback, count and byte eviction, LRU refresh,
network isolation and click-window lifecycle.
Recorded real-game evidence validates current Uncrashed menu widget discovery,
identity publication and the Current settings crop for Air 75 II Racing on the
audited build. Rendered evidence proves the WPF layout and click-window
interaction. Neither evidence proves every drone artwork, a distinct-PC
transfer or multiplayer compatibility; those require separate recorded runs.
