# Application updates settings page — technical specification

## Sources

- [`SettingsWindow.xaml`](../../../src/FPVChaseAndTag.App/SettingsWindow.xaml)
- [`SettingsWindow.xaml.cs`](../../../src/FPVChaseAndTag.App/SettingsWindow.xaml.cs)
- [`ApplicationUpdateService.cs`](../../../src/FPVChaseAndTag.App/Services/ApplicationUpdateService.cs)
- [`GitHubUpdateCredentials.cs`](../../../src/FPVChaseAndTag.App/Services/GitHubUpdateCredentials.cs)
- [`GitHubReleaseClient.cs`](../../../src/FPVChaseAndTag.Updates/GitHubReleaseClient.cs)
- [`GitHubAppDeviceClient.cs`](../../../src/FPVChaseAndTag.Updates/GitHubAppDeviceClient.cs)
- [Update-available window](../application-update-available/technical.md)
- [Shared technical foundation](../shared/technical-foundation.md)

## Layout

The page title is followed by a wrapping caption with `0,8,0,20` margin. The status card shows current version, latest known release, and a wrapping status line. The conditional GitHub panel contains a label, 6-DIP caption gap, a 22-DIP bold device code, instructions, and horizontal Connect/Disconnect buttons (150-DIP minimum each, 8-DIP gap). Check-at-startup uses the shared toggle. Manual Check has a 210-DIP minimum and 18-DIP top margin; Open release has the same minimum and an 8-DIP top margin.

## State model

`ApplicationUpdateState` includes `Available`, `UpToDate`, `RateLimited`, `InvalidRelease`, `AuthenticationRequired`, `Offline`, and `NotConfigured`; local technical reasons can additionally map to match-active or throttled copy. Manual checking disables its button until completion. The latest-release button is collapsed unless a bounded release model exists.

Automatic checks default to enabled. Successful startup checks are throttled by a bounded 4-KiB state document; optional update checking must never block application startup. Active-match policy can defer actions.

## Network and authentication bounds

- Release response maximum: 1 MiB; JSON depth 24.
- Download candidate maximum: 512 MiB.
- Redirect maximum: 5, validated hop-by-hop.
- Device-auth response maximum: 16 KiB; JSON depth 8.
- Credentials require validated `ghu_`/`ghr_` token forms and are protected with Windows DPAPI plus application entropy.
- The device code is shown only during sign-in and collapsed afterward; secret device/access/refresh values are never logged or displayed.

Release metadata, redirects, archive paths, signatures, assets, and persisted results are hostile input. The update pipeline validates version, expected asset, lengths, hashes/signature/pinned signer as configured, paths, manifests, and package bounds outside this page.

## Failure and lifecycle

Cancellation, timeout, DNS/network failure, rate limit, invalid metadata, missing configuration, credential-save failure, and browser/open-release failure map to safe localized states. Disconnect deletes stored credentials and refreshes the page. Window close cancels pending device sign-in. Stale async results must not re-enable or overwrite a newer operation incorrectly.

## Verification checklist

- Render every state, known/unknown release, configured/unconfigured, connected/disconnected, and active-match block.
- Verify Check disables exactly for the operation lifetime and recovers on every exception path.
- Test response/redirect/asset boundaries with deterministic update tests.
- Confirm device code lifecycle and DPAPI token non-disclosure.
- Confirm no update install starts merely from opening this page or checking.
- Confirm real update claims appear in `docs/test-results.md` before being described as validated.
