[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$workflowPath = Join-Path $root '.github\workflows\codeql.yml'
$aggregatePath = Join-Path $root 'tools\test.ps1'
$adrPath = Join-Path $root 'docs\decisions\0023-explicit-codeql-availability-gate.md'
$readinessPath = Join-Path $root 'docs\release-readiness.md'

foreach ($requiredPath in @(
    $workflowPath,
    $aggregatePath,
    $adrPath,
    $readinessPath
)) {
    if (-not (Test-Path -LiteralPath $requiredPath -PathType Leaf)) {
        throw "Required CodeQL policy file is missing: $requiredPath"
    }
}

$workflow = Get-Content -LiteralPath $workflowPath -Raw
$aggregate = Get-Content -LiteralPath $aggregatePath -Raw
$adr = Get-Content -LiteralPath $adrPath -Raw
$readiness = Get-Content -LiteralPath $readinessPath -Raw

if ($workflow -cnotmatch '(?m)^permissions: \{\}\r?$' -or
    $workflow -cnotmatch '(?ms)^  analyze:\r?\n.*?^    permissions:\r?\n      actions: read\r?\n      contents: read\r?\n      security-events: write\r?$' -or
    [regex]::Matches($workflow, 'security-events: write').Count -ne 1 -or
    $workflow -notmatch '(?m)^    - cron: "23 4 \* \* 1"$') {
    throw 'Only CodeQL analysis may upload security events. Keep weekly analysis and the no-permission skip.'
}
foreach ($language in @('csharp', 'javascript-typescript', 'actions')) {
    if ([regex]::Matches($workflow, "(?m)^          - language: $language\r?$").Count -ne 1) {
        throw "The CodeQL matrix must include exactly one $language analysis."
    }
}
if ($workflow -notmatch '(?m)- language: csharp\s+os: windows-latest\s+build-mode: manual' -or
    -not $workflow.Contains('run: ./tools/build.ps1') -or $workflow.Contains('upload-sarif')) {
    throw 'Keep the reviewed C# build and one CodeQL upload per language.'
}

$analysisGate = "if: `${{ github.event.repository.visibility == 'public' || vars.CODEQL_PRIVATE_GHAS_ENABLED == 'true' }}"
$unavailableGate = "if: `${{ github.event.repository.visibility != 'public' && vars.CODEQL_PRIVATE_GHAS_ENABLED != 'true' }}"

if (-not $workflow.Contains($analysisGate, [StringComparison]::Ordinal)) {
    throw 'The CodeQL analysis job is not gated on public visibility or the explicit private-GHAS variable.'
}

if (-not $workflow.Contains($unavailableGate, [StringComparison]::Ordinal)) {
    throw 'The explicit private-repository skip job is missing or does not invert the analysis gate.'
}

foreach ($requiredText in @(
    'SKIP - CodeQL unavailable without GHAS',
    '::notice title=CodeQL not executed::',
    'The analysis job was intentionally not started; this workflow result is not CodeQL validation.',
    'Setting CODEQL_PRIVATE_GHAS_ENABLED does not enable GitHub Advanced Security by itself.',
    'GITHUB_STEP_SUMMARY'
)) {
    if (-not $workflow.Contains($requiredText, [StringComparison]::Ordinal)) {
        throw "The CodeQL workflow is missing the explicit evidence text: $requiredText"
    }
}

if ($workflow -match '(?m)^\s*continue-on-error\s*:') {
    throw 'The CodeQL workflow must not conceal an analysis failure with continue-on-error.'
}

$initMatch = [regex]::Match($workflow, 'github/codeql-action/init@(?<sha>[0-9a-f]{40})')
$analyzeMatch = [regex]::Match($workflow, 'github/codeql-action/analyze@(?<sha>[0-9a-f]{40})')
if (-not $initMatch.Success -or -not $analyzeMatch.Success) {
    throw 'CodeQL init and analyze must both be pinned to full commit SHAs.'
}

if ($initMatch.Groups['sha'].Value -ne $analyzeMatch.Groups['sha'].Value) {
    throw 'CodeQL init and analyze must use the same pinned action commit.'
}

function Test-CodeQlAnalysisEnabled {
    param(
        [Parameter(Mandatory)]
        [string] $Visibility,

        [Parameter(Mandatory)]
        [AllowEmptyString()]
        [string] $PrivateGhasVariable
    )

    return $Visibility -eq 'public' -or $PrivateGhasVariable -eq 'true'
}

if (-not (Test-CodeQlAnalysisEnabled -Visibility 'public' -PrivateGhasVariable '')) {
    throw 'Public repositories must run CodeQL without a private-GHAS variable.'
}

if (-not (Test-CodeQlAnalysisEnabled -Visibility 'private' -PrivateGhasVariable 'true')) {
    throw 'Private repositories explicitly declaring GHAS availability must run CodeQL.'
}

if (Test-CodeQlAnalysisEnabled -Visibility 'private' -PrivateGhasVariable '') {
    throw 'Private repositories without the explicit GHAS variable must not start an unavailable analysis.'
}

if (Test-CodeQlAnalysisEnabled -Visibility 'private' -PrivateGhasVariable 'false') {
    throw 'Only the exact value true may opt a private repository into CodeQL analysis.'
}

if (-not $aggregate.Contains('tests\CodeQlPolicy.Tests.ps1', [StringComparison]::Ordinal)) {
    throw 'tools/test.ps1 must execute the CodeQL availability policy test.'
}

foreach ($document in @($adr, $readiness)) {
    foreach ($requiredText in @('CODEQL_PRIVATE_GHAS_ENABLED', 'GitHub Advanced Security')) {
        if (-not $document.Contains($requiredText, [StringComparison]::Ordinal)) {
            throw "A canonical English CodeQL policy document is missing: $requiredText"
        }
    }
}

Write-Host 'CodeQL policy tests passed: public/private gates, explicit skip evidence, pinned action parity, aggregate wiring and canonical English documentation are present.'
$global:LASTEXITCODE = 0
