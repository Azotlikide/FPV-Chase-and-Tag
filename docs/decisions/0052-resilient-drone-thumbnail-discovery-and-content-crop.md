# ADR 0052 — Resilient drone thumbnail discovery and content crop

Date: 13 November 2026

Status: crop/retry policy retained; menu/cache/preview policy superseded by ADR 0053

## Context

ADR 0051 allowed one retry 500 ms after a selected-drone cache miss. Supplied
real-session observations showed two shortcomings: the settings card can become
capturable later than that single retry, and normalizing the complete card can
leave a small drone occupying only a few pixels in the participant row.

The canonical telemetry identity, approved-build restriction, unique visible
window requirement, short-lived full frame and authenticated direct-GNS-only
profile exchange remain unchanged.

## Decision

- One coordinator operation remains active for the fresh
  `(SessionEpoch, DroneProfileGeneration, DroneId)` key until it succeeds, the
  key changes, the application closes, or a non-retryable unsupported build is
  observed. Only one capture can execute at a time.
- Retryable absence, ambiguity and transient capture failure use the bounded
  cadence 500 ms, 2 s, 5 s, then at most once every 10 s. This is one bounded
  task, not an accumulating queue. Every delay and capture is cancellable, and
  freshness is checked before capture, after capture and before persistence.
- The extractor first locates the same unambiguous Current settings card. It
  then estimates the smooth local background, ignores the top-left brand-badge
  region, bounds centered high-contrast model content, adds a square safety
  margin and falls back to the complete card when confidence is insufficient.
- Only the resulting normalized PNG is retained. The complete captured frame
  is still cleared immediately and is never persisted or transmitted.
- Cache schema 2 identifies the original content-cropped wire thumbnail.
  ADR 0053 adds a compatible dual-resolution schema, larger bounded LRU bank
  and menu-time wake-up; the crop and retry behavior in this decision remains.

## Consequences

An identity observed before the card becomes visible can acquire its thumbnail
later without a Settings action or another drone change. Small centered models
receive a larger useful presentation, while ambiguous or off-centre content
fails back to the prior bounded card crop. Periodic attempts inspect only the
single visible approved Uncrashed window, never activate it and never send
input.

Deterministic fixtures cover backoff, cancellation, stale identity, cache
migration, centered zoom, top-left badge exclusion and fallback. They do not
prove current Uncrashed window discovery, every drone artwork, a distinct-PC
profile exchange or multiplayer compatibility; those claims require a new
consented recorded run.
