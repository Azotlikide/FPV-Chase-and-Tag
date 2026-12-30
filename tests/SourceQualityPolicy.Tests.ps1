[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$workflow = Get-Content -LiteralPath (Join-Path $projectRoot '.github/workflows/quality.yml') -Raw
$profile = Get-Content -LiteralPath (Join-Path $projectRoot 'tools/check-security-profile.ps1') -Raw
$targets = Get-Content -LiteralPath (Join-Path $projectRoot 'tools/SecurityProfile.targets') -Raw
$analyzer = Get-Content -LiteralPath (Join-Path $projectRoot 'tools/run-powershell-analysis.ps1') -Raw
$luaPackage = Get-Content -LiteralPath (Join-Path $projectRoot 'tools/lua-syntax-check/package.json') -Raw | ConvertFrom-Json
$luaLock = Get-Content -LiteralPath (Join-Path $projectRoot 'tools/lua-syntax-check/package-lock.json') -Raw | ConvertFrom-Json -AsHashtable

foreach ($marker in @(
    './tools/check-security-profile.ps1',
    '-p:NuGetAuditMode=all',
    'npm audit --audit-level=high',
    'dotnet format ./FPVChaseAndTag.slnx --verify-no-changes --no-restore --severity warn',
    './tools/run-powershell-analysis.ps1',
    'npm ci --ignore-scripts',
    'npm run check')) {
    if ($workflow.IndexOf($marker, [StringComparison]::Ordinal) -lt 0) {
        throw "The source-quality workflow is missing: $marker"
    }
}
foreach ($marker in @('-p:AnalysisLevelSecurity=10.0-all', '-p:TreatWarningsAsErrors=true',
        'CustomAfterMicrosoftCommonTargets', 'SecurityProfile.targets', '$checked.Contains($_)')) {
    if (-not $profile.Contains($marker, [StringComparison]::Ordinal)) {
        throw "Missing SDK security profile check: $marker"
    }
}
foreach ($marker in @('analysislevelsecurity_10_all', 'CscCommandLineArgs', 'SkipCompilerExecution',
        '_SkipAnalyzers', 'Missing SDK security configuration')) {
    if (-not $targets.Contains($marker, [StringComparison]::Ordinal)) {
        throw "Missing per-project security analyzer evidence check: $marker"
    }
}
foreach ($pin in @(
    "`$version = '1.25.0'",
    "`$packageBytes = 14658674L",
    "`$packageSha256 = '14E634C828EB98EFB9F40B2918BA90F139ED5ECCDF663A2A747736D996995D60'")) {
    if ($analyzer.IndexOf($pin, [StringComparison]::Ordinal) -lt 0) {
        throw "The PSScriptAnalyzer runner is missing its official package pin: $pin"
    }
}
if ($luaPackage.dependencies.luaparse -ne '0.3.1' -or
    $luaLock['packages']['node_modules/luaparse']['version'] -ne '0.3.1' -or
    [string]$luaLock['packages']['node_modules/luaparse']['integrity'] -ne 'sha512-b21h2bFEbtGXmVqguHogbyrMAA0wOHyp9u/rx+w6Yc9pW1t9YjhGUsp87lYcp7pFRqSWN/PhFkrdIqKEUzRjjQ==') {
    throw 'The Lua parser dependency is not exactly locked to the audited luaparse package.'
}

Write-Host 'Source quality policy covers SDK security analyzers, formatting, pinned PSScriptAnalyzer and locked Lua parsing.'
