# ADR 0027 — Allow bounded public room creation without a client secret

- Date: 30 October 2026
- Status: Worker deployed and bounded HTTPS creation validated; client publication still required

## Context

The first Cloudflare deployment protected `POST /v1/rooms` with one shared organizer key. The public ZIP deliberately omitted that key, so a fresh installation could join a room but could not create one. Copying the key into a public executable or configuration file would not fix the design: any user could extract and reuse the same secret, while legitimate users would still depend on maintainer-specific provisioning.

FPV Chase & Tag is intended to let any participant host a consensual session. Room creation therefore needs to be public without making it unlimited or weakening the temporary per-peer capabilities used after creation.

## Decision

The public client sends a bounded room request over HTTPS without `X-FPVCT-Creation-Key`. Cloudflare supplies the connecting client address at the edge. The Worker validates that value, derives a fixed-length HMAC-SHA-256 pseudonym with `FPVCT_SIGNALING_CREATION_KEY`, and passes only the pseudonym to the internal `RoomDirectory`. The raw address is neither persisted nor logged. The Cloudflare secret is a server-only HMAC key, not a credential distributed to users.

`RoomDirectory` serializes creation and enforces both the existing 1,024-room global cap and strict requester limits: at most six creations in 60 seconds and eight active rooms. A rejected request returns HTTP 429 with the bounded `rate-limited` code and `Retry-After`. Existing limits remain unchanged: HTTPS, a 4 KiB request body, 2–8 exact peer identities, 30–3,600 second lifetime, random room IDs, random 256-bit per-peer capabilities, bounded signaling envelopes, expiry, replay protection, and authenticated end-to-end GNS encryption.

No client package, environment variable, diagnostic, invitation, or repository file contains the server secret. The package and publication audits continue to reject DPAPI organizer blobs and raw credentials.

## Consequences

- Every installation can select **Create** after first launch; **Join** is a user choice, not a packaging restriction.
- A shared NAT can group several legitimate users under one requester quota. The selected limits leave room for ordinary retries while bounding abuse. A distributed attacker can still consume the free service envelope; Cloudflare/account quotas and the global room cap fail closed rather than creating unbounded cost.
- Turnstile or another interactive proof is reserved for a measured abuse incident because it would require a browser or WebView flow in the Windows application.
- The Worker must be deployed before a credential-free client is published. Old clients may continue sending the obsolete header while the compatible Worker ignores it; the header is removed from new clients.
- The DPAPI file can be removed from application packaging only after the Worker is compatible. Deployment tooling may retain a protected recovery copy of the server HMAC key.
- This ADR and deterministic tests are not evidence that the production Worker has changed. A bounded deployed check, exact version, and limitations must be recorded in `docs/test-results.md` before publication claims are updated.
