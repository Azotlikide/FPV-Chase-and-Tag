# UNCRASHED-FPV-Chase-and-Tag

<p align="center">
  <a href="../../README.md">English</a> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.it.md">Italiano</a> · <a href="README.ko.md">한국어</a> · <a href="README.pt-BR.md">Português (Brasil)</a> · <strong>Español</strong> · <a href="README.ru.md">Русский</a> · <a href="README.uk.md">Українська</a>
</p>

<p align="center">
  <img src="../assets/hero.svg" alt="FPV Chase &amp; Tag" width="100%">
</p>

<p align="center">
  <img alt="Windows x64" src="https://img.shields.io/badge/platform-Windows%20x64-0078D4?logo=windows11&logoColor=white">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white">
  <a href="../../LICENSE"><img alt="GPL-3.0 license" src="https://img.shields.io/badge/license-GPL--3.0-2EA44F"></a>
</p>

<p align="center"><strong>Uno persigue, los demás corren contra el reloj. Juega al pilla-pilla en Uncrashed con 2 a 8 pilotos y un HUD personalizable.</strong></p>

<p align="center"><a href="#primeros-pasos"><strong>Primeros pasos</strong></a> · <a href="https://github.com/Azotlikide/FPV-Chase-and-Tag/releases">Versiones para Windows</a> · <a href="../tour.md">HUD y resultados</a> · <a href="../roadmap.md">Hoja de ruta</a> · <a href="../../SUPPORT.md">Ayuda</a></p>

## Así funciona una persecución

El ala azul indica quién escapa y suma tiempo. La mira roja señala a los cazadores. Basta con acercarse lo suficiente para atrapar a otro piloto. Los drones no tienen que tocarse.

### Classic

**Al atrapar a otro piloto, intercambiáis los papeles.** Alex atrapa a Sam a los `00:20`. Diez segundos después, Sam atrapa a Alex y su reloj vuelve a correr. Diez segundos más de huida y Sam llega a `00:30`. Gana quien acumule más tiempo de huida.

![Sam escapa durante 20 segundos, persigue a Alex durante 10 y vuelve a escapar durante 10. Sam suma 30 segundos y Alex 10.](../assets/classic-time.svg)

### Infection

**Cada piloto atrapado se une a la caza.** Alex atrapa a Sam a los 20 segundos. Juntos atrapan a Mia a los 40 segundos. Mia es quien más aguanta en esta ronda. Gana quien acumule más tiempo de supervivencia entre todas las rondas.

![Alex empieza la caza. Sam se une a los 20 segundos y Mia sobrevive 40 segundos.](../assets/infection-time.svg)

**Easy Hunter** · El anfitrión puede ampliar el radio de captura si la persecución se alarga o el cazador va por detrás en el marcador.

## Primeros pasos

1. En [Releases](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases) → **Assets**, busca el ZIP de Windows x64 cuyo nombre termina en **win-x64.zip**.
2. Haz clic derecho en el ZIP y elige **Extraer todo**.
3. Abre la carpeta extraída **FPV Chase & Tag** y haz doble clic en `FPVChaseAndTag.exe`. La primera vez que abras la aplicación, lee las condiciones de los componentes de Windows.

Incluye .NET. El ZIP portátil no está firmado. [Ayuda](../../SUPPORT.md#first-launch)

<details>
<summary>¿Windows bloquea el archivo?</summary>

Solo si has verificado el ZIP y confías en su origen, haz clic derecho antes de extraerlo y elige **Propiedades → General → Desbloquear → Aplicar**. Si la casilla no aparece, omite este paso. Mantén activas las protecciones de Windows.

</details>

## Compatibilidad

- Windows x64 y la edición de Steam de Uncrashed. La interfaz está en inglés.
- Si falta Visual C++ para conectarte a una sala, la aplicación te ofrece la descarga oficial de Microsoft.
- La telemetría se limita a pruebas individuales autorizadas en la versión [26145167](../decisions/0013-game-build-compatibility-gate.md). Cierra el juego antes de configurarla.
- Falta comprobar las salas compartidas. No uses el módulo en multijugador ni en sesiones públicas.

## Preguntas frecuentes

<details>
<summary><strong>¿Por qué falta el EXE?</strong></summary>

**Code → Download ZIP** contiene el código fuente. Busca el ZIP de Windows entre los archivos de la versión. [↗](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases)

</details>

<details>
<summary><strong>¿Se modifica el juego al abrir la aplicación?</strong></summary>

No. La telemetría se configura por separado y puede descargar y verificar UE4SS 3.0.1 con tu permiso. [↗](../ui.md#manage-telemetry)

</details>

<details>
<summary><strong>¿Necesito una cuenta? ¿Qué ven los demás?</strong></summary>

No necesitas otra cuenta. Los perfiles nuevos comparten el nombre y avatar de Steam. Desactívalo en **Settings → Diagnostics & privacy** para aparecer como Pilot. La conexión directa puede revelar tu IP. [↗](../../PRIVACY.md)

</details>

<details>
<summary><strong>¿Puede otra persona usar mi invitación?</strong></summary>

Sí. Envía cada código por privado a una sola persona de confianza. Si se filtra, vuelve a crear la sala y las invitaciones. [↗](../../SECURITY.md#if-a-secret-was-exposed)

</details>

<details>
<summary><strong>¿Por qué falla un código válido?</strong></summary>

Algunas redes bloquean la conexión directa autenticada y cifrada. No hay un servidor de retransmisión alternativo. Mantén activo el cortafuegos y consulta el código de error. [↗](../../SUPPORT.md#troubleshooting)

</details>

<details>
<summary><strong>¿Cómo lo desinstalo todo?</strong></summary>

Cierra Uncrashed, quita el módulo si lo instalaste mediante **Telemetry → Uninstall**, cierra la aplicación y elimina su carpeta. [↗](../../SUPPORT.md#uninstall)

</details>

## Conexión entre pilotos

Cloudflare facilita el contacto. Los pilotos intercambian los datos del juego directamente. El anfitrión decide capturas, papeles y puntos. Las trayectorias y puntuaciones no pasan por Cloudflare. [↗](../networking.md)

![Cloudflare · Conexión entre pilotos](../assets/connection-guide.svg)

## Desarrollo y contribuciones

[Compilar el código](../../CONTRIBUTING.md#build-from-source) · [Compilar con IA](../ai/README.md) · [AGENTS.md](../../AGENTS.md) · [Documentación](../README.md) · [Validación](../validation.md#open-limitations-before-v1) · [Changelog](../../CHANGELOG.md)

## Licencia

Proyecto comunitario independiente y no oficial. El responsable indica que se autorizó la distribución gratuita para partidas privadas entre amigos. Sin monetización ni garantías en la medida permitida por la ley. Los componentes de terceros conservan sus licencias.

[GPL-3.0-only](../../LICENSE) · [Third-party notices](../../THIRD_PARTY_NOTICES.md) · [ADR 0008](../decisions/0008-real-two-player-integration-boundary.md#distribution-and-play)
