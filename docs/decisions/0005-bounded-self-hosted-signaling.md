# ADR 0005 — Bounded self-hosted WSS signaling

- Status: accepted; service validated locally, GNS ICE integration in progress
- Date: 20 October 2026

## Decision

Internet rendezvous uses a separate stateless ASP.NET Core service that relays only opaque blobs produced by GameNetworkingSockets. It authenticates room creation and every expected identity, expires capabilities, and enforces ordering, size, rate, room/peer count, and bounded queues. TLS is mandatory outside the explicit loopback test mode.

The service is neither the end-to-end identity authority nor a game-traffic relay. GNS certificates and the invitation-bound identity remain mandatory even when the service is compromised. TURN remains a separate decision and is disabled by default.

## Consequences

- No position or score is entrusted to the service.
- Self-hosting does not require Steam services.
- Failures and duplicated or reordered signals must be tolerated or fail explicitly.
- Local WebSocket success does not justify an Internet P2P claim; native ICE, callbacks, and cross-network validation remain required.
