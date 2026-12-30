# General settings page — technical specification

## Sources

- [`SettingsWindow.xaml`](../../../src/FPVChaseAndTag.App/SettingsWindow.xaml)
- [`SettingsWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/SettingsWindow.xaml.cs)
- [`LocalSettings.cs`](../../../src/FPVChaseAndTag.App/Services/LocalSettings.cs)
- [`MainViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.cs)
- [`TrayIconService.cs`](../../../src/FPVChaseAndTag.App/Services/TrayIconService.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

## Layout and controls

The page uses the shared section title, explanatory captions, `SettingsCardStyle`, `SettingsToggleStyle`, and ComboBox geometry. Toggle rows retain a 44-DIP-or-larger interaction height; their switches are 36 × 20 DIP with a 14-DIP knob inset 3 DIP. Descriptions wrap within the page column rather than widening the window.

## Preference contract

| Preference | Type | Default | Accepted values |
|---|---|---:|---|
| `MinimizeToSystemTray` | Boolean | False | True/False |
| `RememberLastSessionMode` | Boolean | True | True/False |
| `LastSessionMode` | String | `join` | `create`; all other input normalizes to `join` |
| `RematchAutoReturnSeconds` | Integer | 10 | UI choices 5, 10, 15, 20, 25, 30; persisted input clamped 5–30 |

The last-mode value changes when the main selector changes only if remember-mode behavior permits it. Disabling remembrance does not need to erase the stored historical value; startup behavior must still choose the safe Join default.

## Tray behavior

When tray minimization is enabled and the main window enters `Minimized`, `TrayIconService` hides it and shows the notification icon. Double-click/Open restores and activates it; Exit performs the application exit path. Disabling the preference leaves normal Windows minimization behavior and no persistent tray icon. The Settings window itself does not independently become the tray owner.

## Automatic-return behavior

The selected number is bound two-way to `MainViewModel.RematchAutoReturnSeconds` and saved locally. It controls the final-result Back-to-lobby progress duration, not match duration. Values outside 5–30 are normalized; UI exposes discrete five-second increments only. Reduced motion does not remove the countdown's functional progress.

## Persistence and errors

Handlers save via normalized atomic `LocalSettings`. IOException/authorization failure is non-fatal. No personal data is stored by these preferences. Legacy/malformed settings receive defaults according to the shared shell persistence contract.

## Verification checklist

- Toggle tray behavior on/off and test minimize, Open, double-click, and Exit.
- Test remembered Create, remembered Join, and remembrance disabled across restart.
- Select each of the six auto-return choices and verify final-result progress duration.
- Load below-minimum, above-maximum, and nonstandard persisted values.
- Verify immediate changes do not require a Save button and a failed write does not crash.
