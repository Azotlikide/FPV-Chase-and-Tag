# Interface settings page — technical specification

## Sources

- [`SettingsWindow.xaml`](../../../src/FPVChaseAndTag.App/SettingsWindow.xaml)
- [`SettingsWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/SettingsWindow.xaml.cs)
- [`AppearanceService.cs`](../../../src/FPVChaseAndTag.App/Services/AppearanceService.cs)
- [`OverlayDisplayService.cs`](../../../src/FPVChaseAndTag.App/Services/OverlayDisplayService.cs)
- [`OverlayLayoutStore.cs`](../../../src/FPVChaseAndTag.App/Services/OverlayLayoutStore.cs)
- [`MainViewModel.Overlay.cs`](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.Overlay.cs)
- [Overlay shell](../overlay-shell/technical.md)
- [Overlay edit mode](../overlay-edit-mode/technical.md)
- [Shared technical foundation](../shared/technical-foundation.md)

## Layout

The page is vertically scrollable. Scale and display use two-column
label/ComboBox rows. Reduce motion uses the shared 36 × 20 DIP switch. One HUD
card contains the session-only Show/Hide action, the primary Edit HUD action,
the current `n of 7 elements visible` summary and concise explanatory copy.
Per-widget controls live only in the detached HUD Editor.

## Scale and display contracts

| Setting | Default | Accepted values |
|---|---:|---|
| Interface scale | 100% | 80, 90, 100, 110, 125, 150 |
| Overlay display ID | Automatic/empty | Bounded valid `\\.\DISPLAY…` identifier, max 64 chars, allowed letters/digits/`\\ . - _` |
| Reduce motion | False | Boolean |

Scale applies immediately to registered windows from their DIP baselines. Monitor DPI still multiplies physical pixels. If the chosen display disappears or its identifier fails validation, selection falls back safely rather than placing the overlay off-screen.

## Widget registry

The controlled IDs are `leaderboard`, `personal-timer`, `local-role`, `players`,
`direction-indicator`, `final-result`, and `start-countdown`. Each stores
visibility, normalized anchor position, scale, opacity, and widget-specific
options where applicable. The editor can reset one widget, one scene, or the
complete HUD to `OverlayWidgetRegistry` defaults.

## Visibility and edit actions

Show/Hide toggles the overlay service without changing match data. Edit opens
the single detached HUD Editor and hides Settings until editing ends. The
full-size target overlay becomes a neutral, nonactivating placement canvas.
Apply persists the current draft and establishes a new baseline; Done applies
and closes; Cancel or the caption close action restores the last successfully
applied baseline. Commands expose dynamic labels so current state is
understandable.

## Persistence, validation, and failure

General interface preferences use bounded `LocalSettings`; layout uses the separately bounded/normalized overlay layout store. Positions are clamped to [0,1], unknown widget IDs/options are rejected or defaulted, and malformed files cannot create unbounded UI. Display enumeration failure leaves a fallback option. A write failure is non-fatal and must not corrupt the previous valid layout.

## Accessibility and reduced motion

Scale must not be treated as text zoom only: hit targets, window dimensions, caption heights, and geometry scale together. Reduced motion disables/transforms gear movement, selector sliding, pending pulsing, overlay celebration/rematch rotation, and other nonessential storyboards while retaining checks, selection, countdown content, and progress meaning. High contrast replaces semantic brushes as defined globally.

## Verification checklist

- Exercise all six scale choices at 100–400% monitor DPI and constrained work areas.
- Enumerate one/multiple/removed displays and malformed persisted display IDs.
- Toggle and reset all seven widgets independently; then reset each scene and
  the complete HUD.
- Enter Edit, move widgets, Apply, continue editing, Cancel, re-enter, Done,
  and restart.
- Verify reduced motion on every documented animation.
- Corrupt/oversize layout data and confirm defaults without off-screen controls.
- Confirm presentation changes never alter match authority or results.
