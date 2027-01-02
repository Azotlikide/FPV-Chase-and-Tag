# FPV Chase & Tag UI element reference

This directory is the component-level reference for every product-owned UI surface in the Windows application. It is intentionally split into two documents per element:

- `overview.md` explains the purpose, visible content, appearance conditions, and user-facing behavior without requiring implementation knowledge.
- `technical.md` records the implementation contract: source files, data, geometry, authored sizes, bounds, formatting, colors, typography, states, motion, input, accessibility, persistence, privacy, failure handling, and verification.

Repository convention requires documentation to remain in English. Values in these files describe the current implementation, not an aspirational mock-up.

## How to read dimensions

WPF values are authored in device-independent pixels (DIP), where 1 DIP is 1/96 inch. A number written as `52 DIP` is not guaranteed to occupy 52 physical monitor pixels. The conversion and work-area constraints are defined in [the shared technical foundation](shared/technical-foundation.md#units-dpi-and-application-scale).

## Evidence labels

| Label | Meaning |
|---|---|
| **Source-backed** | Directly derived from a cited XAML or C# implementation. |
| **Deterministic preview** | Rendered by the isolated `SIMULATION / DEMO` UI preview harness; it proves presentation only. |
| **Observed runtime** | May be claimed only when recorded in `docs/test-results.md`. |
| **Not validated** | No claim of real-game, multiplayer, Internet, installer, or updater success is made. |

The visual catalog under `artifacts/ui-display-report-20261107-final-v2/` is generated local evidence and may be regenerated with `tools/create-ui-display-report.ps1`. It is not evidence of a real Uncrashed session or real networking.

## Complete component catalog

### Main application window

| Element | Simple description | Technical specification |
|---|---|---|
| Main window shell and title bar | [Overview](main-window-shell/overview.md) | [Technical](main-window-shell/technical.md) |
| Settings shortcut and popup menu | [Overview](settings-menu/overview.md) | [Technical](settings-menu/technical.md) |
| Create/Join mode selector | [Overview](session-mode-selector/overview.md) | [Technical](session-mode-selector/technical.md) |
| Create invitation controls | [Overview](create-invitation/overview.md) | [Technical](create-invitation/technical.md) |
| Join invitation controls | [Overview](join-invitation/overview.md) | [Technical](join-invitation/technical.md) |
| Copy/Paste confirmation feedback | [Overview](clipboard-feedback/overview.md) | [Technical](clipboard-feedback/technical.md) |
| Connection and validation feedback | [Overview](connection-status/overview.md) | [Technical](connection-status/technical.md) |
| Participant roster | [Overview](participant-roster/overview.md) | [Technical](participant-roster/technical.md) |
| Participant row | [Overview](participant-row/overview.md) | [Technical](participant-row/technical.md) |
| Latency indicator | [Overview](latency-indicator/overview.md) | [Technical](latency-indicator/technical.md) |
| Match settings row | [Overview](match-settings/overview.md) | [Technical](match-settings/technical.md) |
| Main footer and primary actions | [Overview](main-footer-actions/overview.md) | [Technical](main-footer-actions/technical.md) |

### Settings window

| Element | Simple description | Technical specification |
|---|---|---|
| Settings shell and navigation | [Overview](settings-window-shell/overview.md) | [Technical](settings-window-shell/technical.md) |
| General settings page | [Overview](settings-general/overview.md) | [Technical](settings-general/technical.md) |
| Game rules settings page | [Overview](settings-game-rules/overview.md) | [Technical](settings-game-rules/technical.md) |
| Interface settings page | [Overview](settings-interface/overview.md) | [Technical](settings-interface/technical.md) |
| Audio settings page | [Overview](settings-audio/overview.md) | [Technical](settings-audio/technical.md) |
| Telemetry settings summary | [Overview](settings-telemetry/overview.md) | [Technical](settings-telemetry/technical.md) |
| Application updates settings page | [Overview](settings-application-updates/overview.md) | [Technical](settings-application-updates/technical.md) |
| Diagnostics and privacy page | [Overview](settings-diagnostics-privacy/overview.md) | [Technical](settings-diagnostics-privacy/technical.md) |

### Auxiliary product windows

| Element | Simple description | Technical specification |
|---|---|---|
| Windows component terms | [Overview](windows-components/overview.md) | [Technical](windows-components/technical.md) |
| Visual C++ for rooms | [Overview](network-runtime/overview.md) | [Technical](network-runtime/technical.md) |
| Telemetry setup and authorization | [Overview](telemetry-setup/overview.md) | [Technical](telemetry-setup/technical.md) |
| Telemetry management and live data | [Overview](telemetry-live-management/overview.md) | [Technical](telemetry-live-management/technical.md) |
| Help window | [Overview](help-window/overview.md) | [Technical](help-window/technical.md) |
| Update-available window | [Overview](application-update-available/overview.md) | [Technical](application-update-available/technical.md) |
| Update result notification | [Overview](application-update-result/overview.md) | [Technical](application-update-result/technical.md) |

### In-game overlay

| Element | Simple description | Technical specification |
|---|---|---|
| Overlay shell and visibility policy | [Overview](overlay-shell/overview.md) | [Technical](overlay-shell/technical.md) |
| Leaderboard | [Overview](overlay-leaderboard/overview.md) | [Technical](overlay-leaderboard/technical.md) |
| Personal timer | [Overview](overlay-personal-timer/overview.md) | [Technical](overlay-personal-timer/technical.md) |
| Local role pill | [Overview](overlay-role-pill/overview.md) | [Technical](overlay-role-pill/technical.md) |
| Player identity list | [Overview](overlay-player-list/overview.md) | [Technical](overlay-player-list/technical.md) |
| Relative direction bar | [Overview](overlay-direction-bar/overview.md) | [Technical](overlay-direction-bar/technical.md) |
| Match-start countdown | [Overview](overlay-countdown/overview.md) | [Technical](overlay-countdown/technical.md) |
| Final result panel | [Overview](overlay-final-result/overview.md) | [Technical](overlay-final-result/technical.md) |
| Victory celebration layer | [Overview](overlay-victory-celebration/overview.md) | [Technical](overlay-victory-celebration/technical.md) |
| Overlay edit mode | [Overview](overlay-edit-mode/overview.md) | [Technical](overlay-edit-mode/technical.md) |

### System-owned companion surfaces

| Element | Simple description | Technical specification |
|---|---|---|
| System tray icon and menu | [Overview](system-tray/overview.md) | [Technical](system-tray/technical.md) |
| Tooltips and context menus | [Overview](tooltips-and-context-menus/overview.md) | [Technical](tooltips-and-context-menus/technical.md) |
| Native confirmation/error dialogs | [Overview](native-dialogs/overview.md) | [Technical](native-dialogs/technical.md) |

## Coverage boundary

The catalog treats a UI element as a surface with an independent purpose, state model, layout contract, or visibility lifecycle. Atomic visuals are documented under their owning element:

- avatar, host crown, local marker, drone thumbnail, readiness/role label, and row divider are covered by **Participant row**;
- signal bars, numerical RTT, color thresholds, and accessible tooltip are covered by **Latency indicator**;
- result rows, outcome art, result actions, rematch state, and automatic-return progress are covered by **Final result panel**;
- the settings notification dot, gear animation, popup separator, and update action are covered by **Settings shortcut and popup menu**;
- shared button, toggle, text, card, palette, typography, DPI, high-contrast, and reduced-motion rules are defined once in the shared foundation and explicitly inherited by every technical file.

Operating-system chrome outside the custom product windows, the Windows taskbar itself, file pickers, and external GitHub/browser pages are not product-owned UI and are outside this catalog. Their launch points are still documented where relevant.

## Maintenance rule

Any UI behavior change must update both files for the affected component. A technical change is incomplete if it updates only a screenshot or only XAML. Follow [the documentation contract](shared/documentation-contract.md) and preserve source links, min/max values, state tables, and the verification matrix.
