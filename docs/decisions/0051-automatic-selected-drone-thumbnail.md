# ADR 0051 — Automatic selected-drone thumbnail coordination

Date: 11 November 2026

Status: superseded in retry/crop policy by ADR 0052 and in menu/cache/preview policy by ADR 0053; identity and transport contract retained

## Context

Telemetry v2 already exposes a fresh tuple of session epoch, selected-drone
profile generation and canonical asset identifier. ADR 0048 required the user
to open Telemetry and press a capture button after opening Uncrashed's visible
Current settings card. That extra operation made the player list stale even
though the application already knew exactly when the selected identity changed.

## Decision

- `MainViewModel` owns one internal coordinator keyed by
  `(SessionEpoch, DroneProfileGeneration, DroneId)`. A new key cancels the
  previous attempt; application shutdown cancels the remaining attempt.
- A cache hit is applied to the local participant row immediately. A miss may
  capture the already-visible approved Uncrashed window without activating it,
  sending input or changing game state.
- ADR 0052 replaces the single 500 ms retry and full-card normalization after
  observations from a live session showed that initial discovery can take longer
  and that small models remain unreadable inside the complete card. The key,
  cancellation and stale-result rules below remain unchanged.
- The full frame remains short-lived and is cleared by the extractor. ADR 0053
  replaces the original 16-entry/single-image cache with a bounded 128-entry
  dual-resolution LRU bank. The
  canonical asset ID is the key; a color receives a separate entry only when
  telemetry exposes a distinct canonical asset identity.
- Telemetry presents the selected name and image passively. It has no capture
  button, callback or manual-operation state.
- The existing ADR 0048 direct-profile contract is unchanged: a local profile
  may be sent only over authenticated direct GNS, remote profiles remain
  session-only, and signaling never carries the thumbnail.

## Consequences

The player list can update as soon as telemetry reports a new selected drone,
and the saved bank is reusable after application restart. Automatic does not
mean guaranteed: a closed or ambiguous card, an unapproved build or a changed
layout still fails closed. Deterministic fixtures establish orchestration only;
a separately consented real-game run is still required before claiming actual
window discovery, crop quality, color-variant identity or peer receipt.
