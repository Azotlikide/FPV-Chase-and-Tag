# ADR 0057 — Resolved Current settings drone identity

Date: 16 November 2026

Status: accepted from supplied live-menu and installed-frame evidence; post-fix
real-menu revalidation pending

Supersedes: ADR 0056

## Context

The owner supplied consecutive live Uncrashed menu screenshots in which the
visible Current settings card changed between `Air 75 II Racing`, `Air 65 II
Champion` and `1`, while FPV Chase & Tag continued to display `Rookie` with the
same fallback thumbnail. Read-only inspection established that the installed
manifest-owned `0.8.3` module was current and that its IPC frame itself carried
`Rookie`; the launcher, codec and persistent cache were faithfully consuming a
wrong identity produced at the telemetry source.

Uncrashed's UMG text blocks may retain a Blueprint designer value in the raw
`Text` property while a binding supplies the value actually rendered by Slate.
The scanner read that raw property and accepted `Rookie` at the first ancestor
that also contained an image. It then cached that widget root and scanned it
before newer visible anchors. Separately, ADR 0056 required an ASCII letter and
therefore rejected the owner-observed legitimate model name `1`.

## Decision

- Read a text block through its resolved UMG display path first, using bounded
  protected calls, and retain the raw `Text` property only as a compatibility
  fallback for an unbound block.
- Start only from a visible text block whose resolved value is exactly `Current
  settings`. Walk every ancestor within the existing fixed depth and bounded
  widget budget instead of returning the first usable label-and-image pair.
- Prefer the audited visible `HorizontalBox` card root, then the strongest
  model candidate, so a nested designer fallback cannot outrank the complete
  Current settings card.
- Inspect fresh visible anchor candidates before the cached root. A newly
  observed card can therefore replace a stale or hidden selection immediately;
  all previous stale-result checks remain in force before persistence or
  sharing.
- A selected-drone display name must contain at least one ASCII alphanumeric
  character. This accepts `Air 75 II Racing`, `Mobula8`, `X-Class`, `2.5"
  Kayou Mini` and the observed model name `1`, while rejecting punctuation-only
  captions such as `*`, `-` and `•`. Existing length, instruction-text,
  finite-data and hostile-input checks remain unchanged at telemetry, cache,
  MATCH7 and presentation boundaries.
- Apply the same resolved-text and full-ancestor algorithm to the dedicated
  read-only drone-profile probe so the diagnostic path cannot validate a
  different selection rule from production.
- Advance the manifest-owned telemetry component to `0.8.4`, recognize the
  owned `0.8.3` payload for replacement and preserve UE4SS and unrelated game
  files.

## Consequences

The canonical identifier and thumbnail bank are now keyed from the model name
actually presented by the visible settings card, rather than from `Rookie` or
another designer fallback. Selecting a numeric model such as `1` follows the
same automatic cache, capture, click-to-enlarge and authenticated direct
profile flow as an alphabetic model. Punctuation-only captions remain neutral
and cannot be persisted or sent to a peer.

Deterministic coverage must reproduce the exact `Rookie` fallback against each
of `Air 75 II Racing`, `Air 65 II Champion` and `1`, verify fresh-card
preemption, keep punctuation-only rejection, and render the numeric identity
with its clickable preview. The supplied screenshots and installed `0.8.3`
frame remain pre-fix evidence. They do not establish a successful post-fix
physical menu selection, distinct-PC transfer or published update.
