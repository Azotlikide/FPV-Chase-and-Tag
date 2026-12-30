# ADR 0021 — Signed GitHub release updates, disabled by default

## Status

Accepted for V1 preparation; public activation remains blocked until the repository and signing certificate are configured.

## Decision

The application may manually or at startup query the latest stable release of an explicitly configured GitHub repository. No personal repository is compiled into the binary. Without both a valid repository and the SHA-256 fingerprint of the expected signer certificate, the feature is disabled and makes no request.

An update is offered only when the release is neither a draft nor a prerelease and its version is strictly newer. The only accepted asset is `FPVChaseAndTag-Setup.exe`. The bounded download is first written to a partial file and must match the exact name, size, and SHA-256 digest supplied by GitHub. Windows must then validate Authenticode, and the embedded certificate must match the configured SHA-256 fingerprint using a constant-time comparison. The application closes only after that verified installer starts successfully.

Automatic checks are separated by at least twelve hours. Network and GitHub rate-limit failures never block startup. No update starts during a match.

## Consequences

- Compromising an unrelated repository, mirror, or otherwise trusted Windows certificate is insufficient to satisfy every check.
- Certificate rotation requires a controlled public-configuration update before the previous certificate expires.
- The first signed installer and the real install/update/uninstall flow remain mandatory physical validations.
- Prereleases are intentionally not offered through the stable channel.
