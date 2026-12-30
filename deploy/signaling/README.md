# Public WSS signaling endpoint

> [!CAUTION]
> **Secondary self-hosting reference, not the default product deployment.** The
> supported project path uses `deploy/cloudflare-signaling/`. Do not provision a
> VPS, change DNS, open provider firewall ports, or run this stack without an
> explicit architecture decision and human authorization.

This deployment exposes **signaling only**. Game and test messages still use the
authenticated GameNetworkingSockets P2P connection. It provides no TURN relay.

Requirements:

1. A small public Linux VPS with Docker Compose.
2. A DNS `A` or `AAAA` record for a dedicated host name pointing to that VPS.
3. Explicitly allow inbound TCP 80/443 and UDP 443 on the VPS or provider firewall.
4. Copy `.env.example` to `.env`, create the ignored `secrets/` directory, and
   generate two different 32-byte secrets into the two files named there. For
   example, run `openssl rand -hex 32 | tr -d '\n' > secrets/example-signaling-creation-key.txt`
   and repeat independently for `secrets/example-reverse-proxy-key.txt`. The proxy-key
   file must not contain a trailing newline because its exact contents become
   an HTTP header value. Restrict both files to the deployment account. Compose mounts them read-only under
   `/run/secrets`; secret values are not placed in `.env`, Compose service
   environment variables, or command arguments. Never send the proxy key to a
   player. Only the host enters the room-creation key in the test application.
5. From this directory, after reviewing the files, run
   `docker compose up -d --build`.
6. Verify liveness at `https://YOUR_DOMAIN/healthz` and dependency readiness at
   `https://YOUR_DOMAIN/readyz`, then enter that HTTPS origin in the app.

Caddy obtains and renews the public certificate. Its access log removes
authorization headers and complete client IP fields. The ASP.NET backend is
reachable only on the private Compose network and accepts the TLS forwarding
claim only with the independent proxy secret.
