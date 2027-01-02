# Create invitation controls — technical specification

## Sources of truth

- [`MainWindow.xaml`](../../../src/FPVChaseAndTag.App/MainWindow.xaml)
- [`MainViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.cs)
- [`MainViewModel.GroupSession.cs`](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.GroupSession.cs)
- [`PrivateMatchInvitationCode.cs`](../../../src/FPVChaseAndTag.Integration/PrivateMatchInvitationCode.cs)
- [Clipboard feedback specification](../clipboard-feedback/technical.md)
- [Shared technical foundation](../shared/technical-foundation.md)

## Visibility and ownership

Before creating or renewing the hosted room, check the [system runtime](../network-runtime/technical.md). A cancelled prompt must leave the existing invitation intact.

The Create invitation grid is visible only when `IsCreateMode=true`. The Join grid occupies the same parent row when false. The host view model owns the authoritative displayed invitation string and slot selection.

## Geometry

The parent invitation row is 96 DIP high with margins `0,14,0,24`, leaving a 58-DIP control height.

| Column | Width | Content |
|---:|---:|---|
| 0 | Auto | `Invite code` label, 16-DIP semibold muted style |
| 1 | 18 DIP | Gap |
| 2 | Remainder | 58-DIP-high invitation surface |
| 3 | 14 DIP | Gap |
| 4 | 96 DIP | Copy button |

Inside the invitation surface:

- outer fill `SurfaceRaisedBrush`, 12-DIP radius, no stroke;
- leading Refresh hit region 58 DIP wide and the full 58-DIP height;
- Refresh glyph is Segoe Fluent Icons `E72C` through `EmbeddedPasteButtonStyle`;
- code text uses 16-DIP semibold text, 14-DIP horizontal margins, centered vertically, and `CharacterEllipsis`;
- the full code remains in the bound value even if the visible string is trimmed.

## Invitation bounds and display

- Product invitation prefix: `FPVCT-`.
- Current format marker `-MATCH8.`.
- Visible fingerprint portion: 8 characters.
- Maximum accepted/generated code length: 12,000 characters.
- Placeholder/unavailable value: em dash (`—`).
- The field does not wrap; long text is trimmed visually.

The deterministic preview may use short fictional values such as `7K4M-2Q9D`; these are explicitly not real invitation evidence.

## Copy enablement and action

Copy is allowed only when:

1. the displayed value is not `—`; and
2. either no group slot model exists or the selected group invitation slot is vacant.

On success, `Clipboard.SetText(InvitationCode)` receives the untrimmed bound string, the neutral check feedback starts, and status changes to the localized invitation-copied message. Clipboard `ExternalException` and thread-state failures are caught and mapped to a safe `Clipboard unavailable` status; no secret value is included in the error.

## Refresh action

- Refresh is a deliberate secondary action, not an automatic animation.
- It can replace an existing room/invitation and invalidates the old shareable material according to session logic.
- The command is enabled only while a Create invitation may be created or renewed and the view model is not in a conflicting busy state.
- A host may reuse a valid existing host session when returning to Create; refresh remains the explicit replacement path.

## Colors and states

| State | Field | Copy action |
|---|---|---|
| Available | Raised neutral surface, primary text | Neutral gray `ActionSurfaceBrush` |
| Unavailable (`—`) | Same neutral field | Command disabled; shared opacity 0.40 |
| Copy confirmed | Same field | Same neutral surface; check replaces label for about 1 second |
| Clipboard failure | Same layout | No check; safe footer status changes |

The Create field must never inherit the Join invalid red surface. Blue and green are not used for ordinary Copy/Refresh feedback.

## Security and privacy

- Invitation content is hostile input even when locally generated; parsing and serialization remain bounded.
- Do not log, include in public screenshots, or expose invitation secrets in reports.
- The displayed code can contain signaling/authentication material; the fingerprint-like visible prefix does not make the whole code public.
- Copy is user-triggered and writes only to the local Windows clipboard.

## Verification checklist

- Measure 58-DIP field/action height, 58-DIP leading action, 96-DIP Copy width, and 14-DIP inter-control gap.
- Verify long code display trims but clipboard receives the complete bound value.
- Verify `—` disables Copy.
- Verify a consumed group slot cannot be copied again.
- Verify Refresh is neutral and replaces only after explicit activation.
- Verify Create never shows the Join danger surface after mode switching.
- Verify successful Copy changes only the content to a check and leaves the gray surface unchanged.
- Verify clipboard failure exposes no invitation text.

No deterministic preview of this row validates a real signaling room, Internet path, or participant connection.
