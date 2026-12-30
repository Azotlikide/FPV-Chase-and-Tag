# FPV Chase & Tag UI system

This document is the visual source of truth for the Windows application. UI changes must reuse resources from `Resources/Theme.xaml` instead of copying a color, radius, size or interaction state into a view.

For the complete component inventory, plain-language behavior, source-backed dimensions, state matrices, limits, and verification checklists, see the [UI element reference](ui-elements/README.md).

## Principles

- Restrained hierarchy: blue marks the Create/Join selection and host identity, green marks a positive action or Ready state, and red is reserved for errors.
- A standalone surface uses a 12 px outer radius. Nested surfaces use 8 px.
- Controls with the same role share the same hover, pressed and disabled behavior.
- Fixed lobby and setup windows intentionally suppress decorative mouse-focus
  outlines. The detached HUD Editor is keyboard-operable: Tab traverses its
  controls, arrows adjust a focused slider or move the selected HUD element,
  and each editor component exposes a visible focus state without changing
  layout.
  Escape, Alt+Space and native Alt+F4 remain available.
- Literal colors are forbidden outside the semantic palette at the beginning of `Theme.xaml`.
- Margins and gaps use the 4 px spacing scale. A different value requires a documented visual reason.

## Semantic palette

| Use | Resource | Value |
|---|---|---:|
| Window background | `WindowColor` | `#111214` |
| Section surface | `SurfaceColor` | `#17181B` |
| Field / raised surface | `SurfaceRaisedColor` | `#1D1F24` |
| Neutral action | `ActionSurfaceColor` | `#27292F` |
| Neutral hover | `SurfaceHoverColor` | `#30333A` |
| Neutral selection | `SelectedSurfaceColor` | `#263448` |
| Border | `BorderColor` | `#353840` |
| Interactive border | `InteractiveBorderColor` | `#4A4E59` |
| Keyboard focus | `FocusColor` | `#7A8292` |
| Primary text | `TextColor` | `#F4F5F7` |
| Secondary text | `MutedColor` | `#A8AEBD` |
| Faint text | `FaintColor` | `#686E7C` |
| Selection/host accent | `AccentColor` | `#087FF5` |
| Positive state | `SuccessColor` | `#00CF65` |
| Error | `DangerColor` | `#FF6470` |

Each color exposes a `SolidColorBrush` with the same name ending in `Brush`. Blue must not be used for ordinary actions such as Copy, Paste, Refresh, Join or Restart.

## Spacing and geometry

The shared scale is `Space2`, `Space4`, `Space8`, `Space12`, `Space16`, `Space20`, `Space24`, `Space32` and `Space40`. The shell uses `ShellPadding`; a section uses `SectionPadding`; fields and actions use `FieldPadding` and `ControlPadding` respectively.

- `ButtonCornerRadius` / `ControlCornerRadius`: 12 px.
- `InnerCornerRadius`: 8 px.
- Standard square action: 52 × 52 px with `SquareIconButtonStyle`.
- Fixed main window: 760 × 780 logical pixels.
- The player list is inset symmetrically by 28 px; each row is 64 px, its centered content region is 63 px, and separators exist only between two rows.
- Section dividers keep exactly 24 px from their edge to the visible edge of adjacent content above and below. The test-only UI preview harness measures all six gaps after layout and rejects any value outside tolerance; that harness is not compiled into the primary application.
- Every player uses the same centered 44 × 44 px slot; the avatar or fallback is 36 px. The host uses a 2.5 px blue ring and an 18 × 12 px vector crown centered at twelve o'clock, slightly overlapping the ring, with no side decoration and no clipping.
- Rounded interactive controls use one solid 12-DIP-radius surface, with no stroke, outer silhouette, outline inset or top/bottom cap. Hover, pressed, focus and disabled states change fill or opacity only. The window frame, section dividers and avatar ring remain non-interactive structural elements.
- The Match settings row owns 158 DIP and the Players viewport 262 DIP, so 46-DIP setting controls are no longer clipped by their parent row while the window remains 760 × 780.

## Typography

| Role | Resource |
|---|---|
| Product title | `HeroFontSize` |
| Section title | `SectionTitleFontSize`, `SectionTitleStyle` |
| Action / value | `ActionFontSize` |
| Body | `BodyFontSize` |
| Field label | `LabelFontSize`, `FieldLabelStyle` |
| Caption | `CaptionFontSize`, `CaptionStyle` |

`DisplayFontFamily` is reserved for titles; `TextFontFamily` is used elsewhere. `You` and `Waiting for a player…` are secondary italic text.

## Reusable components

- `BaseButtonStyle`: the single template for radius, fill, focus, hover, pressed and disabled states, with `BorderThickness=0`.
- `QuietButtonStyle` / `SecondaryActionButtonStyle`: ordinary gray actions.
- `PrimaryButtonStyle`: blue only for an exceptional primary action; do not use it in the invitation row.
- `SuccessButtonStyle` and `ReadyToggleButtonStyle`: positive actions and Ready state.
- `SquareIconButtonStyle`: Restart, Settings and other standalone square actions.
- `HostStepButtonStyle`: embedded minus/plus buttons with a rounded hover surface contained inside the field.
- `NumericStepperSurfaceStyle`: the shared solid surface for all three numeric settings.
- `InvitationSurfaceStyle`: the shared solid surface for the invitation field; its embedded action shares the exact field height.
- `EmbeddedPasteButtonStyle`: neutral action embedded in the invitation field.
- `ControlFocusVisualStyle`: intentionally suppresses WPF's decorative focus
  adorner. Fixed lobby controls do not opt into Tab traversal; the HUD Editor
  does and implements visible focus states inside its component templates.

