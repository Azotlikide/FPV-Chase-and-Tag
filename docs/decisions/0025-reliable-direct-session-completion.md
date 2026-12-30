# 0025 — Prove reliable direct-session completion before teardown

Date: 30 October 2026

## Status

Accepted.

## Context

The native direct-process validation client sent its final authoritative-state acknowledgement and immediately disposed GameNetworkingSockets. `SendMessageToConnection` accepted the reliable message, but the direct transport did not flush it and the native library could be deinitialized before the service thread delivered it. This produced an intermittent hosted failure even though repeated fast local runs usually passed.

## Decision

- Direct host and client transports flush every successful reliable send, matching the assisted transport.
- Direct connection metrics expose both queued reliable bytes and sent-but-unacknowledged reliable bytes.
- The process harness uses an explicit completion round trip: after validating the final state acknowledgement, the host sends a reliable bounded `GoodbyeMessage`; the host remains alive until its reliable backlog is drained, and the client reports success only after receiving that exact completion message.
- Native process tests validate host and client output independently, check available exit codes, and expose only bounded path- and invitation-safe failure details.
- The test is not retried and its deadline is not extended to hide the race.

## Consequences

Reliable control sends perform one explicit flush, favoring deterministic low-latency delivery over batching. The completion proof belongs only to the permanently labelled network test harness; it does not create a product simulation or change the application protocol. The one-PC LAN-interface test still does not establish two-PC or Internet behavior.
