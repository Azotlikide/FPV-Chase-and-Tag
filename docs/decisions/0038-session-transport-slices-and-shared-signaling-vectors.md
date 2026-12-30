# ADR 0038: responsibility slices and shared signaling vectors

## Status

Accepted.

## Context

Private-match orchestration, assisted networking, custom signaling and direct
transport each accumulated several unrelated responsibilities in one source
file. That made security review difficult: a lifecycle change appeared beside
clock synchronization, packet reception, native callbacks and diagnostics.
The .NET and Cloudflare signaling implementations also had independent tests,
so a wire-format boundary could drift while each implementation remained
internally consistent.

## Decision

Keep the existing public types and behavior, but divide their implementation
into narrow source slices:

- private-match host session: handshake, clock mapping, runtime loop,
  transmission, telemetry and lifecycle;
- private-match client session: runtime loop and transmission;
- assisted peer: signaling, reception, transmission, diagnostics and lifecycle;
- custom signaling bridge: signaling, reception, transmission, diagnostics,
  native interop and lifecycle;
- direct transport: separate host, client, native-library gate, diagnostic
  classifier and shared contracts.

Partial classes are used where state must remain shared without changing the
public API or timing behavior. Architecture policy tests require the slices,
cap each at 600 lines and reject reintroduction of the removed monolithic
`PrivateMatchSessions.cs` and `DirectTransport.cs` files.

The .NET and Cloudflare signaling tests consume the same checked-in
`tests/fixtures/signaling-v1-compatibility.json`. It pins the exact outbound and
inbound JSON bytes, access-token width, decoded/envelope limits, JavaScript-safe
maximum sequence and UTF-8 identity boundary. Both implementations remain in
use: Cloudflare is the primary deployment and ASP.NET Core is the secondary
self-hosting reference, so neither implementation is removed.

## Consequences

This is a mechanical source-boundary change, not a protocol or runtime-state
redesign. Partial classes still share private state at compile time. The host
and client `RunAsync` state machines remain intentionally cohesive and are the
largest slices; converting them to independently scheduled components would
change ordering and requires separate end-to-end evidence. Future protocol
changes must update the shared vector and both consumers in the same change.
