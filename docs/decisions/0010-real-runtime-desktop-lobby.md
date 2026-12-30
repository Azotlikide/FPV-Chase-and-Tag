# ADR 0010 — Connect the desktop lobby to the real private-match runtime

Date: 2026-10-20
Status: accepted; room-creation credential paragraph superseded by ADR 0027

## Decision

`FPVChaseAndTag.App` references `FPVChaseAndTag.Integration` and uses the real Uncrashed telemetry provider, GameNetworkingSockets/ICE transport and host-authoritative match engine for Create/Join. The initial graphical integration is limited to two players. Readiness is explicit for both participants, settings lock when the peer joins, and only the host can start or stop the match.

The original implementation gave only the organizer application a local DPAPI-protected creation credential and made the public ZIP Join-only. ADR 0027 supersedes that distribution model: every installation can request a room, while abuse controls remain on the Worker and no shared client secret is packaged.

## Rationale

This reuses the tested milestone-6 boundary instead of duplicating networking or rules inside WPF. It preserves participant-host authority, keeps Cloudflare limited to rendezvous signaling, and lets both players use one consented telemetry/install experience. Limiting the first real graphical run to two players avoids presenting the rules engine’s eight-player capacity as transport-validated.

## Consequences

- The graphical lobby uses the real private-match runtime rather than a product-facing synthetic mode.
- Internal generated fixtures remain isolated from public packages and cannot be used as real-game evidence.
- The app package includes the native locked GNS/ICE dependencies and integration assembly.
- Reports are generated from the real session and stored locally in redacted form.
- A successful room-creation smoke test is not evidence of a two-PC or two-game match.
- Adding more graphical participants requires separate transport, synchronization and real-run validation.
