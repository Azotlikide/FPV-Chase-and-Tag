# ADR 0008 — Real two-player integration boundary

- Date: 20 October 2026
- Status: implementation and consented setup prepared; two-real-game validation pending

The participant-neutral timing and capture envelope is extended by
[ADR 0042](0042-participant-neutral-capture-envelope.md), and synchronized
post-capture presentation is extended by
[ADR 0043](0043-scheduled-role-transition-protocol-v5.md).

## Decision

Add a separate `FPVChaseAndTag.Integration` boundary between Telemetry, Networking and Core. The host is the only rules authority. Each PC reads only its own `UncrashedTelemetryProvider`; the client sends bounded expiring telemetry over authenticated and encrypted GameNetworkingSockets, while the host sends authoritative state over the reliable control channel.

Remote monotonic timestamps are accepted only after four validated clock
samples and while the resulting mapping remains inside the freshness, RTT and
uncertainty envelope. A bounded 64-sample-per-player buffer converts the client
clock into the host timeline. Its scored grid is the ordered union of all
participant sample timestamps below a common watermark, drained in bounded
batches; a single endpoint therefore does not define the grid. It never
interpolates through a map, session, epoch, validity, sequence-gap or
`SpatialJump` boundary, and it converts a clean chord longer than 100 ms into a
`Gap`. Frames older than 500 ms, reliable client unavailability and ambiguous
capture timing suspend the rules engine rather than accruing escape time.

The private-match invitation wraps the existing temporary certificate-bound assisted invitation and direct-only ICE policy. Cloudflare remains signaling-only; no trajectories, scores or match commands enter the Worker. The integration refuses `SimulatedTelemetryProvider` and reports no successful real match unless both real streams, a common map, clock synchronization, authoritative states and at least one capture are observed.

## Consequences

- The integration can be consumed by the WPF application later without moving rules or networking into the game process.
- The standalone `FPVChaseAndTag-PrivateMatchTest.exe` is a validation harness, not the final player installer.
- The supported run connects two separate solo Uncrashed sessions for free, non-commercial, consensual play. It does not target a public Uncrashed lobby.
- The harness manages pinned UE4SS/module setup and removal only after explicit local consent on each PC and records every owned file in a manifest.
- Reports contain no participant names, invitation material, public addresses or personal paths; map names are reduced to a SHA-256 prefix.
- No TURN relay exists. A direct ICE failure remains a failed test.
- Automated tests prove synchronization, rejection and deterministic rule behavior, not two running games.

## Distribution and play

The project owner reports that the Uncrashed developer permits **free public
distribution of the unofficial companion** for **private play among friends**,
provided the project earns no money from it. The project will offer the
companion without sales, subscriptions, paid access or other monetization.

The owner first reported this scope on 20 October 2026, reconfirmed private
play on 29 December and confirmed free public distribution on 30 December.
This is the owner's account. The project has no independently verified written
agreement from the studio and claims no endorsement.

- The distribution decision covers the companion. It confers no rights to
  redistribute Uncrashed files, game artwork or other third-party materials.
  Review the [package components](../legal/component-provenance.md) separately.
- The project's choice to distribute for free leaves recipients' rights under
  [GPL-3.0-only](../../LICENSE) unchanged. See [ADR 0024](0024-gpl-3.0-only-licensing.md).
- Public availability does not authorize public lobbies or multiplayer module
  tests. Each player must consent locally to installation or removal. The
  approved procedure covers solo telemetry on the audited build only.

## Evidence for play

A historical host report recorded two real telemetry streams on a common map
and 15 captures over a direct Internet connection. The report does not identify
the client versions or establish that both players were in the same Uncrashed
lobby. The [current test boundary](../validation.md#open-limitations-before-v1)
remains solo while shared-lobby compatibility is unverified.
