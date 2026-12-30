# Match settings row — technical specification

## Sources

- [`MatchSettingsView.xaml`](../../../src/FPVChaseAndTag.App/Views/MatchSettingsView.xaml)
- [`MatchSettingsView.xaml.cs`](../../../src/FPVChaseAndTag.App/Views/MatchSettingsView.xaml.cs)
- [`MainViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.cs)
- [`MainViewModel.GroupSession.cs`](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.GroupSession.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

## Parent allocation and grid

The main window gives the section 158 DIP, with 24-DIP top and bottom margins. The title/header row is 34 DIP; controls begin after a 4-DIP gap. The content grid is:

| Column | Width | Content |
|---:|---:|---|
| 0 | 220 DIP | Starting Hunter selector |
| 1 | 16 DIP | Gap |
| 2 | Remainder share | Capture distance |
| 3 | 16 DIP | Gap |
| 4 | Remainder share | Capture cooldown |
| 5 | 16 DIP | Gap |
| 6 | Remainder share | Match duration |

The numeric controls are 46 DIP high and divide internally into 36-DIP decrement, flexible value, and 36-DIP increment columns. The participant selector uses the shared 46-DIP ComboBox geometry. The random option includes a 22 × 22 DIP die visual with a 9-DIP text gap.

## Numeric contracts

| Setting | Default | Minimum | Maximum | Step | Display unit |
|---|---:|---:|---:|---:|---|
| Capture distance | 1.5 | 0.25 | 25 | 0.25 | metres |
| Capture cooldown | 2 | 0 | 30 | 1 | seconds |
| Match duration | 5 | 1 | 60 | 1 | minutes |

All incoming values must be finite and normalized to the product step/range before presentation. Decrement is disabled at minimum and increment at maximum. Repeated clicks cannot wrap around.

## Starting Hunter selector

Options contain the currently eligible participants in stable session order plus `Random` as the final option. Selection is represented by a stable participant identifier, not display-name equality. Participant removal, host migration policy, or capacity changes must safely reconcile an invalid selection. `Random` is an explicit sentinel; presentation must not manufacture a participant result.

## Editability matrix

Editing requires all of the following: Create mode, local host authority, rules not locked, match not active, and no conflicting busy transition. Guests and Join mode retain read-only visibility. Authoritative session updates may update displayed values even when local controls are disabled.

## Colors, typography, and input

Controls inherit `ActionSurfaceBrush`, 12-DIP radii, shared text/muted typography, hover/pressed opacities, and 0.40 disabled opacity. Plus/minus targets remain 36 × 46 DIP. Mouse activates steppers and ComboBox items; standard ComboBox keyboard navigation remains available. Automation names must include setting name, current value, and unit.

## Validation and trust

Rule messages are hostile network input. Non-finite, out-of-range, unauthorized, stale, or incoherent changes are rejected by authoritative host/session logic. UI disablement is not the security boundary. The participant host remains authoritative and signaling must not carry trajectories or scores.

## Verification checklist

- Measure all seven grid columns and 46-DIP control height.
- Test every default, minimum, maximum, and one step on either side of a boundary.
- Test fractional distance formatting under supported cultures.
- Verify `Random` stays last and duplicate display names do not confuse identity.
- Verify host/Create/unlocked combinations and every read-only combination.
- Verify authoritative remote values update without enabling guest editing.
- Verify malformed values cannot display `NaN`, infinity, or an overflowing number.

Preview manipulation proves only UI state handling, not authoritative multiplayer rule synchronization.
