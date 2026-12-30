# Telemetry setup and authorization — overview

## Purpose

The Telemetry setup view explains exactly what the optional local telemetry component does before any installation is authorized. It is shown when the component is absent or needs an explicit setup decision.

## What it explains

The page states that telemetry is read-only, remains local to the companion's integration path, and can be removed. A status card reports the detected installation state and version. At the bottom, `Quit` leaves without changing the game, while the primary authorization action gives explicit consent to the audited install workflow.

During an operation, a concise status and optional 0–100% progress bar appear. The game must be closed, installation/removal is manifest-driven, and setup must preserve third-party mods and unrelated game files.

## Safety boundary

Opening this window does nothing to the game. Installation requires the local player's consent. The current test procedure covers a pinned UE4SS installation for solo telemetry on the audited build. The [distribution and play scope](../../decisions/0008-real-two-player-integration-boundary.md#distribution-and-play) is recorded separately. Shared-lobby compatibility remains unverified.
