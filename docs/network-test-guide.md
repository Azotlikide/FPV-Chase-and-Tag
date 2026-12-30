# Two-PC Internet test record

> **SIMULATION / DEMO** — Historical, standalone network harness, 20 October 2026. The harness used synthetic traffic and ran outside the primary package. No game, telemetry module or multiplayer lobby was involved.

For the current app, use [companion invitations](ui.md#create-or-join-a-companion-room) and [troubleshooting](../SUPPORT.md#troubleshooting). The old harness required an organizer credential. [ADR 0027](decisions/0027-bounded-public-room-creation.md) superseded that setup. Never request a server key from a player or put one in the desktop app.

## Tested artifact

| Field | Historical value |
| --- | --- |
| Package | `FPVChaseAndTag-NetworkTest-win-x64.zip` |
| Version | `0.5.0-preview.3` |
| SHA-256 | `0229E1715740CCED06255B91C9BA9FD8CD347608152EA1DE97BDA9633F2360C2` |
| Scope | Unsigned, self-contained Windows x64 harness on two PCs and two networks |

## How to interpret the reports

The host and guest returned separate redacted reports for the same version and service. The review checked the following observations together.

- Both reports showed `passed`, authenticated peer identity and encrypted GameNetworkingSockets traffic. Both the initial connection and reconnect reported `DirectInternet`.
- Reliable and unreliable exchanges, round-trip measurements, jitter, loss and seven clock samples were present. The synthetic capture and role exchange completed.
- `turnRelayConfigured` was `false`. Cloudflare carried connection negotiation only. The tested pair established a direct path.

A `DirectLan` result, two processes on one PC or a working HTTPS endpoint cannot establish this result. A direct ICE timeout or failure without TURN is a failed connection. It gives no reason to disable a firewall or forward a port.

The observation covers only that preview and network pair. No broader NAT, current client, physical installation or gameplay claim follows. See the [transport investigation](internet-p2p-preparation.md) and [public validation record](validation.md).
