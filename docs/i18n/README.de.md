# UNCRASHED-FPV-Chase-and-Tag

<p align="center">
  <a href="../../README.md">English</a> · <a href="README.fr.md">Français</a> · <strong>Deutsch</strong> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.it.md">Italiano</a> · <a href="README.ko.md">한국어</a> · <a href="README.pt-BR.md">Português (Brasil)</a> · <a href="README.es.md">Español</a> · <a href="README.ru.md">Русский</a> · <a href="README.uk.md">Українська</a>
</p>

<p align="center">
  <img src="../assets/hero.svg" alt="FPV Chase &amp; Tag" width="100%">
</p>

<p align="center">
  <img alt="Windows x64" src="https://img.shields.io/badge/platform-Windows%20x64-0078D4?logo=windows11&logoColor=white">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white">
  <a href="../../LICENSE"><img alt="GPL-3.0 license" src="https://img.shields.io/badge/license-GPL--3.0-2EA44F"></a>
</p>

<p align="center"><strong>Einer jagt, die anderen fliegen gegen die Uhr. Für 2–8 Piloten in Uncrashed mit anpassbarem HUD.</strong></p>

<p align="center"><a href="#erste-schritte"><strong>Erste Schritte</strong></a> · <a href="https://github.com/Azotlikide/FPV-Chase-and-Tag/releases">Windows-Versionen</a> · <a href="../tour.md">HUD und Ergebnisse</a> · <a href="../roadmap.md">Roadmap</a> · <a href="../../SUPPORT.md">Hilfe</a></p>

## So läuft eine Verfolgung ab

Der blaue Flügel zeigt, wer gerade entkommt und Zeit sammelt. Das rote Fadenkreuz markiert die Jäger. Für einen Fang reicht es, nah genug heranzufliegen. Die Drohnen müssen sich nicht berühren.

### Classic

**Bei jedem Fang wechseln die beiden ihre Rollen.** Alex fängt Sam nach `00:20`. Zehn Sekunden später fängt Sam Alex und Sams Uhr läuft weiter. Nach weiteren zehn Sekunden auf der Flucht steht sie bei `00:30`. Wer insgesamt am längsten entkommt, gewinnt.

![Sam entkommt 20 Sekunden lang, jagt 10 Sekunden und entkommt weitere 10 Sekunden. Sam kommt auf 30 Sekunden, Alex auf 10.](../assets/classic-time.svg)

### Infection

**Wer gefangen wird, jagt mit.** Alex fängt Sam nach 20 Sekunden. Gemeinsam fangen sie Mia nach insgesamt 40 Sekunden. Mia hält in dieser Runde am längsten durch. Über alle Runden gewinnt die längste Gesamtüberlebenszeit.

![Alex jagt von Anfang an, Sam ab Sekunde 20. Mia überlebt 40 Sekunden.](../assets/infection-time.svg)

**Easy Hunter** · Der Gastgeber kann bei langer Verfolgung oder Punkterückstand des Jägers den Fangradius vergrößern.

## Erste Schritte

1. Suche unter [Releases](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases) → **Assets** die Windows-x64-Datei mit der Endung **win-x64.zip**.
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

Ja. Teile jeden Code privat mit einer vertrauten Person. Bei Weitergabe erstelle einen neuen Raum mit neuen Einladungen. [↗](../../SECURITY.md#if-a-secret-was-exposed)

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

[Selbst kompilieren](../../CONTRIBUTING.md#build-from-source) · [Mit KI bauen](../ai/README.md) · [AGENTS.md](../../AGENTS.md) · [Dokumentation](../README.md) · [Prüfergebnisse](../validation.md#open-limitations-before-v1) · [Changelog](../../CHANGELOG.md)

## Lizenz

Unabhängiges, inoffizielles Community-Projekt. Laut Projektleitung ist die kostenlose Verteilung für privates Spielen unter Freunden erlaubt. Keine Monetarisierung. Ohne Gewähr im gesetzlich zulässigen Umfang. Fremdkomponenten behalten ihre Lizenzen.

[GPL-3.0-only](../../LICENSE) · [Third-party notices](../../THIRD_PARTY_NOTICES.md) · [ADR 0008](../decisions/0008-real-two-player-integration-boundary.md#distribution-and-play)
