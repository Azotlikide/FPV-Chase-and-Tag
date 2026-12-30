# UNCRASHED-FPV-Chase-and-Tag

<p align="center">
  <img src="docs/assets/hero.svg" alt="FPV Chase & Tag — private chase-and-tag companion for Uncrashed" width="100%">
</p>

<p align="center">
  <img alt="Windows x64" src="https://img.shields.io/badge/platform-Windows%20x64-0078D4?logo=windows11&logoColor=white">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white">
  <a href="LICENSE"><img alt="GPL-3.0 license" src="https://img.shields.io/badge/license-GPL--3.0-2EA44F"></a>
</p>

<p align="center">
  <strong>How long can you stay ahead of the Hunter?</strong><br>
  FPV Chase &amp; Tag adds chase games, live scores and a customizable HUD to Uncrashed on Windows.
</p>

<p align="center">
  <a href="docs/tour.md"><strong>See the HUD and results</strong></a> &nbsp; · &nbsp;
  <a href="#get-started">Get started</a> &nbsp; · &nbsp;
  <a href="#compatibility">Compatibility</a> &nbsp; · &nbsp;
  <a href="#faq">FAQ</a> &nbsp; · &nbsp;
  <a href="docs/roadmap.md">Roadmap</a>
</p>

> **Source preview** · The Windows ZIP is not available yet. [Build from source](CONTRIBUTING.md#build-from-source) or check [Releases](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases) for future downloads. Telemetry is limited to approved solo tests.

## What you get

In **Classic**, a catch swaps the Hunter and the Evader. In **Infection**, each pilot you catch joins the hunt. The host can turn on **Easy Hunter** to widen the capture radius during a long chase or when the Hunter falls behind.

| Escape time and standings | Who’s chasing whom |
| :---: | :---: |
| ![Local pilot leads by 32 seconds.](docs/assets/screenshots/hud-leaderboard.png) | ![Local pilot is the Evader. Rival pilot is the Hunter.](docs/assets/screenshots/hud-players.png) |

These HUD screenshots use fictional pilots. Move the panels, choose a display and hide the elements you don’t need. Uncrashed handles flight and physics.

**[Explore the two modes and the results screen →](docs/tour.md)** &nbsp; · &nbsp; [Arrange the HUD](docs/ui.md#edit-the-hud)

## Get started

When the Windows release is available, you’ll need one ZIP.

1. Download the **Windows x64 ZIP** from [Releases](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases).
2. Right-click the ZIP and choose **Extract All**.
3. Open the extracted **FPV Chase & Tag** folder and double-click `FPVChaseAndTag.exe`.

The app includes .NET. The ZIP is unsigned, so Windows may show a SmartScreen warning. [First launch help](SUPPORT.md#first-launch)

## Compatibility

| | Current support |
| --- | --- |
| PC | Windows x64 and the Steam edition of Uncrashed. |
| Telemetry | Solo tests on [build 26145167](docs/decisions/0013-game-build-compatibility-gate.md). The app checks the game executable too. Close Uncrashed before setup. If you see **Game update detected**, stop and [check support](SUPPORT.md#troubleshooting). |
| Multiplayer | The rules support 2–8 pilots. A real Uncrashed multiplayer-lobby match has not yet been recorded in the [validation evidence](docs/validation.md#open-limitations-before-v1). Keep the module out of multiplayer and public sessions. |

## FAQ

<details>
<summary><strong>Why is there no EXE in the ZIP I downloaded?</strong></summary>

GitHub’s **Code → Download ZIP** contains source files. The built app will be a separate Windows x64 ZIP under [Releases](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases).

</details>

<details>
<summary><strong>Does opening the app change my game?</strong></summary>

Opening the companion leaves your game files alone. [Telemetry setup](docs/ui.md#manage-telemetry) is separate and requires your permission. It can fetch and verify UE4SS 3.0.1 if needed.

</details>

<details>
<summary><strong>Do I need an account? What do other pilots see?</strong></summary>

There’s no companion account. New profiles share your Steam display name and avatar by default. Turn sharing off under **Settings → Diagnostics & privacy** before connecting to appear as Pilot. Drone details are separate. Direct connections can reveal your IP address. [Privacy settings](PRIVACY.md)

</details>

<details>
<summary><strong>Can someone else use my invitation?</strong></summary>

Yes. Treat each code like a password and send it privately to one trusted person. If it leaks, [replace the room](SECURITY.md#if-a-secret-was-exposed) and send new invitations.

</details>

<details>
<summary><strong>Why can a valid invitation fail to connect?</strong></summary>

Cloudflare helps peers find each other. Game data uses an authenticated, encrypted direct connection. Some networks block that path and there’s no relay fallback. Keep your firewall enabled and [check the error code](SUPPORT.md#troubleshooting).

</details>

<details>
<summary><strong>How do I remove everything?</strong></summary>

If you installed telemetry, close Uncrashed and uninstall the module from the companion first. Then close the companion and remove its folder. [Removal and saved data](SUPPORT.md#uninstall)

</details>

## How peers connect

<p align="center">
  <img src="docs/assets/connection-guide.svg" alt="Cloudflare exchanges connection details. The host and guests exchange game data directly." width="100%">
</p>

The participant hosting the room decides captures, role changes and scores. Cloudflare carries neither trajectories nor scores. [Connection guide](docs/networking.md) · [Report a problem](SUPPORT.md#report-a-problem)

## Develop and contribute

[Build and test](CONTRIBUTING.md) · [Documentation](docs/README.md) · [Changelog](CHANGELOG.md) · [Release checklist](docs/release-readiness.md) · [Security reports](SECURITY.md) · [Code of conduct](CODE_OF_CONDUCT.md)


## License

The owner reports the developer's permission for [free public distribution of the companion for private play among friends](docs/decisions/0008-real-two-player-integration-boundary.md#distribution-and-play). The project will not monetize it.

Original FPV Chase & Tag code, documentation, and project-created assets are licensed under [GNU GPL v3](LICENSE) (`GPL-3.0-only`). Third-party components and media retain their own licenses and notices in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) and the [asset provenance register](docs/legal/asset-provenance.md).

FPV Chase & Tag is an unofficial community companion. It is independent of Luminite, Uncrashed, Valve, Steam, Epic Games and Cloudflare.

Use the companion at your own risk. It comes without warranty to the extent permitted by law. See [GPL sections 15–17](LICENSE) for the warranty and liability terms.
