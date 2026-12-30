[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$manifestPath = Join-Path $projectRoot '.config\dotnet-tools.json'
$thresholdPath = Join-Path $projectRoot 'config\critical-coverage-thresholds.json'
$coverageScript = Get-Content -LiteralPath (Join-Path $projectRoot 'tools\check-critical-coverage.ps1') -Raw
$coverageRunner = Get-Content -LiteralPath (Join-Path $projectRoot 'tools\run-critical-coverage-targets.ps1') -Raw
$adversarialTests = Get-Content -LiteralPath (Join-Path $projectRoot 'tests\FPVChaseAndTag.Adversarial.Tests\Program.cs') -Raw
$aggregate = Get-Content -LiteralPath (Join-Path $projectRoot 'tools\test.ps1') -Raw
$qualityWorkflow = Get-Content -LiteralPath (Join-Path $projectRoot '.github\workflows\quality.yml') -Raw
$solution = Get-Content -LiteralPath (Join-Path $projectRoot 'FPVChaseAndTag.slnx') -Raw

$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
$coverageTool = $manifest.tools.'dotnet-coverage'
if ($manifest.version -ne 1 -or -not $manifest.isRoot -or
    $coverageTool.version -ne '18.12.0' -or
    @($coverageTool.commands).Count -ne 1 -or
    $coverageTool.commands[0] -ne 'dotnet-coverage') {
    throw 'The Microsoft dotnet-coverage tool must remain root-scoped and exactly pinned to 18.12.0.'
}

$policy = Get-Content -LiteralPath $thresholdPath -Raw | ConvertFrom-Json
if ($policy.schemaVersion -ne 1) {
    throw 'The critical coverage policy schema is unsupported.'
}
$minimums = [ordered]@{
    'FPVChaseAndTag.Core' = @(85, 70)
    'FPVChaseAndTag.Telemetry' = @(75, 60)
    'FPVChaseAndTag.Networking' = @(40, 35)
    'FPVChaseAndTag.Integration' = @(42, 30)
    'FPVChaseAndTag.Signaling' = @(45, 40)
    'FPVChaseAndTag.Updates' = @(75, 60)
}
if (@($policy.assemblies).Count -ne $minimums.Count) {
    throw 'The coverage policy must contain exactly the six critical production assemblies.'
}
foreach ($entry in $minimums.GetEnumerator()) {
    $threshold = @($policy.assemblies) | Where-Object { $_.name -eq $entry.Key }
    if (@($threshold).Count -ne 1) {
        throw "Coverage threshold is missing or duplicated for $($entry.Key)."
    }
    if ([double]$threshold.minimumLinePercent -lt $entry.Value[0] -or
        [double]$threshold.minimumBranchPercent -lt $entry.Value[1]) {
        throw "Coverage thresholds for $($entry.Key) were weakened below the measured baseline guard."
    }
}

$criticalClassMinimums = [ordered]@{
    'FPVChaseAndTag.Telemetry.TelemetryFrameCodec' = @(85, 75)
    'FPVChaseAndTag.Networking.Protocol.ProtocolCodec' = @(70, 60)
    'FPVChaseAndTag.Networking.Security.AssistedInvitation' = @(80, 65)
    'FPVChaseAndTag.Networking.Transport.BoundedInbox<T>' = @(95, 90)
    'FPVChaseAndTag.Integration.PrivateMatchInvitationCode' = @(80, 70)
    'FPVChaseAndTag.Signaling.SignalingRoomRegistry' = @(80, 70)
}
if (@($policy.classes).Count -ne $criticalClassMinimums.Count) {
    throw 'The coverage policy must contain exactly the six hostile-input and queue classes.'
}
foreach ($entry in $criticalClassMinimums.GetEnumerator()) {
    $threshold = @($policy.classes) | Where-Object { $_.name -eq $entry.Key }
    if (@($threshold).Count -ne 1) {
        throw "Critical class coverage threshold is missing or duplicated for $($entry.Key)."
    }
    if ([double]$threshold.minimumLinePercent -lt $entry.Value[0] -or
        [double]$threshold.minimumBranchPercent -lt $entry.Value[1]) {
        throw "Critical class coverage thresholds for $($entry.Key) were weakened."
    }
}

foreach ($marker in @(
    "'--output-format', 'cobertura'",
    "'config\critical-coverage-thresholds.json'",
    'minimumLinePercent',
    'minimumBranchPercent',
    'Critical coverage gate failed')) {
    if ($coverageScript.IndexOf($marker, [StringComparison]::Ordinal) -lt 0) {
        throw "The critical coverage gate is missing: $marker"
    }
}
foreach ($marker in @(
    "'--without-local-listeners'",
    'FPVChaseAndTag.Adversarial.Tests.dll',
    'All bounded critical coverage targets completed.')) {
    if ($coverageRunner.IndexOf($marker, [StringComparison]::Ordinal) -lt 0) {
        throw "The critical coverage runner is missing its bounded marker: $marker"
    }
}

foreach ($marker in @(
    'HostileCaseCount = 4_096',
    'ValidPropertyCaseCount = 512',
    'SignalingSoakCycles = 64',
    '0x54454C454D455452UL',
    '0x50524F544F434F4CUL',
    '0x494E564954415449UL',
    'operations = 100_000',
    'target-backpressure',
    'target-unavailable')) {
    if ($adversarialTests.IndexOf($marker, [StringComparison]::Ordinal) -lt 0) {
        throw "The deterministic adversarial suite is missing its fixed bound or seed: $marker"
    }
}
foreach ($forbiddenNetworkPrimitive in @('TcpListener', 'HttpListener', 'ClientWebSocket', 'WebApplication.CreateBuilder')) {
    if ($adversarialTests.IndexOf($forbiddenNetworkPrimitive, [StringComparison]::Ordinal) -ge 0) {
        throw "The bounded adversarial suite must not open a listener or network client: $forbiddenNetworkPrimitive"
    }
}

foreach ($marker in @(
    'AdversarialQualityPolicy.Tests.ps1',
    'FPVChaseAndTag.Adversarial.Tests.dll',
    'Invoke-BoundedTestProcess')) {
    if ($aggregate.IndexOf($marker, [StringComparison]::Ordinal) -lt 0) {
        throw "The default aggregate does not enforce the adversarial suite: $marker"
    }
}
if ($solution.IndexOf('tests/FPVChaseAndTag.Adversarial.Tests/FPVChaseAndTag.Adversarial.Tests.csproj', [StringComparison]::Ordinal) -lt 0) {
    throw 'The deterministic adversarial test project is missing from the solution.'
}
foreach ($marker in @(
    'name: Measured critical coverage',
    './tools/check-critical-coverage.ps1 -NoRestore',
    'critical.cobertura.xml',
    'timeout-minutes: 20')) {
    if ($qualityWorkflow.IndexOf($marker, [StringComparison]::Ordinal) -lt 0) {
        throw "Source-quality CI is missing its measured coverage gate: $marker"
    }
}

Write-Host 'Measured coverage, deterministic hostile-input properties, and bounded in-process soak are policy-gated.'
$global:LASTEXITCODE = 0
