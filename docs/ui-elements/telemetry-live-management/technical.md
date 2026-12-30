# Telemetry management and live data — technical specification

## Sources

- [`TelemetryWindow.xaml`](../../../src/FPVChaseAndTag.App/TelemetryWindow.xaml)
- [`TelemetryWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/TelemetryWindow.xaml.cs)
- [`UncrashedTelemetryProvider.cs`](../../../src/FPVChaseAndTag.Telemetry/UncrashedTelemetryProvider.cs)
- [`TelemetryNormalizer.cs`](../../../src/FPVChaseAndTag.Telemetry/TelemetryNormalizer.cs)
- [`LocalDroneProfileSource.cs`](../../../src/FPVChaseAndTag.App/Services/LocalDroneProfileSource.cs)
- [`DroneThumbnailExtractor.SavedCrop.cs`](../../../src/FPVChaseAndTag.App/Services/DroneThumbnailExtractor.SavedCrop.cs)
- [ADR 0063](../../decisions/0063-keep-profile-discovery-outside-the-game.md)
- [`TelemetryConsentWindow.xaml`](../../../src/FPVChaseAndTag.App/TelemetryConsentWindow.xaml)
- [`TelemetryInstallationManager.cs`](../../../src/FPVChaseAndTag.Installation/TelemetryInstallationManager.cs)
- [Telemetry setup shell dimensions](../telemetry-setup/technical.md)
- [Shared technical foundation](../shared/technical-foundation.md)

## Visibility and top status cards

`ManagementPanel` is visible only for an installed/manageable component; onboarding collapses. Its top row has three equal cards separated by 12-DIP gaps. Cards use 12-DIP radius and `16,13` padding. Field labels use the shared uppercase/secondary style; values are 15-DIP semibold after 5 DIP. Map is ellipsized and exposes its safe complete text in a tooltip.

## Scrollable live-data geometry

The vertical ScrollViewer occupies the flexible middle row, has a 6-DIP right content margin, disables horizontal scrolling, and separates major cards by 10 DIP.

The live card uses `16,14` padding and rows separated by 10/12 DIP. Its first metric grid uses proportional columns `1* / 1* / 1* / 1.55* / 0.85*` for X, Y, Z, speed, sequence. Values are 15-DIP semibold and ellipsized. Orientation/pilot use `2* / 18 DIP / 1*` and 13-DIP text.

Drone identity uses a 58 × 58 DIP, 8-radius, 1-stroke thumbnail with 3-DIP image inset, followed by a 12-DIP gap and flexible name/status. The application mark provides a fallback for missing artwork. Profile status is a polite live region.

Other actors use a heading/count (`0 / 7` through `7 / 7`), wrapping privacy caption, and a bounded ItemsControl. Lines are Consolas 11 DIP, no-wrap, ellipsized. An italic faint empty label appears when none exist.

## Data bounds and freshness

- Local sample fields must be finite, coherent, bounded, and current; otherwise display `—`.
- Sequence is treated as untrusted bounded telemetry metadata, not wall-clock truth.
- Remote actor display maximum: 7 (the remaining participants in an 8-player room).
- Queues/buffers are bounded; stale frames are rejected and cross-PC monotonic timestamps are never compared directly.
- Actor/pilot labels are privacy-normalized and must not expose object addresses, Steam IDs, user names, or trajectories in logs.

Telemetry may include position/orientation for local rules processing, but signaling must not carry trajectories or scores. This management view is local-only presentation.

## Bottom actions and operations

Update, Repair, and Uninstall are three equal columns with 10-DIP gaps. Update is primary; Repair is quiet; Uninstall is quiet with danger foreground. All require explicit activation and game-closed safety where files change. Operations share the 0–100 progress/status panel, disable conflicts, and refresh installed/version state at completion. Uninstall removes only manifest-owned files and preserves third-party content.

## Thumbnail behavior

The companion reads the saved profile and its matching JPEG outside the game.
It validates the crop and caches bounded artwork. The production path does
not enumerate game widgets or request a rendering of the game window.
A fresh legacy identity can reuse a unique verified cached image. Missing or
incoherent artwork leaves the fallback visible. Direct `MATCH8` profile
messages carry only the bounded thumbnail (up to 128 × 128 pixels and 11 KiB).
The larger local preview stays on this PC. Signaling carries neither image.

## Download consent

Initial setup explains the download before the user allows installation.
Management uses a separate owner-bound confirmation for a full install or
repair with Cancel as the default. Local module updates and removal have
separate paths. The game must be closed before any file changes.

## Verification checklist

- Exercise live, waiting, stale, corrupt, discontinuous, and unavailable streams.
- Test non-finite/extreme positions, speeds, orientations, sequence values, and long labels.
- Render remote actor counts 0–7 and confirm no eighth remote entry.
- Verify vertical scrolling and absence of horizontal scrolling at all scales.
- Test Update/Repair/Uninstall with game open/closed, cancellation, denial, and idempotent retry.
- Verify saved identity without a pawn/map, thumbnail fallback, dual-resolution
  bounds, 128-entry/32-MiB eviction and click-preview behavior.
- Audit UI/logs for prohibited identity/path/trajectory disclosure.

Only recorded evidence in `docs/test-results.md` may support real-game telemetry claims; previews are `SIMULATION / DEMO` presentation data.
