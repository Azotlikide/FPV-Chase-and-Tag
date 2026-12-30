# Why the companion uses direct connections

This record summarizes the Internet transport investigation of 20 October 2026. For current controls see the [lobby guide](ui.md), [networking protocol](networking.md) and [signaling service](signaling-service.md).

## Transport choice

The initial [GameNetworkingSockets decision](decisions/0004-primary-network-transport.md) covered direct IP connections. The [portable Internet test](decisions/0006-direct-only-portable-internet-test.md) added a pinned native build with `ENABLE_ICE=ON`, bounded STUN configuration and a custom signaling adapter. The package manifest bound the native library to its hash.

ICE can exchange multiple ordered candidates and negotiate again after a disconnect. A single copy-and-paste offer would miss later messages. The project chose [Cloudflare Workers and Durable Objects](decisions/0007-cloudflare-workers-signaling.md) for that exchange and retained the [self-hosted service](decisions/0005-bounded-self-hosted-signaling.md) as a separate reference. [Public room creation](decisions/0027-bounded-public-room-creation.md) later removed the client-side organizer credential.

The participant host remains authoritative. A STUN server helps discover an endpoint. GNS checks peer identity and encryption. Neither signaling nor STUN transports gameplay. The [direct-only policy](../src/FPVChaseAndTag.Networking/Transport/AssistedTransportOptions.cs) has no TURN or Steam relay fallback. Restrictive networks can prevent a connection.

## What the investigation established

Two local processes exercised the packaged transport with local and deployed signaling. A subsequent pair of reports established direct Internet connectivity and reconnect for one pair of PCs on separate networks. See the [historical report and acceptance criteria](network-test-guide.md) for the exact evidence. The result does not establish connectivity for a different network pair, real game telemetry or multiplayer compatibility.
