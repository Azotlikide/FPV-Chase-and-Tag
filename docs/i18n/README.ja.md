# UNCRASHED-FPV-Chase-and-Tag

<p align="center">
  <a href="../../README.md">English</a> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <a href="README.zh-CN.md">简体中文</a> · <strong>日本語</strong> · <a href="README.it.md">Italiano</a> · <a href="README.ko.md">한국어</a> · <a href="README.pt-BR.md">Português (Brasil)</a> · <a href="README.es.md">Español</a> · <a href="README.ru.md">Русский</a> · <a href="README.uk.md">Українська</a>
</p>

<p align="center">
  <img src="../assets/hero.svg" alt="FPV Chase &amp; Tag" width="100%">
</p>

<p align="center">
  <img alt="Windows x64" src="https://img.shields.io/badge/platform-Windows%20x64-0078D4?logo=windows11&logoColor=white">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white">
  <a href="../../LICENSE"><img alt="GPL-3.0 license" src="https://img.shields.io/badge/license-GPL--3.0-2EA44F"></a>
</p>

<p align="center"><strong>追うのはひとり。逃げる側は時間との勝負。Uncrashed で 2〜8 人の鬼ごっこを楽しむためのカスタム HUD 付きアプリです。</strong></p>

<p align="center"><a href="#始め方"><strong>始め方</strong></a> · <a href="https://github.com/Azotlikide/FPV-Chase-and-Tag/releases">Windows 版</a> · <a href="../tour.md">HUD と結果</a> · <a href="../roadmap.md">ロードマップ</a> · <a href="../../SUPPORT.md">ヘルプ</a></p>

## 追いかけっこの流れ

青い翼は逃げているパイロットを表し、その間だけ得点に時間が加算されます。赤い照準は追う側です。捕獲範囲まで近づけば、ドローン同士が触れなくても捕まえられます。

### Classic

**捕まえると、2 人の役割が入れ替わります。** 開始から `00:20` で Alex が Sam を捕まえます。10 秒後に Sam が Alex を捕まえると、Sam のタイマーが再び動き出します。さらに 10 秒逃げると、Sam の合計は `00:30`。逃げた時間の合計が最も長い人が勝ちです。

![Sam は 20 秒逃げ、10 秒追いかけ、さらに 10 秒逃げます。逃げた時間は Sam が計 30 秒、Alex が 10 秒です。](../assets/classic-time.svg)

### Infection

**捕まった人も追う側に加わります。** 開始 20 秒で Alex が Sam を捕まえ、40 秒で 2 人が Mia を捕まえます。このラウンドで最も長く逃げたのは Mia です。全ラウンドの合計生存時間が最も長い人が勝ちです。

![最初は Alex が追い、20 秒後に Sam が加わります。Mia は 40 秒逃げます。](../assets/infection-time.svg)

**Easy Hunter** · 追跡が長引いたときやハンターの得点が低いときに、捕獲範囲を広げる設定です。

## 始め方

1. [Releases](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases) の **Assets** で、末尾が **win-x64.zip** の Windows x64 用ファイルを探します。
2. ZIP を右クリックし、**すべて展開** を選びます。
3. 展開した **FPV Chase & Tag** フォルダーを開き、`FPVChaseAndTag.exe` をダブルクリックします。 初回起動時に Windows コンポーネントの使用条件をご確認ください。

.NET は同梱されています。ポータブル版 ZIP は未署名です。 [ヘルプ](../../SUPPORT.md#first-launch)

<details>
<summary>Windows にブロックされた場合</summary>

入手元を信頼でき、ZIP を検証済みの場合に限り、展開前に右クリックして **プロパティ → 全般 → 許可する → 適用** を選びます。項目がなければ不要です。Windows の保護は有効のままにしてください。

</details>

## 対応環境

- Windows x64 と Steam 版 Uncrashed。アプリの表示言語は英語です。
- ルームの作成や参加に必要な Visual C++ がない場合は、アプリが Microsoft の公式ダウンロードを案内します。
- テレメトリはビルド [26145167](../decisions/0013-game-build-compatibility-gate.md) で承認されたソロテストに限ります。設定前にゲームを終了してください。
- 共有ロビーは未検証です。マルチプレイや公開セッションでモジュールを使わないでください。

## よくある質問

<details>
<summary><strong>EXE が見つかりません。</strong></summary>

**Code → Download ZIP** はソースコードです。Windows 用 ZIP はリリースの添付ファイルから選んでください。 [↗](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases)

</details>

<details>
<summary><strong>起動するとゲームが変更されますか？</strong></summary>

いいえ。別途テレメトリを設定するときに、同意を得て UE4SS 3.0.1 をダウンロードして検証できます。 [↗](../ui.md#manage-telemetry)

</details>

<details>
<summary><strong>登録は必要ですか？相手には何が見えますか？</strong></summary>

専用アカウントは不要です。新規プロフィールは Steam 名と画像を共有します。**Settings → Diagnostics & privacy** でオフにすると Pilot と表示されます。直接接続では IP アドレスが相手に伝わることがあります。 [↗](../../PRIVACY.md)

</details>

<details>
<summary><strong>招待コードは他人も使えますか？</strong></summary>

はい。信頼できるひとりだけに個別に送ってください。漏れた場合は部屋を作り直して招待し直します。 [↗](../../SECURITY.md#if-a-secret-was-exposed)

</details>

<details>
<summary><strong>コードが正しいのに接続できません。</strong></summary>

ネットワークによっては認証済みの暗号化された直接接続が制限されます。代替リレーはありません。ファイアウォールを有効にしたままエラーコードを確認してください。 [↗](../../SUPPORT.md#troubleshooting)

</details>

<details>
<summary><strong>削除するには？</strong></summary>

Uncrashed を終了し、導入済みのモジュールを **Telemetry → Uninstall** で削除します。アプリを閉じてフォルダーを削除してください。 [↗](../../SUPPORT.md#uninstall)

</details>

## 接続の仕組み

Cloudflare が接続を仲介し、ゲームデータは参加者間で直接送信します。捕獲、役割、得点はホストが判定します。飛行経路や得点は Cloudflare を経由しません。 [↗](../networking.md)

![Cloudflare · 接続の仕組み](../assets/connection-guide.svg)

## 開発と貢献

[ソースからビルド](../../CONTRIBUTING.md#build-from-source) · [AI を使う](../ai/README.md) · [AGENTS.md](../../AGENTS.md) · [ドキュメント](../README.md) · [検証結果](../validation.md#open-limitations-before-v1) · [Changelog](../../CHANGELOG.md)

## ライセンス

独立した非公式のコミュニティ製アプリです。管理者によると、友人同士で私的に遊ぶための無料配布が許可されています。収益化は行いません。法令で認められる範囲で無保証です。第三者の素材には各ライセンスが適用されます。

[GPL-3.0-only](../../LICENSE) · [Third-party notices](../../THIRD_PARTY_NOTICES.md) · [ADR 0008](../decisions/0008-real-two-player-integration-boundary.md#distribution-and-play)
