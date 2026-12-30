# Signaling service

FPV Chase & Tag uses HTTPS to create a temporary room and secure WebSockets (WSS) to exchange connection information. Players need only the configured companion app and a private invitation. See the [lobby guide](ui.md#create-or-join-a-companion-room) or [connection help](../SUPPORT.md#troubleshooting).

## How a room works

1. A participant host requests a room. The [Cloudflare Worker](../deploy/cloudflare-signaling/src/index.ts) uses a server-only HMAC key to derive a pseudonym from the edge-provided source address. The directory applies quotas to that key. Players never receive or paste the server secret.
2. A directory Durable Object creates a separate, expiring room for the expected GameNetworkingSockets (GNS) identities. Each peer gets its own random bearer credential. The room stores its hash. A credential can resume its socket until expiry, so protect every copy of an invitation.
3. Peers exchange bounded, opaque ICE negotiation messages. Sequence checks survive reconnects. GNS authenticates the expected peers and encrypts the direct connections. The participant host validates telemetry and applies the [match rules](rules-engine.md).
4. A room expires automatically. Cloudflare carries no trajectories, drone profiles, gameplay commands or scores. There is no TURN relay. A successful room request can still end in a failed direct connection.

The [privacy notice](../PRIVACY.md#who-receives-data) describes network metadata visible to the hosting provider, STUN service and connected peers.

## Room limits

| Worker control | Limit |
| --- | --- |
| Live rooms | 1,024 total, up to 8 active per requester |
| New rooms | 6 per requester in 60 seconds |
| Requested room lifetime | 30–3,600 seconds |
| Expected identities | 2–8, one active WebSocket per identity |
| Creation body | 4 KiB |
| Signal and envelope | 8 KiB decoded signal, 12 KiB envelope |
| Incoming traffic | 128 frames per peer per 10 seconds, including malformed frames |

A shared network can place multiple players under one quota. For HTTP 429, respect `Retry-After`. Repeatedly replacing a room uses more of the allowance. See [bounded creation](decisions/0027-bounded-public-room-creation.md) and [authenticated resume](decisions/0035-authenticated-signaling-resume-and-bounds.md) for the protocol decisions.

## Check the implementation

- The [contributor checks](../CONTRIBUTING.md#choose-the-right-checks) use locked dependencies, TypeScript, [local workerd tests](../deploy/cloudflare-signaling/test/run-blackbox.mjs) and a Wrangler dry run. The [package scripts](../deploy/cloudflare-signaling/package.json) distinguish the dry run from deployment. The optional in-runtime test was separated after a [Windows bootstrap issue](https://github.com/cloudflare/workers-sdk/issues/14214).
- `GET /healthz` checks liveness. `GET /readyz` also checks the server configuration and directory storage. Neither proves a peer connection, NAT traversal or gameplay.
- The [deployment guide](../deploy/cloudflare-signaling/README.md) is for maintainers with explicit account and deployment authorization. The [deployment script](../tools/deploy-cloudflare-signaling.ps1) includes account pinning and server-secret management. Keep credentials, recovery files and local deployment state out of Git and release packages.
- The [ASP.NET Core and Caddy deployment](../deploy/signaling/README.md) remains a separate self-hosting reference. The primary [Worker configuration](../deploy/cloudflare-signaling/wrangler.jsonc) disables application observability. Provider quotas can still cause an outage. Check [Workers pricing](https://developers.cloudflare.com/workers/platform/pricing/), [Workers limits](https://developers.cloudflare.com/workers/platform/limits/) and [Durable Objects limits](https://developers.cloudflare.com/durable-objects/platform/limits/) for current terms.

## Preparing a public release

The [operations checklist](signaling-operations.md) covers readiness, service limits, costs and rollback. The package test uses a placeholder. The public release workflow separately checks the reviewed Worker before building the ZIP.

## Earlier observations

The [20 October 2026 transport test](network-test-guide.md) used an earlier organizer-controlled service. On 30 October 2026 the [public creation policy](decisions/0027-bounded-public-room-creation.md) replaced that gate. Six short-lived HTTPS room requests succeeded and the seventh was rate limited. That check covered creation and throttling only. Current service availability and real-game compatibility require their own evidence. See [validation](validation.md).
