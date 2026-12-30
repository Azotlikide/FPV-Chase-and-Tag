# Connection and validation feedback — technical specification

## Sources

- [`MainWindow.xaml`](../../../src/FPVChaseAndTag.App/MainWindow.xaml)
- [`MainViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.cs)
- [`MainViewModel.GroupSession.cs`](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.GroupSession.cs)
- [`MainViewModel.GameControl.cs`](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.GameControl.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

## Geometry and content

The status grid occupies the flexible first footer column and is capped at 245 DIP. Its icon column is 22 DIP; text consumes the remainder. Copy is 12-DIP semibold, single-line, vertically centered, and `CharacterEllipsis`. The element cannot push the fixed 190-DIP game-control group or 166-DIP primary action out of the 680-DIP main content width.

The bound model supplies text, icon visibility, glyph/shape, foreground, and overall visibility. Empty status collapses rather than reserving an extra message row. It is a transient summary, not a scrolling log.

## Semantic states

| Class | Intended content | Palette |
|---|---|---|
| Neutral guidance | Next prerequisite or harmless state | `MutedBrush` / `TextBrush` |
| In progress | Connecting, preparing, launching | Accent/primary semantics |
| Success | Completed local/session transition | `SuccessBrush` |
| Warning/error | Invalid, unavailable, rejected, timed out | `DangerBrush` |

Raw remote exception strings, invitation payloads, personal paths, full IP addresses, Steam identifiers, and user names must not be inserted. Remote/network input is normalized to localized bounded messages. Rapid changes replace the previous message; they do not queue unbounded notifications.

## Lifecycle and interaction

The element is read-only and non-interactive. Commands update it through `MainViewModel` property changes on the UI dispatcher. Mode switches, new operations, and later authoritative state may replace stale copy. Text trimming affects presentation only; accessible name/help text should expose the complete safe message where WPF automation permits.

## Boundary and failure cases

- Empty text: collapse icon and text container.
- Very long localization: one-line ellipsis within 245 DIP.
- Clipboard/session failure: safe localized category, never the secret input.
- Stale async completion: operation-generation/cancellation logic must prevent an obsolete result from overwriting the current state.
- Unknown state: neutral bounded fallback rather than fabricated success.
- Preview harness: fictional messages must be labelled presentation evidence only.

## Verification checklist

- Measure 245-DIP maximum and 22-DIP icon column at all supported scales.
- Test short, long, right-to-left/localized, empty, success, warning, and error copy.
- Confirm footer action widths never move when text changes.
- Confirm no private values or raw exception dumps appear.
- Confirm status replacement follows the latest operation and is dispatcher-safe.
- Confirm color alone is not the only signal: message wording and icon convey state.

No status string by itself validates real-game, relay, multiplayer, installer, or Internet behavior.
