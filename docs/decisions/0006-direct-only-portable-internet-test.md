# ADR 0006 — Portable direct-only Internet network test

Date: 20 October 2026. Status: accepted for milestone 5 testing.

## Decision

Ship a separate self-contained Windows x64 test application, `FPVChaseAndTag-NetworkTest.exe`, that does not use Uncrashed or UE4SS. It remains outside the primary application package and is permanently labelled `SIMULATION / DEMO` and test-only. It uses the locked local GameNetworkingSockets build with `ENABLE_ICE=ON`, explicit bounded STUN configuration, custom WSS rendezvous signaling, ephemeral certificate-bound peer identities and authenticated GNS encryption.

Signaling carries only opaque GNS rendezvous messages. The actual reliable/unreliable probes, timing exchange and simulated capture event use GNS peer traffic. Direct private and public ICE candidates are allowed; TURN/relay is deliberately absent. A NAT combination that cannot establish a direct path must fail with a specific no-TURN result.

The automatic scenario measures reliable and unreliable exchanges, seven four-timestamp monotonic-clock samples, RTT/jitter/loss, deterministic high-speed capture and role exchange, then destroys the old native instance and reconnects with a fresh expiring room and certificates. This sequential lifecycle is required because the current native binding permits only one initialized GNS instance per process.

Reports redact full addresses, peer identities, invitation secrets, user names and personal paths. Invitations remain temporary bearer secrets and must be shared privately. The unsigned ZIP includes a complete hash manifest and a locked native DLL hash.

## Consequences

- Restrictive NAT can fail without fallback; this is intentional and must not be called an Internet P2P pass.
- A public HTTPS/WSS deployment remains an external prerequisite. The current implementation uses the approved Cloudflare Workers `workers.dev` endpoint and requires neither a paid domain nor a server firewall rule.
- The test reveals peer network addresses to the two participants and cannot prevent DDoS.
- Local process evidence validates packaging and protocol behavior, not two-PC Internet traversal.
- The two redacted Internet reports were reviewed on 20 October 2026. That gate is satisfied; milestone 6 is tracked separately in ADR 0008 and is now ready for a free, private, non-commercial two-solo-session run, while real two-game validation remains pending.
