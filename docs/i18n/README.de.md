# UNCRASHED-FPV-Chase-and-Tag

<p align="center">
  <a href="../../README.md">English</a> · <a href="README.fr.md">Français</a> · <strong>Deutsch</strong> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.it.md">Italiano</a> · <a href="README.ko.md">한국어</a> · <a href="README.pt-BR.md">Português (Brasil)</a> · <a href="README.es.md">Español</a> · <a href="README.ru.md">Русский</a> · <a href="README.uk.md">Українська</a>
</p>

<p align="center">
  <img src="../assets/hero.svg" alt="FPV Chase &amp; Tag · Uncrashed: FPV Drone Simulator" width="100%">
</p>

<p align="center">
  <img alt="Windows x64" src="https://img.shields.io/badge/platform-Windows%20x64-0078D4?logo=windows11&logoColor=white">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white">
  <a href="../../LICENSE"><img alt="GPL-3.0 license" src="https://img.shields.io/badge/license-GPL--3.0-2EA44F"></a>
</p>

<p align="center">
  <strong>Einer jagt, die anderen fliegen gegen die Uhr.</strong><br>
  FPV Chase &amp; Tag für <em>Uncrashed: FPV Drone Simulator</em> · 2–8 Piloten · Anpassbares HUD
</p>

<p align="center"><a href="#erste-schritte"><strong>Erste Schritte</strong></a> · <a href="https://github.com/Azotlikide/FPV-Chase-and-Tag/releases">Windows-Versionen</a> · <a href="../tour.md">HUD und Ergebnisse</a> · <a href="../roadmap.md">Roadmap</a> · <a href="../../SUPPORT.md">Hilfe</a></p>

## So läuft eine Verfolgung ab

Rot jagt Blau. Um jemanden zu fangen, musst du nur nah genug an die andere Drohne heranfliegen. Die Drohnen müssen sich nicht berühren.

### Classic

Player A jagt Player B. Sobald Player A aufholt, **jagt Player B hinter Player A her.** Wer insgesamt am längsten entkommt, gewinnt.

![Player A überholt Player B. Die Farben wechseln und Player B nimmt die Verfolgung auf.](../assets/classic-chase.gif)

### Infection

Wer gefangen wird, jagt mit. Player A fängt Player B und **beide jagen jetzt Player C.** Wer über alle Runden hinweg die längste Überlebenszeit sammelt, gewinnt.

![Player A fängt Player B. Beide roten Drohnen verfolgen nun Player C.](../assets/infection-chase.gif)

**Easy Hunter** · Der Gastgeber kann bei langer Verfolgung oder Punkterückstand des Jägers den Fangradius vergrößern.

## Erste Schritte

1. **[ZIP für Windows x64 herunterladen](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases/download/v1.0.0/FPVChaseAndTag-1.0.0-win-x64.zip)** · [Bedingungen für Windows-Komponenten](../../packaging/app/WINDOWS-COMPONENTS.txt)
2. Klicke mit der rechten Maustaste auf die ZIP-Datei und wähle **Alle extrahieren**.
3. Öffne den entpackten Ordner **FPV Chase & Tag** und starte `FPVChaseAndTag.exe` per Doppelklick. Lies beim ersten Start die Bedingungen für die Windows-Komponenten.

.NET ist enthalten. Das portable ZIP-Archiv ist nicht signiert. [Hilfe](../../SUPPORT.md#first-launch)

<details>
<summary>Windows blockiert das Archiv?</summary>

Nur bei einer geprüften ZIP-Datei aus vertrauenswürdiger Quelle vor dem Entpacken rechtsklicken und **Eigenschaften → Allgemein → Zulassen → Übernehmen** wählen. Fehlt das Kästchen, überspringe den Schritt. Lass den Windows-Schutz aktiv.

</details>

## Kompatibilität

- Windows x64 und die Steam-Version von Uncrashed. Die App ist auf Englisch.
- Fehlt Visual C++ für den Mehrspielermodus, bietet die App den Download direkt bei Microsoft an.
- Telemetrie nur für genehmigte Solotests mit Build [26145167](../decisions/0013-game-build-compatibility-gate.md). Schließe das Spiel vor der Einrichtung.
- Gemeinsame Lobbys sind noch nicht bestätigt. Verwende das Modul weder im Mehrspielerbetrieb noch in öffentlichen Sitzungen.

## Häufige Fragen

<details>
<summary><strong>Warum fehlt die EXE?</strong></summary>

**Code → Download ZIP** enthält den Quellcode. Das Windows-Paket findest du bei den Versionsdateien. [↗](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases)

</details>

<details>
<summary><strong>Ändert der Start die Spieldateien?</strong></summary>

Nein. Erst die getrennte Telemetrieeinrichtung kann mit deiner Zustimmung UE4SS 3.0.1 laden und prüfen. [↗](../ui.md#manage-telemetry)

</details>

<details>
<summary><strong>Brauche ich ein Konto? Was sehen andere?</strong></summary>

Kein zusätzliches Konto. Neue Profile teilen Steam-Namen und Avatar. Deaktiviere das unter **Settings → Diagnostics & privacy**, um als Pilot zu erscheinen. Direkte Verbindungen können deine IP-Adresse offenlegen. [↗](../../PRIVACY.md)

</details>

<details>
<summary><strong>Kann jemand meine Einladung benutzen?</strong></summary>

Ja. Teile jeden Code privat mit einer vertrauten Person. Falls der Code in falsche Hände gerät, erstelle einen neuen Raum und verschicke neue Einladungen. [↗](../../SECURITY.md#if-a-secret-was-exposed)

</details>

<details>
<summary><strong>Warum funktioniert ein gültiger Code nicht?</strong></summary>

Manche Netze blockieren die authentifizierte, verschlüsselte Direktverbindung. Es gibt kein Ausweichrelais. Lass die Firewall aktiv und prüfe den Fehlercode. [↗](../../SUPPORT.md#troubleshooting)

</details>

<details>
<summary><strong>Wie entferne ich alles?</strong></summary>

Schließe Uncrashed, entferne das installierte Modul über **Telemetry → Uninstall**, beende die App und lösche ihren Ordner. [↗](../../SUPPORT.md#uninstall)

</details>

## Verbindung zwischen Piloten

Cloudflare vermittelt den Kontakt. Die Piloten tauschen Spieldaten direkt aus. Der Gastgeber entscheidet über Fänge, Rollen und Punkte. Flugbahnen und Punkte gehen nicht an Cloudflare. [↗](../networking.md)

![Cloudflare · Verbindung zwischen Piloten](../assets/connection-guide.svg)

## Entwicklung

[Selbst kompilieren](../../CONTRIBUTING.md#build-from-source) · [Mit KI bauen](../ai/README.md) · [AGENTS.md](../../AGENTS.md) · [Dokumentation](../README.md) · [Prüfergebnisse](../validation.md#open-limitations) · [Changelog](../../CHANGELOG.md)

## Lizenz

Ich habe FPV Chase & Tag entwickelt, um mit Freunden in Uncrashed Fangen zu spielen. Ich [stelle die App für private Runden kostenlos zur Verfügung](../decisions/0008-real-two-player-integration-boundary.md#distribution-and-play) und verdiene damit kein Geld.

FPV Chase & Tag ist ein unabhängiges, inoffizielles Projekt. Für Komponenten von Drittanbietern gelten deren eigene Lizenzen. Die App wird ohne Gewähr bereitgestellt, soweit gesetzlich zulässig.

[GPL-3.0-only](../../LICENSE) · [Lizenzhinweise zu Drittanbietern](../../THIRD_PARTY_NOTICES.md)
