# Copy and paste confirmation feedback — technical specification

## Sources and ownership

- [`MainWindow.xaml`](../../../src/FPVChaseAndTag.App/MainWindow.xaml)
- [`MainWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/MainWindow.xaml.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

The code-behind owns two independent transient flags for Copy and Paste. A shared UI timer polls at 100-ms intervals and clears each flag once its monotonic deadline is reached. The intended visible duration is 1,000 ms; polling means the realized duration can extend by at most one timer interval under normal dispatcher scheduling.

## Visual contract

| Surface | Resting content | Confirmed content | Host geometry |
|---|---|---|---|
| Copy button | `Copy` text | Fluent check `E73E` | 96 × 58 DIP |
| Embedded Paste button | Fluent clipboard `E77F` | Fluent check `E73E` | 58 × 58 DIP |

The button or embedded region retains its existing `ActionSurfaceBrush`/neutral surface, radius, border, opacity, and dimensions. The glyph uses `TextBrush`; it does not acquire `SuccessBrush`. No decorative strokes or pseudo-rays are drawn around it.

## State machine

1. At rest, confirmation is false and normal content is visible.
2. A successful clipboard call sets that action's confirmation flag and deadline.
3. The normal content collapses and the check becomes visible without changing layout.
4. The timer clears the flag at or after the deadline and stops when neither action is pending.
5. A second success before expiry replaces the deadline, effectively restarting the interval.
6. A failure never enters the confirmed state.

There is no transform, opacity storyboard, color interpolation, particle effect, or size animation. Reduced-motion preference therefore produces the same content swap; the state itself remains useful feedback.

## Error and privacy behavior

Clipboard exceptions are caught by the owning action. The status line receives localized, non-secret failure copy. Invitation payloads are not logged. Paste reads are defensively bounded before they reach parsing. A confirmation check is not persisted and is reset when the window closes.

## Verification checklist

- The stable hit target prevents pointer displacement during feedback.
- Automation meaning must remain the action (`Copy invitation` or `Paste invitation`), not an unlabeled check.
- Verify surface pixels before, during, and after confirmation are the same neutral gray.
- Verify duration at dispatcher idle and under load; allow the 100-ms polling granularity.
- Verify simultaneous Copy and Paste deadlines remain independent.
- Verify no decorative ray elements, green background, bounce, or fade exist.
- Verify clipboard failure produces no check and no secret-bearing text.

This feedback proves only a local clipboard API outcome.
