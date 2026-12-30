# ADR 0042: participant-neutral capture envelope

## Status

Accepted for deterministic safeguards. ADR 0046 supersedes the proposed
scheduled shared activation with immediate authoritative mutation. Paired
physical validation with the host assignment reversed remains a release gate.

## Context

The participant host remains the authoritative rules processor, but that
authority must not make the physical player who happens to host easier to tag
or harder to escape from. The two PCs have independent monotonic clocks,
different telemetry cadences, asymmetric network paths and bounded packet
loss. A host-relative timestamp is therefore an estimate, not an exact fact.

A deterministic result can be participant-neutral only inside a stated timing
and telemetry envelope. Outside that envelope, continuing to award escape time
or accepting an uncertain capture would privilege one participant. The safe
behavior is to stop scoring until a new common baseline exists.

## Decision

- Native packet-receive timestamps, rather than a later application-loop time,
  feed clock synchronization and remote telemetry ingress.
- Four-timestamp samples expose a conservative offset uncertainty made from
  half the observed RTT, disagreement with the retained median mapping and a
  bounded 100 ppm drift allowance as the sample ages. A stale, critical or
  excessively uncertain mapping closes the fairness gate and pauses scoring.
- Every ordinary source or transport sequence hole becomes a `Gap`. A clean
  interpolation chord is limited to 100 ms. Buffer overflow, invalid
  availability, map/epoch change and stale common telemetry also fail closed.
- The synchronized frame grid is the ordered union of all participant source
  timestamps below the common watermark. It is drained in bounded batches, so
  neither the locally sampled endpoint nor the slower endpoint alone chooses
  every scored interval.
- Capture evaluation uses the first entry into a conservative radius across the
  complete common piecewise-linear interval. It pays the combined clock
  uncertainty once as a symmetric spatial margin equal to the maximum segment
  speed multiplied by that uncertainty. It does not trim both ends of every
  union-grid interval: doing so recreates a blind band at each source timestamp
  whenever the 9–14 ms observed uncertainty approaches the roughly 19 ms union
  interval. The combined temporal envelope is still paid once: when it consumes
  the complete nominal overlap, no simultaneous trajectory or separation is
  proved and the interval remains ambiguous. Otherwise a deep, provable contact
  is accepted, a provable separation is rejected, and a near-radius indeterminate
  contact freezes scoring instead of being counted as ordinary escape time.
- A positive client availability notice is advisory. Only accepted telemetry
  with matching map and epoch can reopen the gate; a negative notice closes it
  immediately over reliable control.

The invariant is deliberately narrower than “no host advantage”: for the same
bounded, honest telemetry and clock evidence, changing which physical
participant is assigned `HOST` must not change the capture decision, capture
time, roles or score. Ambiguous evidence must produce no score for either side.

## Consequences

High jitter, loss or clock uncertainty can pause a round even when both drones
remain visible. This loss of availability is preferable to silently assigning
an advantage. The lobby RTT indicator is diagnostic only; its color and value
do not enter the rules engine and cannot prove fairness.

These safeguards do not make a participant host trustworthy. A modified host
can still falsify or suppress authoritative results, and the current
participant-host architecture is not an anti-cheat system. Preventing that
requires a mutually trusted referee or server-authoritative design.

The host necessarily commits a capture before a client can receive its
authoritative state. Deterministic scoring is protected, but equal human
notification time is neither implemented nor promised. The former proposal
for a future shared activation instant was implemented by protocol V5 and then
superseded in production by ADR 0046 because its deliberate reveal/resume delay
made play less responsive. MATCH6 mutates immediately and relies on normal
reliable delivery/recovery; network transit and rendering remain non-zero and
must be measured physically rather than described as simultaneous.

Before any “host-neutral” release claim, two physical PCs must run the same
build twice with the host assignment and initial Hunter assignment reversed.
Both bounded traces must agree on capture times, roles and scores, and the
visible role transition must be observed on both sides. Deterministic fixtures
do not replace that evidence.
