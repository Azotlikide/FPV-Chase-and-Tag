# Earlier beta installations

The public project starts with a source snapshot. No public Windows release is available yet. When the first public ZIP appears in [Releases](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases), verify and extract it in a new folder using the [first launch guide](../SUPPORT.md#first-launch). Earlier beta installations check a separate channel. Keep any existing installation until you have checked the new one.

The rest of this page records the earlier beta process. Public updates require no GitHub sign-in.

Only the project owner could authorize the beta GitHub App with read-only access to release files. Never share an access token, refresh credential or device code.

## Manual installation for older versions

Versions v0.7.0 through v0.7.9 cannot safely complete this bridge update. The v0.7.0 launcher cannot authenticate to private releases. Versions v0.7.1 through v0.7.9 can download an update, but their copied WPF helper lacks required native files. A newer archive cannot repair that running helper.

The beta recovery procedure required a manual download of the complete v0.7.11 ZIP, checksum verification and extraction into a fresh folder. That ZIP is outside the public release channel. The unpublished v0.7.10 candidate must not be distributed.

## Remove a saved beta connection

In an earlier beta, open **Settings → Application updates** and choose **Disconnect** before switching channels.

The short-lived user credential and refresh credential are encrypted with Windows DPAPI for the current user in `%LOCALAPPDATA%\FPVChaseAndTag\github-update-credential.dat`. Authentication is limited to GitHub's API. Credentials are never forwarded to asset redirects. **Disconnect** removes the local credentials. The owner can also revoke access in GitHub and reconnect if needed.

## Public updates

See [application updates and recovery](application-updates.md) for the verification and recovery steps. Public releases support anonymous checks and downloads. The release workflow blocks a private v1 tag. The [release readiness checklist](release-readiness.md) covers the remaining security and hardware checks.
