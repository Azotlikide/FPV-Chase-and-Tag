# UNCRASHED-FPV-Chase-and-Tag

<p align="center">
  <a href="../../README.md">English</a> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.it.md">Italiano</a> · <strong>한국어</strong> · <a href="README.pt-BR.md">Português (Brasil)</a> · <a href="README.es.md">Español</a> · <a href="README.ru.md">Русский</a> · <a href="README.uk.md">Українська</a>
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
  <strong>한 명은 술래가 되고 나머지는 최대한 오래 도망칩니다.</strong><br>
  FPV Chase &amp; Tag (<em>Uncrashed: FPV Drone Simulator</em> 전용) · 2~8명 · 맞춤 설정이 가능한 HUD
</p>

<p align="center"><a href="#시작하기"><strong>시작하기</strong></a> · <a href="https://github.com/Azotlikide/FPV-Chase-and-Tag/releases">Windows 버전</a> · <a href="../tour.md">HUD와 결과</a> · <a href="../roadmap.md">로드맵</a> · <a href="../../SUPPORT.md">도움말</a></p>

## 추격 방법

빨간색은 술래, 파란색은 도망치는 쪽입니다. 상대 드론에 충분히 가까이 가면 잡을 수 있어요. 드론끼리 부딪힐 필요는 없습니다.

### Classic

Player A가 Player B를 쫓습니다. 잡는 순간 **Player B가 술래가 되어 Player A를 쫓습니다.** 도망친 시간을 합쳐 가장 긴 사람이 이깁니다.

![Player A가 Player B를 추월하면 두 드론의 색이 바뀌고 Player B가 추격을 시작합니다.](../assets/classic-chase.gif)

### Infection

잡힌 사람도 술래가 됩니다. Player A가 Player B를 잡으면 **둘이 함께 Player C를 쫓습니다.** 모든 라운드의 생존 시간을 합쳐 가장 긴 사람이 이깁니다.

![Player A가 Player B를 잡습니다. 두 빨간 드론이 함께 Player C를 쫓습니다.](../assets/infection-chase.gif)

**Easy Hunter** · 추격이 길어지거나 술래가 점수에서 뒤처질 때 호스트가 포획 반경을 넓히도록 설정할 수 있습니다.

## 시작하기

1. **[Windows x64용 ZIP 다운로드](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases/download/v1.0.0/FPVChaseAndTag-1.0.0-win-x64.zip)** · [Windows 구성 요소 사용 조건](../../packaging/app/WINDOWS-COMPONENTS.txt)
2. ZIP 파일을 마우스 오른쪽 버튼으로 클릭하고 **모두 추출**을 선택합니다.
3. 압축을 푼 **FPV Chase & Tag** 폴더에서 `FPVChaseAndTag.exe` 파일을 두 번 클릭합니다. 처음 실행할 때 Windows 구성 요소의 사용 조건을 읽어 보세요.

.NET이 포함되어 있습니다. 휴대용 ZIP은 서명되지 않았습니다. [도움말](../../SUPPORT.md#first-launch)

<details>
<summary>Windows가 파일을 차단하나요?</summary>

출처를 신뢰하고 검증한 ZIP에 한해서 압축을 풀기 전에 우클릭한 뒤 **속성 → 일반 → 차단 해제 → 적용**을 선택하세요. 해당 항목이 없으면 건너뛰세요. Windows 보호 기능은 켜 두세요.

</details>

## 호환성

- Windows x64와 Steam판 Uncrashed가 필요합니다. 앱은 영어로 표시됩니다.
- 방을 만들거나 참여할 때 Visual C++가 없으면 앱에서 Microsoft 공식 다운로드를 안내합니다.
- 텔레메트리는 빌드 [26145167](../decisions/0013-game-build-compatibility-gate.md)에서 승인된 싱글 플레이 테스트에만 사용하세요. 설정 전에 게임을 종료하세요.
- 공유 로비 호환성은 확인되지 않았습니다. 멀티플레이 및 공개 세션에서는 모듈을 사용하지 마세요.

## 자주 묻는 질문

<details>
<summary><strong>왜 EXE가 없나요?</strong></summary>

**Code → Download ZIP**에는 소스 코드만 들어 있습니다. 릴리스의 Windows ZIP을 찾으세요. [↗](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases)

</details>

<details>
<summary><strong>앱을 실행하면 게임이 바뀌나요?</strong></summary>

아니요. 별도로 텔레메트리를 설정할 때 동의하면 UE4SS 3.0.1을 내려받고 검증합니다. [↗](../ui.md#manage-telemetry)

</details>

<details>
<summary><strong>계정이 필요한가요? 무엇이 공유되나요?</strong></summary>

별도 계정은 필요 없습니다. 기본적으로 Steam 이름과 아바타를 공유합니다. **Settings → Diagnostics & privacy**에서 끄면 Pilot으로 보입니다. 직접 연결 시 IP 주소가 노출될 수 있습니다. [↗](../../PRIVACY.md)

</details>

<details>
<summary><strong>다른 사람이 초대를 사용할 수 있나요?</strong></summary>

네. 각 코드는 신뢰하는 한 사람에게만 비공개로 보내세요. 유출되면 방을 다시 만들고 새 코드를 보내세요. [↗](../../SECURITY.md#if-a-secret-was-exposed)

</details>

<details>
<summary><strong>올바른 코드로도 연결이 안 되나요?</strong></summary>

일부 네트워크는 인증된 암호화 직접 연결을 차단합니다. 대체 중계 서버는 없습니다. 방화벽은 켜 두고 오류 코드를 확인하세요. [↗](../../SUPPORT.md#troubleshooting)

</details>

<details>
<summary><strong>어떻게 삭제하나요?</strong></summary>

Uncrashed를 닫고 설치한 모듈을 **Telemetry → Uninstall**로 제거한 다음 앱을 종료하고 폴더를 삭제하세요. [↗](../../SUPPORT.md#uninstall)

</details>

## 조종사 간 연결

Cloudflare는 연결을 주선합니다. 게임 데이터는 참가자끼리 직접 주고받습니다. 호스트가 포획, 역할, 점수를 판정하며 비행 경로와 점수는 Cloudflare를 거치지 않습니다. [↗](../networking.md)

![Cloudflare · 조종사 간 연결](../assets/connection-guide.svg)

## 개발과 기여

[소스 빌드](../../CONTRIBUTING.md#build-from-source) · [AI로 빌드](../ai/README.md) · [AGENTS.md](../../AGENTS.md) · [문서](../README.md) · [검증 결과](../validation.md#open-limitations) · [Changelog](../../CHANGELOG.md)

## 라이선스

친구들과 Uncrashed에서 술래잡기를 하려고 FPV Chase & Tag를 만들었습니다. 친구끼리 비공개로 즐길 수 있도록 [무료로 배포하며](../decisions/0008-real-two-player-integration-boundary.md#distribution-and-play) 이 프로젝트로 수익을 얻지 않습니다.

FPV Chase & Tag는 독립적으로 개발한 비공식 프로젝트입니다. 타사 구성 요소에는 각자의 라이선스가 적용됩니다. 법이 허용하는 범위에서 이 앱은 보증 없이 제공됩니다.

[GPL-3.0-only](../../LICENSE) · [타사 라이선스 및 고지 사항](../../THIRD_PARTY_NOTICES.md)
