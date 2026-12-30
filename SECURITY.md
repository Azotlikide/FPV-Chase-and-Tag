# Security policy

Security work targets the current repository head and the newest published release of FPV Chase & Tag. Older prerelease builds may lose support without notice. For ordinary installation, UI or connection problems, see [Support](SUPPORT.md).

## Reporting a vulnerability

Keep suspected vulnerabilities, leaked credentials and sensitive evidence out of issues, pull requests, discussions and public attachments.

1. If the repository offers **Report a vulnerability** in its security tab, use [GitHub's private reporting flow](https://docs.github.com/en/code-security/how-tos/report-and-fix-vulnerabilities/report-privately). The option depends on repository settings and visibility.
2. If the option is absent, use a private contact route published by a maintainer. If none is available, ask only for a private contact through an existing project channel. Withhold the details until you have a trusted recipient.
3. Send the affected version and component, expected and observed behavior, impact and minimal steps using fictional data. A sanitized example is enough. Do not test on other people's systems or a live service.

Exclude real invitations, private keys, tokens, full IP addresses, Steam identifiers, names, personal paths, trajectories, raw logs and crash dumps. When a private channel is available, maintainers can acknowledge the report, assess impact, coordinate a fix and discuss safe attribution with the reporter.

## If a secret was exposed

- **Invitation** — stop using the affected room. The host should close or replace it and share fresh invitations privately. A copied code can grant access until expiry.
- **Account or service credential** — revoke or rotate it with its provider immediately. Disconnect affected accounts and notify the maintainer privately.
- **Committed material** — tell the maintainer where it appeared without copying the value. Removing the latest file leaves earlier copies. Coordinate any history cleanup with the repository owner using [GitHub's guidance on sensitive data](https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/removing-sensitive-data-from-a-repository).

## What a room invitation allows

Anyone holding a valid invitation may claim its assigned guest slot. There is no separate approval prompt for each join. Confirm who you are talking to through a trusted channel before exchanging codes. A profile picture or display name can be copied.

The host and each guest authenticate the expected connection and require encryption. Each endpoint can read and save the data it receives. A direct peer may see your IP address. A modified host can misreport scores. See [what participants receive](PRIVACY.md#who-receives-data).

The room protocol provides no remote desktop, shell, file browser or software installation command. Joining a room does not grant access to Windows or Steam credentials. These design limits cannot rule out software defects or abuse by a participant. Disconnect if the roster is unexpected. If you host, replace the room before inviting trusted players again.

## Security boundaries

- The participant host validates incoming data and decides captures, timing and scores. Peers require authenticated, encrypted GameNetworkingSockets connections. An invitation grants access to a slot. It cannot prove the real-world identity of its recipient.
- [Signaling](docs/signaling-service.md) handles temporary rooms and bounded connection negotiation. Trajectories, scores and gameplay messages stay on direct connections. There is no TURN relay, automatic port forwarding or firewall reconfiguration.
- [Updates](docs/application-updates.md) require the configured repository, HTTPS, an allowed asset, size and digest checks, and safe paths. The portable ZIP is unsigned. The signed-installer path additionally requires a valid Authenticode signature and the pinned signer.
- Game integration requires consent, a compatible audited build and manifest-based file ownership. A fresh installation or full repair can retrieve a pinned UE4SS archive from upstream GitHub over HTTPS. The [downloader](src/FPVChaseAndTag.Installation/TelemetryInstallationManager.Archive.cs) restricts redirects and verifies length and SHA-256 before the installer changes game files. A verified staged copy can be reused.
- Testing is limited to private solo sessions with Uncrashed closed for file changes. Never use the module in public or multiplayer sessions, change flight physics, control a drone, bypass anti-cheat or impersonate Steam.

See the [threat model](docs/security/threat-model.md), [privacy notice](PRIVACY.md) and [validation limits](docs/validation.md) for scope and evidence.
