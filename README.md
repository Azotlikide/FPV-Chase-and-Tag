# UNCRASHED-FPV-Chase-and-Tag

<p align="center">
  <img src="docs/assets/hero.svg" alt="FPV Chase & Tag — private chase-and-tag companion for Uncrashed" width="100%">
</p>

<p align="center">
  <img alt="Windows x64" src="https://img.shields.io/badge/platform-Windows%20x64-0078D4?logo=windows11&logoColor=white">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white">
  <a href="LICENSE"><img alt="GPL-3.0 license" src="https://img.shields.io/badge/license-GPL--3.0-2EA44F"></a>
</p>

FPV Chase & Tag adds chase-and-tag roles, scoring, and a HUD to Uncrashed sessions with friends on Windows.

[Get started](#get-started) · [HUD guide](docs/ui.md#edit-the-hud) · [Documentation](docs/README.md) · [What's changed](CHANGELOG.md) · [Get help](SUPPORT.md)

> **Source preview.** The Windows ZIP is not available yet. Developers can [build from source](CONTRIBUTING.md#build-from-source).

## What you get

The Hunter tries to catch the Evader before time runs out. The participant hosting the room decides captures, role changes and scores. Uncrashed handles flight and physics. The companion never controls a drone.

- Choose Classic, Infection or Easy Hunter and set the round length.
- Arrange the timer, role, player list and rankings in the HUD editor.
- Follow captures with audio cues, review the results and ready up for a rematch.

**Distribution and play.** The project owner reports the developer's permission for [free public distribution of the companion for private play among friends](docs/decisions/0008-real-two-player-integration-boundary.md#distribution-and-play). The project will not monetize it.

**Current scope.** The rules engine supports two to eight pilots. A real Uncrashed multiplayer-lobby match has not yet been recorded in the [validation evidence](docs/validation.md#open-limitations-before-v1). Use the telemetry module only for solo testing on the [supported build](docs/telemetry-protocol.md).

## Get started

Once the Windows release is available, follow these steps.

1. Download the **Windows x64 ZIP** from [Releases](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases).
2. Right-click the ZIP and choose **Extract All**.
3. Open the extracted **FPV Chase & Tag** folder and double-click `FPVChaseAndTag.exe`.

The app includes .NET. The ZIP is unsigned, so Windows may show a SmartScreen warning. [First launch help](SUPPORT.md#first-launch)

<details>
<summary>Updates for earlier beta versions</summary>

Earlier beta builds use a [separate update channel](docs/private-updates.md). Installations from v0.7.0 through v0.7.9 require one manual installation of the complete v0.7.11 ZIP before using the updater. See [application updates](docs/application-updates.md) for recovery.

</details>

## How peers connect

<p align="center">
  <img src="docs/assets/connection-guide.svg" alt="Five-step guide showing Cloudflare signaling followed by a direct authenticated and encrypted peer-to-peer connection" width="100%">
</p>

**Create** makes a temporary room. **Join** accepts a private invitation. Cloudflare exchanges connection details. Each guest and the host exchange gameplay data over an authenticated, encrypted direct connection. Restrictive networks can prevent a connection because there is no TURN relay. See [networking](docs/networking.md) and [privacy](PRIVACY.md).

**Treat each invitation like a password.** Send it privately to one person you trust. Anyone with a valid copy may take that place. A connected peer may learn your IP address and save shared data. If a code leaks, [replace the room](SECURITY.md#if-a-secret-was-exposed) and send fresh invitations.

## Develop and contribute

The Windows app uses C#, WPF and .NET 10. The telemetry module uses Lua, the Cloudflare signaling Worker uses TypeScript, and PowerShell runs the build and packaging checks.

[Build and test](CONTRIBUTING.md) · [Architecture decisions](docs/decisions/) · [Release checklist](docs/release-readiness.md) · [Security reports](SECURITY.md) · [Code of conduct](CODE_OF_CONDUCT.md)

## License

Original FPV Chase & Tag code, documentation, and project-created assets are licensed under [GNU GPL v3](LICENSE) (`GPL-3.0-only`). Third-party components and media retain their own licenses and notices in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) and the [asset provenance register](docs/legal/asset-provenance.md).

FPV Chase & Tag is an unofficial community companion. It is independent of Luminite, Uncrashed, Valve, Steam, Epic Games and Cloudflare.

Use the companion at your own risk. It comes without warranty to the extent permitted by law. See [GPL sections 15–17](LICENSE) for the warranty and liability terms.
