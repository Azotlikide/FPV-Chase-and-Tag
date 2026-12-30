# ADR 0031 — Synchronized start and expiring state snapshots

Date: 3 November 2026

Status: accepted

Protocol V4 remains the historical decision for synchronized match start.
Current invitation and post-capture role-transition semantics are superseded by
[ADR 0043](0043-scheduled-role-transition-protocol-v5.md).

## Context

A paired schema-3 diagnostic capture from a real private session reported countdowns delayed or held on one numeral, uneven end timers and apparently spontaneous role changes. The retained transport evidence does not show multi-second network transit: host-to-client authoritative states have a 16.43 ms median and 35.44 ms maximum correlated one-way delay, while clock round trips have a 31.07 ms median and 47.88 ms maximum. It does show that both 131,072-entry traces wrapped heavily, so the earliest reported incidents cannot be reconstructed.

The existing session sent every changing state reliably, requested an acknowledgement for each one and posted every received state separately to the WPF dispatcher. The countdown UI displayed only the last delivered snapshot. A busy dispatcher could therefore replay obsolete snapshots even while the native transport still reported a low RTT. The host also started immediately from its local Start intent; there was no final client-ready round trip or future common-timeline commitment.

## Decision

- Private-match invitations move to `FPVCT-MATCH4` and private protocol v4. Mixed versions are rejected rather than silently using incompatible start or state semantics.
- After all existing host-authoritative readiness, real-telemetry, map and clock gates pass, the host sends a reliable readiness probe. The client acknowledges only after it has observed the authoritative Ready phase, still has local Ready intent and has at least four accepted clock samples.
- The host then proposes one future countdown instant on its monotonic timeline. Lead time is bounded to 1–5 seconds and incorporates two measured round trips plus two jitter margins. The schedule also carries the exact Running instant. The client validates it against the acknowledged probe and its accepted clock mapping, then acknowledges that exact schedule. The host arms Countdown only after receiving that final acknowledgement with at least 250 ms of lead remaining; otherwise it retries with a fresh probe. Raw monotonic timestamps from different PCs are never compared.
- Losing readiness or valid common telemetry before the committed instant cancels the pending host start. A completed handshake cannot be repeated merely because the UI's Start intent remains set.
- Countdown start, Running, captures, pauses, finishes and every other authoritative event remain reliable and acknowledged. Routine snapshots use a distinct unreliable `ExpiringState` channel at 10 Hz so an old timer snapshot cannot block a newer one. Channel sequence guards and authoritative state versions remain independent replay barriers.
- Every authoritative snapshot carries its host-timeline sample instant. The client projects countdown, running, remaining-match and active-escape timers to estimated host-now before presentation.
- WPF progress delivery is bounded and coalesces only consecutive snapshots with the same phase and authoritative event. Phase and event transitions are retained. Once a Countdown snapshot is applied, the visible numeral advances from a local monotonic anchor instead of waiting for another dispatcher callback.
- The diagnostic buffer keeps separate routine and priority queues. Connection and clock evidence, accepted captures, rejected/boundary telemetry, synchronization failures and the start handshake displace routine samples first when the fixed capacity is reached.

Signaling remains rendezvous-only. It carries no readiness, schedule, trajectory, role or score. The participant host remains the only rules authority.

## Consequences

- A low native RTT is no longer presented as proof that the WPF dispatcher is current. Transport, authoritative-timeline age and presentation backlog are handled separately.
- Routine loss may reduce visual update frequency, but it cannot create head-of-line delay behind obsolete state snapshots. Authoritative transitions still have reliable delivery and acknowledgement.
- Retained captures from the supplied trace remain supported decisions under the detector used by that historical build: all three preserved decisions cross the configured 2 m boundary on coherent synchronized segments. Their nearest recorded telemetry boundary is 222–316 seconds away in trace time. They do not validate the later uncertainty envelope; because the trace wrapped, they also do not validate earlier reported role changes.
- Deterministic tests cover handshake replay suppression, exact schedule acknowledgement, missing/late acknowledgement retry, scheduled host start, stale-gate cancellation, client timer projection, channel rules, UI coalescing/local countdown and priority diagnostic retention.
- No new real two-PC run has exercised protocol v4. Exact cross-PC countdown alignment, behavior under real packet loss and the originally reported early role changes remain pending paired validation.
