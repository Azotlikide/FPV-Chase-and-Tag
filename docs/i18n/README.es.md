# UNCRASHED-FPV-Chase-and-Tag

<p align="center">
  <a href="../../README.md">English</a> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.it.md">Italiano</a> · <a href="README.ko.md">한국어</a> · <a href="README.pt-BR.md">Português (Brasil)</a> · <strong>Español</strong> · <a href="README.ru.md">Русский</a> · <a href="README.uk.md">Українська</a>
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
  <strong>Un piloto persigue y los demás vuelan contrarreloj.</strong><br>
  FPV Chase &amp; Tag para <em>Uncrashed: FPV Drone Simulator</em> · De 2 a 8 pilotos · HUD personalizable
</p>

<p align="center"><a href="#primeros-pasos"><strong>Primeros pasos</strong></a> · <a href="https://github.com/Azotlikide/FPV-Chase-and-Tag/releases">Versiones para Windows</a> · <a href="../tour.md">HUD y resultados</a> · <a href="../roadmap.md">Hoja de ruta</a> · <a href="../../SUPPORT.md">Ayuda</a></p>

## Así funciona una persecución

El rojo persigue al azul. Para atrapar a otro piloto, basta con acercarte a su dron. No hace falta que los drones se toquen.

### Classic

Player A persigue a Player B. En cuanto lo atrapa, **Player B pasa a perseguir a Player A.** Gana quien acumule más tiempo huyendo.

![Player A adelanta a Player B. Los drones intercambian colores y Player B inicia la persecución.](../assets/classic-chase.gif)

### Infection

Cada piloto atrapado se une a la caza. Player A atrapa a Player B y **los dos persiguen a Player C.** Gana quien acumule más tiempo de supervivencia entre todas las rondas.

![Player A atrapa a Player B. Los dos drones rojos persiguen a Player C.](../assets/infection-chase.gif)

**Easy Hunter** · El anfitrión puede ampliar el radio de captura si la persecución se alarga o el cazador va por detrás en el marcador.

## Primeros pasos

1. **[Descargar el ZIP para Windows x64](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases/download/v1.0.0/FPVChaseAndTag-1.0.0-win-x64.zip)** · [Condiciones de los componentes de Windows](../../packaging/app/WINDOWS-COMPONENTS.txt)
2. Haz clic derecho en el ZIP y elige **Extraer todo**.
3. Abre la carpeta extraída **FPV Chase & Tag** y haz doble clic en `FPVChaseAndTag.exe`. La primera vez que abras la aplicación, lee las condiciones de los componentes de Windows.

Incluye .NET. El ZIP portátil no está firmado. [Ayuda](../../SUPPORT.md#first-launch)

<details>
<summary>¿Windows bloquea el archivo?</summary>

Solo si has verificado el ZIP y confías en su origen, haz clic derecho antes de extraerlo y elige **Propiedades → General → Desbloquear → Aplicar**. Si la casilla no aparece, omite este paso. Mantén activas las protecciones de Windows.

</details>

## Compatibilidad

- Windows x64 y la edición de Steam de Uncrashed. La interfaz está en inglés.
- Si falta Visual C++ al crear una sala o al unirte a ella, la aplicación te ofrece la descarga oficial de Microsoft.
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

[Compilar el código](../../CONTRIBUTING.md#build-from-source) · [Compilar con IA](../ai/README.md) · [AGENTS.md](../../AGENTS.md) · [Documentación](../README.md) · [Validación](../validation.md#open-limitations) · [Changelog](../../CHANGELOG.md)

## Licencia

Creé FPV Chase & Tag para jugar al pilla-pilla con amigos en Uncrashed. [Distribuyo la aplicación gratis](../decisions/0008-real-two-player-integration-boundary.md#distribution-and-play) para partidas privadas y no gano dinero con ella.

FPV Chase & Tag es un proyecto independiente y no oficial. Los componentes de terceros conservan sus propias licencias. La aplicación se ofrece sin garantías en la medida en que lo permita la ley.

[GPL-3.0-only](../../LICENSE) · [Licencias y avisos de terceros](../../THIRD_PARTY_NOTICES.md)
