#requires -Version 7.4

[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
[xml] $versionProps = Get-Content -LiteralPath (Join-Path $root 'build\Version.props') -Raw
$applicationVersion = [string] $versionProps.Project.PropertyGroup.FPVCTApplicationVersion
$fileVersion = [string] $versionProps.Project.PropertyGroup.FPVCTFileVersion
$packageBuilder = Get-Content -LiteralPath (Join-Path $root 'tools\package-app.ps1') -Raw
$releaseWorkflow = Get-Content -LiteralPath (Join-Path $root '.github\workflows\release-draft.yml') -Raw
$releaseNotesGenerator = Get-Content -LiteralPath (Join-Path $root 'tools\create-release-notes.ps1') -Raw
$readme = Get-Content -LiteralPath (Join-Path $root 'README.md') -Raw
$privateUpdates = Get-Content -LiteralPath (Join-Path $root 'docs\private-updates.md') -Raw

function Test-ReleaseIdentity([string] $Version, [string] $WindowsVersion) {
    $component = '(?:0|[1-9][0-9]{0,2})'
    return $Version -cmatch "\A$component\.$component\.$component\z" -and
        [string]::Equals($WindowsVersion, "$Version.0", [StringComparison]::Ordinal)
}

if (-not (Test-ReleaseIdentity $applicationVersion $fileVersion)) {
    throw 'Version.props must pair a stable MAJOR.MINOR.PATCH (components 0-999 without leading zeros) with MAJOR.MINOR.PATCH.0.'
}
foreach ($valid in '0.0.0', '1.0.0', '12.34.56', '999.999.999') {
    if (-not (Test-ReleaseIdentity $valid "$valid.0")) {
        throw "Valid release identity rejected for $valid."
    }
}
foreach ($invalid in 'v1.0.0', '01.0.0', '1.00.0', '1.0.00', '1.0', '1.0.0.0', '1.0.0-beta', '1.0.1000', "1.0.0`n") {
    if (Test-ReleaseIdentity $invalid "$invalid.0") {
        throw 'Invalid release identity accepted.'
    }
}
foreach ($mismatch in '1.0.0', '1.0.0.1', '1.0.1.0', '0.9.9.0') {
    if (Test-ReleaseIdentity '1.0.0' $mismatch) {
        throw "Mismatched Windows file version accepted for 1.0.0: $mismatch."
    }
}

foreach ($required in @(
    '$applicationVersionPattern',
    "if (`$null -eq `$releaseTag -and `$version -notmatch '-')",
    'Development packages require an explicit prerelease version in build/Version.props.',
    'RELEASE_TAG version does not exactly match build/Version.props.'
)) {
    if (-not $packageBuilder.Contains($required, [StringComparison]::Ordinal)) {
        throw "Portable packaging is missing the development/release identity guard: $required"
    }
}

if (-not $releaseWorkflow.Contains(
        'if [[ ! "$RELEASE_TAG" =~ ^v(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})$ ]]; then',
        [StringComparison]::Ordinal) -or
    -not $releaseWorkflow.Contains(
        'The requested tag does not exactly match build/Version.props.',
        [StringComparison]::Ordinal)) {
    throw 'The immutable release workflow must continue to accept only an exact stable version tag.'
}

if ($releaseWorkflow -match '(?m)^ +title:|inputs\.title|RELEASE_TITLE|\$displayTitle|--generate-notes' -or
    $releaseWorkflow -cnotmatch '(?m)^      summary:\r?$' -or
    -not $releaseWorkflow.Contains('RELEASE_SUMMARY: ${{ inputs.summary }}', [StringComparison]::Ordinal) -or
    -not $releaseWorkflow.Contains('Summary = $env:RELEASE_SUMMARY', [StringComparison]::Ordinal)) {
    throw 'The dispatch form must supply only a body summary and never a display title.'
}
$publishCommands = [regex]::Matches($releaseWorkflow, '(?m)^ +gh release create .*(?:\n +--.*)+')
if ($publishCommands.Count -ne 2) {
    throw 'Expected one portable publisher and one installer draft publisher.'
}
foreach ($command in $publishCommands) {
    if ($command.Value -cnotmatch '^ +gh release create \$env:RELEASE_TAG @assets ' -or
        $command.Value -cnotmatch '(?m)^ +--title \$env:RELEASE_TAG\r?$' -or
        ([regex]::Matches($command.Value, '--title')).Count -ne 1 -or
        -not $command.Value.Contains('--repo ''${{ github.repository }}''') -or
        -not $command.Value.Contains('--notes-file release-notes.md') -or
        -not $command.Value.Contains('--verify-tag')) {
        throw 'Each publisher must use the exact tag alone, an explicit repository and verified release notes.'
    }
}
if (-not $publishCommands[0].Value.Contains('--latest') -or $publishCommands[0].Value.Contains('--draft') -or
    -not $publishCommands[1].Value.Contains('--draft') -or $publishCommands[1].Value.Contains('--latest')) {
    throw 'Only the portable release may become latest. The signed installer must remain a draft.'
}

if (-not $releaseNotesGenerator.Contains(
        'Installations from v0.7.0 through v0.7.9 require one manual installation of v0.7.11',
        [StringComparison]::Ordinal) -or
    -not $privateUpdates.Contains(
        'manual download of the complete v0.7.11 ZIP',
        [StringComparison]::Ordinal) -or
    -not $privateUpdates.Contains(
        'Versions v0.7.0 through v0.7.9 cannot safely complete this bridge update',
        [StringComparison]::Ordinal)) {
    throw 'The v0.7.11 release instructions must require a manual bridge from every affected v0.7.0-v0.7.9 installation.'
}

$publicRepository = 'Azotlikide/FPV-Chase-and-Tag'
$updaterSource = Get-Content -LiteralPath (Join-Path $root 'src\FPVChaseAndTag.App\Services\ApplicationUpdateService.cs') -Raw
$inventoryGenerator = Get-Content -LiteralPath (Join-Path $root 'tools\generate-release-sbom.ps1') -Raw
if (-not $updaterSource.Contains('owner = "Azotlikide";') -or
    -not $updaterSource.Contains('repository = "FPV-Chase-and-Tag";') -or
    -not $packageBuilder.Contains("repository = '$publicRepository'") -or
    -not $releaseNotesGenerator.Contains("`$Repository = '$publicRepository'") -or
    -not $inventoryGenerator.Contains("https://github.com/$publicRepository")) {
    throw 'The updater, package, release notes and inventory must agree on the public repository.'
}

foreach ($staleInstruction in @(
    'Existing v0.7.0 installations require one manual installation of v0.7.1',
    'In v0.7.1 and later, the repository owner can connect'
)) {
    if ($releaseWorkflow.Contains($staleInstruction, [StringComparison]::Ordinal) -or
        $readme.Contains($staleInstruction, [StringComparison]::Ordinal) -or
        $privateUpdates.Contains($staleInstruction, [StringComparison]::Ordinal)) {
        throw "Stale private-update bridge instruction remains: $staleInstruction"
    }
}

Write-Host "PASS version identity policy: $applicationVersion matches $fileVersion, both titles equal the tag and the private bridge is documented."
$global:LASTEXITCODE = 0
