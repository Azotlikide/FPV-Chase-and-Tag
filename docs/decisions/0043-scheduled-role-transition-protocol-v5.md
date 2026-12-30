# 0043 — Scheduled role transitions in private protocol V5

> **Superseded in the production host runtime by
> [ADR 0046](0046-immediate-role-commit-and-game-modes.md).** The messages
> described here remain bounded and decodable for compatibility and hostile-
> input tests, but captures no longer enter this delayed presentation path.

## Status

Accepted on 4 November 2026.

## Context

Protocol V4 makes a post-capture authoritative state visible as soon as each
process receives or creates it. The participant host can therefore see the new
role before the remote participant, even when capture geometry and scoring are
otherwise participant-neutral. Delaying only the remote UI does not solve the
problem: it can also play role audio or accrue score for a role the player has
not yet been shown.

The product cannot promise mathematical simultaneity across two Windows
dispatchers and an asynchronous network. It can, however, schedule both
presentations against the same synchronized host timeline and keep scoring
closed whenever the bounded agreement is incomplete.

## Decision

- Private invitations use the incompatible prefix `FPVCT-MATCH5`. V4 and V5
  peers reject each other instead of guessing compatible semantics.
- A capture is applied authoritatively at the first provable contact instant,
  but the engine immediately enters `Paused / RoleTransition`. Escape and
  Hunter time stop at the capture instant; the remainder of that telemetry
  interval is not accrued under either new role.
- The post-capture state is bound to one monotonic transition identifier, the
  exact capture state version and event identifier, and two host-monotonic
  deadlines: reveal and later score resume.
- Agreement uses reliable, authenticated control traffic in four bounded
  stages: `RoleTransitionSchedule`, exact schedule acknowledgement, exact
  `RoleTransitionCommit`, then a distinct exact commit acknowledgement. A
  schedule only caches state. A client cannot reveal before a valid commit, and
  the host does not arm before the commit acknowledgement. The two
  acknowledgement message types are deliberately different so a duplicated
  schedule acknowledgement cannot impersonate commit receipt.
- The exact commit acknowledgement (ACK2) is the point of no return. Before
  ACK2, a missing or late stage may be cancelled and rescheduled with a fresh
  identifier. After ACK2, neither peer accepts cancellation or replanning;
  both retain the agreed reveal while scoring stays frozen if later proof is
  unavailable.
- Every acknowledgement echoes the immutable transition identifiers and both
  deadlines. Mismatched, duplicate, stale, late, wrong-direction or
  wrong-channel messages cannot arm another transition.
- Acknowledgement deadlines apply to both the transport-native receive time and
  the time at which the session actually processes the packet. Schedule and
  commit acknowledgements must have arrived and been processed before the
  reveal preparation cutoff; a packet left in a native or application queue
  cannot arm a deadline retroactively.
- The reveal deadline is chosen from bounded RTT and clock-jitter evidence:
  a 500 ms fixed floor (250 ms acknowledgement cutoff plus 250 ms processing
  reserve), two measured RTTs for the four schedule/ACK/commit/ACK legs and
  twice the bounded jitter, capped at five seconds. Missing or late pre-ACK2
  stages cause a reliable cancellation and a new transition identifier;
  identifiers are never reused within a match.
- At the common reveal deadline, both sides publish the cached state to the UI.
  Role audio is therefore selected from that publication, not from receipt of
  the schedule or commit.
- The client acknowledges the capture state only after applying it at reveal.
  The host cannot resume score until that post-reveal acknowledgement exists,
  the later resume deadline has passed, clock fairness remains fresh, and a
  new valid common telemetry baseline exists at or after the resume deadline.
- The reveal acknowledgement must arrive no earlier than reveal and must be
  processed strictly before the scheduled resume instant. If processing misses
  that window, it cannot authorize an immediate catch-up resume. Because the
  roles may already be visible, the committed transition is not cancelled or
  replanned: scoring remains frozen until the session is explicitly ended.
- A gap, stale or uncertain clock, critical RTT, telemetry loss, map or epoch
  change, disconnect, pre-ACK2 cancellation, rematch or shutdown leaves
  scoring frozen and invalidates an uncommitted transition as appropriate. A
  committed transition is never rolled back. No motion segment crosses the
  pause.
- Routine state replication must not expose the post-capture roles before the
  scheduled reveal.

## Consequences

- Normal healthy peers see and hear the role change against the same bounded
  host-timeline deadline, independently of which physical participant is host.
- Network delay cannot award escape or Hunter time while role presentation is
  unresolved. Failure prefers a visible pause over guessing.
- V5 is a breaking private-match protocol change and needs a distinct
  application preview identity and a new two-PC observation before any
  multiplayer validation claim.
- No finite message exchange solves the two-generals problem under arbitrary
  loss. If the final acknowledgement and a cancellation are both prevented,
  one UI can theoretically retain different knowledge. The authenticated
  reliable channel, future deadline, repeated control processing and
  fail-closed score bound this practical risk; documentation must say
  “scheduled within a bounded fairness envelope,” never “perfectly
  simultaneous” or “zero host advantage.”
- A deliberately modified authoritative participant host remains outside this
  decision. A trusted referee is a separately deferred architecture.

## Required evidence

Deterministic coverage must include exact and mismatched acknowledgements,
duplicate and reordered messages, missing first acknowledgement, missing or
late commit, an acknowledgement received on time but processed after its
deadline, missing second acknowledgement, cancellation and rescheduling,
no UI/audio/state exposure before reveal, no score before the post-reveal
acknowledgement and fresh baseline, clock expiry, telemetry boundaries, map or
epoch changes, disconnect and rematch. Physical validation must later use the
same hash-verified V5 build on both PCs and retain paired redacted traces.
