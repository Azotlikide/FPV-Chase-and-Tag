# Privacy notice

FPV Chase & Tag runs on your Windows PC. It needs no central companion account. The project includes no advertising or third-party analytics SDK and does not sell personal data. This notice describes the supplied app. Modified builds and external services may handle data differently.

## Windows component terms

The self-contained app remembers acceptance of the Windows component terms in `%LOCALAPPDATA%\FPVChaseAndTag\windows-components.json`. The file contains a digest of the text you accepted. The app does not send the receipt anywhere. Delete the file with the companion closed to see the terms again.


## Before creating or joining a room

Only connect with people you trust. The invitation authenticates a guest slot. Anyone who obtains a valid copy may use it. Encryption protects data in transit. The host and each connected guest can keep what they receive, and direct connections may reveal your IP address to the other endpoint. See [what a room invitation allows](SECURITY.md#what-a-room-invitation-allows).

Open **Settings → Diagnostics & privacy** before connecting. These controls are independent.

| Setting | Default | Effect |
| --- | --- | --- |
| Share my Steam display name and profile picture with match peers | On | The app can share your display name and a normalized 48 × 48 avatar. Turn this off to use `Pilot` without a picture when you next connect. |
| Save a report for every run | On | Saves local run summaries. Disabling it leaves previously saved reports in place. |
| Record detailed diagnostics | Off | Enables bounded local recording that can contain exact flight paths. Export is a separate step. |

Steam sharing starts on for a new profile. Upgrades keep your saved choice, including an older opt-out. If an existing settings file has no sharing preference or cannot be read, the app keeps sharing off until it can load a valid choice or you turn it on. If an earlier build already changed your setting, check the toggle before connecting. Turning sharing off cannot recall a profile already sent. You may still see your local profile.

**Drone information is separate from the Steam preference.** The app can read the selected drone and its saved image on an approved game build. It can send the model identity, display name and a small thumbnail to participants even when Steam sharing is off. The larger cached preview stays on your PC. See [drone profile discovery](docs/decisions/0063-keep-profile-discovery-outside-the-game.md).

## Who receives data

- **Invited participants.** Clients send the participant host the map and movement samples needed for the rules. The host can distribute player and drone profiles, position and orientation for the HUD, readiness, latency, roles, rules, timing and results to the group over authenticated, encrypted direct connections. Steam account identifiers and local avatar paths are excluded. Other participants can see and record the information they receive.
- **Signaling and connectivity providers.** The [Cloudflare Worker](docs/signaling-service.md) handles temporary room identifiers, peer credentials and opaque ICE negotiation messages over HTTPS/WSS. The edge sees the connecting address and derives a pseudonymous key for abuse limits. The Worker stores token hashes and expires room state. It receives no match scores or flight trajectories from the app protocol. The [configured STUN service](src/FPVChaseAndTag.Networking/Transport/AssistedTransportOptions.cs) can see your source address when discovering a public endpoint. A direct peer connection can expose network addresses to the connected peer.
- **Telemetry setup.** With your consent, a fresh installation or full repair can [fetch UE4SS 3.0.1](src/FPVChaseAndTag.Installation/TelemetryInstallationManager.Archive.cs) from its upstream GitHub release when no verified staged copy is available. GitHub and its release asset host can see connection metadata such as your IP address. This separate HTTPS request uses no private update credentials. Status checks, module-only updates and removal do not fetch the archive.
- **Application updates.** When configured, the app requests release metadata from GitHub and downloads selected updates over HTTPS. Startup checks default to on. You can disable them under **Settings → Application updates**. Opening that page can also trigger a check. The client does not send invitations, Steam identifiers, telemetry or diagnostics with update requests. [Private update access](docs/private-updates.md) uses a separate GitHub connection restricted to my account. **Disconnect** removes the locally encrypted credentials.

Providers process connection metadata under their own policies. The supplied Worker configuration disables application observability. Treat every invitation like a password, including any copy in clipboard history. Invite only people you trust.

## What stays on your PC

- The app keeps settings, HUD layout, cached drone images and update state under your Windows profile. The drone cache is bounded to 128 entries and 32 MiB. Updates also use temporary downloads and verification results.
- The opt-in local telemetry module reads game state such as map, position and orientation. It opens no network connection. The desktop app handles peer communication separately. The approved integration scope is [private solo testing](docs/ui.md#manage-telemetry).
- Saved reports live under `Documents\FPV Chase & Tag\Reports`. Use **Export selected run** for a single report. The list in Settings is a limited view of local files.
- When enabled, detailed diagnostics can write [temporary journals](docs/decisions/0045-bounded-temporary-diagnostic-journal.md) before you export. They can include precise positions, timing, connection events and process statistics. Storage and cleanup are bounded. Interrupted runs may leave temporary files until a later cleanup.

## Export and removal

**Export diagnostics** creates a separate file after confirmation. A compressed file still contains sensitive data. Review reports, exports and screenshots locally. Keep them out of public issues and share only the minimum necessary through a trusted private channel.

Turn off future recording in **Diagnostics & privacy** and remove unwanted saved reports and exported copies separately. Removing the portable app folder does not remove these files. Use [telemetry management](docs/ui.md#manage-telemetry) to remove owned game integration files with the game closed.

The project does not intentionally collect passwords, payment details, chat content, browser history, flight controls or public multiplayer traffic. For questions use [Support](SUPPORT.md) without personal information. Report exposures via the [security policy](SECURITY.md).
