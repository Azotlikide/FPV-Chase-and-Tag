# Join invitation controls — technical specification

## Scope and sources

For an eligible request the [system runtime check](../network-runtime/technical.md) precedes registration of an invitation attempt. Cancelling returns before the input is cleared.

This specification covers the Join-mode invitation field, embedded paste action, validation presentation, Join command, and pending indicator. Shared clipboard timing is specified separately.

- [`MainWindow.xaml`](../../../src/FPVChaseAndTag.App/MainWindow.xaml)
- [`MainWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/MainWindow.xaml.cs)
- [`MainViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.cs)
- [`MainViewModel.GroupSession.cs`](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.GroupSession.cs)
- [`PrivateMatchInvitationCode.cs`](../../../src/FPVChaseAndTag.Integration/PrivateMatchInvitationCode.cs)
- [Clipboard feedback](../clipboard-feedback/technical.md)
- [Shared technical foundation](../shared/technical-foundation.md)

## Ownership and visibility

The grid is visible exactly when `IsJoinMode=true` and shares the same parent row as Create controls. `MainViewModel` owns `JoinInvitationCode`, validation, command availability, status text, and the asynchronous join lifecycle. The UI never treats field appearance as network authority.

## Geometry and typography

The parent row is 96 DIP high with `0,14,0,24` margins, leaving 58 DIP of control height.

| Column | Width | Contract |
|---:|---:|---|
| 0 | Auto | 16-DIP semibold muted `Invite code` label |
| 1 | 18 DIP | Label/field gap |
| 2 | Remainder | One-line input surface, 58 DIP high |
| 3 | 14 DIP | Field/action gap |
| 4 | 96 DIP | Join action |

The input surface uses a 12-DIP radius. Its leading clipboard region is 58 × 58 DIP; the Fluent glyph is `E77F` at 20 DIP and the confirmation glyph is `E73E`. Text is 16-DIP semibold, vertically centered, single-line, and visually ellipsized. The text box limit is 32,768 characters as a defensive UI ceiling; invitation parsing imposes the stricter 12,000-character product limit.

## Validation contract

| Input | Presentation | Join eligibility |
|---|---|---|
| Empty | Neutral raised surface | False |
| Valid, bounded invitation | Neutral raised surface | Subject to connection/busy state |
| Non-empty malformed input | `DangerSurfaceBrush` with danger semantics | False |
| More than 12,000 invitation characters | Invalid | False |
| Surrounding whitespace | Rejected rather than silently normalized | False |
| Unsupported version/marker | Invalid | False |

The invitation parser requires the `FPVCT-` family and the current `-MATCH8.` format marker. Parsing is bounded, errors are non-fatal, and secrets stay out of logs and diagnostic exports.

## Paste behavior

Activation reads Windows clipboard text, truncates the read to the text-box defensive maximum, assigns it to the field, and reruns validation. `ExternalException`, thread-state, and unavailable-clipboard failures map to safe status copy. Successful reading triggers the shared one-second neutral check state. The check confirms only that text was read from the clipboard, not that the invitation or connection succeeded.

## Join and pending behavior

Join requires valid local syntax and an available command. During the asynchronous request, the 96 × 58 DIP action keeps its geometry and displays three 7-DIP dots separated by 5 DIP. Dot opacity cycles from 0.28 to 1 over 450 ms, auto-reverses, and begins at offsets 0, 150, and 300 ms. Reduced motion removes the cycle and uses a static 0.58 opacity.

Connection success, rejection, cancellation, timeout, stale invitation, and remote failure are owned by session logic and summarized in the status element. Repeated activation while pending must not start overlapping requests.

## Colors, input, and accessibility

- Normal field: `SurfaceRaisedBrush`; normal text: `TextBrush`.
- Invalid field: `DangerSurfaceBrush` and the shared danger palette.
- Join uses the shared primary accent treatment when enabled.
- Paste remains a neutral embedded action; confirmation does not turn green.
- The field supports ordinary text editing and clipboard keyboard shortcuts. The application-wide pointer-first focus policy still applies to surrounding buttons.
- Automation names must distinguish Paste from Join and expose invalid/disabled state through standard WPF peers.

## Verification checklist

- Measure the 58-DIP field/action height, 58-DIP paste hit target, 96-DIP Join width, and fixed gaps.
- Exercise empty, shortest valid, 12,000-character boundary, oversized, whitespace, wrong-version, and arbitrary malformed inputs.
- Confirm visual trimming never changes the underlying value.
- Confirm malformed Create content never inherits the Join error state after mode switching.
- Confirm pending dots preserve button size and become static with reduced motion.
- Confirm paste success shows only the neutral check for about one second.
- Confirm failures expose no invitation secret and no unbounded exception text.

Deterministic preview states validate presentation only, not signaling, Internet reachability, or a real multiplayer connection.
