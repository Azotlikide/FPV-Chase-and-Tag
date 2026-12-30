[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$localDotnet = Join-Path $projectRoot '.dotnet\dotnet.exe'
$dotnet = if (Test-Path -LiteralPath $localDotnet -PathType Leaf) { $localDotnet } else { 'dotnet' }

$targets = @(
    @{
        Name = 'Core rules'
        Assembly = 'tests\FPVChaseAndTag.Core.Tests\bin\Release\net10.0\FPVChaseAndTag.Core.Tests.dll'
        Arguments = @()
    },
    @{
        Name = 'Telemetry'
        Assembly = 'tests\FPVChaseAndTag.Telemetry.Tests\bin\Release\net10.0\FPVChaseAndTag.Telemetry.Tests.dll'
        Arguments = @()
    },
    @{
        Name = 'Networking without listeners'
        Assembly = 'tests\FPVChaseAndTag.Networking.Tests\bin\Release\net10.0-windows\FPVChaseAndTag.Networking.Tests.dll'
        Arguments = @('--without-local-listeners')
    },
    @{
        Name = 'Integration'
        Assembly = 'tests\FPVChaseAndTag.Integration.Tests\bin\Release\net10.0-windows\FPVChaseAndTag.Integration.Tests.dll'
        Arguments = @()
    },
    @{
        Name = 'Signaling registry'
        Assembly = 'tests\FPVChaseAndTag.Signaling.Tests\bin\Release\net10.0\FPVChaseAndTag.Signaling.Tests.dll'
        Arguments = @()
    },
    @{
        Name = 'Updates'
        Assembly = 'tests\FPVChaseAndTag.Updates.Tests\bin\Release\net10.0\FPVChaseAndTag.Updates.Tests.dll'
        Arguments = @()
    },
    @{
        Name = 'Deterministic adversarial and bounded soak'
        Assembly = 'tests\FPVChaseAndTag.Adversarial.Tests\bin\Release\net10.0-windows\win-x64\FPVChaseAndTag.Adversarial.Tests.dll'
        Arguments = @()
    }
)

foreach ($target in $targets) {
    $assembly = Join-Path $projectRoot ([string]$target.Assembly)
    if (-not (Test-Path -LiteralPath $assembly -PathType Leaf)) {
        throw "Coverage target is missing: $assembly"
    }

    & $dotnet $assembly @($target.Arguments)
    if ($LASTEXITCODE -ne 0) {
        throw "$($target.Name) failed during coverage collection with exit code $LASTEXITCODE."
    }
}

Write-Host 'All bounded critical coverage targets completed.'
$global:LASTEXITCODE = 0
