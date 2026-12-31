# UNCRASHED-FPV-Chase-and-Tag

<p align="center">
  <a href="../../README.md">English</a> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <strong>简体中文</strong> · <a href="README.ja.md">日本語</a> · <a href="README.it.md">Italiano</a> · <a href="README.ko.md">한국어</a> · <a href="README.pt-BR.md">Português (Brasil)</a> · <a href="README.es.md">Español</a> · <a href="README.ru.md">Русский</a> · <a href="README.uk.md">Українська</a>
</p>

<p align="center">
  <img src="../assets/hero.svg" alt="FPV Chase &amp; Tag" width="100%">
</p>

<p align="center">
  <img alt="Windows x64" src="https://img.shields.io/badge/platform-Windows%20x64-0078D4?logo=windows11&logoColor=white">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white">
  <a href="../../LICENSE"><img alt="GPL-3.0 license" src="https://img.shields.io/badge/license-GPL--3.0-2EA44F"></a>
</p>

<p align="center"><strong>一人追，其他人争分夺秒。在 Uncrashed 中体验 2–8 人追逐，飞行界面可自定义。</strong></p>

<p align="center"><a href="https://github.com/Azotlikide/FPV-Chase-and-Tag/releases">Windows 版本</a> · <a href="../tour.md">飞行界面与成绩</a> · <a href="../roadmap.md">路线图</a> · <a href="../../SUPPORT.md">帮助</a></p>

## 追逐怎么玩

你驾驶蓝色无人机。只要还没被抓到，每一秒都算逃脱时间。红色追捕者可以抄近路切过弯道，进入捕获半径就能抓到你，无需碰撞。

![Classic · 01 A 追 B。02 A 抓到 B，B 保留已累计的时间。03 换 B 追 A，A 开始计时。](../assets/classic.svg)

**01** A 追 B。**02** A 抓到 B，B 保留已累计的时间。**03** 换 B 追 A，A 开始计时。

- **Classic** · 两人交换角色。整场比赛累计逃脱时间最长的飞手获胜。
- **Infection** · 被抓到的飞手加入追捕队。所有回合累计生存时间最长者获胜。
- **Easy Hunter** · 追逐时间过长或追捕者比分落后时，房主可让捕获半径增大。

## 快速开始

1. 打开 [Releases](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases)，在 **Assets** 中查找文件名以 **win-x64.zip** 结尾的 Windows x64 压缩包。
2. 右键单击 ZIP 文件，选择 **全部解压缩**。
3. 打开解压后的 **FPV Chase & Tag** 文件夹，双击 `FPVChaseAndTag.exe`。

已包含 .NET。便携版 ZIP 未签名。 [帮助](../../SUPPORT.md#first-launch)

<details>
<summary>Windows 阻止了文件？</summary>

仅当你已验证压缩包且信任其来源时，才在解压前右键选择 **属性 → 常规 → 解除锁定 → 应用**。如果没有该选项，跳过此步。请保持 Windows 防护开启。

</details>

## 兼容性

- 需要 Windows x64 和 Steam 版 Uncrashed。应用界面为英文。
- 遥测模块仅限在游戏版本 [26145167](../decisions/0013-game-build-compatibility-gate.md) 上进行获准的单人测试。设置前请关闭游戏。
- 尚未验证共用大厅的兼容性。请勿在多人或公开会话中使用该模块。

## 常见问题

<details>
<summary><strong>为什么没有 EXE 文件？</strong></summary>

**Code → Download ZIP** 只包含源代码。请在发布版本的附件中查找 Windows 压缩包。 [↗](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases)

</details>

<details>
<summary><strong>启动应用会修改游戏吗？</strong></summary>

不会。遥测需单独安装，经你同意后可下载并验证 UE4SS 3.0.1。 [↗](../ui.md#manage-telemetry)

</details>

<details>
<summary><strong>需要注册吗？别人能看到什么？</strong></summary>

无需额外账号。新配置默认共享 Steam 昵称和头像。在 **Settings → Diagnostics & privacy** 关闭共享后，你将显示为 Pilot。直连可能会暴露你的 IP 地址。 [↗](../../PRIVACY.md)

</details>

<details>
<summary><strong>别人能使用我的邀请码吗？</strong></summary>

能。每个邀请码只私发给一位可信的人。若泄露，请重建房间并重新邀请。 [↗](../../SECURITY.md#if-a-secret-was-exposed)

</details>

<details>
<summary><strong>邀请码有效却连不上？</strong></summary>

部分网络会阻断经过身份验证的加密直连。系统没有备用中继。请保持防火墙开启并查看错误码。 [↗](../../SUPPORT.md#troubleshooting)

</details>

<details>
<summary><strong>如何卸载？</strong></summary>

关闭 Uncrashed。若已安装遥测模块，先用 **Telemetry → Uninstall** 卸载，再退出应用并删除其文件夹。 [↗](../../SUPPORT.md#uninstall)

</details>

## 飞手如何连接

Cloudflare 协助双方建立连接，游戏数据由飞手直接交换。房主判定捕获、角色和得分。轨迹和得分不经过 Cloudflare。 [↗](../networking.md)

![Cloudflare · 飞手如何连接](../assets/connection-guide.svg)

## 开发与贡献

[从源码构建](../../CONTRIBUTING.md#build-from-source) · [借助 AI 构建](../ai/README.md) · [AGENTS.md](../../AGENTS.md) · [文档](../README.md) · [验证结果](../validation.md#open-limitations-before-v1) · [Changelog](../../CHANGELOG.md)

## 许可证

本项目是独立的非官方社区工具。项目负责人表示已获准免费分发，供朋友私下游玩。项目不进行商业变现，在法律允许的范围内不提供担保。第三方组件保留原许可。

[GPL-3.0-only](../../LICENSE) · [Third-party notices](../../THIRD_PARTY_NOTICES.md) · [ADR 0008](../decisions/0008-real-two-player-integration-boundary.md#distribution-and-play)
