# Telemetry setup and authorization — technical specification

## Sources

- [`TelemetryWindow.xaml`](../../../src/FPVChaseAndTag.App/TelemetryWindow.xaml)
- [`TelemetryWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/TelemetryWindow.xaml.cs)
- [`TelemetryInstallationManager.cs`](../../../src/FPVChaseAndTag.Installation/TelemetryInstallationManager.cs)
- [`TelemetrySetupFailurePresenter.cs`](../../../src/FPVChaseAndTag.App/Infrastructure/TelemetrySetupFailurePresenter.cs)
- [Shared technical foundation](../shared/technical-foundation.md)

## Window and shell geometry

The shared Telemetry window is 780 × 720 DIP, fixed, custom-framed, center-owner, with 32-DIP caption height and 10-DIP radius. Its root margin is `36,28,36,32`. Header artwork is 40 × 40 DIP with an 18-DIP gap; title is 28-DIP bold and subtitle follows after 3 DIP. The Close target occupies the standard 40-DIP caption column.

The installation-state card uses `SurfaceRaisedBrush`, 12-DIP radius, and `20,16` padding. State is 17-DIP semibold; detail wraps after a 5-DIP gap; version is 12-DIP semibold muted in the Auto-width right column.

## Onboarding layout

The permission heading is 24 DIP with a 12-DIP bottom margin. Intro copy is 14 DIP, line height 21. Three guarantees—read-only, local, removal—sit under a 22-DIP top margin in a left-border callout with an 18-DIP content inset. Each item heading is 15-DIP semibold; caption copy starts 4 DIP later, with 16-DIP separation between items.

The operation panel is in the final root row with a 16-DIP top margin. Status uses 13-DIP muted wrapping text and polite live-region semantics. Progress is 5 DIP high, range 0–100. The action grid begins after 18 DIP: flexible Quit, 12-DIP gap, 220-DIP primary authorization.

## Visibility and state machine

`OnboardingPanel` is visible for installable/not-installed states and `ManagementPanel` is collapsed. The operation panel becomes visible when explanation/actions or progress are required. While installing, conflicting actions are disabled, progress/status update on the dispatcher, and Close/Quit behavior follows cancellation/safe-exit policy. Successful detection transitions to management; failure stays in setup with safe categorized copy.

## Installation safety requirements

- Explicit authorization is mandatory.
- The game must be closed before modifying integration files.
- Pinned inputs, manifest-driven placement, bounded archive/path validation, and an idempotent tested removal path are required.
- Preserve third-party mods and game files; never delete by broad directory assumption.
- Do not create firewall rules, open ports, register URI schemes, or start public services.
- Only the audited solo integration gate is approved; public/multiplayer use remains prohibited.

Paths and errors shown in UI are redacted; no personal path, Steam identifier, user name, invitation secret, or full public IP is logged. Failure presenter maps exceptions to safe user-facing categories.

## Verification checklist

- State/detail and operation text are polite automation live regions.
- Authorization wording must identify the action and not imply blanket consent.
- Verify absent, eligible, game-running block, authorization, installing, progress, success, failure, cancellation, repair-required, and version-mismatch states.
- Measure every window/card/callout/action dimension at supported scales.
- Verify no file mutation occurs before authorization and removal is manifest-scoped/idempotent.
- Record any real solo-game validation only in `docs/test-results.md`.

Deterministic setup previews validate layout only.
