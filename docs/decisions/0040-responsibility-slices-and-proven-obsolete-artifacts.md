# ADR 0040: responsibility slices and proven obsolete artifacts

## Status

Accepted.

## Decision

The authoritative `ChaseAndTagEngine` remains one sealed type but is implemented
as responsibility-focused partial files for state, transitions, telemetry,
capture, scoring, rematch and snapshot projection. The split is mechanical: the
same private state and public contract remain authoritative on the host, while
architecture tests bound each slice so it cannot silently grow back into one
monolith.

Executable test projects keep only registration and their common runner in
`Program.cs`. Test bodies, support code and fixtures live in feature-named
`Program.*.cs` partials. This preserves the existing deterministic console-test
contract while making ownership and failures easier to locate.

Repository artifacts are deleted only when their lack of production and test
consumers is demonstrated. The excluded legacy `OverlayWindow`,
`OverlayViewModel` and `LayoutInspectorOverlay` sources were replaced by the
compiled `OverlayHudWindow` and `OverlayHudViewModel`, so the old files and their
stale project exclusions are removed. `FixedWindowRateLimiter` had no product
caller and is retained only as a deterministic fixture in the networking testing
assembly.

Production signaling limiters remain because the signaling host and room
registry call them. Likewise, `UiPreviewRenderer`, `LoopbackTestTransport` and
`SimulatedTelemetryProvider` remain outside primary product compilation because
dedicated test assemblies still consume them. Being excluded from a product
project is not, by itself, evidence that an artifact is obsolete.
