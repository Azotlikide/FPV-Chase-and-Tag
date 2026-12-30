# ADR 0014 — Separate match completion, connection lifetime and room lease

Date: 25 October 2026

Status: accepted

## Context

Preview `0.6.0-preview.23` stopped both host and client loops as soon as the authoritative state became `Finished`. The client then deliberately sent `goodbye`, which looked like a network loss after a match. Separately, a signaling room has a thirty-minute lease. The service sends `room-expired`, but the WebSocket bridge's inbound model did not represent that message and could reduce it to a generic close. The host could therefore keep displaying a dead invitation without an explanation.

Existing detailed diagnostics record packets, clock samples, telemetry and capture decisions, but not connection lifecycle transitions. The two real traces received on 25 October show a healthy session lasting about 310.5 seconds followed by a deliberate client `goodbye`; they cannot attribute earlier disconnects that were not recorded.

## Decision

- Match completion and connection completion are separate events. Desktop session controls keep the connection open after `Finished`. Historical automated scenarios keep their finite behavior through an explicit option that defaults to off.
- The room lease is only a pre-connection rendezvous lease. Before secure establishment, `room-expired` is preserved as a bounded code and the application visibly renews the host invitation. Once the GNS peer is secure, rendezvous WebSocket closure does not tear down an established game connection.
- The UI displays the remaining host lease and an explicit renewal state. An expired or invalid Join code never becomes an error on the Create surface.
- A client that genuinely loses the connection returns to an explicit failure state. It does not silently reconnect using a potentially expired invitation; the player may join again with a fresh invitation.
- Diagnostic schema version 3 adds only bounded lifecycle transitions (`starting`, `waitingForPeer`, `secureConnected`, `matchFinishedConnectionRetained`, `remoteGoodbye`, `closed`, `failed`), a sanitized machine code and, when available, the numeric native end reason. It retains no arbitrary native text, invitation secret, address, identifier, name or path.

## Consequences

- A result screen or idle lobby no longer causes a programmed disconnect.
- An unused host invitation is renewed instead of silently remaining dead.
- Future exports can distinguish an intentional close, pre-connection expiry and an actual transport failure.
- The lack of a TURN relay is unchanged: some NAT combinations may still prevent direct connectivity. This change is not universal Internet-network validation.
- A real two-PC validation of the new lifecycle remains required before claiming it works in every game condition.
