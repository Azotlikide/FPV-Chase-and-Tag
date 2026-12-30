# ADR 0004 — GameNetworkingSockets as the primary network candidate

- Status: accepted for direct IP; assisted Internet blocked by package capabilities
- Date: 20 October 2026

## Context

FPV Chase & Tag requires two distinct flows: reliable control/state and perishable recent positions. The participant host remains authoritative. The transport must encrypt, authenticate the identity expected by the invitation, expose honest diagnostics, and later allow ICE to be studied without claiming access to Steam services.

## Decision

The repository keeps one candidate player transport stack: GameNetworkingSockets through `GameNetworkingSockets.Net` 0.3.1 and `GameNetworkingSockets.Net.Certificates` 0.3.1. Versions and NuGet content hashes are recorded in `src/FPVChaseAndTag.Networking/packages.lock.json`.

The transport creates an ephemeral Ed25519 authority for each invitation and distinct certificates bound to the host and client identities. The client enforces `IPAllowWithoutAuth=0`, `IPLocalHostAllowWithoutAuth=0`, and encryption. The host requires the certified identity and authenticated flag before `AcceptConnection`, then verifies encryption in `Connected`. Control and telemetry use reliable and unreliable/perishable modes respectively.

Using the open-source library does not grant access to Steam lobbies, friends, signaling, or relays. Valve-hosted P2P APIs require configuration and, depending on the service, a separate SDK or agreement; none of those services are claimed here.

## Functional test and gate

The first two-process GNS test closed with `5003`. Diagnostics reproduced the error in the binding's official test application: `StatusInfo` is packed to 4 bytes while the Valve Windows ABI uses 8 bytes. The handle remained readable, but the state became `None`, so the server never called `AcceptConnection`. A raw callback adapter locally corrects this offset and rejects every unknown ABI size.

The test harness now uses GNS directly. Gates 1 and 2 below are satisfied; gate 3 is satisfied only for two processes on one PC through its LAN interface:

1. reproducible encrypted and authenticated success over loopback;
2. negative and positive certificate and identity verification;
3. a two-PC LAN test with consent and no silent firewall rule;
4. RTT, loss, reordering, reconnection, and host-disconnection measurements.

## Consequences

- Milestone 4 has a reproducible encrypted and authenticated direct transport.
- The one-PC LAN test proves neither two-PC operation nor Internet operation.
- Native package 0.3.1 is built with `ENABLE_ICE=OFF`, and the binding does not expose custom signaling; `GnsTransportCapabilities` therefore prevents any Internet or relay claim.
- No public endpoint, STUN service, signaling service, relay, UPnP mapping, or firewall rule is configured at this stage.
- The Internet step requires a reproducible ICE build and signaling binding, not a second unfinished transport stack.

Milestone 5 update: the repository now contains the custom-signaling adapter and a local ICE/WSS proof. The NuGet DLL still lacks ICE, and the decision not to advertise Internet or relay support by default remains unchanged.

## References

- <https://github.com/ValveSoftware/GameNetworkingSockets>
- <https://github.com/ValveSoftware/GameNetworkingSockets/blob/master/README_P2P.md>
- <https://github.com/vrimar/GameNetworkingSockets.Net>
