[CmdletBinding()]
param(
    [switch] $InstallLocalSdk
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Assert-DotnetInstaller {
    param([byte[]] $Bytes)

    $expected = '3BB07BC8025211836C1E4F9D3F6A044E55B1FB6EEC518A6C78851D04E210442B'
    if ($Bytes.Length -ne 60817 -or [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($Bytes)) -cne $expected) {
        throw 'The .NET installation script does not match the reviewed size and SHA-256.'
    }
}

function Select-CompatibleSdk {
    param([string[]] $Versions, [version] $Minimum)

    return $Versions | Where-Object { $_ -match '^10\.0\.\d+\z' -and [version] $_ -ge $Minimum } |
        Sort-Object { [version] $_ } -Descending | Select-Object -First 1
}

function Get-Dotnet10Sdk {
    param([string] $DotnetCommand)

    if (-not $DotnetCommand -or -not (Test-Path -LiteralPath $DotnetCommand) -and -not (Get-Command $DotnetCommand -ErrorAction SilentlyContinue)) {
        return $null
    }

    $versions = @(& $DotnetCommand --list-sdks 2>$null | ForEach-Object { ($_ -split '\s+')[0] } | Where-Object { $_ -match '^10\.' })
    $minimum = (Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../global.json') | ConvertFrom-Json).sdk.version
    return Select-CompatibleSdk -Versions $versions -Minimum $minimum
}

if ($MyInvocation.InvocationName -eq '.') { return }

$projectRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$localDotnet = Join-Path $projectRoot '.dotnet\dotnet.exe'
$dotnetCommand = if (Test-Path -LiteralPath $localDotnet) { $localDotnet } elseif (Get-Command dotnet -ErrorAction SilentlyContinue) { 'dotnet' } else { $null }
$sdkVersion = Get-Dotnet10Sdk -DotnetCommand $dotnetCommand

if (-not $sdkVersion -and $InstallLocalSdk) {
    $source = 'https://raw.githubusercontent.com/dotnet/install-scripts/ee83f9c42135205be4e0503bd472b6f99c9b7d51/src/dotnet-install.ps1'
    $handler = [Net.Http.SocketsHttpHandler]::new()
    $handler.AllowAutoRedirect = $false
    $handler.UseCookies = $false
    $client = [Net.Http.HttpClient]::new($handler)
    $client.MaxResponseContentBufferSize = 60817
    $client.Timeout = [TimeSpan]::FromSeconds(60)
    try {
        $bytes = $client.GetByteArrayAsync($source).GetAwaiter().GetResult()
        Assert-DotnetInstaller $bytes
    }
    finally { $client.Dispose() }

    $temporaryDirectory = [IO.Directory]::CreateTempSubdirectory('FPVChaseAndTag-bootstrap-')
    $installer = Join-Path $temporaryDirectory.FullName 'dotnet-install.ps1'
    try {
        [IO.File]::WriteAllBytes($installer, $bytes)
        $locked = [IO.File]::OpenRead($installer)
        try {
            Assert-DotnetInstaller ([IO.File]::ReadAllBytes($installer))
            & $installer -Channel '10.0' -Quality 'GA' -Architecture 'x64' -InstallDir (Join-Path $projectRoot '.dotnet') -NoPath
        }
        finally { $locked.Dispose() }
    }
    finally {
        [IO.File]::Delete($installer)
        $temporaryDirectory.Delete()
    }

    $dotnetCommand = $localDotnet
    $sdkVersion = Get-Dotnet10Sdk -DotnetCommand $dotnetCommand
}

if (-not $sdkVersion) {
    throw 'No .NET 10 SDK meets global.json. Install the current supported .NET 10 SDK, or rerun with -InstallLocalSdk for an explicit non-admin repository-local installation.'
}

Write-Host "Using .NET SDK $sdkVersion."
Write-Host 'Bootstrap checks completed.'
