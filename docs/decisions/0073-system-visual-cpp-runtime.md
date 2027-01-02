# ADR 0073 — Check Visual C++ when a pilot requests a room

## Context

The self-contained app includes the .NET desktop runtime. Five native libraries in the Windows x64 package also depend on Microsoft Visual C++ v14. The WPF copy named vcruntime140_cor3.dll does not satisfy the native imports. Microsoft describes the [redistribution conditions](https://learn.microsoft.com/en-us/cpp/windows/redistributing-visual-cpp-files) and [current x64 download](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist).

## Decision

Use the system runtime. Check the three imported filenames in the x64 system directory on demand, before opening a room or consuming a join code. Missing files lead to an explicit browser action using Microsoft's fixed x64 HTTPS permalink. The app never downloads a DLL from a third party, extracts a runtime from a game, accepts license terms for a pilot, runs an installer, or asks for elevation.

## Limits

File presence cannot establish version compatibility, integrity or successful loading. A damaged or outdated installation may still need an update or repair. Native transport validation stays independent. The approach adds no Visual C++ redistributable to the ZIP. The existing [Windows redistribution decision](../legal/windows-distribution.md) still applies to the components that ship.
