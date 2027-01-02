# Overlay player identity list — technical specification

## Sources

- [`OverlayHudWindow.xaml`](../../../src/FPVChaseAndTag.App/OverlayHudWindow.xaml)
- [`OverlayHudViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/OverlayHudViewModel.cs)
- [`OverlayPlayerViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/OverlayPlayerViewModel.cs)
- [`OverlayLayoutStore.cs`](../../../src/FPVChaseAndTag.App/Services/OverlayLayoutStore.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

## Geometry

The 224-DIP named panel has a 32-DIP header and 40-DIP rows. The first
56 DIP of each row hold a 30-DIP portrait or 22-DIP fallback symbol.
A 58-DIP column holds the role. Names and roles share the leaderboard's
16-DIP semibold style and baseline. Long names end in an ellipsis instead
of changing the font size or vertical position of a row.
Eight rows and the header occupy 352 DIP.

The 60-DIP compact panel hides the header and adds 10 DIP of horizontal
and 8 DIP of vertical padding. Each 44-DIP row centers a 36-DIP circular
avatar with a role ring and 3-DIP inset. The panel scales to fit.

## Ordering and content

Both modes follow the [leaderboard](../overlay-leaderboard/technical.md)
ordering, including its tie breaker. Duplicate names occupy separate rows.
Missing artwork falls back to the pilot's role symbol. Named rows retain
the role text even when a portrait loads.

## Options and persistence

The mode enum has exactly `AvatarsOnly` and `AvatarsAndNames` (default). Invalid persisted values normalize to default. Mode, position, and visibility persist; participants do not. New-session reset clears previous identities.

## Privacy and failure cases

Only presentation names/avatars are shown. Steam IDs, IP addresses, internal participant IDs, and invitation material are prohibited. Remote avatar bytes are bounded/decoded by the shared avatar policy; invalid data yields fallback. Duplicate names remain separate rows based on identity.

## Verification checklist

- Render 2,3,4,6,8 players in both 224- and 60-DIP modes.
- Test long/short/duplicate names, every role, local row, missing/rejected avatar.
- Verify that both named tables align at every row when scaled equally.
- Check compact 44-DIP rows, 40-DIP column and 36-DIP avatar.
- Compare both lists after score changes and ties.
- Verify max-height placement on a 640 × 360 target and normalization after display changes.
- Audit automation/visual output for prohibited identifiers.
