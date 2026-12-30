[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$script = Get-Content -LiteralPath (Join-Path $projectRoot 'tools/generate-release-sbom.ps1') -Raw
$workflow = Get-Content -LiteralPath (Join-Path $projectRoot '.github/workflows/release-draft.yml') -Raw

foreach ($pin in @(
    "`$toolVersion = '4.1.4'",
    "`$toolBytes = 80520136L",
    "`$toolSha256 = '9BA208CBEC21C93B6D1BA01F50681A47D9D14D302F59B33E505B220B89AA0363'",
    "releases/download/v`$toolVersion/sbom-tool-win-x64.exe",
    "spdxVersion -ne 'SPDX-2.2'",
    '$jsonEscapedWindowsUsersPath',
    'ConvertTo-Json -Compress',
    'runner-local path')) {
    if ($script.IndexOf($pin, [StringComparison]::Ordinal) -lt 0) {
        throw "The release SBOM generator is missing a required pin or privacy gate: $pin"
    }
}
foreach ($workflowMarker in @(
    './tools/generate-release-sbom.ps1',
    "-Filter 'FPVChaseAndTag-*.spdx.json'",
    'Get-ChildItem release-assets',
    '$sbom.Count -ne 1',
    '$sbom[0].FullName')) {
    if ($workflow.IndexOf($workflowMarker, [StringComparison]::Ordinal) -lt 0) {
        throw "The release workflow is missing its SPDX asset gate: $workflowMarker"
    }
}

foreach ($publisherGate in @(
    '$sbom.Count -ne 1',
    '$sbom[0].FullName')) {
    $occurrences = [Regex]::Matches($workflow, [Regex]::Escape($publisherGate)).Count
    if ($occurrences -lt 2) {
        throw "Both the portable release and signed-installer draft must require exactly one SPDX asset: $publisherGate"
    }
}

Write-Host 'Release SBOM pin and publication policy tests passed.'
