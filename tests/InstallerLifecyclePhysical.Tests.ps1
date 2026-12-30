#requires -Version 7.4

[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ($env:CI -ne 'true' -or [string]::IsNullOrWhiteSpace($env:RUNNER_TEMP)) {
    throw 'Physical installer preflight is restricted to an explicitly disposable CI runner.'
}

$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$runId = [Guid]::NewGuid().ToString('N')
$testsRoot = [IO.Path]::GetFullPath((Join-Path $root 'artifacts\tests'))
$testRoot = [IO.Path]::GetFullPath((Join-Path $testsRoot "installer-lifecycle-physical-$runId"))
$allowedPrefix = $testsRoot + [IO.Path]::DirectorySeparatorChar
if (-not $testRoot.StartsWith($allowedPrefix, [StringComparison]::OrdinalIgnoreCase) -or
    -not [IO.Path]::GetFileName($testRoot).StartsWith('installer-lifecycle-physical-', [StringComparison]::Ordinal)) {
    throw 'Physical installer preflight escaped artifacts/tests.'
}

$fixtureRoot = Join-Path $testRoot 'fixture'
$archiveRoot = Join-Path $fixtureRoot 'archive'
$payloadRoot = Join-Path $archiveRoot 'FPV Chase & Tag'
$documentationRoot = Join-Path $payloadRoot 'Documentation'
$outputRoot = Join-Path $fixtureRoot 'output'
$workingRoot = Join-Path $fixtureRoot 'working'
$evidenceRoot = Join-Path $testRoot 'evidence'
$distRoot = [IO.Path]::GetFullPath((Join-Path $root 'dist'))
$packagePath = [IO.Path]::GetFullPath((Join-Path $distRoot "installer-lifecycle-physical-$runId.zip"))
$compilerPath = Join-Path $root 'artifacts\tools\InnoSetup-6.7.4\ISCC.exe'
$installerPath = Join-Path $outputRoot 'FPVChaseAndTag-Setup.exe'
$reportPath = Join-Path $evidenceRoot 'installer-lifecycle.json'

try {
    if (-not (Test-Path -LiteralPath $compilerPath -PathType Leaf)) {
        throw 'Pinned Inno Setup compiler is missing from the disposable runner.'
    }

    New-Item -ItemType Directory -Path $documentationRoot -Force | Out-Null
    New-Item -ItemType Directory -Path $distRoot -Force | Out-Null
    $appPath = Join-Path $payloadRoot 'FPVChaseAndTag.exe'
    [IO.File]::WriteAllBytes($appPath, [Text.Encoding]::UTF8.GetBytes('physical installer lifecycle fixture'))
    Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination (Join-Path $documentationRoot 'LICENSE')

    $records = @(
        foreach ($relative in @('FPVChaseAndTag.exe', 'Documentation/LICENSE')) {
            $candidate = Join-Path $payloadRoot $relative.Replace('/', [IO.Path]::DirectorySeparatorChar)
            $info = Get-Item -LiteralPath $candidate
            [ordered]@{
                name = $relative
                bytes = $info.Length
                sha256 = (Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash
            }
        }
    )
    [xml] $versionProps = Get-Content -LiteralPath (Join-Path $root 'build\Version.props') -Raw
    $manifest = [ordered]@{
        schemaVersion = 1
        application = 'FPV Chase & Tag'
        version = [string] $versionProps.Project.PropertyGroup.FPVCTApplicationVersion
        target = 'Windows x64 self-contained'
        files = $records
    }
    [IO.File]::WriteAllText(
        (Join-Path $payloadRoot 'MANIFEST.json'),
        (($manifest | ConvertTo-Json -Depth 5) + [Environment]::NewLine),
        [Text.UTF8Encoding]::new($false))
    Compress-Archive `
        -Path (Join-Path $archiveRoot '*') `
        -DestinationPath $packagePath `
        -CompressionLevel NoCompression

    & (Join-Path $root 'tools\build-installer.ps1') `
        -PackagePath $packagePath `
        -InnoCompilerPath $compilerPath `
        -OutputDirectory $outputRoot `
        -WorkingDirectory $workingRoot
    if (-not (Test-Path -LiteralPath $installerPath -PathType Leaf)) {
        throw 'Physical installer preflight did not build its exact installer fixture.'
    }

    & (Join-Path $root 'tools\test-installer-lifecycle.ps1') `
        -InstallerPath $installerPath `
        -PackagePath $packagePath `
        -OutputDirectory $evidenceRoot

    if (-not (Test-Path -LiteralPath $reportPath -PathType Leaf)) {
        throw 'Physical installer preflight did not retain its lifecycle report.'
    }
    $report = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json
    if ($report.schemaVersion -ne 3 -or
        $report.status -ne 'passed' -or
        $report.failurePhase -ne 'complete' -or
        -not $report.installProcessCompleted -or
        -not $report.installPayloadVerified -or
        -not $report.upgradeProcessCompleted -or
        -not $report.upgradePayloadVerified -or
        -not $report.uninstallProcessCompleted -or
        -not $report.uninstallPayloadRemoved -or
        -not $report.userStatePreserved -or
        -not $report.foreignFilePreserved -or
        -not $report.diagnosticLogsComplete -or
        -not $report.disposableCleanupComplete -or
        $null -ne $report.gateFailureCode) {
        throw 'Physical installer preflight report did not establish every required lifecycle phase.'
    }

    Write-Host 'PASS physical installer lifecycle preflight: install, manifest, upgrade, uninstall, state and evidence.'
}
finally {
    if (Test-Path -LiteralPath $packagePath -PathType Leaf) {
        Remove-Item -LiteralPath $packagePath -Force
    }
    if (Test-Path -LiteralPath $fixtureRoot -PathType Container) {
        $resolvedFixture = [IO.Path]::GetFullPath($fixtureRoot)
        if ($resolvedFixture.StartsWith($testRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            Remove-Item -LiteralPath $resolvedFixture -Recurse -Force
        }
    }
}

$global:LASTEXITCODE = 0
