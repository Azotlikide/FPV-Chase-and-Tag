# UNCRASHED-FPV-Chase-and-Tag

<p align="center">
  <a href="../../README.md">English</a> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.it.md">Italiano</a> · <a href="README.ko.md">한국어</a> · <strong>Português (Brasil)</strong> · <a href="README.es.md">Español</a> · <a href="README.ru.md">Русский</a> · <a href="README.uk.md">Українська</a>
</p>

<p align="center">
  <img src="../assets/hero.svg" alt="FPV Chase &amp; Tag" width="100%">
</p>

<p align="center">
  <img alt="Windows x64" src="https://img.shields.io/badge/platform-Windows%20x64-0078D4?logo=windows11&logoColor=white">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white">
  <a href="../../LICENSE"><img alt="GPL-3.0 license" src="https://img.shields.io/badge/license-GPL--3.0-2EA44F"></a>
</p>

<p align="center"><strong>Um piloto persegue, os outros correm contra o relógio. Pega-pega para 2 a 8 pilotos no Uncrashed, com HUD personalizável.</strong></p>

<p align="center"><a href="#primeiros-passos"><strong>Primeiros passos</strong></a> · <a href="https://github.com/Azotlikide/FPV-Chase-and-Tag/releases">Versões para Windows</a> · <a href="../tour.md">HUD e resultados</a> · <a href="../roadmap.md">Planos</a> · <a href="../../SUPPORT.md">Ajuda</a></p>

## Como funciona a perseguição

A asa azul indica quem está fugindo e somando tempo. A mira vermelha indica quem está caçando. Para pegar outro piloto, basta chegar perto o suficiente. Os drones não precisam se tocar.

### Classic

**A cada captura, os dois pilotos trocam de papel.** Alex pega Sam aos `00:20`. Dez segundos depois, Sam pega Alex e seu cronômetro volta a correr. Com mais dez segundos de fuga, Sam chega a `00:30`. Ganha quem acumular mais tempo de fuga.

![Sam foge por 20 segundos, caça por 10 e foge por mais 10. Sam soma 30 segundos e Alex soma 10.](../assets/classic-time.svg)

### Infection

**Quem é pego passa a caçar também.** Alex pega Sam aos 20 segundos. Juntos, eles pegam Mia aos 40 segundos. Mia foi quem resistiu mais nessa rodada. Ganha quem somar mais tempo de sobrevivência em todas as rodadas.

![Alex começa caçando. Sam se junta à caçada aos 20 segundos. Mia resiste por 40 segundos.](../assets/infection-time.svg)

**Easy Hunter** · O anfitrião pode ampliar o raio de captura quando a perseguição se prolonga ou o caçador está atrás no placar.

## Primeiros passos

1. Em [Releases](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases) → **Assets**, procure o ZIP para Windows x64 com o nome terminado em **win-x64.zip**.
2. Clique com o botão direito no ZIP e selecione **Extrair Tudo**.
3. Abra a pasta extraída **FPV Chase & Tag** e clique duas vezes em `FPVChaseAndTag.exe`. Na primeira vez que abrir o aplicativo, leia os termos dos componentes do Windows.

O .NET já vem incluído. O ZIP portátil não tem assinatura digital. [Ajuda](../../SUPPORT.md#first-launch)

<details>
<summary>O Windows bloqueou o arquivo?</summary>

Somente se você verificou o ZIP e confia na origem, clique com o botão direito antes da extração e escolha **Propriedades → Geral → Desbloquear → Aplicar**. Se a caixa não aparecer, pule essa etapa. Mantenha as proteções do Windows ativadas.

</details>

## Compatibilidade

- Windows x64 e Uncrashed da Steam. A interface do aplicativo está em inglês.
- Se faltar o Visual C++ para criar ou entrar em uma sala, o aplicativo oferece o download oficial da Microsoft.
- Telemetria restrita a testes solo autorizados na versão [26145167](../decisions/0013-game-build-compatibility-gate.md). Feche o jogo antes de configurar.
- Salas compartilhadas ainda não foram validadas. Não use o módulo em sessões públicas ou multijogador.

## Perguntas frequentes

<details>
<summary><strong>Por que não encontro o EXE?</strong></summary>

**Code → Download ZIP** contém o código-fonte. Procure o ZIP para Windows entre os arquivos da versão. [↗](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases)

</details>

<details>
<summary><strong>Abrir o aplicativo modifica o jogo?</strong></summary>

Não. A configuração separada da telemetria pode baixar e verificar o UE4SS 3.0.1 com sua permissão. [↗](../ui.md#manage-telemetry)

</details>

<details>
<summary><strong>Preciso de uma conta? O que os outros veem?</strong></summary>

Não é preciso outra conta. Novos perfis compartilham nome e avatar da Steam. Desative em **Settings → Diagnostics & privacy** para aparecer como Pilot. A conexão direta pode revelar seu IP. [↗](../../PRIVACY.md)

</details>

<details>
<summary><strong>Outra pessoa pode usar meu convite?</strong></summary>

Sim. Envie cada código em particular a uma pessoa de confiança. Se vazar, recrie a sala e os convites. [↗](../../SECURITY.md#if-a-secret-was-exposed)

</details>

<details>
<summary><strong>Por que um código válido falha?</strong></summary>

Algumas redes bloqueiam a conexão direta autenticada e criptografada. Não há retransmissão alternativa. Mantenha o firewall ativo e consulte o código do erro. [↗](../../SUPPORT.md#troubleshooting)

</details>

<details>
<summary><strong>Como remover tudo?</strong></summary>

Feche o Uncrashed, remova o módulo instalado em **Telemetry → Uninstall**, feche o aplicativo e exclua a pasta. [↗](../../SUPPORT.md#uninstall)

</details>

## Conexão entre pilotos

A Cloudflare ajuda os participantes a se encontrar. Os dados do jogo circulam diretamente entre eles. O anfitrião define capturas, papéis e pontuações. Trajetórias e placares não passam pela Cloudflare. [↗](../networking.md)

![Cloudflare · Conexão entre pilotos](../assets/connection-guide.svg)

## Desenvolvimento

[Compilar o código-fonte](../../CONTRIBUTING.md#build-from-source) · [Compilar com IA](../ai/README.md) · [AGENTS.md](../../AGENTS.md) · [Documentação](../README.md) · [Validação](../validation.md#open-limitations-before-v1) · [Changelog](../../CHANGELOG.md)

## Licença

Projeto independente e não oficial. Segundo o responsável, a distribuição gratuita para partidas privadas entre amigos foi autorizada. Sem monetização e sem garantia nos limites da lei. Componentes de terceiros mantêm suas licenças.

[GPL-3.0-only](../../LICENSE) · [Third-party notices](../../THIRD_PARTY_NOTICES.md) · [ADR 0008](../decisions/0008-real-two-player-integration-boundary.md#distribution-and-play)
