[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$workflow = Get-Content -LiteralPath (Join-Path $root '.github\workflows\ui-compatibility.yml') -Raw
$runner = Get-Content -LiteralPath (Join-Path $root 'tools\test-ui-compatibility.ps1') -Raw

foreach ($required in @(
    'windows-2022',
    'windows-2025',
    'retention-days: 7',
    'if: always()',
    'persist-credentials: false',
    'SIMULATION-DEMO-ui-compatibility-',
    'push:',
    '- main',
    'test-ui-compatibility.ps1'
)) {
    if (-not $workflow.Contains($required, [StringComparison]::Ordinal)) {
        throw "UI compatibility workflow is missing: $required"
    }
}

foreach ($required in @(
    'requestedDpiPercent = @(100, 125, 150, 175, 200, 250, 300, 400)',
    'physicalMonitorValidated = $false',
    'displayHotPlugValidated = $false',
    "evidenceClassification = 'SIMULATION / DEMO'",
    'Assert-ReadyPreviewSuccessColor',
    'Assert-BorderlessDesignMatrix',
    'Assert-InfectionSeriesVisualMatrix',
    'Assert-HudEditorVisualMatrix',
    'readySemanticGreenPixels = $readyGreenPixels',
    'borderlessDesignCases = $borderlessDesignCases',
    'infectionVisualCases = $infectionVisualCases',
    'hudEditorVisualCases = $hudEditorVisualCases',
    '$imageCount -ne 102',
    "'UI_COMPATIBILITY_FAILED'",
    "dotnet restore `$project --runtime win-x64 --locked-mode",
    "dotnet build `$project --configuration Release --runtime win-x64 --no-restore",
    "'UI_RESTORE_FAILED'"
)) {
    if (-not $runner.Contains($required, [StringComparison]::Ordinal)) {
        throw "UI compatibility runner is missing: $required"
    }
}

Write-Host 'PASS UI compatibility policy: two hosted Windows images, bounded evidence and explicit physical limitations.'
