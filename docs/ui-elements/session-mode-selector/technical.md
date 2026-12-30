# Create/Join mode selector — technical specification

## Sources of truth

- [`MainWindow.xaml`](../../../src/FPVChaseAndTag.App/MainWindow.xaml)
- [`MainWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/MainWindow.xaml.cs)
- [`MainViewModel.cs`](../../../src/FPVChaseAndTag.App/ViewModels/MainViewModel.cs)
- [`LocalSettings.cs`](../../../src/FPVChaseAndTag.App/Services/LocalSettings.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

## Geometry

- Parent row: 58 DIP high and 680 DIP wide at the authored main-window size.
- Track: full row, `SurfaceRaisedBrush`, 11-DIP X/Y radius.
- Columns: two equal star columns; each is 340 DIP at nominal width.
- Selection rectangle: exactly half of the measured track width and the full measured track height.
- Selection radius: 11 DIP; fill `AccentBrush`.
- Radio controls: transparent surface, centered content, 19-DIP semibold display font.
- The selection rectangle is non-hit-testable and translated horizontally; the two radio controls own input.

The indicator width and height are recalculated from `SessionModeSurface.ActualWidth/2` and `ActualHeight` on size changes, so interface scaling preserves equal halves.

## State and persistence

| Condition | Selected mode |
|---|---|
| Default persisted settings | Join (`LastSessionMode="join"`). |
| `RememberLastSessionMode=true` and last value exactly `create` | Create. |
| Remember disabled or invalid normalized value | Join. |
| Test/non-persistent constructor fallback | Create can be forced for deterministic preview use only. |

Persisted values normalize to `create` or `join`. Changing mode saves the current value only when the remember preference is active.

`IsJoinMode` is always the logical negation of `IsCreateMode`; no third or indeterminate state exists.

## Motion

| Parameter | Value |
|---|---:|
| Property | Selection `TranslateTransform.X` |
| Create target | 0 DIP |
| Join target | half of actual track width |
| Duration | 170 ms |
| Easing | Quadratic ease-out |
| Reduced motion | Existing animation removed; target set synchronously |

The indicator is initialized directly on size change, which prevents an opening animation from an unmeasured zero width.

## Workflow side effects

- Create and Join commands are asynchronous because changing workflow can preserve, reuse, or prepare session resources.
- Returning to Create can reuse an existing host session and invitation rather than destroying/recreating it automatically.
- Switching to Join clears Create-only presentation but does not apply Join input validation to the Create surface.
- The selector is presentation and workflow control; it does not carry trajectories, scores, or telemetry.

## Colors and interaction

- Unselected text: `MutedBrush`.
- Selected and hovered text: `OnAccentBrush`.
- Track: `SurfaceRaisedBrush`.
- Selected half: `AccentBrush`.
- No stroke or focus outline is drawn.
- Each half uses a hand cursor and a radio-button group named `SessionMode`.

## Accessibility and input

The labels are visible text content of radio buttons. Product windows disable Tab traversal, so pointer selection is the supported primary path. Programmatic command state and `IsChecked` remain synchronized one-way from the view model.

## Edge cases

- If actual width is zero during initialization, the handler waits for a loaded/measured state.
- The selected rectangle width is clamped to zero or greater.
- Rapid selection changes begin from the currently rendered transform; reduced motion cancels animation first.
- Long localized labels have no explicit trimming; the current English labels are intentionally short.

## Verification checklist

- Verify two exactly equal hit regions at every supported scale.
- Verify the blue indicator is exactly one-half of the measured track.
- Verify Create target is X=0 and Join target is X=track/2.
- Verify 170-ms ease-out motion and immediate reduced-motion transition.
- Verify mode persistence enabled/disabled and invalid persisted-value normalization.
- Verify invalid Join text does not leave the Create invitation surface red after switching.
- Verify switching mode alone does not claim a successful room or connection.
