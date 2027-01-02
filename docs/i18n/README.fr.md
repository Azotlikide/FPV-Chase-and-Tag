# UNCRASHED-FPV-Chase-and-Tag

<p align="center">
  <a href="../../README.md">English</a> · <strong>Français</strong> · <a href="README.de.md">Deutsch</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.it.md">Italiano</a> · <a href="README.ko.md">한국어</a> · <a href="README.pt-BR.md">Português (Brasil)</a> · <a href="README.es.md">Español</a> · <a href="README.ru.md">Русский</a> · <a href="README.uk.md">Українська</a>
</p>

<p align="center">
  <img src="../assets/hero.svg" alt="FPV Chase &amp; Tag" width="100%">
</p>

<p align="center">
  <img alt="Windows x64" src="https://img.shields.io/badge/platform-Windows%20x64-0078D4?logo=windows11&logoColor=white">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white">
  <a href="../../LICENSE"><img alt="GPL-3.0 license" src="https://img.shields.io/badge/license-GPL--3.0-2EA44F"></a>
</p>

<p align="center"><strong>Un pilote chasse, les autres jouent contre la montre. De 2 à 8 pilotes dans Uncrashed, avec un HUD personnalisable.</strong></p>

<p align="center"><a href="#démarrage-rapide"><strong>Démarrage rapide</strong></a> · <a href="https://github.com/Azotlikide/FPV-Chase-and-Tag/releases">Versions Windows</a> · <a href="../tour.md">HUD et résultats</a> · <a href="../roadmap.md">Feuille de route</a> · <a href="../../SUPPORT.md">Aide</a></p>

## Comment se déroule une poursuite ?

L’aile bleue indique qui s’échappe et marque des points. La cible rouge indique qui chasse. Pour capturer un pilote, il suffit de s’approcher assez près de son drone, sans avoir à le toucher.

### Classic

**À chaque capture, les rôles s’inversent.** Alex attrape Sam au bout de `00:20`. Dix secondes plus tard, Sam rattrape Alex et son chrono repart. Encore dix secondes de fuite et Sam passe à `00:30`. Le pilote qui cumule le plus de temps en fuite gagne.

![Sam fuit pendant 20 secondes, chasse pendant 10 secondes, puis fuit encore 10 secondes. Sam totalise 30 secondes et Alex 10.](../assets/classic-time.svg)

### Infection

**Chaque pilote attrapé rejoint les chasseurs.** Alex attrape Sam au bout de 20 secondes. Ensemble, ils rattrapent Mia à la 40ᵉ seconde. Mia a tenu le plus longtemps sur cette manche. Pour gagner la partie, il faut cumuler le plus de temps de survie sur l’ensemble des manches.

![Alex chasse dès le départ. Sam rejoint Alex après 20 secondes. Mia tient 40 secondes.](../assets/infection-time.svg)

**Easy Hunter** · L’hôte peut élargir le rayon de capture si la poursuite s’éternise ou si le chasseur est en retard au score.

## Démarrage rapide

1. Dans [Releases](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases), ouvre **Assets** et cherche le ZIP Windows x64 dont le nom se termine par **win-x64.zip**.
2. Fais un clic droit sur le ZIP et choisis **Extraire tout**.
3. Ouvre le dossier extrait **FPV Chase & Tag** et double-clique sur `FPVChaseAndTag.exe`. Au premier lancement, lis les conditions des composants Windows.

.NET est inclus. Le ZIP portable n’est pas signé. [Aide](../../SUPPORT.md#first-launch)

<details>
<summary>Windows bloque le fichier ?</summary>

Seulement si tu as vérifié le ZIP et si tu fais confiance à sa provenance, fais un clic droit dessus avant l’extraction, puis **Propriétés → Général → Débloquer → Appliquer**. Si la case est absente, passe cette étape. Garde les protections Windows actives.

</details>

## Compatibilité

- Windows x64 et l’édition Steam d’Uncrashed. L’interface de l’application est en anglais.
- Si Visual C++ manque pour créer ou rejoindre un salon, l’application propose le téléchargement officiel de Microsoft.
- Télémétrie limitée aux essais solo autorisés sur la version [26145167](../decisions/0013-game-build-compatibility-gate.md). Ferme le jeu avant la configuration.
- Le fonctionnement en salon partagé reste à vérifier. N’utilise pas le module en multijoueur ni en session publique.

## Questions fréquentes

<details>
<summary><strong>Pourquoi le ZIP ne contient-il aucun exécutable ?</strong></summary>

**Code → Download ZIP** contient les sources. Pour l’application, cherche le ZIP Windows dans les fichiers de la version. [↗](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases)

</details>

<details>
<summary><strong>Ouvrir l’application modifie-t-il le jeu ?</strong></summary>

Non. L’installation de la télémétrie demande ton accord et peut télécharger puis vérifier UE4SS 3.0.1. [↗](../ui.md#manage-telemetry)

</details>

<details>
<summary><strong>Ai-je besoin d’un compte ? Que voient les autres ?</strong></summary>

Pas de compte supplémentaire. Par défaut, un nouveau profil partage ton nom et ton avatar Steam. Désactive le partage dans **Settings → Diagnostics & privacy** pour apparaître comme Pilot. La connexion directe peut révéler ton adresse IP. [↗](../../PRIVACY.md)

</details>

<details>
<summary><strong>Quelqu’un peut-il utiliser mon invitation ?</strong></summary>

Oui. Envoie chaque code en privé à une seule personne de confiance. Si un code fuite, recrée le salon et renouvelle les invitations. [↗](../../SECURITY.md#if-a-secret-was-exposed)

</details>

<details>
<summary><strong>Pourquoi la connexion échoue-t-elle malgré un code valide ?</strong></summary>

Certains réseaux bloquent la liaison directe chiffrée et authentifiée. Aucun relais de secours n’est prévu. Garde le pare-feu actif et consulte le code d’erreur. [↗](../../SUPPORT.md#troubleshooting)

</details>

<details>
<summary><strong>Comment tout désinstaller ?</strong></summary>

Ferme Uncrashed, retire d’abord le module via **Telemetry → Uninstall** si nécessaire, puis ferme l’application et supprime son dossier. [↗](../../SUPPORT.md#uninstall)

</details>

## Connexion entre pilotes

Cloudflare met les participants en relation. Les données de jeu circulent directement entre eux. L’hôte décide des captures, des rôles et des scores. Cloudflare ne reçoit ni trajectoires ni scores. [↗](../networking.md)

![Cloudflare · Connexion entre pilotes](../assets/connection-guide.svg)

## Compiler et contribuer

[Compiler les sources](../../CONTRIBUTING.md#build-from-source) · [Compiler avec une IA](../ai/README.md) · [AGENTS.md](../../AGENTS.md) · [Documentation](../README.md) · [Validations](../validation.md#open-limitations-before-v1) · [Changelog](../../CHANGELOG.md)

## Licence

Projet communautaire indépendant et non officiel. Le responsable indique avoir obtenu l’autorisation de distribuer gratuitement l’application pour jouer en privé entre amis. Aucune monétisation. Utilisation sans garantie dans les limites prévues par la loi. Les composants tiers conservent leurs licences.

[GPL-3.0-only](../../LICENSE) · [Third-party notices](../../THIRD_PARTY_NOTICES.md) · [ADR 0008](../decisions/0008-real-two-player-integration-boundary.md#distribution-and-play)
