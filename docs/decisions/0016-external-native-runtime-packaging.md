# ADR 0016 — Keep native runtime outside the single file

- Status: superseded by ADR 0019 for fingerprint derivation; external layout remains accepted
- Date: October 26, 2026

## Context

The application is published as a self-contained .NET single-file executable. Internet transport nevertheless depends on a Windows x64 `GameNetworkingSockets.dll` built with `ENABLE_ICE=ON` and locked by SHA-256. With `IncludeNativeLibrariesForSelfExtract=true`, the bundle also contained the non-ICE native NuGet variant. .NET extracted and loaded that copy before the ICE DLL placed beside the EXE, so the app could not create a room.

## Decision

Managed assemblies remain inside `FPVChaseAndTag.exe`, while native dependencies are published beside it with `IncludeNativeLibrariesForSelfExtract=false`. After publication, the packaging script replaces the four GNS libraries with the locked ICE build and verifies the `GameNetworkingSockets.dll` fingerprint.

The runtime also installs a bounded native import resolver for `GameNetworkingSockets`. The original implementation accepted one repository-coded SHA-256. ADR 0019 replaces that fixed compiler-output fingerprint with the exact fingerprint embedded during each pinned native build. Other libraries retain standard native resolution.

## Consequences

- The EXE must not be copied or launched in isolation; its native DLLs must remain beside it.
- The ZIP root contains more files, but only the EXE, manifest, and required native runtime.
- The package gate verifies required dependencies and the exact ICE fingerprint.
- The former DPAPI organizer-credential packaging rule is superseded by ADR 0027; no room-creation credential belongs in any client package or local publish folder.
- This decision validates transport loading and room creation on the organizer PC; it is not a complete two-PC validation.
