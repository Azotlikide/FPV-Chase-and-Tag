[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release',

    [string] $GnsSha256,

    [string] $AbseilSha256,

    [string] $CryptoSha256,

    [string] $ProtobufSha256
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$localDotnet = Join-Path $projectRoot '.dotnet\dotnet.exe'
$dotnet = if (Test-Path -LiteralPath $localDotnet) { $localDotnet } else { 'dotnet' }
$env:DOTNET_CLI_HOME = Join-Path $projectRoot 'artifacts\dotnet-cli-home'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
New-Item -ItemType Directory -Path $env:DOTNET_CLI_HOME -Force | Out-Null

Push-Location $projectRoot
try {
    $arguments = @(
        'build',
        '.\FPVChaseAndTag.slnx',
        '--configuration', $Configuration,
        '--nologo',
        '--disable-build-servers',
        '--maxcpucount:1',
        '-p:RestoreBuildInParallel=false',
        '-p:RestoreLockedMode=true',
        '-p:MSBuildEnableWorkloadResolver=false'
    )
    $nativeFingerprintParameters = @(
        [pscustomobject]@{ Name = 'GnsSha256'; Property = 'FPVCTGnsSha256'; Value = $GnsSha256 }
        [pscustomobject]@{ Name = 'AbseilSha256'; Property = 'FPVCTAbseilSha256'; Value = $AbseilSha256 }
        [pscustomobject]@{ Name = 'CryptoSha256'; Property = 'FPVCTCryptoSha256'; Value = $CryptoSha256 }
        [pscustomobject]@{ Name = 'ProtobufSha256'; Property = 'FPVCTProtobufSha256'; Value = $ProtobufSha256 }
    )
    $providedNativeFingerprints = @(
        $nativeFingerprintParameters |
            Where-Object { -not [string]::IsNullOrWhiteSpace([string] $_.Value) }
    )
    if ($providedNativeFingerprints.Count -ne 0 -and
        $providedNativeFingerprints.Count -ne $nativeFingerprintParameters.Count) {
        throw 'GnsSha256, AbseilSha256, CryptoSha256, and ProtobufSha256 must be supplied together.'
    }
    foreach ($fingerprint in $providedNativeFingerprints) {
        if ([string] $fingerprint.Value -notmatch '^[A-Fa-f0-9]{64}$') {
            throw "$($fingerprint.Name) must be an exact 64-character SHA-256 value."
        }
        $arguments += "-p:$($fingerprint.Property)=$(([string] $fingerprint.Value).ToUpperInvariant())"
    }
    & $dotnet @arguments
    if ($LASTEXITCODE -ne 0) {
        throw "Build failed with exit code $LASTEXITCODE."
    }
}
finally {
    Pop-Location
}