Numeric controls are composed as `minus | value + unit | plus`. The editable value width follows a hidden WPF measuring element, so the complete `value + unit` group recenters as one unit after every change (`1.5 m`, `2 s`, `60 min`). The unit is never editable.

The chaser selector aligns every player at the left edge without an empty icon gutter. `Random` is always the final option and is the only entry reserving a 22 px gutter for its three-dimensional vector die.

## States and quality gate

Every change must check at least: normal, hover, pressed, mouse focus, disabled, long English copy and 100/125/150/175/200/250/300/400% DPI. A hover fill must never escape its parent radius, and no interactive control may reintroduce a persistent outline. Development preview tooling may expose bounds without changing data; the primary application has no layout-inspector entry point.

Internal screenshot generation uses isolated fictional participants and deterministic state. It is unavailable in release packages, performs no networking or telemetry collection, and never constitutes evidence of a real connection or game stream.

## Overlay components

- [ADR 0065](decisions/0065-responsive-flight-hud.md) defines the responsive
  factory arrangement. At 100% scale, timer and role share a 420-DIP span
  with a 12-DIP gap. The 420-DIP direction strip follows 12 DIP below.
  The two lists start 16 DIP inside the top corners. The countdown and final
  result use the center. Manually placed widgets retain proportional anchors.
- Live panels have solid `#070B11` backgrounds and 8-DIP corners. Headers
  and icon fields use `#1C293A`. Primary text uses `#F4F5F7` and secondary
  text uses `#B9C8D7`. The blue wing (`#087FF5`) and red target (`#FF5263`)
  distinguish Evader and Hunter. High contrast follows Windows system colors.
- The 340-DIP leaderboard and 224-DIP player list share a 32-DIP header,
  40-DIP rows and score order. The local leaderboard row has a 2-DIP inset
  outline. The player list labels each role and uses a role symbol for a
  missing portrait. Avatars-only mode uses 44-DIP rows with 36-DIP portraits.
- The 240 × 64 DIP timer and 168 × 64 DIP role panel each reserve 64 DIP
  for the icon. The timer identifies total, attempt or Infection round.
  The role caption shows Your role, Captured or Paused. Icon-only mode
  reduces the role panel to a 64-DIP square.
- The heading dot stays above the contacts. A cluster shows the count at
  the nearest bearing. The visible track grows from 48 to 64 DIP when
  Show distance is enabled. Overlapping labels favor nearer contacts.
- The 640-DIP result panel centers readiness before each right-aligned time.
  Three 52-DIP actions share the footer with 12-DIP gaps. Match details is
  disabled, Rematch controls local readiness and Back to lobby shows the
  return progress clipped to its rounded surface. Infection intermissions
  substitute one noninteractive progress strip.
- The 264 × 168 DIP countdown uses three amber lamps, a 350 ms dark
  interval and a green GO! signal. Reduce animations keeps each step.
  The victory animation runs for up to eight seconds in the top 158 DIP
  of the result panel. Reduced motion leaves a still trophy and laurels.
- HUD editing uses a detached 360 × 720 DIP window, with a 320 × 600 DIP
  minimum, three persistent scene tabs and a fixed element list. The selected
  display remains the full-size layout canvas; no editing toolbar or context
  menu is drawn over a HUD card. One noninteractive 1-DIP `BorderBrush`
  rectangle frames the complete editor with a 10-DIP radius; its title has no
  separate outline. Title, body and footer share `WindowBrush`, with no
  internal footer separator. Undo and Redo stay fixed at 36 DIP; Cancel, Apply
  and Done use three equal columns across the remaining footer width.
- The editor owns visibility, scale, opacity and content options. Exclusive
  enum choices remain visible as segmented single-choice controls. Display,
  Content and Reset accordions are independent; only Reset all requires a
  themed inline confirmation.
- The target canvas reuses the real widget bodies with one deterministic set
  of eight fictional pilots. Vector avatars, names, roles, ranks, scores,
  times, readiness, distances, result content and countdown values make every
  element understandable without consuming live state. The editor labels the
  values as fictional; its isolated presentation model never enters match,
  telemetry, network or persistence state. A selected hidden element is shown
  at 30 percent opacity with one blue outline; other hidden elements remain
  absent.
- Whole-card dragging and keyboard movement keep each rendered widget within a
  12-DIP safe margin. Edges and centers snap within 8 DIP, Alt temporarily
  disables snapping, and guides exist only while moving. A requested 50–150
  percent scale remains persisted even if the effective render scale must be
  reduced to fit a smaller canvas.
- Empty edit-canvas pixels remain click-through and the overlay remains
  nonactivating. The selected widget alone rises above its scene z-order during
  editing. Overlap is allowed and reported as a nonblocking warning.
- Apply atomically persists the draft and establishes a new cancel baseline;
  Done applies then closes; Cancel and the close button restore the last
  successful Apply. Undo/redo is bounded to 100 states, and one drag or slider
  gesture produces one history entry.
