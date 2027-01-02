# Support for FPV Chase & Tag

This unofficial community project offers best-effort support for the companion. For a suspected vulnerability or a leaked credential, follow the [security policy](SECURITY.md) before opening an issue.

## First launch

Look for `FPVChaseAndTag-<version>-win-x64.zip` under **Assets**. If only **Source code** is listed, that archive is for [building the project](CONTRIBUTING.md#build-from-source).

1. Download the **Windows x64 ZIP** from [Releases](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases).
2. Right-click the ZIP and choose **Extract All**.
3. Open the extracted **FPV Chase & Tag** folder and double-click `FPVChaseAndTag.exe`.

Keep the extracted files together. The app includes .NET. This portable build is unsigned, so Windows may show a SmartScreen warning. If you’re unsure where the file came from, stop before opening it.

The first launch shows the [Windows component terms](packaging/app/WINDOWS-COMPONENTS.txt). You can also read them in the extracted Documentation folder. Declining closes the app. Agreeing does not install telemetry.

<details>
<summary>Windows blocked the ZIP or you want to verify it</summary>

To check the ZIP before opening it, download `SHA256SUMS.txt` from the same release. In PowerShell, open the download folder and run `Get-FileHash -Algorithm SHA256 -LiteralPath '.\FPVChaseAndTag-X.Y.Z-win-x64.zip'` using the actual ZIP filename. Compare the full hash with the entry for that file. If the values differ, do not run the app. A match verifies the file against the published checksum but cannot identify its publisher.

Only if you trust the source and have verified the ZIP, right-click the ZIP before extraction and choose **Properties → General → Unblock → Apply**. Skip this if the checkbox is absent. If you already extracted the files, extract them again into a fresh folder. Keep Windows protections enabled. [Microsoft guidance](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.utility/unblock-file)

</details>

## Visual C++ for rooms

If you see **Visual C++ required**, select **Download from Microsoft**, run `vc_redist.x64.exe` from your browser’s downloads, then choose **Check now** in FPV Chase & Tag. If Visual C++ is already installed, choose **Repair** if offered. Closing this prompt leaves the invitation unused, though it can still expire.

Use [Microsoft's x64 download](https://aka.ms/vc14/vc_redist.x64.exe) or the [official Visual C++ page](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist). The same update can help if the runtime is present but outdated. Never download loose DLLs from unofficial sites.

## Telemetry setup

Review [what the app shares](PRIVACY.md) before creating or joining a room. The [lobby and HUD guide](docs/ui.md) explains the controls. The telemetry module is limited to approved private solo testing on an audited build. Keep it out of multiplayer and public sessions.

The portable build excludes UE4SS from the ZIP. After your approval, a fresh telemetry installation or full repair can download **UE4SS 3.0.1** from GitHub (about 5.3 MiB). Close Uncrashed first. The app reuses a verified local copy when available and checks the archive before changing game files.

## Uninstall

1. If you installed telemetry, close Uncrashed first. In the companion, choose **Telemetry → Uninstall** and review the prompt. If removal stops because ownership is unclear, keep the app and game files in place and [report the problem](#report-a-problem). Leave other mods alone.
2. Wait for any update to finish. Quit all copies of the companion, including its tray icon if present. Move any personal files you want to keep out of the extracted **FPV Chase & Tag** folder, then remove that folder.

<details>
<summary>Optional cleanup of settings, reports and exports</summary>

After successful removal, review only the data you no longer need.

- Settings and cached images under `%LOCALAPPDATA%\FPVChaseAndTag` include `settings.json`, `overlay-layout.json` and `DroneProfiles`. Keep the `Install` folder and any configuration you still use.
- Look for saved reports in `Documents\FPV Chase & Tag\Reports` and temporary journals in `%TEMP%\FPVChaseAndTag\Diagnostics`. Review exported copies separately.

See [what stays on your PC](PRIVACY.md#what-stays-on-your-pc).

</details>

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
