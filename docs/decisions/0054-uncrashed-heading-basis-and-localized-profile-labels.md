# ADR 0054 — Uncrashed heading basis and localized profile labels

Date: 15 November 2026

Status: accepted from supplied real two-PC evidence; post-fix real-session
revalidation pending

## Context

Two screenshots from a real v0.9.2 two-PC session exposed two deterministic
interpretation errors. A participant held in the crosshair appeared 90 degrees
left on the direction bar. Each PC also published its own localized
`Terminez au moins 10 courses…` progress instruction as a drone name while the
same peer correctly received and displayed the other player's actual model and
thumbnail.

The first symptom proves that the direction bar used Unreal actor yaw as the
drone's body-forward heading even though this Uncrashed Pawn's observed
body/camera forward axis is actor yaw minus 90 degrees. The mirrored local and
remote profile evidence proves that authenticated profile transport and roster
presentation work; the false label originates in local Current settings text
selection. The instruction contains a digit, so the former digit-bearing
fallback incorrectly preferred it in the smallest anchored subtree.

## Decision

- Compute world bearing with `atan2(deltaY, deltaX)`. Normalize the local
  body-forward heading from `actor yaw − 90°`, then normalize world bearing
  minus body-forward heading to `[-180°, 180°)`. The change remains
  presentation-only and cannot affect capture or scoring.
- Treat a digit-bearing Current settings value as instruction-like when its
  bounded text has more than four whitespace-separated words, at least two
  lowercase-leading words, or sentence punctuation. Such values receive no
  model score regardless of widget object naming. This rejects localized
  progress prose without logging it or maintaining a translation denylist.
- Retain exact generic-caption rejection. After either rejection, continue the
  existing bounded visual-parent search until a compact model label and its
  correlated image are found; otherwise publish no identity.
- Apply the same selection rule to the developer-only diagnostic probe so it
  cannot report a label that production rejects.
- Advance the telemetry component to `0.8.1`, pin the new module and installer
  hashes, and recognize the immediately preceding `0.8.0` module as an
  updateable owned version. The manifest-driven update does not replace UE4SS.

## Consequences

A participant directly ahead projects to the center tick; right, left and
behind retain their signed cardinal positions. A localized race-count or
unlock instruction no longer creates a canonical drone key or displaces the
real label. Once the corrected module observes the card, the real model
identity replaces the false local identity and the existing automatic cache or
capture flow supplies its image. Any obsolete false cache entry remains
bounded and unreachable until normal LRU eviction.

Deterministic tests cover the observed heading basis, all four cardinal
directions, French/English/Italian instruction shapes, legitimate numeric model
names, payload integrity and the bounded parent continuation. Rendered WPF
evidence covers the centered direction marker and named drone rows. A real
post-fix two-PC direction-bar and localized Current settings session is still
required before claiming real-session validation.
