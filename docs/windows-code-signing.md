# Windows distribution and code signing

The portable build is unsigned. These verification instructions apply after a public Windows release is available. Verify the download using the [first launch instructions](../SUPPORT.md#first-launch). A checksum can detect a changed download. Authenticode identifies a signer, and SmartScreen evaluates reputation separately. The [project license](../LICENSE) governs redistribution independently of Windows publisher trust.

## Verify a portable download with GitHub

GitHub automatically signs a [release attestation](https://docs.github.com/en/code-security/concepts/supply-chain-security/immutable-releases) for an immutable publication. It binds the tag, commit and uploaded assets. The earlier [v0.9.20 beta verification](validation.md#signed-release-record) covered that release and its three files. This check needs no Windows certificate or change to the machine's trust settings.

Use a current [GitHub CLI](https://cli.github.com/) with read access to the repository. Use at least [2.93.0](https://github.com/cli/cli/security/advisories/GHSA-8xvp-7hj6-mcj9). Replace `X.Y.Z` with the version listed in [Releases](https://github.com/Azotlikide/FPV-Chase-and-Tag/releases) and run these commands in PowerShell from the folder containing the original ZIP.

```powershell
$repo = 'Azotlikide/FPV-Chase-and-Tag'
$version = 'X.Y.Z'
gh release verify "v$version" --repo $repo
if ($LASTEXITCODE -ne 0) { throw 'Release verification failed.' }
gh release verify-asset "v$version" "./FPVChaseAndTag-$version-win-x64.zip" --repo $repo
if ($LASTEXITCODE -ne 0) { throw 'ZIP verification failed.' }
```

Both checks must succeed before relying on the download. Use the same [asset check](https://cli.github.com/manual/gh_release_verify-asset) on the SPDX document and `SHA256SUMS.txt` if downloaded. The signature authenticates the published files. It cannot establish how the build ran, identify a Windows publisher or remove a SmartScreen warning.

## What this repository supports

The [release workflow](../.github/workflows/release-draft.yml) publishes a portable ZIP or prepares a separate signed installer draft. The [installer build](../tools/build-installer.ps1) can use a certificate from the Windows certificate store, SHA-256 and an RFC 3161 HTTPS timestamp. The workflow checks the resulting Authenticode status and compares the signer's certificate digest with the expected pin.

Keep automatic installer launch disabled until there is an approved trusted signer, a verified pin and physical installation, update, recovery and removal evidence. The [installer reference](../packaging/installer/README.md) describes build inputs. The [signing policy](code-signing-policy.md) controls approval and key handling.

## Options considered

| Distribution path | What would change |
| --- | --- |
| Microsoft Store with MSIX | Microsoft signs accepted MSIX packages. This would require a different package and certification process. Submitting an EXE through the Store retains publisher signing requirements. [Distribution paths](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/choose-distribution-path) and [first publication](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/publish-first-app) |
| Direct installer with Azure Artifact Signing | A provider-managed workflow would require supported identity verification and new CI integration. Check current [eligibility and setup](https://learn.microsoft.com/en-us/azure/artifact-signing/quickstart), [product details](https://azure.microsoft.com/en-us/products/artifact-signing) and [pricing](https://azure.microsoft.com/en-us/pricing/details/artifact-signing/) before committing to a plan. |
| Direct installer with a certificate authority | A trusted public certificate requires publisher verification and appropriate key storage. Review Microsoft's [code-signing options](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options). Even an EV certificate cannot guarantee that a new download avoids [SmartScreen warnings](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation). |
| SignPath Foundation | The proposed open-source route depends on eligibility, verifiable builds, documented policies and manual signing approval. Review the [Foundation terms](https://signpath.org/terms.html). Acceptance is external and no integration is active. |

## Decision

Retain the clearly disclosed unsigned ZIP for direct downloads. Revisit the SignPath proposal after public publication and reproducible release builds. A provider change needs a reviewed decision, verified identity, recovery plan and [release evidence](release-readiness.md). Update player instructions with the verified publisher name only after validating a real signature.
