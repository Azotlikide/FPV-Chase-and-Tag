# FPV Chase & Tag — Cloudflare signaling

This deployment is the primary milestone-5 rendezvous service. It uses a `workers.dev` HTTPS/WSS address, one SQLite-backed Durable Object per temporary room, a bounded directory object, and the WebSocket Hibernation API. It is protocol-compatible with `FPVChaseAndTag.Signaling`; the portable app does not need a different transport.

On 31 December 2026 the updated service passed the HTTPS health and readiness checks. Two test clients on one PC verified WSS signaling, reconnection, orderly closure and room expiry. See the [validation record](../../docs/validation.md) for the scope and the initial closure failure. Direct game traffic and two-PC play require separate tests.

The original authenticated service and public-WSS test completed on 20 October 2026. On 30 October version `29b093a1-34c1-4777-929f-42eb4c457397` deployed bounded public room creation. Six production requests succeeded and the seventh returned the expected rate limit.

## Security

- `POST /v1/rooms` accepts public application clients over HTTPS. It does not accept or require a shared client secret.
- Cloudflare's edge-provided client address is converted immediately to an HMAC pseudonym with the server-only `FPVCT_SIGNALING_CREATION_KEY`; raw addresses are not persisted or logged.
- The directory permits at most six creations per 60 seconds and eight active rooms per requester, in addition to the 1,024-room global cap. A limited request receives `429`, `rate-limited`, and `Retry-After`.
- Each peer receives a random 256-bit bearer capability; only its SHA-256 hash is stored in the room object.
- Rooms expire after 30–3,600 seconds, allow 2–8 exact GNS identities, one active socket per identity, increasing sequences, 8 KiB signals, 12 KiB envelopes and 128 signals per 10 seconds.
- Cloudflare transports only opaque GNS ICE rendezvous messages. Reliable/unreliable test data, clocks and capture events use the direct GNS path.
- GNS still verifies ephemeral certificates, exact peer identities and authenticated encryption end-to-end. Trust in Cloudflare signaling never replaces peer authentication.
- Production accepts HTTPS/WSS only. The opt-in HTTP exception exists exclusively for `127.0.0.1` workerd integration tests and is absent from the deployed configuration.
- Observability is disabled and the Worker contains no application logging of paths, tokens, peer identities or addresses.

The server HMAC secret is never written to Git, a URL, or a command-line argument and never enters the application package. `.dev.vars`, `.wrangler/`, and `node_modules/` are ignored. Invitations remain temporary bearer secrets and must be shared privately.

## Local validation

Run the Worker checks from the repository root with the [CI-pinned Node.js version](../../.node-version). The [package manifest](package.json) lists compatible Node.js versions.

```powershell
./tools/deploy-cloudflare-signaling.ps1
npm.cmd --prefix deploy/cloudflare-signaling run test:cloudflare-plugin
```

The first command checks installed dependencies or runs `npm ci --ignore-scripts` on a fresh checkout. With no deployment flags, it runs `npm run check` and stops after the Wrangler dry run. The checks include strict TypeScript validation and eight black-box tests over HTTP and WebSockets. The [runner](test/run-blackbox.mjs) starts workerd on an ephemeral loopback port through Wrangler's JavaScript API. It checks that the temporary room directory is ready and empty, runs Vitest, stops the Worker, verifies port release and removes the test state.

The optional second command runs nine tests inside workerd, including Durable Object hibernation and room creation throttling. Both suites import the [same protocol fixture](../../tests/fixtures/signaling-v1-compatibility.json) as the .NET tests. On Windows, the plugin uses the repository's ignored `artifacts` directory when it gives SQLite a shorter temporary path.

Run `node --test deploy/cloudflare-signaling/test/blackbox-lifecycle.test.mjs` to verify that a nonempty room directory or an interrupted run fails the check, releases the port and removes temporary storage.

For a separate two-process GNS check, run `./tests/CloudflareSignaling.Tests.ps1` with a local app package. The local checks provide no evidence of connectivity to the deployed service or between two networks.

## Deployment

These actions change the Cloudflare account and must be run only after explicit authorization:

```powershell
./tools/deploy-cloudflare-signaling.ps1 -Authenticate
./tools/deploy-cloudflare-signaling.ps1 -GenerateCreationKey -Deploy
```

Wrangler opens the official OAuth flow. The second command generates a random 256-bit server HMAC secret, uploads it without placing it on the command line, stores only a Windows-DPAPI-protected recovery copy under ignored `artifacts/`, deploys to `fpv-chase-and-tag-signaling.<account-subdomain>.workers.dev`, verifies `/healthz`, and saves only the public endpoint plus non-sensitive health evidence. No user pastes this value into the application. Manual double-entry remains available with `-SetCreationKey` but does not create a recoverable local copy.

`/healthz` reports dependency-free Worker liveness. `/readyz` separately probes
the Durable Object directory/storage path and returns HTTP 503 if it cannot be
used. Room responses containing the temporary peer credentials are marked
`no-store`/`no-cache` with a no-referrer policy. Credentials remain valid only
for their room lifetime and authenticate a single active socket plus a later
resume with replay state preserved.

Keep the exact deployment evidence private. Summarize only the observed checks and their limits in the [validation record](../../docs/validation.md).

The first deployment can succeed before Cloudflare has issued the certificate for a new account subdomain. In that case, the final bounded verification intentionally fails: wait for certificate activation, then rerun `-Deploy` or `tests/CloudflareDeployedSignaling.Tests.ps1`. Never use HTTP or disable TLS validation as a workaround.

No VPS, Docker, paid domain, inbound firewall rule or permanent port mapping is involved. If the Cloudflare account does not yet have a `workers.dev` subdomain, Cloudflare will require choosing the free account subdomain once.

## Free-plan envelope

Checked against Cloudflare documentation on 20 October 2026; limits and prices can change:

- Workers Free: 100,000 requests/day, 10 ms CPU per Worker invocation and 128 MB memory.
- Durable Objects Free: 100,000 billed requests/day and 13,000 GB-s/day.
- Incoming WebSocket messages are billed at a 20:1 ratio for DO compute requests; outgoing messages and protocol pings are not charged as messages.
- Hibernation avoids duration charging while rooms are idle.
- SQLite DO storage: 5 GB total per Free account and 1 GB per object; this service stores only small room metadata and sequence counters and deletes it at expiry.
- The service additionally caps itself at 1,024 live rooms. Free-plan quota exhaustion must fail; it is not an Internet validation. Paid Workers are optional and currently start at USD 5/month, but this project does not require upgrading.

Official references: [Workers pricing](https://developers.cloudflare.com/workers/platform/pricing/), [Workers limits](https://developers.cloudflare.com/workers/platform/limits/), [Durable Objects limits](https://developers.cloudflare.com/durable-objects/platform/limits/), [WebSocket Hibernation](https://developers.cloudflare.com/durable-objects/examples/websocket-hibernation-server/).
