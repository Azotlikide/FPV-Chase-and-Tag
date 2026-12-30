[CmdletBinding()]
param(
    [switch] $NoRestore,

    [switch] $NoBuild,

    [switch] $SkipToolRestore,

    [string] $CoverageToolPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$localDotnet = Join-Path $projectRoot '.dotnet\dotnet.exe'
$dotnet = if (Test-Path -LiteralPath $localDotnet -PathType Leaf) { $localDotnet } else { 'dotnet' }
$env:DOTNET_COVERAGE_TELEMETRY_OPTOUT = '1'
$env:DOTNET_COVERAGE_NOLOGO = '1'

if (-not $SkipToolRestore -and [string]::IsNullOrWhiteSpace($CoverageToolPath)) {
    & $dotnet tool restore
    if ($LASTEXITCODE -ne 0) {
        throw "Pinned dotnet tool restore failed with exit code $LASTEXITCODE."
    }
}

if (-not $NoRestore) {
    & $dotnet restore (Join-Path $projectRoot 'FPVChaseAndTag.slnx') -p:RestoreLockedMode=true -m:1
    if ($LASTEXITCODE -ne 0) {
        throw "Locked solution restore failed with exit code $LASTEXITCODE."
    }
}

$testProjects = @(
    'tests\FPVChaseAndTag.Core.Tests\FPVChaseAndTag.Core.Tests.csproj',
    'tests\FPVChaseAndTag.Telemetry.Tests\FPVChaseAndTag.Telemetry.Tests.csproj',
    'tests\FPVChaseAndTag.Networking.Tests\FPVChaseAndTag.Networking.Tests.csproj',
    'tests\FPVChaseAndTag.Integration.Tests\FPVChaseAndTag.Integration.Tests.csproj',
    'tests\FPVChaseAndTag.Signaling.Tests\FPVChaseAndTag.Signaling.Tests.csproj',
    'tests\FPVChaseAndTag.Updates.Tests\FPVChaseAndTag.Updates.Tests.csproj',
    'tests\FPVChaseAndTag.Adversarial.Tests\FPVChaseAndTag.Adversarial.Tests.csproj'
)
if (-not $NoBuild) {
    foreach ($relativeProject in $testProjects) {
        & $dotnet build (Join-Path $projectRoot $relativeProject) --no-restore --configuration Release --maxcpucount:1
        if ($LASTEXITCODE -ne 0) {
            throw "Coverage target build failed for $relativeProject with exit code $LASTEXITCODE."
        }
    }
}

$artifactDirectory = Join-Path $projectRoot 'artifacts\coverage'
New-Item -ItemType Directory -Path $artifactDirectory -Force | Out-Null
$reportPath = Join-Path $artifactDirectory 'critical.cobertura.xml'
$runner = Join-Path $projectRoot 'tools\run-critical-coverage-targets.ps1'
$shell = Join-Path $PSHOME 'pwsh.exe'
if (-not (Test-Path -LiteralPath $shell -PathType Leaf)) {
    $shell = (Get-Process -Id $PID).Path
}

$collectArguments = @(
    'collect',
    '--nologo',
    '--output-format', 'cobertura',
    '--output', $reportPath,
    $shell,
    '-NoProfile',
    '-NonInteractive',
    '-File', $runner
)
if ([string]::IsNullOrWhiteSpace($CoverageToolPath)) {
    & $dotnet tool run dotnet-coverage @collectArguments
}
else {
    $resolvedTool = [IO.Path]::GetFullPath((Join-Path $projectRoot $CoverageToolPath))
    if (-not (Test-Path -LiteralPath $resolvedTool -PathType Leaf)) {
        throw "Coverage tool is missing: $resolvedTool"
    }
    & $resolvedTool @collectArguments
}
if ($LASTEXITCODE -ne 0) {
    throw "Critical coverage collection failed with exit code $LASTEXITCODE."
}
if (-not (Test-Path -LiteralPath $reportPath -PathType Leaf)) {
    throw 'Critical coverage collection did not produce a Cobertura report.'
}

[xml] $report = Get-Content -LiteralPath $reportPath -Raw
$thresholdPath = Join-Path $projectRoot 'config\critical-coverage-thresholds.json'
$policy = Get-Content -LiteralPath $thresholdPath -Raw | ConvertFrom-Json
if ($policy.schemaVersion -ne 1 -or @($policy.assemblies).Count -eq 0) {
    throw 'Critical coverage threshold policy has an unsupported or empty schema.'
}

$failures = [Collections.Generic.List[string]]::new()
foreach ($threshold in @($policy.assemblies)) {
    $package = @($report.coverage.packages.package) |
        Where-Object { $_.name -eq $threshold.name } |
        Select-Object -First 1
    if ($null -eq $package) {
        $failures.Add("$($threshold.name): assembly is absent from the coverage report")
        continue
    }

    $linePercent = [double]::Parse(
        [string]$package.'line-rate',
        [Globalization.CultureInfo]::InvariantCulture) * 100
    $branchPercent = [double]::Parse(
        [string]$package.'branch-rate',
        [Globalization.CultureInfo]::InvariantCulture) * 100
    Write-Host ('COVERAGE {0}: line={1:N2}% (minimum {2:N2}%), branch={3:N2}% (minimum {4:N2}%)' -f
        $threshold.name,
        $linePercent,
        [double]$threshold.minimumLinePercent,
        $branchPercent,
        [double]$threshold.minimumBranchPercent)

    if ($linePercent + 0.0001 -lt [double]$threshold.minimumLinePercent) {
        $failures.Add(('{0}: line coverage {1:N2}% is below {2:N2}%' -f
            $threshold.name, $linePercent, [double]$threshold.minimumLinePercent))
    }
    if ($branchPercent + 0.0001 -lt [double]$threshold.minimumBranchPercent) {
        $failures.Add(('{0}: branch coverage {1:N2}% is below {2:N2}%' -f
            $threshold.name, $branchPercent, [double]$threshold.minimumBranchPercent))
    }
}

foreach ($threshold in @($policy.classes)) {
    $package = @($report.coverage.packages.package) |
        Where-Object { $_.name -eq $threshold.assembly } |
        Select-Object -First 1
    $class = if ($null -eq $package) {
        $null
    }
    else {
        @($package.classes.class) |
            Where-Object { $_.name -eq $threshold.name } |
            Select-Object -First 1
    }
    if ($null -eq $class) {
        $failures.Add("$($threshold.name): class is absent from the coverage report")
        continue
    }

    $linePercent = [double]::Parse(
        [string]$class.'line-rate',
        [Globalization.CultureInfo]::InvariantCulture) * 100
    $branchPercent = [double]::Parse(
        [string]$class.'branch-rate',
        [Globalization.CultureInfo]::InvariantCulture) * 100
    Write-Host ('COVERAGE {0}: line={1:N2}% (minimum {2:N2}%), branch={3:N2}% (minimum {4:N2}%)' -f
        $threshold.name,
        $linePercent,
        [double]$threshold.minimumLinePercent,
        $branchPercent,
        [double]$threshold.minimumBranchPercent)

    if ($linePercent + 0.0001 -lt [double]$threshold.minimumLinePercent) {
        $failures.Add(('{0}: line coverage {1:N2}% is below {2:N2}%' -f
            $threshold.name, $linePercent, [double]$threshold.minimumLinePercent))
    }
    if ($branchPercent + 0.0001 -lt [double]$threshold.minimumBranchPercent) {
        $failures.Add(('{0}: branch coverage {1:N2}% is below {2:N2}%' -f
            $threshold.name, $branchPercent, [double]$threshold.minimumBranchPercent))
    }
}

if ($failures.Count -ne 0) {
    throw "Critical coverage gate failed:`n - $($failures -join "`n - ")"
}

Write-Host "Critical coverage thresholds passed. Report: $reportPath"
$global:LASTEXITCODE = 0
