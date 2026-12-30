# ADR-0001 — .NET 10 LTS and WPF

- Status: accepted
- Date: 19 October 2026

## Context

The product targets Windows x64, with Windows 11 as the priority. It must be distributable as a self-contained application that does not require players to install an SDK, and it must provide a native interface and overlay. The specification favors C#, an LTS .NET release, and WPF/MVVM.

At the time of the decision, .NET 10 is an active LTS release supported until 14 November 2028. The audited workstation had the 10.0 runtimes but no SDK; milestone 2 then explicitly installed SDK `10.0.402` and runtime `10.0.13` under `.dotnet/`. .NET 8 approaches end of support on 10 November 2026.

## Decision

- Target `net10.0-windows` and WPF for the Windows application.
- Use `FPVChaseAndTag` as the root namespace.
- Eventually publish a self-contained `win-x64` build; measure before deciding on single-file publishing, ReadyToRun, or trimming.
- Use `global.json` with a `10.0.100` floor, roll forward only within the latest .NET 10 feature band, and disallow previews.
- Allow a repository-local SDK through `tools/bootstrap.ps1 -InstallLocalSdk` only after an explicit request; keep `.dotnet/` ignored.
- Do not couple Core, Telemetry, Networking, or Persistence to WPF.

## Consequences

The local SDK now enables reproducible builds without a system-wide installation. Players will eventually receive a self-contained publication and will not need to install .NET.

## Rejected alternatives

- .NET 8: LTS, but too close to end of support at project start.
- .NET 9: STS in maintenance with imminent end of support.
- WinUI, Avalonia, or Electron: no concrete benefit justifies departing from the requested WPF choice and Windows-only target.
