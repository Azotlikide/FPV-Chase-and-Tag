# UNCRASHED-FPV-Chase-and-Tag

<p align="center">
  <a href="../../README.md">English</a> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.it.md">Italiano</a> · <a href="README.ko.md">한국어</a> · <a href="README.pt-BR.md">Português (Brasil)</a> · <a href="README.es.md">Español</a> · <a href="README.ru.md">Русский</a> · <strong>Українська</strong>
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
  <strong>Один пілот наздоганяє, решта намагаються протриматися якнайдовше.</strong><br>
  FPV Chase &amp; Tag для <em>Uncrashed: FPV Drone Simulator</em> · 2–8 пілотів · Налаштовуваний HUD
</p>

<p align="center"><a href="#швидкий-старт"><strong>Швидкий старт</strong></a> · <a href="https://github.com/Azotlikide/FPV-Chase-and-Tag/releases">Версії для Windows</a> · <a href="../tour.md">HUD і результати</a> · <a href="../roadmap.md">Плани</a> · <a href="../../SUPPORT.md">Допомога</a></p>

## Як відбувається погоня

Червоний наздоганяє, синій тікає. Щоб упіймати іншого пілота, досить підлетіти до його дрона на близьку відстань. Торкатися його не потрібно.

### Classic

Player A женеться за Player B. Щойно Player A наздоганяє Player B, **уже Player B женеться за Player A.** Перемагає той, хто загалом найдовше тікав від погоні.

![Player A обганяє Player B. Дрони міняються кольорами, і Player B починає погоню.](../assets/classic-chase.gif)

### Infection

Кожен спійманий пілот долучається до полювання. Player A ловить Player B, і **тепер вони разом переслідують Player C.** Перемагає пілот із найбільшим сумарним часом виживання за всі раунди.

![Player A ловить Player B. Обидва червоні дрони переслідують Player C.](../assets/infection-chase.gif)

**Easy Hunter** · Ведучий може збільшити радіус захоплення, якщо погоня затягується або мисливець відстає за очками.

## Швидкий старт

1. **[Завантажити ZIP для Windows x64](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases/download/v1.0.0/FPVChaseAndTag-1.0.0-win-x64.zip)** · [Умови використання компонентів Windows](../../packaging/app/WINDOWS-COMPONENTS.txt)
2. Клацніть ZIP правою кнопкою миші й виберіть **Видобути все**.
3. Відкрийте розпаковану папку **FPV Chase & Tag** і двічі клацніть `FPVChaseAndTag.exe`. Під час першого запуску ознайомтеся з умовами використання компонентів Windows.

.NET входить до комплекту. Переносний ZIP не має цифрового підпису. [Допомога](../../SUPPORT.md#first-launch)

<details>
<summary>Windows блокує файл?</summary>

Лише якщо ви перевірили ZIP і довіряєте джерелу, перед розпакуванням клацніть правою кнопкою та виберіть **Властивості → Загальні → Розблокувати → Застосувати**. Якщо прапорця немає, пропустіть цей крок. Залиште захист Windows увімкненим.

</details>

## Сумісність

- Windows x64 і версія Uncrashed зі Steam. Інтерфейс застосунку англомовний.
- Якщо для створення кімнати або входу до неї бракує Visual C++, застосунок запропонує завантажити його із сайту Microsoft.
- Телеметрія дозволена лише для погоджених одиночних тестів на збірці [26145167](../decisions/0013-game-build-compatibility-gate.md). Перед налаштуванням закрийте гру.
- Сумісність зі спільним лобі ще не перевірено. Не використовуйте модуль у багатокористувацьких чи публічних сеансах.

## Поширені запитання

<details>
<summary><strong>Чому немає EXE?</strong></summary>

**Code → Download ZIP** містить вихідний код. Шукайте ZIP для Windows серед файлів випуску. [↗](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases)

</details>

<details>
<summary><strong>Чи змінює запуск файли гри?</strong></summary>

Ні. Телеметрію налаштовують окремо. З вашого дозволу застосунок може завантажити й перевірити UE4SS 3.0.1. [↗](../ui.md#manage-telemetry)

</details>

<details>
<summary><strong>Чи потрібен акаунт? Що бачать інші?</strong></summary>

Окремий акаунт не потрібен. Новий профіль показує ім’я й аватар Steam. Вимкніть це в **Settings → Diagnostics & privacy**, щоб відображатися як Pilot. Пряме з’єднання може розкрити вашу IP-адресу. [↗](../../PRIVACY.md)

</details>

<details>
<summary><strong>Чи може хтось інший скористатися запрошенням?</strong></summary>

Так. Надсилайте кожен код приватно одній довіреній людині. У разі витоку створіть кімнату та запрошення заново. [↗](../../SECURITY.md#if-a-secret-was-exposed)

</details>

<details>
<summary><strong>Чому правильний код не працює?</strong></summary>

Деякі мережі блокують пряме зашифроване з’єднання з автентифікацією. Резервного ретранслятора немає. Залиште брандмауер увімкненим і перевірте код помилки. [↗](../../SUPPORT.md#troubleshooting)

</details>

<details>
<summary><strong>Як усе видалити?</strong></summary>

Закрийте Uncrashed, видаліть установлений модуль через **Telemetry → Uninstall**, закрийте застосунок і видаліть його папку. [↗](../../SUPPORT.md#uninstall)

</details>

## Зв’язок між пілотами

Cloudflare допомагає встановити зв’язок. Учасники обмінюються ігровими даними напряму. Ведучий визначає захоплення, ролі й очки. Траєкторії та очки через Cloudflare не передаються. [↗](../networking.md)

![Cloudflare · Зв’язок між пілотами](../assets/connection-guide.svg)

## Розробка

[Збірка з вихідного коду](../../CONTRIBUTING.md#build-from-source) · [Збірка зі ШІ](../ai/README.md) · [AGENTS.md](../../AGENTS.md) · [Документація](../README.md) · [Результати перевірок](../validation.md#open-limitations) · [Changelog](../../CHANGELOG.md)

## Ліцензія

Я створив FPV Chase & Tag, щоб грати з друзями у квача в Uncrashed. Я [безкоштовно поширюю застосунок](../decisions/0008-real-two-player-integration-boundary.md#distribution-and-play) для приватних ігор і не заробляю на ньому.

FPV Chase & Tag — незалежний неофіційний проєкт. Сторонні компоненти мають власні ліцензії. Застосунок надається без гарантій у межах, дозволених законом.

[GPL-3.0-only](../../LICENSE) · [Ліцензії та повідомлення третіх сторін](../../THIRD_PARTY_NOTICES.md)
