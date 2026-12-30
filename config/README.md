# Public service configuration

`PublicServices.example.json` is a non-secret template. Copy it to the ignored
`config/PublicServices.local.json` only for a local package build, or install a
final `PublicServices.json` beside `FPVChaseAndTag.exe`.

- `signalingEndpoint` is the exact HTTPS root of the approved `*.workers.dev`
  Worker. It contains no room, token, or creation credential.
- `githubRepository` is the exact `owner/repository` used for release metadata.
- `updateSignerSha256` is the 64-hex SHA-256 hash of the DER-encoded certificate
  that must sign `FPVChaseAndTag-Setup.exe`.

The application also accepts `FPVCT_SIGNALING_ENDPOINT`,
`FPVCT_GITHUB_REPOSITORY`, and `FPVCT_UPDATE_SIGNER_SHA256` as local process
overrides. Signaling and signer values must pass their validation checks. If no
valid GitHub repository is configured, update checks use the official
`Azotlikide/FPV-Chase-and-Tag` repository. Portable ZIP update checks
do not require a signer pin or GitHub authentication. Until the first public release, there is no ZIP to download.
When a valid signer pin is present, the updater uses the signed installer path.
This file must never contain `FPVCT_SIGNALING_CREATION_KEY`, invitation
codes, certificate private keys, PFX data, passwords, or tokens.
