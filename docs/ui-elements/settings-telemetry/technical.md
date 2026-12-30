# Telemetry settings summary — technical specification

## Sources

- [`SettingsWindow.xaml`](../../../src/FPVChaseAndTag.App/SettingsWindow.xaml)
- [`SettingsWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/SettingsWindow.xaml.cs)
- [`TelemetryWindow.xaml`](../../../src/FPVChaseAndTag.App/TelemetryWindow.xaml)
- [`TelemetryWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/TelemetryWindow.xaml.cs)
- [Telemetry setup](../telemetry-setup/technical.md)
- [Telemetry live management](../telemetry-live-management/technical.md)
- [Shared technical foundation](../shared/technical-foundation.md)

## Geometry

Below the section title, the summary card has an 18-DIP top and 14-DIP bottom margin. Its first row contains a flexible status stack and an Auto-width badge. Status is 18-DIP semibold; version/details use the shared caption style with a 5-DIP top margin. The badge uses `SelectedSurfaceBrush`, 12-DIP radius, `13,7` padding, and semibold muted text. The Open action spans both card columns, is left aligned, has minimum width 210 DIP, and starts 20 DIP below the summary.

## Data and states

The page reads a safe, localized summary from the main telemetry state. Exact setup detail remains owned by `TelemetryWindow`; this page must not duplicate complex install/live controls. Missing version uses bounded fallback copy. State refresh occurs when the page/window is loaded and after relevant telemetry operations.

## Interaction and safety

`OpenTelemetry` opens or activates the dedicated owned window. The action alone cannot install UE4SS, modify game files, or grant consent. Installation and removal require explicit consent, a manifest and a closed game. The test procedure covers the audited solo build. The [distribution and play scope](../../decisions/0008-real-two-player-integration-boundary.md#distribution-and-play) is separate from shared-lobby compatibility.

## Privacy and resilience

The summary must not display personal filesystem paths, telemetry packet payloads, player names, Steam IDs, or full IPs. Discovery failures map to state text. UI preview values are synthetic and permanently presentation-only.

## Verification checklist

- Exercise absent, setup-required, installed, running/live, stale/error, and version-unknown summaries.
- Verify badge, 18-DIP state text, 5-DIP detail gap, and 210-DIP action minimum.
- Confirm Open reuses/activates the correct telemetry window state.
- Confirm the summary performs no installation or removal side effect.
- Confirm no personal paths or raw diagnostics appear.
