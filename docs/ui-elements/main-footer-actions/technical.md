# Main footer and primary actions — technical specification

## Sources

- [`MainWindow.xaml`](../../../src/FPVChaseAndTag.App/MainWindow.xaml)
- [`MainViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.cs)
- [`MainViewModel.GameControl.cs`](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.GameControl.cs)
- [`MainViewModel.GroupSession.cs`](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.GroupSession.cs)
- [Connection status](../connection-status/technical.md)
- [Shared technical foundation](../shared/technical-foundation.md)

## Geometry

The footer begins with a 24-DIP top margin in the final main-window row. Its horizontal grid is:

| Column | Width | Owner |
|---:|---:|---|
| 0 | Remainder | Status/guidance, capped at 245 DIP |
| 1 | 190 DIP | Game-process controls |
| 2 | 12 DIP | Gap |
| 3 | 166 DIP | Primary room/match action |

All principal controls are 52 DIP high. Launch consumes the full 190-DIP game-control group. When running, Restart is 52 DIP wide, followed by a 10-DIP internal gap and Stop in the remainder. The main action is fixed at 166 × 52 DIP, so label transitions do not move adjacent content.

## State-to-label contract

| Match/local state | Primary label | Typical command state |
|---|---|---|
| Not locally ready | `Ready` | Enabled only when prerequisites hold |
| Ready guest | `Not ready` | Allows withdrawing readiness |
| Ready host / startable room | `Start match` | Enabled only when authoritative start conditions hold |
| Countdown, Running, or Paused | `Stop match` | Host/authority policy applies |
| Finished guest | `Waiting for host` | Disabled |
| Finished host | `Preparing rematch` | Busy/disabled while transition is prepared |

`CanUseGameControls`, command `CanExecute`, room authority, participant readiness, telemetry/game availability, and busy flags jointly determine enablement. Visual state is never the authority boundary.

## Game-process controls

The displayed group reflects locally observed/managed process state. Launch, Restart, and Stop are mutually arranged so only the relevant configuration is visible. Commands must handle missing executables, access denial, an already-exited process, cancellation, and launch failures without raw exception text or destructive fallback. They must not modify the game, install UE4SS, or alter flight physics merely because a button is shown.

## Appearance and motion

The principal action inherits the shared primary treatment; destructive Stop semantics use the existing danger/quiet style selected in XAML. Hover, press, disabled opacity, focus, high-contrast, and application scaling come from the shared foundation. The footer itself has no layout animation. Busy transitions change content/state in place.

## Input and accessibility

Buttons expose localized automation names equal to their current action. Disabled waiting states must remain readable by assistive technology. The status element is separate so changing guidance does not rename the action. Repeated clicks while a command is executing must not schedule duplicate process/session operations.

## Failure and privacy

Errors are categorized into safe localized status copy. Personal executable paths, invitation data, Steam identifiers, user names, full IP addresses, and raw process diagnostics are not placed in the footer. Async completions must be generation/cancellation aware so stale actions cannot overwrite newer state.

## Verification checklist

- Measure 190/12/166-DIP fixed columns and every 52-DIP height.
- Capture Launch-only and Restart+Stop configurations.
- Exercise every state/label row and every command-disabled reason.
- Verify very long localization trims/fits without moving columns.
- Verify double activation cannot duplicate an operation.
- Verify process errors remain safe and the app remains responsive.
- Verify transitions to/from Finished align with final-result overlay state.

Deterministic button states are presentation evidence only; real game/process/network claims require recorded evidence in `docs/test-results.md`.
