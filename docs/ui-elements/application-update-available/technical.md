# Update-available window — technical specification

## Sources

- [`ApplicationUpdateWindow.xaml`](../../../src/FPVChaseAndTag.App/ApplicationUpdateWindow.xaml)
- [`ApplicationUpdateWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/ApplicationUpdateWindow.xaml.cs)
- [`ApplicationUpdateService.cs`](../../../src/FPVChaseAndTag.App/Services/ApplicationUpdateService.cs)
- [`GitHubReleaseClient.cs`](../../../src/FPVChaseAndTag.Updates/GitHubReleaseClient.cs)
- [`PortableUpdateInstaller.cs`](../../../src/FPVChaseAndTag.Updates/PortableUpdateInstaller.cs)
- [Update result](../application-update-result/technical.md)
- [Shared technical foundation](../shared/technical-foundation.md)

## Window and root geometry

The prompt is 680 × 510 DIP, fixed, center-owner, custom transparent chrome, taskbar-visible, with 32-DIP caption and 10-DIP frame radius. Content uses `34,43,34,30`; the close button uses the exact shared caption style at the outer top-right edge, matching MainWindow rather than occupying content space.

There is no header mark. The 27-DIP **Update available** heading is followed by a 21-DIP accent version transition and a wrapping 19-DIP release title.

## Release notes and actions

The notes are flat, without a selected-surface card. A flexible ScrollViewer contains plain-text bullet lists under **What changed** and **Current status**. It preserves list boundaries and line wrapping but never executes Markdown or links. Missing structured notes use neutral local copy. The operation panel follows the notes; status and optional Cancel share a row, progress is 5 DIP, and the bottom retains flexible Later plus a 220-DIP Install action.

## State model

| State | Install/Later | Operation panel |
|---|---|---|
| Candidate review | Both available | Collapsed |
| Downloading/verifying | Conflicting actions disabled | Visible; progress/status; Cancel as allowed |
| Launching updater | Disabled/closing according to handoff | Status visible |
| Cancelled/recoverable failure | Re-enabled safely | Safe failure/cancel status |
| Handoff accepted | App follows updater shutdown protocol | No false completed result |

Window close and Later are defer paths and must not mark the release installed. The owner may be temporarily disabled only for the operation lifecycle and restored on recoverable failure.

## Validation bounds

Release metadata is capped at 1 MiB, package at 512 MiB, redirects at 5. Portable archives allow at most 4,096 files plus manifest structure, at most 2 GiB uncompressed, and a 2-MiB manifest; paths, duplicate names, reparse behavior, hashes, sizes, expected executable/updater, and signer policy are validated. Download progress cannot exceed declared/bounded lengths.

Release-note markers, bullet counts, per-item length and total text are bounded. Text outside the marker contract is ignored. Release notes are plain display text, never executable markup.

## Verification checklist

- Render normal and long structured notes, plus missing-contract fallback.
- Exercise review, downloading 0/50/100, cancellation, verification, launch, failure, and defer.
- Verify every fixed dimension and all supported scales.
- Run deterministic hostile metadata/archive/redirect/signature tests.
- Confirm closing/defer never writes a completed state.
- Confirm there is no logo, nested card, `What's new`, Release page action or portable-ZIP paragraph.
- Compare the top-right close button against MainWindow at 100%, 125% and 150% and require at most one physical pixel of deviation.
- Record real updater evidence in `docs/test-results.md` before claiming success.
