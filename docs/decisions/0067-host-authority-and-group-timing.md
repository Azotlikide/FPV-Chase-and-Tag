# ADR 0067 — Keep authority fixed during role changes

Accepted for the deterministic implementation on 28 December 2026. External
validation remains pending.

## Decision

Keep the authenticated participant host for the lifetime of the MATCH8
room. Exchange roles at the first proven contact in Classic, or add hunters
in Infection. Keep scoring the remainder of the interval on the original
host timeline. The next group poll sends the resulting authoritative state
reliably as soon as the contact is processed. There is no added reveal timer,
election or wait for an acknowledgement. A retained rematch starts with a
fresh quorum and fresh telemetry under the same authority.

| Option | What would have to change | Decision |
| --- | --- | --- |
| Change hunter on the current host | Roles, protected pairs, attempts, event and state versions | Use this path. It retains one contact order, one clock and all replay guards. |
| Transfer authority on a tag | Establish new authenticated links, a trusted cutover and a common time basis, reconcile in-flight inputs, cooldowns, attempts, versions and acknowledgements | Reject. A role change provides no evidence that another peer owns a complete, verified state. |
| Elect another host after loss | Prove membership and the last agreed checkpoint, prevent concurrent authorities and reject stale epochs across every peer | Unsupported. An initialized group ends on participant loss. Start a new room for a different host. |

MATCH8 has neither a migration protocol nor an independently verified
checkpoint. The latest client replica omits trajectory history, pending gaps
and internal protection gates. Display timers include a projection. Neither
that view nor a client-reported score can seed a replacement authority.
Signaling remains limited to rendezvous. There is no protocol version,
channel encoding, invitation or signaling change.

## Timing and failure handling

- A changed state version can represent a timer tick alone. The group now
  sends the first state, a new phase, changed rules or a new event reliably.
  Otherwise it sends the latest changed state on the expiring channel after
  at least 100 ms since the previous state send. A poll sends at most one
  snapshot per peer. Host progress remains independent of this rate limit.
  Reliable delivery still depends on the transport. A withheld terminal
  state cannot be inferred by the client.
- Previously every changed version used reliable control in addition to
  periodic snapshots. The [offline comparison](../networking.md#offline-group-timing-exercise)
  measures the avoided traffic. A smaller queue can leave more capacity
  for a capture, but no delivery deadline follows from this model.
- Reject every non-increasing telemetry sequence. On established group
  links, discard a first unseen late telemetry envelope within the previous
  63 sequence positions without consuming a protocol violation. One 64-bit
  mask per guard bounds memory. Zero, known duplicates, older packets,
  invalid direction, wrong identities and invalid sessions remain violations.
  A late packet cannot restore a missing trajectory.
- A buffer overrun marks the first surviving synchronized frame. Deferring
  this marker to the incoming tail previously allowed a spurious crossing.
  Pauses freeze recapture time. Discontinuities discovered after an outage
  still disarm contact and interrupt affected attempts once. A frame older
  than the pause can supply negative evidence only.
- One remote clock contributes one uncertainty bound. Two remote pilots
  contribute two. This can delay or prevent marginal contacts. Preserve the
  conservative gate. Changing authority on a tag would change the timing
  basis and would not remove path asymmetry.

## Evidence and limits

The [rules tests](../rules-engine.md#internal-deterministic-tests) and group
fixtures run outside the product. They exercise the production engine,
clock mappings, serialization, replica and role projection with deterministic
inputs. They do not cover GNS scheduling, real display latency, multiplayer
compatibility or real flight. Future external measurements require separate
authorization and paired traces with reversed assignments. The current
module authorization remains limited to the audited solo test.

Related decisions are [synchronized start](0031-synchronized-start-and-expiring-state.md),
[immediate roles](0046-immediate-role-commit-and-game-modes.md)
and [group sessions](0049-authenticated-three-to-eight-participant-session.md).
