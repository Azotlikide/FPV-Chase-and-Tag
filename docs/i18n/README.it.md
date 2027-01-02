# UNCRASHED-FPV-Chase-and-Tag

<p align="center">
  <a href="../../README.md">English</a> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <strong>Italiano</strong> · <a href="README.ko.md">한국어</a> · <a href="README.pt-BR.md">Português (Brasil)</a> · <a href="README.es.md">Español</a> · <a href="README.ru.md">Русский</a> · <a href="README.uk.md">Українська</a>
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
  <strong>Un pilota insegue, gli altri volano contro il tempo.</strong><br>
  FPV Chase &amp; Tag per <em>Uncrashed: FPV Drone Simulator</em> · Da 2 a 8 piloti · HUD personalizzabile
</p>

<p align="center"><a href="#primi-passi"><strong>Primi passi</strong></a> · <a href="https://github.com/Azotlikide/FPV-Chase-and-Tag/releases">Versioni Windows</a> · <a href="../tour.md">HUD e risultati</a> · <a href="../roadmap.md">Roadmap</a> · <a href="../../SUPPORT.md">Assistenza</a></p>

## Come funziona l’inseguimento

Il drone rosso insegue quello blu. Per prendere un altro pilota basta avvicinarsi al suo drone, anche senza toccarlo.

### Classic

Player A insegue Player B. Appena lo prende, **è Player B a inseguire Player A.** Vince chi passa più tempo in fuga.

![Player A supera Player B. I droni si scambiano i colori e Player B parte all’inseguimento.](../assets/classic-chase.gif)

### Infection

Chi viene preso si unisce alla caccia. Player A prende Player B e **insieme inseguono Player C.** Vince chi accumula più tempo di sopravvivenza sommando tutti i round.

![Player A prende Player B. I due droni rossi inseguono Player C.](../assets/infection-chase.gif)

**Easy Hunter** · L’host può ampliare il raggio di cattura se l’inseguimento si prolunga o il cacciatore è indietro nel punteggio.

## Primi passi

1. **[Scarica lo ZIP per Windows x64](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases/download/v1.0.0/FPVChaseAndTag-1.0.0-win-x64.zip)** · [Condizioni dei componenti Windows](../../packaging/app/WINDOWS-COMPONENTS.txt)
2. Fai clic destro sullo ZIP e scegli **Estrai tutto**.
3. Apri la cartella estratta **FPV Chase & Tag** e fai doppio clic su `FPVChaseAndTag.exe`. Al primo avvio leggi le condizioni dei componenti di Windows.

.NET è incluso. Lo ZIP portatile non è firmato. [Assistenza](../../SUPPORT.md#first-launch)

<details>
<summary>Windows blocca il file?</summary>

Solo se hai verificato lo ZIP e ti fidi della fonte, prima di estrarlo fai clic destro e scegli **Proprietà → Generale → Annulla blocco → Applica**. Se la casella manca, salta il passaggio. Lascia attive le protezioni di Windows.

</details>

## Compatibilità

- Windows x64 ed edizione Steam di Uncrashed. L’interfaccia è in inglese.
- Se manca Visual C++ per creare una stanza o entrarci, l’app propone il download ufficiale di Microsoft.
- Telemetria limitata ai test individuali autorizzati sulla build [26145167](../decisions/0013-game-build-compatibility-gate.md). Chiudi il gioco prima di configurarla.
- Le lobby condivise restano da verificare. Non usare il modulo in multigiocatore o in sessioni pubbliche.

## Domande frequenti

<details>
<summary><strong>Perché manca il file EXE?</strong></summary>

**Code → Download ZIP** contiene i sorgenti. Cerca lo ZIP Windows tra gli allegati della versione. [↗](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases)

</details>

<details>
<summary><strong>L’avvio modifica il gioco?</strong></summary>

No. L’installazione separata della telemetria può scaricare e verificare UE4SS 3.0.1 con il tuo consenso. [↗](../ui.md#manage-telemetry)

</details>

<details>
<summary><strong>Serve un account? Cosa vedono gli altri?</strong></summary>

Nessun account aggiuntivo. I nuovi profili condividono nome e avatar Steam. Disattiva la condivisione in **Settings → Diagnostics & privacy** per apparire come Pilot. Il collegamento diretto può rivelare il tuo IP. [↗](../../PRIVACY.md)

</details>

<details>
<summary><strong>Altri possono usare il mio invito?</strong></summary>

Sì. Invia ciascun codice in privato a una sola persona fidata. In caso di divulgazione, ricrea la stanza e gli inviti. [↗](../../SECURITY.md#if-a-secret-was-exposed)

</details>

<details>
<summary><strong>Perché un codice valido non funziona?</strong></summary>

Alcune reti bloccano il collegamento diretto autenticato e cifrato. Non è previsto un relay alternativo. Lascia attivo il firewall e controlla il codice di errore. [↗](../../SUPPORT.md#troubleshooting)

</details>

<details>
<summary><strong>Come disinstallo tutto?</strong></summary>

Chiudi Uncrashed, rimuovi il modulo se installato con **Telemetry → Uninstall**, chiudi l’app e cancella la cartella. [↗](../../SUPPORT.md#uninstall)

</details>

## Connessione tra piloti

Cloudflare facilita il contatto. I piloti si scambiano direttamente i dati. L’host decide catture, ruoli e punteggi. Traiettorie e punteggi non passano da Cloudflare. [↗](../networking.md)

![Cloudflare · Connessione tra piloti](../assets/connection-guide.svg)

## Sviluppo e contributi

[Compilare dai sorgenti](../../CONTRIBUTING.md#build-from-source) · [Compilare con l’IA](../ai/README.md) · [AGENTS.md](../../AGENTS.md) · [Documentazione](../README.md) · [Verifiche](../validation.md#open-limitations) · [Changelog](../../CHANGELOG.md)

## Licenza

Ho creato FPV Chase & Tag per giocare ad acchiapparella con gli amici in Uncrashed. [Distribuisco gratuitamente l’app](../decisions/0008-real-two-player-integration-boundary.md#distribution-and-play) per le partite private e non ne ricavo alcun guadagno.

FPV Chase & Tag è un progetto indipendente e non ufficiale. I componenti di terze parti mantengono le proprie licenze. L’app è fornita senza garanzie nei limiti consentiti dalla legge.

[GPL-3.0-only](../../LICENSE) · [Licenze e avvisi di terze parti](../../THIRD_PARTY_NOTICES.md)
