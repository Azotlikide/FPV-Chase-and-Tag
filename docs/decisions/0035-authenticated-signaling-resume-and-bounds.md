# ADR 0035: authenticated signaling resume and hostile-input bounds

## Status

Accepted.

## Decision

Signaling credentials are **short-lived authenticated resume credentials**, not
one-shot tokens. Each credential is 32 random bytes, encoded as exactly 43
base64url characters, belongs to one room and peer, and expires with the room
(at most one hour). Only one WebSocket for that peer may be active at a time. A
resume must present the same bearer credential again; per-target sequence state
survives disconnects and Durable Object hibernation, so reconnecting cannot
reset replay protection.

One-shot tokens were rejected because a normal transient network loss would
make the invitation unusable without a second authenticated token-delivery
channel. The bearer remains a capability: anyone who obtains it can resume as
that peer after the legitimate socket disconnects. It therefore stays only in
the invitation, is never logged, and is zeroed from temporary decoded buffers.

Both implementations apply the following interoperable bounds:

- string GNS identities contain 1–31 UTF-8 bytes; generic identities contain
  2–64 hexadecimal characters;
- sequences are positive and at most `9,007,199,254,740,991`, the exact
  JavaScript-safe integer range;
- every complete inbound frame, including malformed frames, consumes the
  128-frames-per-10-seconds peer quota before JSON/base64 processing;
- signals contain at most 8,192 decoded bytes and envelopes at most 12,288
  UTF-8 bytes;
- the .NET peer queue holds 64 envelopes (at most 786,432 serialized bytes) and
  a send has a 10-second deadline;
- the Worker gives each socket at most 786,432 outbound bytes per 10-second
  window and closes a consumer that exceeds that budget.

Room creation is limited to six attempts per pseudonymous requester per minute.
The primary Worker also caps active rooms per requester and total persisted rate
events. Raw addresses are neither persisted nor logged.

## Operational health

`/healthz` is process liveness and does not touch storage. `/readyz` checks the
room directory/storage dependency and returns HTTP 503 when it is unavailable.
Room-creation responses, which contain bearer credentials, always carry
`Cache-Control: no-store`, `Pragma: no-cache`, `Referrer-Policy: no-referrer`
and `X-Content-Type-Options: nosniff`.
