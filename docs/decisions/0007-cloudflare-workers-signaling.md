# ADR 0007 — Cloudflare Workers + Durable Objects for public signaling

- Date: 20 October 2026
- Status: accepted for milestone 5; room-creation authentication superseded by ADR 0027

## Decision

Use Cloudflare Workers on the Free plan and the account’s `workers.dev` hostname as the primary public deployment for the existing version-1 WSS signaling protocol. A bounded SQLite-backed `RoomDirectory` Durable Object creates rooms and enforces the 1,024-room cap. Each room is a distinct SQLite-backed `SignalingRoom` Durable Object using WebSocket Hibernation, expiry alarms, hashed peer capabilities, persistent sequence barriers and per-socket bounded rate state.

The ASP.NET Core/Caddy implementation remains a secondary self-hosting option and protocol reference; it is no longer a prerequisite. No paid VPS, Docker host, domain, inbound firewall rule or permanent port mapping is required for the primary test.

The Worker is only a rendezvous path for opaque GNS custom-signaling messages. It is not a TURN relay, does not carry game/test traffic and is not authoritative for peer identity. GNS certificates, expected identities and authenticated encryption remain mandatory end-to-end.

## Consequences

- Account OAuth and explicit deployment authorization are the only external prerequisites.
- ADR 0027 replaces the client-held organizer credential with bounded public creation and a server-only HMAC secret; temporary per-peer capabilities remain bearer secrets.
- Free-plan quotas can make signaling unavailable and do not imply relay capacity or successful NAT traversal.
- workers.dev provides public HTTPS/WSS without buying a domain.
- Local workerd/Vitest and two-process GNS tests establish protocol compatibility. Separate paired reports now establish deployed `DirectInternet` behavior for one two-PC/two-network configuration, not universal NAT compatibility.
- Direct public-IP mode remains an explicit diagnostic fallback requiring user-managed reachability; no UPnP, port opening or firewall mutation is automated.
- Manual copy/paste ICE signaling is not selected: GNS custom signaling can require multiple ordered trickle messages and reconnect negotiation, so a static offer/answer exchange would be unreliable and would expand the attack surface. The small WSS rendezvous remains the safe no-VPS option.
