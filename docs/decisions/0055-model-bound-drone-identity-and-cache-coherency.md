# ADR 0055 — Model-bound drone identity and cache coherency

Date: 15 November 2026

Status: accepted from supplied live-menu evidence; post-fix real-menu
revalidation pending

## Context

The owner supplied a live Uncrashed menu screenshot in which Current settings
showed the blue `Meteor 75 Pro II` artwork and the launcher displayed the same
model name, but the participant row reused a dark thumbnail from another
drone. This proves that menu-time name discovery works and isolates the defect
to identity/cache association.

Production previously derived the canonical identity from the selected image
resource path whenever one was present. Uncrashed can reuse a render target or
other card resource while changing the model text and rendered pixels. Two
different models could therefore receive the same `drone-v1-*` key. The cache
also accepted that key without checking whether its stored model name matched
the fresh telemetry name, allowing the older image to be presented under the
new label indefinitely.

## Decision

- Canonical identity input always includes the sanitized lowercase compact
  model name. When a virtual asset path exists, append it to the name rather
  than replacing the name. A distinct exposed asset can still separate model
  variants, while a shared render target can no longer collapse different
  models into one identity.
- A persistent cache load requires both the canonical identifier and the exact
  validated display name to match the fresh telemetry frame. A legacy
  collision is a cache miss, never a usable image.
- On that miss, retain the existing automatic coordinator: apply the name
  immediately, capture the single visible approved Current settings card,
  reject stale results, persist only the normalized PNG and publish only the
  bounded wire image over authenticated direct GNS.
- Advance the telemetry installer component to `0.8.2`, recognize the owned
  `0.8.1` module for manifest-driven replacement, and leave UE4SS and game
  files outside the owned manifest untouched.

## Consequences

Changing from one named model to another cannot reuse the first model's cached
thumbnail even if Uncrashed exposes the same resource object. Existing
incorrect entries become unreachable after the new identity contract; the
name check also fails closed while an older producer is still active. The
bounded bank, capture serialization, crop, click preview, transport and
signaling rules from ADRs 0051–0053 remain unchanged.

Deterministic tests reproduce a shared-resource/shared-key collision, require
an automatic replacement crop, prove stable repeat identity and verify the
module and installer payload. The supplied screenshot is pre-fix evidence;
only a new recorded menu selection can establish real post-fix behavior.
