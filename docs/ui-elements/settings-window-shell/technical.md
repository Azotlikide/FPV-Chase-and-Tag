# Settings window shell and navigation — technical specification

## Sources

- [`SettingsWindow.xaml`](../../../src/FPVChaseAndTag.App/SettingsWindow.xaml)
- [`SettingsWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/SettingsWindow.xaml.cs)
- [`AppearanceService.cs`](../../../src/FPVChaseAndTag.App/Services/AppearanceService.cs)
- [`LocalSettings.cs`](../../../src/FPVChaseAndTag.App/Services/LocalSettings.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

## Window contract

| Property | Authored value |
|---|---:|
| Width × height | 920 × 680 DIP |
| Resize mode | `NoResize` |
| Window style | `None` |
| Transparency | Enabled for rounded custom frame |
| Startup location | Center owner |
| Caption height | 32 DIP × effective scale |
| Frame radius/stroke | 10 DIP / 1 DIP |

`AppearanceService` scales from the 920 × 680 DIP baseline and keeps the window within the selected monitor work area with the shared 16-DIP safety inset. Physical pixels depend on both application scale and monitor DPI.

## Shell geometry

The content grid uses margin `26,8,26,26`. Its main columns are 196 DIP navigation, 28 DIP gap, a 1-DIP vertical divider, and the remaining page area. The title/caption region is outside the page scroll viewers. Each navigation button is 46 DIP high, uses an 11-DIP surface radius, and has a 7-DIP vertical gap.

Navigation order is fixed:

1. General
2. Game rules
3. Interface
4. Audio
5. Telemetry
6. Updates
7. Diagnostics & privacy

Selected navigation uses `SelectedSurfaceBrush`; unselected navigation uses `ActionSurfaceBrush`. The selected page alone is visible. Page scrollbars are vertical and do not change rail geometry.

## Lifecycle and persistence

The window receives the shared `MainViewModel` and service dependencies from the main window. On load it reads normalized `LocalSettings`, current telemetry/update state, overlay layout, available displays, sound catalogs, and diagnostic reports. Most preference handlers save immediately through atomic bounded persistence.

The settings document is limited to 64 KiB and JSON depth 16. Invalid JSON/root/content is quarantined where possible and defaults are used. Unsupported enum-like strings, ranges, display IDs, versions, sound IDs, and array counts are normalized before controls are populated. Write denial must not prevent the application from running.

## Input and accessibility

The title region supports window drag; the top-right Close target follows the same custom-caption convention as the main window. Navigation buttons expose localized names and selected state. Standard controls retain their WPF keyboard semantics, while global appearance policy removes lingering decorative keyboard focus. Every page must remain usable at 80–150% app scale and high contrast.

## Failure boundaries

- A page load failure must not reveal personal paths or raw secrets.
- A missing monitor/sound/update state falls back to a safe current/default option.
- Closing Settings must not stop an unrelated session operation.
- Preview mode suppresses side effects and uses deterministic values; it is not a product entry point.

## Verification checklist

- Measure 920 × 680 DIP baseline, frame, content margins, 196/28/1-DIP shell columns, and 46/7-DIP navigation rhythm.
- Open every page and confirm only one is visible and selected styling follows it.
- Confirm long pages scroll without moving navigation or caption controls.
- Exercise all application scales and a constrained monitor work area.
- Corrupt/oversize a test settings file and verify bounded fallback/quarantine behavior.
- Verify close, owner centering, dragging, high contrast, and localized navigation strings.
