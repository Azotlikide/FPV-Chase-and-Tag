# Support for FPV Chase & Tag

This unofficial community project offers best-effort support for the companion. For a suspected vulnerability or a leaked credential, follow the [security policy](SECURITY.md) before opening an issue.

## First launch

The public repository currently provides [source and build instructions](CONTRIBUTING.md#build-from-source). No Windows release is available yet. The steps below apply once the project publishes a portable ZIP.

1. Open [GitHub Releases](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases) and choose a published Windows release. Download its `FPVChaseAndTag-<version>-win-x64.zip` and `SHA256SUMS.txt`. GitHub's source archives do not contain the built app.
2. Open PowerShell in the download folder. Run `Get-FileHash -Algorithm SHA256 -LiteralPath '.\FPVChaseAndTag-X.Y.Z-win-x64.zip'`, replacing `X.Y.Z` with the version you downloaded. Compare the full hash with the line for that exact filename in `SHA256SUMS.txt`. Stop if the values differ or you cannot verify the source.
3. The ZIP is unsigned. Windows may display a SmartScreen warning. A matching checksum verifies the download against the release files but gives no independent proof of publisher identity. For a trusted download, open the ZIP's **Properties**, select **Unblock** if offered and choose **Apply**. Keep Windows protections enabled.
4. Extract the entire archive into a writable folder. Open **FPV Chase & Tag** and run `FPVChaseAndTag.exe`. Keep the helper, libraries, manifest and subfolders together. The Windows x64 app includes its .NET runtime.

Review [what the app shares](PRIVACY.md) before creating or joining a room. The [lobby and HUD guide](docs/ui.md) explains the controls. The telemetry module is limited to approved private solo testing on an audited build. Keep it out of multiplayer and public sessions.

The portable build excludes UE4SS from the ZIP. After your approval, a fresh telemetry installation or full repair can download **UE4SS 3.0.1** from GitHub (about 5.3 MiB). Close Uncrashed first. The app reuses a verified local copy when available and checks the archive before changing game files.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| The app will not start or a file is missing | Verify the ZIP and extract it into a fresh folder. Keep your existing copy until the new one works. Never download individual replacement DLLs. |
| **Game update detected** | Stop using telemetry and wait for a compatibility review. Do not replace the fingerprint or force an install. |
| **Repair required** | Close Uncrashed. Review [telemetry management](docs/ui.md#manage-telemetry). Leave files with uncertain ownership and other mods untouched. |
| UE4SS download or verification failed | Check access to GitHub and try again with Uncrashed closed. Never substitute an archive from a mirror or skip verification. If the problem persists, report the short error code. |
| **Invalid or expired invitation** | Match the companion versions. Paste the complete unused invitation for that guest, without extra spaces. Ask the host for a fresh invitation privately if it has expired or was already attempted. |
| Room creation is rate limited | Wait before trying again. Several people on a shared network can count toward the same [creation limit](docs/signaling-service.md#room-limits). Replacing the room disconnects its participants. |
| The invitation works but the direct connection fails | Some network combinations prevent a direct path. There is no TURN fallback. Keep firewall and router protections in place. Record the short error code. |
| **Start match** is unavailable | Check the [roster and readiness requirements](docs/ui.md#check-readiness). A visible drone image alone does not establish live telemetry. |
| The HUD is missing | Check **Show HUD**, **Settings → Interface → Overlay display** and the element's visibility in [Edit HUD](docs/ui.md#edit-the-hud). |
| An update is missing or failed | Check **Settings → Application updates**. Follow the [update guide](docs/application-updates.md) for manual recovery and [earlier beta guidance](docs/private-updates.md) if applicable. |

## Report a problem

Search [existing issues](https://github.com/Azotlikide/FPV-Chase-and-Tag/issues) first. Use **Issues → New issue** and choose **Bug report** or **Feature request**. For a bug, include the companion version, Windows version, display scale for visual issues, steps, expected result, actual result and any safe error code. Tell us how often it happened. Describe what you observed without repeating an unsafe action.

Keep invitations, credentials, full IP addresses, Steam identifiers, names, personal paths, exact trajectories, raw reports, diagnostic exports and crash dumps out of public posts. Crop and redact screenshots, including avatars and the clipboard. If you cannot remove sensitive details, leave the attachment out.

See [validation evidence](docs/validation.md) for the limits of earlier tests and the [documentation index](docs/README.md) for other tasks.
