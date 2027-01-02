# UNCRASHED-FPV-Chase-and-Tag

<p align="center">
  <strong>English</strong> · <a href="docs/i18n/README.fr.md">Français</a> · <a href="docs/i18n/README.de.md">Deutsch</a> · <a href="docs/i18n/README.zh-CN.md">简体中文</a> · <a href="docs/i18n/README.ja.md">日本語</a> · <a href="docs/i18n/README.it.md">Italiano</a> · <a href="docs/i18n/README.ko.md">한국어</a> · <a href="docs/i18n/README.pt-BR.md">Português (Brasil)</a> · <a href="docs/i18n/README.es.md">Español</a> · <a href="docs/i18n/README.ru.md">Русский</a> · <a href="docs/i18n/README.uk.md">Українська</a>
</p>

<p align="center">
  <img src="docs/assets/hero.svg" alt="FPV Chase & Tag — private chase-and-tag companion for Uncrashed" width="100%">
</p>

<p align="center">
  <img alt="Windows x64" src="https://img.shields.io/badge/platform-Windows%20x64-0078D4?logo=windows11&logoColor=white">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white">
  <a href="LICENSE"><img alt="GPL-3.0 license" src="https://img.shields.io/badge/license-GPL--3.0-2EA44F"></a>
</p>

<p align="center">
  <strong>One pilot hunts. Everyone else races the clock.</strong><br>
  FPV Chase &amp; Tag brings playground tag to Uncrashed, with a live HUD and scores for 2–8 pilots.
</p>

<p align="center">
  <a href="#get-started"><strong>Get started</strong></a> ·
  <a href="https://github.com/Azotlikide/FPV-Chase-and-Tag/releases">Windows releases</a> ·
  <a href="docs/tour.md">HUD &amp; results</a> ·
  <a href="#compatibility">Compatibility</a> ·
  <a href="#faq">FAQ</a> ·
  <a href="docs/roadmap.md">Roadmap</a>
</p>

## How a chase works

A blue wing means the pilot is escaping and scoring. A red target marks a hunter. A tag counts as soon as the drones are close enough, even if they don’t touch.

### Classic

**A tag swaps the roles.** Alex catches Sam after `00:20`. Ten seconds later Sam catches Alex and starts scoring again. Another ten seconds of escape brings Sam to `00:30`. The pilot with the most escape time wins.

![Sam escapes for 20 seconds, hunts for 10, then escapes for another 10. Sam scores 30 seconds and Alex scores 10.](docs/assets/classic-time.svg)

### Infection

**Every pilot caught joins the hunt.** Alex catches Sam after 20 seconds. Together they catch Mia at 40 seconds. Mia survives longest this round. The highest total survival time across all rounds wins.

![Alex hunts from the start. Sam joins Alex at 20 seconds. Mia survives for 40 seconds.](docs/assets/infection-time.svg)

The host can enable **Easy Hunter** to widen the capture radius in a long chase or when the Hunter trails on score. [Explore the HUD and results](docs/tour.md) · [Arrange your HUD](docs/ui.md#edit-the-hud)

## Get started

1. Open [Releases](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases) and look under **Assets** for the **Windows x64 ZIP** marked `win-x64.zip`.
2. Right-click the ZIP and choose **Extract All**.
3. Open the extracted **FPV Chase & Tag** folder and double-click `FPVChaseAndTag.exe`. Review the Windows component terms on first launch.

The portable app includes .NET. The ZIP is unsigned. [First launch help](SUPPORT.md#first-launch) · [Build from source](CONTRIBUTING.md#build-from-source)

<details>
<summary>Windows blocked the download?</summary>

Only for a [verified ZIP](SUPPORT.md#first-launch) from a source you trust, right-click the ZIP before extraction and choose **Properties → General → Unblock → Apply**. If there’s no checkbox, skip this step. If the source is uncertain, stop. Keep Windows protections on.

</details>

## Compatibility

| | Current support |
| --- | --- |
| PC | Windows x64 and the Steam edition of Uncrashed. The app interface is in English. |
| Rooms | If Visual C++ is missing, the app offers [Microsoft’s official download](SUPPORT.md#visual-c-for-rooms) when you create or join a room. |
| Telemetry | Solo tests on [build 26145167](docs/decisions/0013-game-build-compatibility-gate.md). The app checks the game executable too. Close Uncrashed before setup. If you see **Game update detected**, stop and [check support](SUPPORT.md#troubleshooting). |
| Multiplayer | The rules support 2–8 pilots. A real Uncrashed multiplayer-lobby match has not yet been recorded in the [validation evidence](docs/validation.md#open-limitations-before-v1). Keep the module out of multiplayer and public sessions. |

## FAQ

<details>
<summary><strong>Why is there no EXE in the ZIP I downloaded?</strong></summary>

GitHub’s **Code → Download ZIP** contains source files. Look for a Windows x64 ZIP under [Releases](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases).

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

[Build and test](CONTRIBUTING.md) · [Build with AI](docs/ai/README.md) · [Agent instructions](AGENTS.md) · [Documentation](docs/README.md) · [Changelog](CHANGELOG.md) · [Release checklist](docs/release-readiness.md) · [Security reports](SECURITY.md) · [Code of conduct](CODE_OF_CONDUCT.md)

## License

The owner reports the developer's permission for [free public distribution of the companion for private play among friends](docs/decisions/0008-real-two-player-integration-boundary.md#distribution-and-play). The project will not monetize it.

Original FPV Chase & Tag code, documentation, and project-created assets are licensed under [GNU GPL v3](LICENSE) (`GPL-3.0-only`). Third-party components and media retain their own licenses and notices in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) and the [asset provenance register](docs/legal/asset-provenance.md).

FPV Chase & Tag is an unofficial community companion. It is independent of Luminite, Uncrashed, Valve, Steam, Epic Games and Cloudflare.

Use the companion at your own risk. It comes without warranty to the extent permitted by law. See [GPL sections 15–17](LICENSE) for the warranty and liability terms.
