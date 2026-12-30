# ADR 0019 — Pair managed and native release builds by fingerprint

- Status: accepted
- Date: 30 October 2026

## Context

The GameNetworkingSockets sources, submodule revision, vcpkg revision, target and ICE exports are pinned and verified. The resulting PE bytes are not invariant across supported Visual Studio toolsets: GitHub's Windows 2026 image produced a different SHA-256 from the earlier Windows 2022 build even though both compiled the same reviewed sources with `ENABLE_ICE=ON`.

One repository-coded output hash therefore caused the release aggregate to reject the native runtime it had just built. Merely adding each compiler-specific output hash to an allowlist would repeat this failure whenever the hosted toolchain changes and could pair a managed executable with the wrong native build.

## Decision

The native build remains rooted in the locked binding commit, GameNetworkingSockets submodule commit and vcpkg commit. `build-gns-ice.ps1` must still verify `ENABLE_ICE=ON`, required exports and bounded staged files.

Every managed build that will execute or package that runtime receives the SHA-256 of the freshly built `GameNetworkingSockets.dll` as the validated `FPVCTGnsSha256` MSBuild property. The Networking assembly stores it as assembly metadata. Its native resolver accepts only the adjacent DLL with that exact fingerprint.

Package manifests record the same fingerprint. Package tests verify the extracted DLL against the manifest, and native process fixtures receive the same fingerprint that was passed to their managed build. A malformed or missing fingerprint fails the build or test.

The canonical validation document records a locally observed package and remains a truthful source-level validation record. It does not require a hosted-runner package to reproduce those exact bytes across compiler toolsets. Each generated release package is instead bound to its own manifest, `SHA256SUMS.txt` and GitHub build-provenance attestation before publication.

The historic Windows 2022 fingerprint remains only as the default for ordinary managed builds that do not stage a generated native fixture. Release and native-process lanes must override it from their current pinned build.

## Consequences

- Managed and native release artifacts cannot drift from one another even when compiler output changes.
- A hosted-runner toolchain update no longer requires accepting an unaudited global hash in source.
- Source, dependency and export pinning remains the trust root; this decision does not claim bit-for-bit reproducible native compilation.
- The package remains subject to its complete file manifest and release checksum/attestation gates.
- A local evidence ZIP can still be compared explicitly with `ReleaseEvidence.Tests.ps1 -RequirePackage`, but compiler-dependent hosted packages are not rejected for differing from that local observation.
- This mechanism validates build pairing only. It does not add real-game, two-PC or Internet validation.
