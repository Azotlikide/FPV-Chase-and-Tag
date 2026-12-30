# ADR 0048 — User-triggered drone thumbnail and direct profile exchange

Date: 7 November 2026

Status: superseded in part by ADR 0051; direct-profile safety contract retained

ADR 0051 replaces only the requirement for an explicit capture action. The
approved-build/window checks, in-memory frame clearing, bounded persistent
cache, hostile PNG validation and authenticated direct-GNS-only exchange below
remain authoritative.

## Context

Telemetry IPC v2 exposes a canonical selected-drone identifier and bounded
display name, but the audited reflected texture export did not yield usable
pixels. A private-Lab harness previously located the white **Current settings**
card in the visible Uncrashed window and produced one usable crop at two screen
resolutions. That historical observation is design input, not validation of
this product implementation or a guarantee across builds, layouts or
localizations.

The lobby needs a stable local cache and an optional way to show the same
thumbnail to authenticated peers. The signaling service is only a rendezvous
boundary and may not carry the image, trajectory, score or match state.

## Decision

- Capture occurs only after an explicit user action. Exactly one visible,
  non-minimized Uncrashed window must exist and its executable SHA-256 must
  match the approved game build. The user is instructed to open the exact
  **Current settings** card first.
- The complete client frame exists only in memory while the extractor finds
  one unambiguous plausible square. Its byte buffer is explicitly cleared when
  extraction finishes. Only the crop is normalized and retained.
- The retained format is a single, non-animated, metadata-free PNG between 32
  and 128 pixels per side and at most 11 KiB. The cache accepts an image only
  when a fresh telemetry-v2 identity exists before and after capture and the
  canonical identity is unchanged.
- The local cache is bounded to 16 entries, uses hashed filenames below one
  fixed application-owned root, rejects reparse traversal, writes atomically,
  revalidates the SHA-256 and raster bounds on load, and never stores a full
  frame, game path, peer path or URL.
- A `DroneProfileUpdate` carries the session ID, authenticated participant ID,
  canonical drone ID, bounded display name, telemetry profile generation,
  optional PNG and SHA-256. The protocol validates the complete PNG structure,
  CRCs, zlib output, scanline filters, dimensions, encoded size and digest
  before the application decoder receives it.
- Two-participant sessions send the profile as reliable control on the
  existing authenticated direct GNS connection. In a group, the host accepts a
  profile only from the GNS peer bound to that participant ID and fans it out
  only over other authenticated direct GNS connections. Signaling never
  carries profile data.
- A later thumbnail may enrich the same telemetry generation only when the
  canonical ID and display name are unchanged and the prior profile had no
  image. A rollback, same-generation identity change or second different image
  is rejected. Application-local revision counters still ensure that each
  accepted enrichment is transmitted once.
- The UI always has a truthful fallback: name only when identity is known,
  otherwise a neutral unknown-drone presentation. Long names are ellipsized;
  row geometry does not depend on their full length.

## Consequences

Peers learn the selected drone name and, under ADR 0051, the rendered thumbnail
when automatic bounded capture succeeds. They do not receive a source path, native object
address, full game frame or account identifier. The image is presentation data
and cannot influence authoritative capture, roles or scoring.

The crop can fail closed when the panel is closed, ambiguous, moved,
localized, restyled, occluded or used by a future unapproved build. No truthful
implementation can promise a thumbnail on every future game build. A real
consented run must establish panel discovery, crop quality, cache reuse,
profile change behavior and authenticated peer receipt before those behaviors
are described as validated.
