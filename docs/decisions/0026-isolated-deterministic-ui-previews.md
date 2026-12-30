# ADR 0026: Isolate deterministic UI previews from live machine state

- Status: accepted
- Date: 2026-10-30

## Context

Release packaging compares screenshots produced by the packaged executable and the byte-identical local publish output. Interactive windows correctly react to persisted preferences, monitor DPI, placement callbacks, local installation state, running processes and live telemetry. Those inputs are not deterministic publication evidence and asynchronous changes can occur between otherwise equivalent captures.

`TelemetryWindow` exposed this race in hosted run `41126659456`: one process captured before its asynchronous status refresh completed and the other captured afterward.

## Decision

Windows rendered for publication evidence must have an explicit preview mode whenever their normal state depends on mutable machine data or asynchronous callbacks. In that mode they must:

- use fixed, non-sensitive preview data;
- avoid live file, process, network and profile inspection;
- avoid timers and interactive DPI, placement or persisted-scale subscriptions;
- apply their complete visual state synchronously before capture.

Normal interactive construction remains the only path that loads live state. Visual comparison thresholds remain strict; preview isolation must remove nondeterminism rather than conceal it.

## Consequences

Package evidence is reproducible and cannot accidentally include local telemetry, installation status, profile data or timing-dependent text. New previewable windows with mutable inputs require a deterministic preview boundary and a structural or behavioral regression test.
