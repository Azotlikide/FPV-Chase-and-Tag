# Application updates

## Install or update the portable app

No public Windows package is available yet. The following instructions apply once a release is published. In the meantime, see [building from source](../CONTRIBUTING.md#build-from-source).

1. Download the complete Windows x64 ZIP from the [official releases](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases). Compare its SHA-256 with the matching release checksum.
2. Extract the entire folder into a new, writable location with enough space for both versions. Keep `MANIFEST.json` and `FPVChaseAndTag.Updater.exe` beside `FPVChaseAndTag.exe`. Launch the application from the extracted folder.
3. Open **Settings → Application updates**. Choose **Download and update** when a newer version is available. Optional startup checks run at most once every 12 hours after a successful check.

Earlier beta installations use a [separate update channel](private-updates.md). Public releases support anonymous checks. When the app lacks a configured repository, it uses the official repository above.

Updating the portable app leaves game files alone. Telemetry setup requires separate consent, a closed game and the approved build. During a first installation or full repair the app checks a staged UE4SS 3.0.1 archive and downloads the pinned upstream archive from GitHub if necessary. Status checks, module-only updates and removal do not fetch that archive. See [ADR 0071](decisions/0071-separate-ue4ss-download.md). The integration is limited to approved solo testing.

## What the prompt shows

**Update available** shows the installed and target versions, the release title, **What changed** and **Current status**. New release titles equal the complete version tag, such as `v1.0.0`. A short descriptive summary opens the GitHub release body outside the launcher markers. The launcher displays the tag as the title and uses the first change for its compact summary.

`tools/create-release-notes.ps1` reads the matching `CHANGELOG.md` section. Added, Changed, Fixed, Removed and Security bullets populate **What changed**. Validation status populates **Current status**. Within the versioned markers the launcher accepts up to 16 bullets per section, 1,000 characters per bullet and 12,000 characters overall. It displays inert text. Older releases without the structured contract receive a neutral fallback. Download instructions and warnings remain outside the markers.

## Verification and replacement

The portable updater checks the exact `FPVChaseAndTag-{version}-win-x64.zip` asset, its size and GitHub's SHA-256 digest. The app verifies the installed files against the manifest before copying its dedicated helper beside the download. It stays open if the helper fails the readiness check. The helper waits up to two minutes for the parent to exit, hashes the ZIP again, extracts from the verified stream and checks every staged file against the release manifest.

The helper moves the old folder to a sibling backup, verifies its managed files and copies local additions from that backup. This preserves files saved during move retries. A changed managed file or a conflict between a local file and a new package entry stops the update. The helper attempts to restore the original folder and only relaunches a manifest-verified application. The next startup consumes one bounded result record without local paths. Settings and reports outside the portable folder remain in place.

The portable package is unsigned. GitHub's digest checks the download against its release metadata. It provides no independent signer identity. A configured signer pin selects the separate `FPVChaseAndTag-Setup.exe` path, which requires valid Authenticode and the pinned certificate. Unsigned installers are refused.

## Recover from an interrupted update

- **A file is busy.** Close other copies of the app and programs using its files. Wait for the helper to exit, then retry. The helper already retries transient directory locks for a bounded interval.
- **A file was changed or conflicts with the package.** Back up personal files outside the app folder. Extract a verified complete ZIP into a fresh directory. Copy back only your own data after checking for name conflicts. Keep the supplied executables and manifest together.
- **The original folder is missing.** If Windows prevented restoration, a sibling `.fpvct-backup-*` folder may contain the original files. Preserve it and any local additions. Use a freshly verified ZIP for recovery. Never launch a partial `.fpvct-update-*` directory or merge the contents of two packages.
- **Removing the portable app.** Close it and save any personal files before removing its extracted folder. To remove managed telemetry too, use the app's separate removal action first with the game closed. Keep its active installation manifest until removal succeeds. If removal reports a lock, release the file and retry.

## Verified Windows updates

The [0.9.19 to 0.9.20 checks](validation.md#portable-upgrade-from-0919) used **Download and update** twice with an existing GitHub connection. Both copies restarted on 0.9.20 and reported **FPV Chase & Tag is up to date.** All 72 installed files matched the release. Settings and HUD layout were unchanged.

The [0.9.18 to 0.9.19 checks](validation.md#portable-upgrade-from-0918) include a Windows update started with **Download and update** using an existing GitHub connection. The application downloaded the private ZIP, installed it and reopened on 0.9.19. All 72 files matched the release, and the saved settings and HUD layout were unchanged.

Separate hosted tests verified replacement and restart on two Windows versions. With a locked local file, the original version reopened with its files intact. A new GitHub sign-in, physical security prompts, separate physical drives and interrupted replacement still require observation. See the [lifecycle decision](decisions/0068-manifest-lifecycle.md).
