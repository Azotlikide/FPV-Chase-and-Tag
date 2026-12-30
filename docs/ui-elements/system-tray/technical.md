# System tray icon and menu — technical specification

## Sources

- [`TrayIconService.cs`](../../../src/FPVChaseAndTag.App/Services/TrayIconService.cs)
- [`MainWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/MainWindow.xaml.cs)
- [`LocalSettings.cs`](../../../src/FPVChaseAndTag.App/Services/LocalSettings.cs)
- [General settings](../settings-general/technical.md)
- [Shared technical foundation](../shared/technical-foundation.md)

## Ownership and lifecycle

`TrayIconService` owns a Windows Forms `NotifyIcon`, application icon, context menu, and main-window callbacks. It is created for the application lifetime but becomes visible only when tray minimization is enabled and the main window is hidden. Disposal hides and disposes native resources exactly once.

| Trigger | Result |
|---|---|
| Main window minimized + preference true | Hide main window; show tray icon |
| Double click icon | Restore normal window state, show, activate, hide tray icon |
| `Open FPV Chase & Tag` | Same restore path |
| `Exit` | Invoke controlled application shutdown |
| Preference false / normal visible main window | Tray icon not persistently visible |

Restoration must account for a previously minimized state and bring the existing window forward; it must not create a duplicate main window.

## System-owned presentation

Menu text and icon asset are product-owned; notification-area slot size, rendered physical pixels, menu padding, font, corner radius, color, shadow, keyboard navigation, overflow chevron, and screen placement are Windows-owned and therefore have no stable WPF DIP contract. The documentation must not promise exact pixel/color parity with custom windows.

The two menu items are ordered Open then Exit, separated only if implemented by the native menu configuration. Product identity is `FPV Chase & Tag`; executable identity remains `FPVChaseAndTag.exe`.

## Accessibility and failures

Windows supplies notification-icon/menu accessibility. Labels must remain explicit and localized. Explorer restart, unavailable shell, icon creation failure, or disposed window must fail without crashing; normal taskbar/window access remains the fallback. Exit must follow cleanup paths rather than abruptly terminating managed state.

## Verification checklist

- Test preference on/off, minimize, restore by double-click/menu, repeated cycles, and Exit.
- Verify exactly one icon and one main window.
- Restart Explorer and test high-DPI/multi-monitor taskbars where practical.
- Verify icon/menu accessibility and localization under light/dark/high-contrast Windows themes.
- Confirm no tray action modifies the game, networking, or telemetry installation.
