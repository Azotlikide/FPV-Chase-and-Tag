# Build FPV Chase & Tag with an AI assistant

[Back to the project](../../README.md) · [Agent instructions](../../AGENTS.md) · [Full contributor guide](../../CONTRIBUTING.md)

## Start from a clean copy

On Windows x64, install Git, PowerShell 7.4 or later and a compatible [.NET 10 SDK](../../global.json). Start in a short folder such as `C:\src` to leave room for nested NuGet paths. Clone the repository so the assistant can inspect changes and run the publication audit.

```powershell
git clone https://github.com/Azotlikide/FPV-Chase-and-Tag.git
Set-Location FPV-Chase-and-Tag
```

Open this folder in your coding assistant. If you downloaded the source ZIP instead, extract it first. Git-based checks require a clone. For the ready-to-run Windows app, see [Releases](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases).

## A prompt you can paste

> Read AGENTS.md and CONTRIBUTING.md. Inspect the current checkout without discarding any edits. Check the installed SDK against global.json. Run the bootstrap and Release build below, stop on the first error and explain the smallest fix. Show me the output path and the checks you ran. Keep the game closed. Do not install mods, start network listeners, change credentials, deploy or publish anything.

## What a successful build looks like

Run each step separately from the repository root. The first checks the SDK. The second restores locked dependencies and compiles the solution.

```powershell
./tools/bootstrap.ps1
./tools/build.ps1
```

Find the desktop executable with `Get-ChildItem src/FPVChaseAndTag.App/bin/Release -Recurse -Filter FPVChaseAndTag.exe`. Keep the adjacent files together. A successful compile does not produce a portable release or configure multiplayer.

| If you see… | Next check |
| --- | --- |
| SDK resolution failed | Compare `dotnet --list-sdks` with [global.json](../../global.json). The optional `./tools/bootstrap.ps1 -InstallLocalSdk` downloads a local SDK with your approval. |
| A locked restore failed | Check package availability and the reported dependency before changing any lock file. |
| MSB3030 reports missing runtime files that exist on disk | Check the full paths. If they reach 260 characters, try a fresh checkout closer to the drive root and repeat the build. |
| A connection or transport check is unavailable | Read [service configuration](../../config/README.md) and [native build requirements](../toolchain-policy.md). Keep local addresses and credentials private. |

For a UI patch, follow the [render and measurement guide](../../skills/fpv-change-validation/SKILL.md). For tests that require local sockets or a native build, see [which checks to run](../../CONTRIBUTING.md#choose-the-right-checks). Always distinguish an isolated test from a real flight.
