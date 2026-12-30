[CmdletBinding()]
param(
    [ValidateRange(1, 600)] [int] $DurationSeconds = 30,
    [string] $OutputPath,
    [switch] $Quiet
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$localDotnet = Join-Path $projectRoot '.dotnet\dotnet.exe'
$dotnet = if (Test-Path -LiteralPath $localDotnet -PathType Leaf) { $localDotnet } else { 'dotnet' }
$probeAssembly = Join-Path $projectRoot 'src\FPVChaseAndTag.Telemetry.Probe\bin\Release\net10.0\FPVChaseAndTag.Telemetry.Probe.dll'

if (-not (Test-Path -LiteralPath $probeAssembly -PathType Leaf)) {
    & (Join-Path $projectRoot 'tools\build.ps1') -Configuration Release
    if ($LASTEXITCODE -ne 0) {
        throw "Build failed with exit code $LASTEXITCODE."
    }
}

$arguments = @($probeAssembly, '--duration-seconds', $DurationSeconds.ToString([System.Globalization.CultureInfo]::InvariantCulture))
if ($OutputPath) {
    $arguments += @('--output', $OutputPath)
}
if ($Quiet) {
    $arguments += '--quiet'
}

& $dotnet @arguments
exit $LASTEXITCODE
