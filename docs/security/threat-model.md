# Threat model

Initial version: October 19, 2026. This covers the target design; a mitigation described here is not a shipped feature until test evidence says so.

## Security goals

- Never turn an invitation, peer or signaling payload into command execution, a file download or arbitrary disk write.
- Authenticate the expected peer, preserve host-authoritative state integrity and limit replay.
- Keep the in-game module minimal: local telemetry readout only, with no network stack.
- Protect invitations, addresses, personal paths and account identifiers in logs and exports.
- Install, repair and uninstall without overwriting or deleting third-party files.
- Fail closed: missing or invalid essential telemetry pauses both the round and scoring.

## Assets and trust boundaries

Assets include the Uncrashed process and files, invitation/identity/update keys, authoritative round state, local trajectory and network metadata, results, installer manifests, dependencies and release binaries.

Trust boundaries are: game process to local IPC; IPC to companion; client to participant host; host to clients; signaling/STUN/TURN; update/dependency supply chain; and installer to the game directory. The host and clients can cheat on their own machines, so this project does not promise anti-cheat or a trusted global leaderboard.

## Required controls

| Threat | Required mitigation before release |
|---|---|
| Guessed, stolen or replayed invite | ≥128-bit random secret, expiry, revocation, host-controlled admission, rate limit, never log full secret |
| Display-name impersonation | bind a key/fingerprint from the trusted invite to the authenticated channel |
| Replay or duplicate event | protocol/session epoch/sequence/state revision/event ID and bounded replay window |
| Malformed, non-finite or oversized packet | validate length before allocation, schema, finite numbers, ranges and rates; reject without crash |
| Flood or slow peer | bounded queues, replaceable recent telemetry, separate reliable control, per-peer limits |
| Stale data, teleport, packet loss or gap | freshness threshold; map/epoch/respawn and sequence-hole boundaries; 100 ms maximum interpolation chord; reset history and pause |
| Host/client cadence or clock asymmetry biases a capture | native receive time, bounded mapping age/RTT/uncertainty, union timestamp grid, conservative timing margin, and no scoring while a contact is ambiguous |
| Compromised signaling | never authoritative; end-to-end peer authentication; no trajectory or score in signaling |
| Malicious relay | end-to-end encryption, explicit path display and consent, honest direct-only failure |
| P2P address exposure / DDoS | clear warning, bounded reconnect and rate controls; no protection claim |
| Torn or replaced IPC frame | version/length/generation/integrity, double buffer or message channel, user ACL, non-blocking reader |
| Compromised UE4SS/module | exact version and asset, provenance/hash/license, minimum code, explicit consent, no module networking |
| Existing-mod collision | preflight inventory, backup manifest, refusal on unresolved conflict, hash-aware restore |
| Path traversal/reparse point | canonicalize under an allowed root; reject absolute, `..` and reparse escapes |
| Destructive uninstall | delete only manifested project-created files and compare current hashes first |
| CSV formula injection | neutralize text beginning with formula/control prefixes; offer typed JSON |
| Tampered update | Check the configured repository, versioned asset, size and digest. Signed installers additionally require valid Authenticode and the embedded signer pin. Key protection and rotation remain signing requirements. |
| CI/dependency compromise | lock dependencies, pin actions by SHA, minimal permissions, SBOM, analysis and release approval |
| Diagnostic leak | redact by default, preview and consent before export, no analytics or automatic upload |

## Milestone 4 implemented protocol controls

The direct invitation proof uses a random 256-bit secret and a 128-bit
session. Its expiry, revocation, one-use rule and five-failure budget apply
to that proof. HMAC-SHA-256 covers the session, version, identity and two
random 256-bit nonces with constant-time comparison and replay rejection.

An assisted group invitation carries a short-lived signaling capability and
client certificate material. Admission depends on the authenticated GNS
identity, session and expected roster. The host controls who receives the
invitation. There is no per-join human approval prompt. Protect the entire
invitation as a bearer secret, including during reconnect.

The protocol codec limits ordinary control payloads to 16 KiB, group
configuration to 64 KiB and telemetry to 1 KiB, plus a 20-byte header.
JSON depth is limited to 16. Bound queues, validate sequences per channel,
reject stale or future telemetry and deduplicate authoritative events.

