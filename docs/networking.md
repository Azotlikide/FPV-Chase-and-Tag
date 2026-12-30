# Milestone 4 networking

## Validated scope

Milestone 4 adds an Uncrashed-independent host-authoritative protocol and an isolated two-process synthetic test harness, permanently labelled **`SIMULATION / DEMO`**. The client authenticates, synchronizes its clock, sends two synthetic high-speed crossing positions, and applies the state computed by the host's rules engine. The host verifies the authoritative-version acknowledgement after capture and role exchange. This harness is test-only development infrastructure, is not shipped with the primary application, and is not a product mode or evidence of Uncrashed behavior.

The proof now runs `GnsDirectHost` and `GnsDirectClient` in two separate processes over real GameNetworkingSockets UDP. It passed on loopback and through an active private LAN interface. The latter is still a one-PC test, not a two-PC LAN validation. The TCP loopback implementation remains only as a unit-test harness.

## Topology and authority

- star topology: each client sends only its local telemetry to the host;
- the host maps timestamps into its monotonic clock and rejects stale, future, duplicate, out-of-order or wrong-identity/session data;
- only the host runs `FPVChaseAndTag.Core` and publishes increasing state versions;
- a client rejects another match or an old/duplicate version and deduplicates authoritative events;
- `SpatialJump` reaches the rules engine unchanged so interpolation cannot bridge a detected respawn/teleport.

## Historical direct harness invitation and authentication

