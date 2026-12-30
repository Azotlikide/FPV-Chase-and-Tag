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

$release = Get-Content -LiteralPath (Join-Path $root '.github/workflows/release-draft.yml') -Raw
$gate = [regex]::Match($release, '(?ms)^  release-gate:\r?\n.*?(?=^  build:)').Value
$check = [regex]::Match($gate, '(?ms)^      - name: Require all three CodeQL analyses .*?(?=^      - name:)').Value
foreach ($required in @(
    'if: ${{ github.event.repository.private != true }}',
    'EXPECTED_RELEASE_SHA: ${{ steps.resolve-release-sha.outputs.release-sha }}',
    '$PSNativeCommandUseErrorActionPreference = $true',
    'gh api --method GET "$actions/workflows/codeql.yml/runs"',
    '-f branch=main -f event=push -f "head_sha=$env:EXPECTED_RELEASE_SHA" -f per_page=1',
    'gh api --method GET "$actions/runs/$runId/jobs"',
    '-f filter=latest -f per_page=100',
    '$env:GH_TOKEN = $null',
    './tools/assert-release-codeql.ps1 -ExpectedSha $env:EXPECTED_RELEASE_SHA -Run $run -JobList $jobList'
)) {
    if (-not $check.Contains($required, [StringComparison]::Ordinal)) {
        throw "The public release gate is missing its CodeQL check: $required"
    }
}

# Exercise the same validator used in the release job without credentials or a live API.
$validator = Join-Path $root 'tools/assert-release-codeql.ps1'
$sha = 'a' * 40
$run = @{
    id = 12345678901L
    head_sha = $sha
    head_branch = 'main'
    event = 'push'
    status = 'completed'
    conclusion = 'success'
}
$jobs = foreach ($language in 'csharp', 'javascript-typescript', 'actions') {
    @{
        name = "Analyze $language"
        run_id = $run.id
        head_sha = $sha
        status = 'completed'
        conclusion = 'success'
        steps = @(
            @{ name = 'Initialize CodeQL'; status = 'completed'; conclusion = 'success' }
            @{ name = 'Build C# projects'; status = 'completed'; conclusion = $(if ($language -eq 'csharp') { 'success' } else { 'skipped' }) }
            @{ name = 'Analyze'; status = 'completed'; conclusion = 'success' }
        )
    }
}
$jobs += @{ name = 'SKIP - CodeQL unavailable without GHAS'; status = 'completed'; conclusion = 'skipped' }
$listing = @{ total_count = $jobs.Count; jobs = $jobs }
$fixture = @{ Run = $run; JobList = $listing } | ConvertTo-Json -Depth 8
$evidence = $fixture | ConvertFrom-Json
& $validator -ExpectedSha $sha -Run $evidence.Run -JobList $evidence.JobList 6>$null

$invalid = @{
    'different release commit' = { $evidence.Run.head_sha = 'b' * 40 }
    'pull request' = { $evidence.Run.event = 'pull_request' }
    'other branch' = { $evidence.Run.head_branch = 'other' }
    'failed workflow' = { $evidence.Run.conclusion = 'failure' }
    'incomplete page' = { $evidence.JobList.total_count++ }
    'only skip explanation' = {
        $evidence.JobList.jobs = @($evidence.JobList.jobs[3])
        $evidence.JobList.jobs[0].conclusion = 'success'
        $evidence.JobList.total_count = 1
    }
    'duplicate job' = { $evidence.JobList.jobs[3] = $evidence.JobList.jobs[0] }
    'different workflow run' = { $evidence.JobList.jobs[1].run_id++ }
    'different job commit' = { $evidence.JobList.jobs[2].head_sha = 'c' * 40 }
    'skipped C#' = { $evidence.JobList.jobs[0].conclusion = 'skipped' }
    'failed JavaScript' = { $evidence.JobList.jobs[1].conclusion = 'failure' }
    'missing Actions' = { $evidence.JobList.jobs[2].name = 'Other' }
    'skipped C# build' = { $evidence.JobList.jobs[0].steps[1].conclusion = 'skipped' }
    'skipped initialization' = { $evidence.JobList.jobs[1].steps[0].conclusion = 'skipped' }
    'skipped analysis' = { $evidence.JobList.jobs[2].steps[2].conclusion = 'skipped' }
}
foreach ($case in $invalid.GetEnumerator()) {
    $evidence = $fixture | ConvertFrom-Json
    & $case.Value
    try {
        & $validator -ExpectedSha $sha -Run $evidence.Run -JobList $evidence.JobList
    }
    catch {
        if ($_.Exception.Message -notmatch '^(CodeQL|The CodeQL|Expected exactly one CodeQL)') { throw }
        continue
    }
    throw "The release gate accepted invalid CodeQL evidence: $($case.Key)."
}
Write-Host "PASS CodeQL policy, including all three release analyses and $($invalid.Count) rejected evidence cases."
$global:LASTEXITCODE = 0
