# Overlay local role pill — technical specification

## Sources

- [`OverlayHudWindow.xaml`](../../../src/FPVChaseAndTag.App/OverlayHudWindow.xaml)
- [`OverlayHudViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/OverlayHudViewModel.cs)
- [`OverlayLayoutStore.cs`](../../../src/FPVChaseAndTag.App/Services/OverlayLayoutStore.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

## Geometry

The 168 × 64 DIP panel has 8-DIP corners and a 64-DIP icon field with a
28-DIP symbol. The 25-DIP bold role name sits above the 14-DIP caption
**Your role**. **Captured** replaces that caption for an Infection Hunter
who started the round as an Evader. **Paused** takes priority. Icon-only
mode uses 64 × 64 DIP and retains the full role in the accessible name.

## State mapping

| Role | Icon | Icon and text |
|---|---|---|
| Evader | `EvaderWingGeometry` | `FlightEvader` / `#087FF5` |
| Hunter | `HunterTargetGeometry` | `FlightHunter` / `#FF5263` |

A data trigger switches the geometry and fill of one path. Role text is localized. When local participant state is missing, the overlay clears the role.

## Lifecycle and trust

The pill derives from the local player's authoritative match snapshot. It updates in place on role transition without animation that could temporarily display two states. Visibility and position persist; role does not. Signaling cannot override authoritative host rules by merely supplying a color/string.

## Verification checklist

- Automation/help text must expose the localized role, not only color/icon.
- Check the 64-DIP icon field, 28-DIP symbol and full 168-DIP width.
- Verify both roles, rapid transitions, missing local state, localization growth, high contrast, and reduced motion.
- Verify a single role symbol and the corresponding label when enabled.
- Confirm hiding/moving the pill does not change the actual role.
