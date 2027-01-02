# UNCRASHED-FPV-Chase-and-Tag

<p align="center">
  <a href="../../README.md">English</a> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.it.md">Italiano</a> · <a href="README.ko.md">한국어</a> · <a href="README.pt-BR.md">Português (Brasil)</a> · <a href="README.es.md">Español</a> · <strong>Русский</strong> · <a href="README.uk.md">Українська</a>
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
  <strong>Один пилот догоняет, остальные стараются продержаться как можно дольше.</strong><br>
  FPV Chase &amp; Tag для <em>Uncrashed: FPV Drone Simulator</em> · 2–8 пилотов · Настраиваемый HUD
</p>

<p align="center"><a href="#быстрый-старт"><strong>Быстрый старт</strong></a> · <a href="https://github.com/Azotlikide/FPV-Chase-and-Tag/releases">Версии для Windows</a> · <a href="../tour.md">HUD и результаты</a> · <a href="../roadmap.md">Планы</a> · <a href="../../SUPPORT.md">Помощь</a></p>

## Как проходит погоня

Красный догоняет, синий уходит от погони. Чтобы поймать другого пилота, достаточно подлететь к его дрону поближе. Касаться его не нужно.

### Classic

Player A преследует Player B. Как только Player A догоняет Player B, **уже Player B гонится за Player A.** Побеждает тот, кто в сумме дольше всех уходил от погони.

![Player A обгоняет Player B. Дроны меняются цветами, и Player B начинает погоню.](../assets/classic-chase.gif)

### Infection

Каждый пойманный пилот присоединяется к охоте. Player A ловит Player B, и **теперь они вместе преследуют Player C.** Побеждает пилот с наибольшим суммарным временем выживания за все раунды.

![Player A ловит Player B. Оба красных дрона преследуют Player C.](../assets/infection-chase.gif)

**Easy Hunter** · Ведущий может увеличить радиус захвата, если погоня затягивается или охотник отстаёт по очкам.

## Быстрый старт

1. **[Скачать ZIP для Windows x64](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases/download/v1.0.0/FPVChaseAndTag-1.0.0-win-x64.zip)** · [Условия использования компонентов Windows](../../packaging/app/WINDOWS-COMPONENTS.txt)
2. Щёлкните ZIP правой кнопкой мыши и выберите **Извлечь всё**.
3. Откройте распакованную папку **FPV Chase & Tag** и дважды щёлкните `FPVChaseAndTag.exe`. При первом запуске ознакомьтесь с условиями использования компонентов Windows.

.NET входит в комплект. У переносного ZIP нет цифровой подписи. [Помощь](../../SUPPORT.md#first-launch)

<details>
<summary>Windows блокирует файл?</summary>

Только если вы проверили ZIP и доверяете источнику, до распаковки щёлкните правой кнопкой и выберите **Свойства → Общие → Разблокировать → Применить**. Если флажка нет, пропустите этот шаг. Оставьте защиту Windows включённой.

</details>

## Совместимость

- Windows x64 и версия Uncrashed из Steam. Интерфейс приложения на английском.
- Если для создания комнаты или входа в неё не хватает Visual C++, приложение предложит загрузить его с сайта Microsoft.
- Телеметрия разрешена только для согласованных одиночных тестов на сборке [26145167](../decisions/0013-game-build-compatibility-gate.md). Перед настройкой закройте игру.
- Совместимость с общим лобби пока не проверена. Не используйте модуль в сетевых и публичных сессиях.

## Частые вопросы

<details>
<summary><strong>Почему нет EXE?</strong></summary>

В **Code → Download ZIP** лежит исходный код. Ищите архив Windows среди файлов релиза. [↗](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases)

</details>

<details>
<summary><strong>Запуск меняет файлы игры?</strong></summary>

Нет. Телеметрия устанавливается отдельно и с вашего согласия может загрузить и проверить UE4SS 3.0.1. [↗](../ui.md#manage-telemetry)

</details>

<details>
<summary><strong>Нужна ли регистрация? Что видят другие?</strong></summary>

Отдельный аккаунт не нужен. Новый профиль показывает имя и аватар Steam. Отключите передачу в **Settings → Diagnostics & privacy**, чтобы отображаться как Pilot. Прямое подключение может раскрыть IP-адрес. [↗](../../PRIVACY.md)

</details>

<details>
<summary><strong>Может ли другой человек воспользоваться приглашением?</strong></summary>

Да. Каждый код отправляйте лично одному доверенному человеку. Если код стал известен другим, создайте комнату и приглашения заново. [↗](../../SECURITY.md#if-a-secret-was-exposed)

</details>

<details>
<summary><strong>Почему верный код не работает?</strong></summary>

Некоторые сети блокируют прямое шифрованное соединение с проверкой подлинности. Запасного ретранслятора нет. Оставьте брандмауэр включённым и проверьте код ошибки. [↗](../../SUPPORT.md#troubleshooting)

</details>

<details>
<summary><strong>Как всё удалить?</strong></summary>

Закройте Uncrashed, удалите установленный модуль через **Telemetry → Uninstall**, закройте приложение и удалите его папку. [↗](../../SUPPORT.md#uninstall)

</details>

## Связь между пилотами

Cloudflare помогает установить связь. Участники обмениваются игровыми данными напрямую. Ведущий определяет захваты, роли и очки. Траектории и очки через Cloudflare не проходят. [↗](../networking.md)

![Cloudflare · Связь между пилотами](../assets/connection-guide.svg)

## Разработка

[Сборка из исходников](../../CONTRIBUTING.md#build-from-source) · [Сборка с ИИ](../ai/README.md) · [AGENTS.md](../../AGENTS.md) · [Документация](../README.md) · [Результаты проверок](../validation.md#open-limitations) · [Changelog](../../CHANGELOG.md)

## Лицензия

Я создал FPV Chase & Tag, чтобы играть с друзьями в догонялки в Uncrashed. Я [бесплатно распространяю приложение](../decisions/0008-real-two-player-integration-boundary.md#distribution-and-play) для закрытых игр и не зарабатываю на нём.

FPV Chase & Tag — независимый неофициальный проект. У сторонних компонентов свои лицензии. Приложение предоставляется без гарантий в пределах, допускаемых законом.

[GPL-3.0-only](../../LICENSE) · [Лицензии и уведомления третьих лиц](../../THIRD_PARTY_NOTICES.md)
