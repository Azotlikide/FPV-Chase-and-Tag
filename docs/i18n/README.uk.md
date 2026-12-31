# UNCRASHED-FPV-Chase-and-Tag

<p align="center">
  <a href="../../README.md">English</a> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.it.md">Italiano</a> · <a href="README.ko.md">한국어</a> · <a href="README.pt-BR.md">Português (Brasil)</a> · <a href="README.es.md">Español</a> · <a href="README.ru.md">Русский</a> · <strong>Українська</strong>
</p>

<p align="center">
  <img src="../assets/hero.svg" alt="FPV Chase &amp; Tag" width="100%">
</p>

<p align="center">
  <img alt="Windows x64" src="https://img.shields.io/badge/platform-Windows%20x64-0078D4?logo=windows11&logoColor=white">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white">
  <a href="../../LICENSE"><img alt="GPL-3.0 license" src="https://img.shields.io/badge/license-GPL--3.0-2EA44F"></a>
</p>

<p align="center"><strong>Один пілот наздоганяє, решта виграють час. Квач для 2–8 пілотів в Uncrashed із налаштовуваним HUD.</strong></p>

<p align="center"><a href="https://github.com/Azotlikide/FPV-Chase-and-Tag/releases">Версії для Windows</a> · <a href="../tour.md">HUD і результати</a> · <a href="../roadmap.md">Плани</a> · <a href="../../SUPPORT.md">Допомога</a></p>

## Як відбувається погоня

Ви керуєте синім дроном. Кожна секунда поза досяжністю йде в залік. Червоний мисливець може зрізати поворот і ввійти в радіус захоплення. Зіткнення не потрібне.

![Classic · 01 A переслідує B. 02 A наздоганяє B. Накопичений час B зберігається. 03 Тепер B переслідує A, а таймер A починає відлік.](../assets/classic.svg)

**01** A переслідує B. **02** A наздоганяє B. Накопичений час B зберігається. **03** Тепер B переслідує A, а таймер A починає відлік.

- **Classic** · Пілоти міняються ролями. Перемагає той, хто найдовше загалом уникав переслідувачів.
- **Infection** · Кожен спійманий пілот стає мисливцем. Виграє той, у кого найбільший сумарний час виживання за всі раунди.
- **Easy Hunter** · Ведучий може збільшити радіус захоплення, якщо погоня затягується або мисливець відстає за очками.

## Швидкий старт

1. У розділі [Releases](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases) → **Assets** знайдіть архів Windows x64 із закінченням **win-x64.zip**.
2. Клацніть ZIP правою кнопкою миші й виберіть **Видобути все**.
3. Відкрийте розпаковану папку **FPV Chase & Tag** і двічі клацніть `FPVChaseAndTag.exe`.

.NET входить до комплекту. Переносний ZIP не має цифрового підпису. [Допомога](../../SUPPORT.md#first-launch)

<details>
<summary>Windows блокує файл?</summary>

Лише якщо ви перевірили ZIP і довіряєте джерелу, перед розпакуванням клацніть правою кнопкою та виберіть **Властивості → Загальні → Розблокувати → Застосувати**. Якщо прапорця немає, пропустіть цей крок. Залиште захист Windows увімкненим.

</details>

## Сумісність

- Windows x64 і версія Uncrashed зі Steam. Інтерфейс застосунку англомовний.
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

[Збірка з вихідного коду](../../CONTRIBUTING.md#build-from-source) · [Збірка зі ШІ](../ai/README.md) · [AGENTS.md](../../AGENTS.md) · [Документація](../README.md) · [Результати перевірок](../validation.md#open-limitations-before-v1) · [Changelog](../../CHANGELOG.md)

## Ліцензія

Незалежний неофіційний проєкт спільноти. За словами власника, дозволено безкоштовне розповсюдження застосунку для приватної гри з друзями. Без монетизації та без гарантій у межах, дозволених законом. Сторонні компоненти зберігають власні ліцензії.

[GPL-3.0-only](../../LICENSE) · [Third-party notices](../../THIRD_PARTY_NOTICES.md) · [ADR 0008](../decisions/0008-real-two-player-integration-boundary.md#distribution-and-play)
