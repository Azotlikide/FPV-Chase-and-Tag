# Update result notification — technical specification

## Sources

- [`ApplicationUpdateResultWindow.xaml`](../../../src/FPVChaseAndTag.App/ApplicationUpdateResultWindow.xaml)
- [`ApplicationUpdateResultWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/ApplicationUpdateResultWindow.xaml.cs)
- [`PortableUpdateResultStore.cs`](../../../src/FPVChaseAndTag.Updates/PortableUpdateResultStore.cs)
- [`Theme.xaml`](../../../src/FPVChaseAndTag.App/Resources/Theme.xaml)
- [Shared technical foundation](../shared/technical-foundation.md)

## Dynamic sizing formula

The XAML design baseline is 368 × 176 DIP, but code measures localized title/message and computes a compact final size.

Constants: outer margin 20 DIP per edge, icon 64 DIP, icon/text gap 16 DIP, text width clamped 120–440 DIP, text/content minimum height 80 DIP, row gap 12 DIP, action row 44 DIP, and a 1-DIP rounding guard where required.

- `window width = 40 + 64 + 16 + measured text width`, therefore nominal 240–560 DIP.
- `window height = 40 + max(80, measured text stack height) + 12 + 44`, therefore minimum 176 DIP and larger only for wrapped localized copy.

The content grid margin is exactly 20 DIP on all sides. Columns are 64 DIP, 16 DIP, dynamic text width. Rows are content (minimum 80), 12-DIP gap, and 44-DIP action. Close button is 120 × 44 DIP, right-aligned in the text column. The caption Close control remains top-right independently of content width.

## Icon geometry and typography

The badge is 64 × 64 DIP, radius 32. Success uses `SuccessBrush` and a 46 × 35 DIP filled SVG-derived check geometry. Relaunch information uses `AccentBrush` and an 8 × 38 DIP information-mark geometry with no enclosing white ring or italic font glyph. Failure uses `DangerBrush` and a 36 × 36 DIP filled cross geometry. All symbols use `OnAccentBrush`.

Title uses display font, 24-DIP bold, wrapping. Message uses 14 DIP, 20-DIP line height, wrapping, with a 4-DIP top gap and polite live semantics.

## Result mapping

| Persisted result | Badge | Title/message rule |
|---|---|---|
| Installed/relaunched outcome | Green check | `Update completed`; installed version in one concise sentence |
| Installed but relaunch failed | Blue information mark | Clear relaunch-required/failure wording; no false install failure |
| Installation failed | Red cross | Concise failure statement; no raw reason/details panel |

Only one icon is visible. No application mark, `Application updates` header block, installed-version header, release notes, `What's new`, or technical details are allowed.

## Input validation and lifecycle

Portable result documents are capped at 4,096 bytes; reason codes at 64 characters; version/state/time are validated and the result is atomically consumed/claimed. Reparse points, malformed JSON, stale/invalid results, or unexpected paths are rejected. Technical reason codes may go to safe logs but are not printed in the popup.

Both Close controls close the non-taskbar window. The content button is default; caption drag is available in the top 32 DIP. Sizing occurs after text measure and before final placement, then `AppearanceService` applies scale/work-area constraints.

## Verification checklist

- Render all three outcomes with shortest and longest supported localized text.
- Measure 20-DIP margins on all four sides, icon/text gap, action gap, and right-aligned Close.
- Confirm width contracts to the longest text line and never exceeds 560 DIP before scale.
- Compare check/info/cross geometry and verify the info mark has no circle or text-font artifact.
- Confirm no `What's new`, version header, app logo, or details block exists.
- Feed malformed/oversized/reparse/stale result documents and verify no popup fabrication.
- Confirm real successful-update claims are backed by `docs/test-results.md`.
