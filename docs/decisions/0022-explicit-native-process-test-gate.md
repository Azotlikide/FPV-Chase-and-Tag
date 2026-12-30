# ADR 0022 — Explicit bounded gate for native process tests

- Status: accepted
- Date: 27 October 2026

## Context

The native networking, GNS security, and private-LAN-interface scenarios launch real Windows processes against the pinned x64 GameNetworkingSockets build. That build is a generated artifact under `artifacts/research/`: it is intentionally absent from Git and from a clean checkout. The aggregate therefore failed in GitHub Actions before reaching deterministic suites that do not depend on this fixture.

Automatically skipping when the DLL is absent would be misleading: a green result could then be read as native transport validation. Copying an unpinned DLL or the non-ICE NuGet variant would instead weaken the security evidence and reproduce the failure described by ADR 0016.

## Decision

`tools/test.ps1` runs the loopback networking and certificate-rejection scenarios when the pinned fixture is available, but the private-interface listener requires the explicit `-IncludePrivateLanTest` switch because Windows may display a firewall-consent prompt. The aggregate fails explicitly when the pinned native fixture is missing. `-SkipNativeProcessTests` omits all three native process scenarios, prints an unambiguous `SKIP` line, and cannot be combined with `-IncludeNativeIce` or `-IncludePrivateLanTest`.

Clean-checkout CI requests that exclusion explicitly. Its success therefore does not count as native process transport validation. The isolated release workflow applies the stronger rule: it first builds the native runtime from pinned revisions, then invokes `tools/test.ps1 -IncludePrivateLanTest`. Deterministic managed and signaling-service process checks remain active in both lanes.

## Consequences

- Developers who have the fixture run the two loopback-safe native scenarios with the default command; a private-interface listener is never opened without the explicit switch.
- An environment without the fixture fails instead of silently skipping.
- GitHub CI remains useful for suites reproducible from tracked files alone, with the limitation visible in the step name and logs.
- A release cannot use `-SkipNativeProcessTests`: its pinned runtime must be built and all three scenarios must be requested explicitly on the isolated runner.
- Earlier local evidence remains bounded to its machine and date; it does not become retroactive CI evidence.
