# ADR 0039: Measured coverage and bounded adversarial quality gates

## Status

Accepted on 4 November 2026.

The repository and its Git references do not contain literal definitions for the historical identifiers `QA-14`, `QA-15`, or `QA-16`. This decision therefore records the approved scopes without inventing missing audit wording:

- measured coverage with calibrated thresholds for critical code;
- deterministic hostile-input property tests;
- bounded in-process resilience testing that does not open a network listener.

## Decision

The official Microsoft `dotnet-coverage` local tool is pinned to version `18.12.0`. The Windows source-quality workflow collects one inspectable Cobertura report from the Core, Telemetry, Networking, Integration, Signaling, Updates, and adversarial console suites. Networking runs with `--without-local-listeners`.

The gate enforces line and branch floors for all six critical production assemblies and stronger class-level floors for:

- `TelemetryFrameCodec`;
- `ProtocolCodec`;
- `AssistedInvitation`;
- `BoundedInbox<T>`;
- `PrivateMatchInvitationCode`;
- `SignalingRoomRegistry`.

The thresholds in `config/critical-coverage-thresholds.json` are below the measured baseline by a deliberate margin. They detect material regressions without pretending that an arbitrary percentage proves correctness. A policy test prevents silently lowering those floors.

The adversarial suite uses a repository-owned xorshift generator with fixed seeds. It runs 4,096 hostile cases per parser family, 512 valid codec properties, every single-byte telemetry-frame mutation, 100,000 bounded-inbox operations, and 64 signaling registry lifecycle cycles. Every loop has a fixed upper bound and the aggregate test runner retains its process timeout and kill path.

The signaling soak is entirely in memory. It exercises bounded queues, backpressure, retry, disconnect, authenticated reconnect, routing, monotonic expiry, and cleanup. It does not create a socket, open a port, start a service, or claim Internet, relay, NAT, or two-machine validation.

## Consequences and limits

- Coverage is measured on deterministic managed suites, not on the WPF UI, native GameNetworkingSockets runtime, installer, real game, or real network paths.
- `SignalingWebSocketHandler` is exercised by separate process integration tests but is not assigned a class-level measured threshold here because a new socket listener would violate the scope of this gate. Its uncovered async transport paths remain visible in the Cobertura artifact.
- Generated cases are reproducible regression inputs, not an unbounded fuzzer and not a security proof.
- Sixty-four registry cycles and 100,000 queue operations are a bounded resilience check, not a long-duration production soak.
- A release still requires the separately consented physical and network validation gates documented elsewhere.
