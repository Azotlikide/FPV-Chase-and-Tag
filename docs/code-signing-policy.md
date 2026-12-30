# Code-signing policy

## Current status

The portable FPV Chase & Tag ZIP is unsigned. This policy governs any future
public signing request. See [Windows distribution options](windows-code-signing.md)
for the alternatives considered and [release readiness](release-readiness.md)
for the separate publication checks. No provider approval or publisher trust
is assumed.

## Scope

Only release artifacts built from an immutable `vMAJOR.MINOR.PATCH` tag in this repository may be submitted for public signing. The approved artifact name is `FPVChaseAndTag-Setup.exe`. Development builds, test harnesses, archives, and untagged commits must not be publicly signed.

## Required approval and evidence

Before requesting a signature, verify each condition below.

1. Required GitHub CI and no-deployment Cloudflare checks must be green for the exact commit.
2. The publication audit, package tests, license policy, and release-evidence gate must pass.
3. The package must contain the project license and every notice required for a bundled third-party dependency.
4. The package manifest, byte length, SHA-256 digest, source tag, and build logs must be retained.
5. A maintainer must manually approve the exact digest. If a separate signing reviewer is available, that reviewer must confirm the tag, digest and release notes before approval. Otherwise disclose the solo-maintainer limitation to the signing provider.

## Key and workflow controls

- Prefer provider-managed, non-exportable keys and CI identity over local PFX files.
- Never commit a certificate backup, private key, password, signing token, or provider credential.
- Restrict signing to the protected release environment and exact release workflow.
- Timestamp with an approved RFC 3161 HTTPS service and verify the resulting Authenticode chain and signer identity.
- The application must check revocation across the certificate chain, excluding only the trust root, before launching a downloaded installer. An offline or indeterminate revocation result must prevent launch. The user may retry when certificate-status services are reachable.
- Reject a signed artifact whose bytes, certificate identity, timestamp, or digest differ from the approved evidence.
- The signer SHA-256 trust anchor must be compiled into the application assembly for the exact release build. Environment variables and per-user or packaged JSON files may describe development/public services, but must never replace the production signer pin at runtime.
- Record certificate rotation (`current` and pre-approved `next` pins), revocation, expiry, compromise, and recovery procedures before enabling public signing.

## User communication

A valid signature identifies the publisher. Microsoft Defender SmartScreen can
still show a warning. Once a real signature is obtained and validated,
installation instructions must name the exact verified publisher. Until then,
the README must disclose the unsigned ZIP. Keep the optional Windows
**Unblock** step for verified downloads in the [first launch instructions](../SUPPORT.md#first-launch).