The direct invitation and challenge below belong to the separate harness.
Current group rooms use the [MATCH8 path](#current-private-match-candidate-match8)
with one certified slot per remote participant.

A direct `fpvchaseandtag://join?...` invitation contains a version, random 128-bit session ID, literal IP address, port, expected host/client identities, expected root, an ephemeral client certificate with its private key, expiry and random 256-bit secret. It is limited to 8,192 characters; unknown or duplicate fields, DNS names, bad encodings, zero ports and incompatible versions are rejected.

The host creates a random 256-bit challenge. The client answers with an equally sized nonce and an HMAC-SHA-256 over version, session, participant identity and both nonces. Comparison is constant-time. A challenge is one-use; an invitation accepts one connection, expires, can be revoked and is revoked after five invalid proofs. `ToString()` is redacted and in-memory secret bytes are zeroed on disposal.

GNS authenticates both ephemeral certificates and identities. The host checks the authenticated client before `AcceptConnection`; the client uses strict native unauthenticated-peer settings and verifies the certified host identity. Both sides reject native unauthenticated or unencrypted flags before application traffic. The bearer invitation must still travel over an already trusted channel and must never be logged.

## Bounded protocol

The versioned binary envelope carries type, channel, sequence and length. Reliable control and expiring state are capped at 16 KiB, expiring telemetry at 1 KiB, JSON depth at 16, and unknown members are rejected. Client and host message allowlists differ. Non-finite numbers, identities, sizes, maps, clocks, states, players and events are validated before use. Receive queues have a fixed capacity and sequences increase strictly per channel.

Clock synchronization uses the standard four request/response timestamps. Four
samples are required before start, then one reliable request refreshes the
mapping every 10 seconds during the match. Only one request may be in flight;
timeout is 2 seconds and each cycle is limited to three attempts. The native
packet-receive timestamp is used instead of the later application-loop time.
The estimator keeps at most 16 samples, computes RTT and host-minus-client
offset, uses median offset, and rejects impossible timing, RTT above five
seconds and samples much worse than the best observed RTT.

The rules gate retains a failed refresh only inside a bounded envelope: the
last accepted mapping may be at most 30 seconds old, its latest RTT must remain
below 250 ms, and its current offset uncertainty may be at most 100 ms. That
uncertainty is half the latest RTT plus disagreement with the retained median,
then grows with a conservative 100 ppm clock-drift allowance. Crossing any
limit pauses scoring until acceptable evidence returns. If a refreshed mapping
would move time backwards or create a gap above 10 ms, the integration emits a
`Gap` boundary before resuming; a small adjustment remains continuous. Ingress
accepts at most 500 ms of age and 100 ms of future lead.

The synchronized buffer converts ordinary source or datagram sequence holes,
overflow and clean chords longer than 100 ms into `Gap`. It evaluates the
ordered union of participant source timestamps below a common watermark in
bounded batches. Reliable negative availability closes the gate immediately;
positive availability alone cannot reopen it without accepted telemetry on the
same map and epoch.

Private-match protocol v2 added a strictly positive monotonic trajectory generation to every telemetry message. The client increments it on each `Gap`, `Respawn`, `MapChanged`, `SessionChanged` or `SpatialJump`, then retains that boundary with the new generation in later datagrams. The host rejects a generation rollback; if it sees an increase without the announced boundary, it synthesizes `Gap`. Losing the first unreliable packet after a discontinuity can therefore no longer silently connect the old position to the new one.

Private-match protocol v4 added a reliable ready probe/acknowledgement and proposed Countdown at a future host-monotonic instant with a bounded 1–5 second lead. The client validates and maps that instant through its accepted clock estimator, then acknowledges the exact schedule. The host arms it only after that final acknowledgement arrives with at least 250 ms remaining; otherwise it retries. Timestamps from the two PCs are never compared directly. Routine authoritative snapshots move to an independent expiring-state channel at 10 Hz, while phase changes and gameplay events remain reliable and acknowledged. Snapshots carry their host-timeline instant so the client projects visible timers through receive age. V4 invitations used `FPVCT-MATCH4`; mixed private-protocol versions are rejected.

Private-match protocol v5 retained that start handshake and added a distinct
post-capture role transition. Capture stops score at the first provable contact
and leaves the engine in `Paused / RoleTransition`. The host sends a reliable
schedule containing the exact capture state/event identity plus common reveal
and later resume instants. The client caches it without changing UI or audio,
then agreement proceeds as Schedule, ScheduleAck, Commit and the distinct
CommitAck. Separating both acknowledgement types prevents a replayed ScheduleAck
from impersonating receipt of the Commit. The host and client arm only after
their respective safe stage with bounded lead remaining; an
incomplete or late exchange is cancelled and re-planned with a new transition
identifier. The client acknowledges the capture state only after revealing it.
Score resumes only after that acknowledgement, the later deadline, a fresh
common telemetry baseline and every clock/fairness gate. Routine state delivery
cannot disclose the new roles early. V5 invitations used `FPVCT-MATCH5`;
V4 and V5 peers reject each other. This was a bounded fairness envelope, not a
claim of mathematical simultaneity or protection from a modified host.

## Current private-match candidate (MATCH8)

The current invitation is `FPVCT-<8-character fingerprint>-MATCH8.<payload>`.
The visible fingerprint is derived from the complete invitation document and
verified during parsing, so replacing the payload without updating it fails.
The self-contained bearer material deliberately remains long; a shorter visual
prefix is not used as authentication. Participants need MATCH8-compatible
apps and freshly generated invitations for the same room.

The product path now owns a fixed roster of two through eight participants.
The host creates one independently certified invitation for each remote slot
and one direct authenticated GNS connection per participant. Each connection
has its own replay sequences, clock estimator, ingress and start
acknowledgements. The host remains the only rules authority. Signaling remains
rendezvous-only and never transports telemetry trajectories, positions,
profiles, match state or scores.

Direct application messages add a personalized bounded group configuration,
strictly validated drone profiles, expiring host-normalized position/orientation
presentation, and host-relative latency presentation. A maximal configuration
with eight independently bounded avatars has a dedicated 64 KiB ceiling;
ordinary control remains 16 KiB and expiring telemetry remains 1 KiB. Every
message is checked against the participant identity attached to the verified
connection and against its active session or match before runtime or fanout.

Drone profiles use a monotonically increasing per-participant room generation
that survives a restart of Uncrashed. An empty identity with no thumbnail
clears the previously shared drone. A first thumbnail can enrich the same
generation when the canonical identity and name match. A later replacement
advances the generation. The host distributes the latest participant snapshots
to every authenticated peer after establishing the roster. Failed profile
sends are retried on the direct reliable control channel.

Capture mutates roles immediately at the exact authoritative contact timestamp.
The engine re-evaluates the remainder of the same common interval after every
atomic capture batch. Reliable state acknowledgement is delivery recovery and
does not impose a role-reveal or score-resume delay. Classic, Infection, Easy
Hunter and per-participant radii are all host-authored configuration.

A retained group rematch preserves authenticated connections, clock maps,
monotonic protocol sequences, replay guards, avatars and drone profiles. It
clears gameplay, synchronized buffers, readiness, presentation telemetry and
the pending start handshake. Stale start acknowledgements are invalidated
before the next receive poll, and the next start requires a new all-player
ready quorum plus fresh same-map common telemetry. These are deterministic
local implementation results, not evidence of a real multi-PC group match.

## From a sample to a role

| Stage | Group path | Timing and ownership |
| --- | --- | --- |
| Collection | `StartTelemetryPump`, `MapBufferedTimestamp`, `PrivateMatchGroupClientRuntime.CreateTelemetry` | Subtract local queue age from the local transport clock. Send a sequenced expiring sample and separate reliable availability. |
| Transit | `PrivateMatchGroupHostCoordinator`, `ProtocolCodec`, `ProtocolSequenceGuard` | Check the verified peer, direction, bounds and room binding before advancing its channel sequence. Use native receive time for ingress. Session loops normally wait for local activity or a 16 ms poll timeout. This is no hard scheduling deadline. |
| Normalization | `ClockSyncEstimator`, `TelemetryIngress` | Map each remote timestamp independently. Carry at least its original uncertainty through later refreshes. Local host samples already use host time. |
| Common time | `SynchronizedTelemetryBuffer`, `PrivateMatchGroupHostRuntime.Advance` | The slowest latest sample bounds the watermark. Process at most 512 frames per advance across up to eight queues of 64. A gap blocks interpolation. Overflow marks the first surviving frame. |
| Contact | `ChaseAndTagEngine`, `SynchronizedCaptureDetector` | Compare piecewise-linear paths on the same interval. Use the pair's combined timing uncertainty and the faster speed for a conservative spatial margin. Freeze unresolved time. A proven contact changes roles at its authoritative timestamp. |
| Delivery | `GroupStateBroadcastPolicy`, `BroadcastState`, `AuthoritativeStateReplica` | Send the first state, new events, phases and changed rules reliably. Send changed routine snapshots at most every 100 ms on the expiring channel. Reject stale versions. Acknowledgements never authorize scoring. |
| Presentation | `PrivateMatchStateSnapshot.FromClient`, `MainViewModel.ApplyState` | Map client now to host time to project running timers. Roles come from accepted player state. WPF coalesces equivalent progress by phase and event ID, with 64 pending items and eight per dispatch by default. Audio follows role and event versions. |

The group direction display uses a separate expiring presentation stream.
The host stamps remote positions at receipt and its local relay at send time.
These values do not establish capture time. The displayed peer latency is
RTT to the host, with the host row showing the mean of known peer RTTs.
Neither RTT nor the orientation stream measures role display latency.

Every non-increasing telemetry envelope is dropped before ingestion or
fanout. A first late, correctly bound envelope up to 63 sequence numbers
behind the newest telemetry no longer consumes a protocol strike in an
established group. A 64-bit per-peer mask still identifies duplicates.
Older envelopes, replays, invalid scopes and control violations remain
subject to the 16-violation disconnect budget. The missing input still
creates a trajectory gap. See [ADR 0067](decisions/0067-host-authority-and-group-timing.md)
for the choice of fixed authority over migration.

## Offline group timing exercise

**SIMULATION / DEMO**. Run the isolated Release test executable from a
restored checkout. Its default path opens no listener.

```powershell
./.dotnet/dotnet.exe build tests/FPVChaseAndTag.Integration.Tests -c Release --no-restore -m:1
1..3 | ForEach-Object {
    & ./.dotnet/dotnet.exe tests/FPVChaseAndTag.Integration.Tests/bin/Release/net10.0-windows/FPVChaseAndTag.Integration.Tests.dll
    if ($LASTEXITCODE) { throw "Offline group exercise failed" }
}
```

`Program.GroupFairness.cs` runs 14 source steps at 40 ms spacing. Two
pilots converge from ±3 m to the same point on step six. The fixture uses
four symmetric clock exchanges per peer, distinct clock origins, 4–16 ms
RTTs, deterministic one-way jitter within ±1.5 ms and a virtual 4 ms poll
grid. It advances the host at the first grid point after all inputs for that
step arrive. It exercises the real group runtime, codec, replica and client
projection. It bypasses native transport and the start handshake. The grid
is an input to the experiment, not the desktop loop timeout. Percentiles
use nearest ranks.

| Metric per run | Result |
| --- | --- |
| 2–8 pilots × 4 schedules × 2 host choices × 2 hunter choices | 112 crossings, 448 remote role projections |
| Maximum contact and role-normalized score difference within matched permutations | 0 µs |
| Contact to host decision, median / p95 / maximum | 14.986 / 17.985 / 17.985 ms |
| Contact to client projection, median / p95 / maximum | 23.986 / 29.985 / 29.985 ms |
| Extra time to proven contact with a third pilot hosting, 24 cases, median / maximum | 2.015 / 4.015 ms |
| Reliable state copies, previous policy model → current | 6,272 → 1,344 |
| Expiring state copies, previous policy model → current | 2,240 → 1,344 |
| Encoded state bytes across those 112 crossings | 24,348,112 → 7,621,952 (68.7% fewer) |
| Hypothetical reliable queue wait before capture, p95 | 79.674 → 0 ms |

The comparison re-encodes the same host states under the `ca62c8e` policy
of sending every changed version reliably plus a periodic copy. Byte counts
include the application envelope and fanout. The separate FIFO estimate
serializes only reliable states to one peer at 64,000 bytes/s. Median
queue wait is zero in both cases. It excludes other traffic, packet
overhead, retransmission and native scheduling. These figures cannot
predict Internet latency, WPF rendering or physical input-to-display time.
The two-remote case pays both uncertainty bounds. The zero difference for
matched permutations does not generalize to arbitrary links.

The same suite checks 56 simultaneous collisions split equally across
Classic and Infection. `Program.GroupRecovery.cs` exercises 56 group runs
with ±80 ppm drift, a missing crossing sample, late arrival on one branch,
a reliable outage and a fresh rematch. The first rounds produced 112
expected pauses, 112 clean resumes and zero spurious captures. All 56
rematches rejected replay and closed the fairness gate on clock expiry.
Separate checks cover an older boundary arriving during a pause, a delayed
final state, and independent sequence guards. No socket, game process,
actual GNS retry or multiplayer compatibility is exercised by these cases.

## Evaluated primary transport

`GameNetworkingSockets.Net` and its certificate package are locked to version 0.3.1. The implementation configures an ephemeral Ed25519 authority plus distinct host/client certificates, requires encryption, and separates reliable control from expiring telemetry. Metrics expose RTT, quality and pending bytes.

Native reason `5003` was caused by a Windows callback ABI bug in binding 0.3.1: Valve uses 8-byte callback packing, while the binding hard-codes 4. The server therefore never observed `Connecting` and never called `AcceptConnection`. A bounded raw-callback adapter now decodes the Windows offsets correctly. The official binding test app reproduced the same corrupted `None → None` callback before the workaround.

The standalone native build cannot create a listener with its native unauthenticated-IP switch set to zero because it has no Steam internal certificate authority. The application therefore verifies the GNS-authenticated client certificate, exact identity and flags before calling `AcceptConnection`, and checks encryption again in `Connected`. A negative test proves that an unexpected server identity is rejected before application authentication.

## Reproduce

```powershell
./tools/build.ps1 -Configuration Release
./tools/test.ps1
```

The default aggregate invokes the isolated two-process loopback networking and certificate-security scenarios. The private-interface scenario is consent-gated because opening its listener can trigger Windows Firewall UI; run it only on an isolated runner or after explicit approval:

```powershell
./tools/test.ps1 -IncludePrivateLanTest
```

These scenarios verify native initialization, mutual certificates, identities, encryption, synchronization and authoritative state, reject invitation material in logs, then delete the private invitation. The LAN test binds only an assigned private IPv4 address. The scripts never create a firewall rule, but Windows itself may ask the interactive user whether to allow that executable.

## Limits and next step

- LAN is validated only between two processes on one PC through a private interface, not between two PCs;
- no firewall rule, local discovery, port forwarding or silent UPnP is created;
- one real Internet pair was measured as `DirectInternet` with 0% observed loss; other NAT combinations, restrictive NAT and relay remain unvalidated;
- a real two-Uncrashed session has now reached `Finished`, but false role changes still prevent capture validation; the networking milestone itself changed no game file.

Milestone 4 is validated. Milestone 5 is validated for the tested Internet pair: two PCs on separate networks negotiated ICE through the public WSS, then directly exchanged authenticated encrypted GNS data before and after reconnect. Two-PC LAN, the broader NAT matrix, restrictive NAT and relay remain explicitly untested. See [Internet P2P preparation](internet-p2p-preparation.md) and the [public validation summary](validation.md).

## Portable milestone 5 Internet harness

`FPVChaseAndTag.NetworkTest` reuses assisted GNS with a temporary `FPVCT-NET1` invitation, strict automatic scenario and redacted report. Direct mode enables only private/public ICE candidates with bounded STUN configuration; relay candidates are disabled. Its 45-second setup timeout allows NAT traversal without hiding failure behind native reason `5003`.

STUN is public-endpoint discovery, not a relay: the configured STUN service sees
the connection's source IP address and returns the public IP/port observed for
that peer, but receives no match or game traffic. Preparing a host invitation
does not configure, resolve or contact STUN. That can begin only when the host
explicitly activates the prepared session, or when a participant explicitly
starts joining. Empty STUN configuration remains local/private-candidate only;
TURN and automatic port or firewall changes remain absent.

Seven four-timestamp samples estimate the mapping between independent monotonic clocks; timestamps from different PCs are never compared directly. The scenario then verifies 8 hashed reliable probes, 100 unreliable round trips, deterministic high-speed capture/role exchange, and disconnect/reconnect with a fresh room, certificates and invitation. Native instances are sequenced because the current binding permits only one per process.

Diagnostics distinguish `DirectLocal`, `DirectLan`, `DirectInternet` and `Relay`, and reports omit full IPs, GNS identities, invitations, user names and personal paths. Both host and client reports obtained `DirectInternet`, satisfying the goal for their network pair; this does not generalize to every NAT. See the [test guide](network-test-guide.md).