The two-process proof now uses encrypted GameNetworkingSockets. Host and client present distinct identity-bound Ed25519 certificates signed by an ephemeral trusted root, require native authentication readiness, verify the exact expected identity and reject native unauthenticated/unencrypted flags. The `5003` cause was incorrect Windows callback packing in binding 0.3.1; a size-bounded ABI adapter corrects it. The invitation carries a client certificate with its private key and must therefore be protected like a password; short expiry does not repair a compromised sharing channel.

## Protocol authority

Clients may send only their local telemetry, acknowledgements, ready state and explicitly authorized requests. Only the host may lock settings, start, pause, resume, finish and issue authoritative capture events. Every syntactically valid message is also checked against the state machine. No protocol message may contain commands, scripts, executable URLs, DLLs or paths to write into the game.

Participant-neutral deterministic checks do not turn the participant host into
a trusted referee. A modified host can still falsify or suppress state. The
current architecture therefore makes no anti-cheat or malicious-host fairness
claim. Under [ADR 0046](../decisions/0046-immediate-role-commit-and-game-modes.md)
the host applies role changes at proven contact and continues scoring.
Acknowledgements support delivery and recovery. Network delay, loss and
local rendering can still affect when participants see a change.

## Milestone 5 signaling controls

Production requires direct HTTPS/WSS. Room creation is public so every installation can host, but it is not unbounded: the Worker requires Cloudflare's edge-provided client address, immediately converts it to a server-secret HMAC pseudonym, and passes only that pseudonym to the `RoomDirectory`. The directory permits at most six creations per 60 seconds and eight active rooms per requester, in addition to the 1,024-room global cap. Raw addresses are not persisted or logged. The server HMAC secret never leaves Cloudflare and is not a client credential. The insecure test switch remains confined to loopback fixtures.

Rooms use a random 128-bit ID and a separate 256-bit capability per expected GNS identity, retaining hashes only. Peer count, lifetime, blobs, queues and signaling rate remain bounded; authenticated source stamping and increasing per-target sequences reject replay across reconnect. Opaque GNS blobs are never interpreted and no telemetry, score, command or file is carried. Signaling never replaces end-to-end GNS identity and encryption. A distributed botnet can still consume the free service envelope; global capacity and Cloudflare quotas fail closed, and an interactive challenge is reserved as a future escalation if actual abuse warrants the added native-app friction.

## Build and update trust

Treat release inputs and transferred artifacts as untrusted. Use the exact
tag and approved source SHA, require clean tagged builds, retain the package
and license checks, verify the notes and asset digests and recheck the tag
target immediately before publication. The contents-write publisher consumes
data only and has no repository checkout. See [ADR 0069](../decisions/0069-release-identity-and-validation.md).

The portable ZIP is unsigned. Its digest depends on the integrity of GitHub
release metadata and the publishing account. The independent signed installer
path remains a draft until its signing and installation requirements pass.
Keep UE4SS outside the distributed package. A missing prerequisite for an
approved fresh installation or full repair requires explicit consent,
upstream-only HTTPS retrieval and pinned size and digest checks before use.

## Privacy and incident response

Direct P2P reveals network addresses to peers and does not stop DDoS. The host sees required telemetry and can falsify results; a client can falsify its own telemetry. These limitations must be shown before connecting. Storage is local by default and exports are explicit.

During an incident, stop the round and connections, preserve redacted local evidence and exact versions, revoke affected invitations or releases, report privately and validate a replacement through the release gates. Never recommend disabling Defender, SmartScreen, the firewall or TLS.

## Open risks after bounded milestone 5 validation

The owner reports permission for [free public distribution of the companion for private play among friends](../decisions/0008-real-two-player-integration-boundary.md#distribution-and-play). A publicly downloadable client can be modified. Authenticate each connection and treat every peer message as untrusted, even with a valid invitation. The current game test procedure covers solo telemetry only. An earlier host report records a successful direct Internet connection, two telemetry streams and 15 captures. It does not establish the version or a shared Uncrashed lobby.

The [historical network harness](../network-test-guide.md) verified direct transport and secure reconnect for one two-PC `DirectInternet` pairing. Other NAT combinations and two-PC LAN behavior remain unverified. The test STUN service has no project-controlled SLA. Without TURN, restrictive NAT can prevent a connection. The portable package is unsigned. Telemetry setup and removal require local consent and use hashes and a manifest. See the [current observations](../validation.md#telemetry-installation-and-status).
