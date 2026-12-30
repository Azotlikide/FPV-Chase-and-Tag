[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$packageBuilder = Get-Content -LiteralPath (Join-Path $root 'tools\package-app.ps1') -Raw
$releaseWorkflow = Get-Content -LiteralPath (Join-Path $root '.github\workflows\release-draft.yml') -Raw

foreach ($required in @(
    "rev-parse --verify 'HEAD^{commit}'",
    'status --porcelain=v1 --untracked-files=all',
    'if ($sourceTreeDirty)',
    'Release packaging requires a clean Git source tree',
    'refs/tags/$releaseTag',
    'Release source tree changed during packaging.',
    'Release source commit changed during packaging.',
    'telemetryInstallerVersion = $installerVersions[0].Groups[''version''].Value',
    'The packaged telemetry installer and installation manager must identify the same version.',
    'privateMatchProtocolVersion = 8',
    ':(glob)third_party/release/*.txt',
    'Duplicate release documentation filename.',
    'RELEASE_TAG does not resolve to the exact packaged source commit.',
    "'release-candidate'",
    'dotnetSdk = $dotnetSdkVersion',
    'requestedDotnetSdk = $requestedDotnetSdk',
    'nativeDependencies = @(',
    "checksumFile = 'SHA256SUMS.txt'",
    'immutableReleaseWorkflowRequired = $true',
    'githubAttestationRequiredForPublicRepository = $true'
)) {
    if (-not $packageBuilder.Contains($required, [StringComparison]::Ordinal)) {
        throw "Package manifest provenance policy is missing: $required"
    }
}

foreach ($required in @(
    'release-sha: ${{ steps.resolve-release-sha.outputs.release-sha }}',
    'ref: ${{ needs.release-gate.outputs.release-sha }}',
    'EXPECTED_RELEASE_SHA: ${{ needs.release-gate.outputs.release-sha }}',
    'Require successful pre-tag validation for the exact source commit',
    'EXPECTED_RELEASE_SHA: ${{ steps.resolve-release-sha.outputs.release-sha }}',
    "require_successful_push_run 'ci.yml' 'CI package preflight'",
    "require_successful_push_run 'quality.yml' 'source-quality validation'",
    "require_successful_push_run 'ui-compatibility.yml' 'hosted Windows UI compatibility'",
    'subject-checksums: release-assets/SHA256SUMS.txt',
    'Verify the immutable tag still targets the approved commit',
    'sha256sum --check SHA256SUMS.txt'
)) {
    if (-not $releaseWorkflow.Contains($required, [StringComparison]::Ordinal)) {
        throw "Release workflow provenance policy is missing: $required"
    }
}

if ($packageBuilder.IndexOf('if ($sourceTreeDirty)') -gt $packageBuilder.IndexOf('& $dotnet restore') -or
    $packageBuilder.IndexOf('Release source tree changed during packaging.') -gt $packageBuilder.IndexOf('new-deterministic-zip.ps1')) {
    throw 'Require clean tagged source before building and again before writing the ZIP.'
}
$build = [regex]::Match($releaseWorkflow, '(?ms)^  build:\r?\n.*?(?=^  attest:)').Value
$publisher = [regex]::Match($releaseWorkflow, '(?ms)^  publish:\r?\n.*?(?=^  verify-release:)').Value
$receipt = [regex]::Match($releaseWorkflow, '(?ms)^  verify-release:\r?\n.*\z').Value
if ($receipt -match 'actions/checkout@|: write|continue-on-error|\./tools/|\./tests/|gh release download') {
    throw 'Verify the original build assets in a separate read-only job without running repository code.'
}
if ($build -match 'contents: write' -or $publisher -match 'actions/checkout@|\./tools/|\./tests/|inputs\.summary' -or
    $releaseWorkflow -match '(?m)^  (?:push|pull_request|schedule):' -or
    [regex]::Matches($releaseWorkflow, 'contents: write').Count -ne 1 -or
    [regex]::Matches($releaseWorkflow, 'sha256sum --check SHA256SUMS.txt').Count -ne 2) {
    throw 'Keep publication manual and isolate the publisher from repository code, with both checksum gates.'
}

function Assert-OrderedSteps {
    param([string] $Job, [string[]] $Steps)
    $last = -1
    foreach ($step in $Steps) {
        $next = $Job.IndexOf($step, [StringComparison]::Ordinal)
        if ($next -le $last) { throw "Missing or misplaced release workflow step: $step" }
        $last = $next
    }
}
Assert-OrderedSteps $build @(
    'notes-sha256: ${{ steps.release-notes.outputs.sha256 }}',
    'ref: ${{ needs.release-gate.outputs.release-sha }}',
    'Verify the immutable source commit',
    './tools/package-app.ps1',
    './tools/assert-release-licenses.ps1 -VerifyPackage',
    './tests/AppPackage.Tests.ps1',
    './tools/generate-release-sbom.ps1',
    './tools/build-installer.ps1 -RequireSigned',
    'Expected exactly one Windows package matching the release tag.',
    'Expected exactly one SPDX SBOM matching the release tag.',
    'Get-AuthenticodeSignature -LiteralPath $installer.FullName',
    'if ($actualSigner -ne $env:FPVCT_UPDATE_SIGNER_SHA256)',
    '$assets += $installer',
    'id: release-notes',
    'VcpkgCommit = $env:FPVCT_VCPKG_COMMIT',
    "AssetDirectory = 'artifacts/release-output'",
    "OutputPath = 'artifacts/release-notes.md'",
    './tools/create-release-notes.ps1 @parameters',
    'Get-FileHash -LiteralPath $notes.OutputPath -Algorithm SHA256',
    'name: release-notes',
    'path: artifacts/release-notes.md',
    'if-no-files-found: error',
    'name: release-assets'
)
Assert-OrderedSteps $publisher @(
    'contents: write',
    'name: release-assets',
    'name: release-notes',
    'path: notes',
    'EXPECTED_NOTES_SHA256: ${{ needs.build.outputs.notes-sha256 }}',
    "Get-Item -LiteralPath 'notes/release-notes.md'",
    'Get-FileHash -LiteralPath $body.FullName -Algorithm SHA256',
    'Expected exactly one verified digest',
    'sha256sum --check SHA256SUMS.txt',
    'Verify the immutable tag still targets the approved commit',
    'gh release create $env:RELEASE_TAG'
)

Assert-OrderedSteps $receipt @(
    'needs: publish',
    "needs.publish.result == 'success' && inputs.kind == 'portable-release'",
    'contents: read',
    'attestations: read',
    'name: release-assets',
    'RELEASE_TAG: ${{ inputs.tag }}',
    '$PSNativeCommandUseErrorActionPreference = $true',
    "[version]'2.93.0'",
    'FPVChaseAndTag-$number-win-x64.zip',
    'FPVChaseAndTag-$number.spdx.json',
    'SHA256SUMS.txt',
    'gh release verify $tag --repo $repository',
    'if ($attempt -eq 6) { throw }',
    'foreach ($name in $names)',
    'gh release verify-asset $tag $file --repo $repository'
)

Write-Host 'PASS release provenance policy: clean source, digest gates, checkout-free publisher and read-only release attestation verification.'
