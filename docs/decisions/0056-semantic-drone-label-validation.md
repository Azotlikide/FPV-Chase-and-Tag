# ADR 0056 — Semantic selected-drone label validation

Date: 15 November 2026

Status: accepted from supplied live-menu evidence; post-fix real-menu
revalidation pending

## Context

The owner supplied a live Uncrashed menu screenshot in which Current settings
showed `Air 65 II Champion`, while the launcher displayed `*` and its built-in
fallback thumbnail. Read-only inspection of the installed `0.9.5` telemetry
frame reproduced the same durable output: a `DroneIdentityKnown` frame whose
display name was exactly `*` and whose canonical identifier had been derived
from that punctuation-only value.

The menu scanner deliberately walks from the exact Current settings anchor to
the smallest ancestor containing a model label and image. A child widget's
internal name exposed `*`; the old score accepted it as a model candidate and
therefore stopped the parent walk before reaching the real ancestor label.
Transport, cache and presentation boundaries treated any non-empty string as a
name, so the bad value could also be serialized and displayed.

## Decision

- A selected-drone display name must contain at least one ASCII letter. This
  accepts observed model forms such as `Air 65 II Champion`, `Mobula8`,
  `X-Class` and `2.5\" Kayou Mini`, while rejecting punctuation-only and
  numeric-only widget captions such as `*`, `-`, `•` and `1`.
- Apply the rule before Lua model scoring. An invalid child remains ineligible,
  so the bounded parent walk continues and can select the real model label.
- Revalidate the final Lua selection before deriving its canonical identifier.
- Apply the same semantic rule at every hostile-data boundary: telemetry frame
  encoding/decoding, MainViewModel selection, automatic capture, persistent
  cache, telemetry diagnostics and authenticated MATCH7 profile messages.
- Keep ordinary participant display-name validation unchanged; this rule is
  specific to selected-drone labels.
- Advance the manifest-owned telemetry component to `0.8.3`, recognize the
  owned `0.8.2` module for replacement, and preserve the existing UE4SS and
  game-file ownership boundaries.

## Consequences

The observed `*` value cannot be displayed, persisted or sent to a peer. While
only that invalid caption is visible, the player row remains in the neutral
`Waiting for drone identity` state with no clickable preview. When the bounded
walk reaches `Air 65 II Champion`, the normal automatic cache/capture path
applies its name and image without requiring a map or flight telemetry.

The deterministic WPF harness exercises the shared acceptance path for both
states and retains the existing click-to-enlarge evidence. Its source card
also includes a deliberate top-left badge; a bounded edge-margin tolerance
lets the content crop move just beyond that badge without discarding detected
model pixels, and the decoded preview must contain none of its color. The supplied
screenshot and installed `0.8.2` frame are pre-fix evidence only; a physical
installation of `0.8.3` and a newly recorded Uncrashed menu selection are still
required to establish post-fix real-game behavior.
