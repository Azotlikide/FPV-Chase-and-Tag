# Tooltips and context menus — technical specification

## Sources

- [`Theme.xaml`](../../../src/FPVChaseAndTag.App/Resources/Theme.xaml)
- [`OverlayHudWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/OverlayHudWindow.xaml.cs)
- [`TelemetryWindow.xaml`](../../../src/FPVChaseAndTag.App/TelemetryWindow.xaml)
- [`ApplicationUpdateWindow.xaml`](../../../src/FPVChaseAndTag.App/ApplicationUpdateWindow.xaml)
- [`ParticipantListView.xaml`](../../../src/FPVChaseAndTag.App/Views/ParticipantListView.xaml)
- [Shared technical foundation](../shared/technical-foundation.md)

## Tooltip geometry and timing

The product tooltip style caps outer width at 360 DIP and text at 336 DIP. Text is 12 DIP with 17-DIP line height and wrapping. Surface padding is `10,7`; palette/radius/border follow the raised overlay/theme tooltip resource. `ToolTipService.ShowDuration` is 15,000 ms where shared style applies. Placement follows WPF/Windows pointer and screen-edge rules.

Tooltips commonly bind to the same safe text as a trimmed TextBlock (map, release title/summary) or to localized action/latency explanations. The visual line may be ellipsized while tooltip exposes the complete already-bounded safe value.

## HUD editor option presentation

The overlay has no context menu or per-card toolbar. The detached HUD Editor
keeps boolean options as labelled toggles and exclusive choices as persistent
segmented controls. Reset actions stay in a dedicated accordion. Changes
update the bounded session draft immediately; Apply/Done/Cancel govern
persistence. Normalization rejects invalid enums and prevents an empty
leaderboard.

## Content, accessibility, and privacy

Every icon-only tool has a localized automation name and, where useful, a
matching tooltip. Segmented controls expose their selected item and a labelled
relationship. Do not use tooltip-only instructions for essential actions;
labels/status must retain the core meaning. Bounded text must be sanitized
before binding—tooltip is not permission to reveal hidden raw values.

## Verification checklist

- A missing resource or absent safe value should suppress/fallback, not display a binding path.
- Verify tooltip width, padding, line height, 15-second duration, screen clamp, high contrast, and long localization.
- Verify every HUD option, exclusive group, reset, Apply/Done/Cancel, and
  keyboard navigation without opening a menu.
- Audit all tooltip/menu strings for secrets, IDs, paths, raw exceptions, and stale state.
