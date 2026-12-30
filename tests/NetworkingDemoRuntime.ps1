Set-StrictMode -Version Latest

function New-NetworkingDemoRuntime {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $ProjectRoot,

        [Parameter(Mandatory)]
        [string] $RunRoot,

        [string] $GnsSha256 = $env:FPVCT_GNS_SHA256
    )

    $root = [System.IO.Path]::GetFullPath($ProjectRoot)
    $run = [System.IO.Path]::GetFullPath($RunRoot)
    $allowedRunsRoot = [System.IO.Path]::GetFullPath((Join-Path $root 'artifacts\tests'))
    if (-not $run.StartsWith($allowedRunsRoot + [System.IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Refusing to stage the networking demo outside artifacts/tests.'
    }

    $buildRoot = [System.IO.Path]::GetFullPath((Join-Path $root 'src\FPVChaseAndTag.NetworkingDemo\bin\Release\net10.0-windows'))
    $nativeRoot = [System.IO.Path]::GetFullPath((Join-Path $root 'artifacts\research\GameNetworkingSockets.Net\artifacts\native\win-x64'))
    $runtimeRoot = [System.IO.Path]::GetFullPath((Join-Path $run 'runtime'))
    if (Test-Path -LiteralPath $runtimeRoot) {
        throw 'The isolated networking-demo runtime already exists.'
    }

    $managedFiles = @(
        'FPVChaseAndTag.Core.dll',
        'FPVChaseAndTag.Networking.dll',
        'FPVChaseAndTag.NetworkingDemo.deps.json',
        'FPVChaseAndTag.NetworkingDemo.dll',
        'FPVChaseAndTag.NetworkingDemo.exe',
        'FPVChaseAndTag.NetworkingDemo.runtimeconfig.json',
        'GameNetworkingSockets.Net.Certificates.dll',
        'GameNetworkingSockets.Net.dll',
        'NSec.Cryptography.dll'
    )
    if ($GnsSha256 -notmatch '^[A-Fa-f0-9]{64}$') {
        throw 'The native process runtime requires the exact SHA-256 produced by the current pinned build.'
    }
    $GnsSha256 = $GnsSha256.ToUpperInvariant()
    $nativeFiles = @('GameNetworkingSockets.dll', 'abseil_dll.dll', 'libcrypto-3-x64.dll', 'libprotobuf.dll')
    $libsodiumSource = Join-Path $buildRoot 'runtimes\win-x64\native\libsodium.dll'
    $libsodiumHash = '64A1F143868309069F0A0A3C8141C0853C4F17243DDF734E92B11C5411739771'

    foreach ($name in $managedFiles) {
        if (-not (Test-Path -LiteralPath (Join-Path $buildRoot $name) -PathType Leaf)) {
            throw "The Release networking demo is incomplete: $name"
        }
    }
    foreach ($name in $nativeFiles) {
        $source = Join-Path $nativeRoot $name
        if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
            throw "The pinned native networking dependency is missing: $name"
        }
        $sourceInfo = Get-Item -LiteralPath $source
        if ($sourceInfo.Length -le 0 -or $sourceInfo.Length -gt 64MB) {
            throw "The pinned native networking dependency has an invalid bounded size: $name"
        }
    }
    $actualGnsSha256 = (Get-FileHash -LiteralPath (Join-Path $nativeRoot 'GameNetworkingSockets.dll') -Algorithm SHA256).Hash
    if ($actualGnsSha256 -ne $GnsSha256) {
        throw "The pinned native networking dependency does not match the current build: GameNetworkingSockets.dll"
    }
    if (-not (Test-Path -LiteralPath $libsodiumSource -PathType Leaf) -or
        (Get-FileHash -LiteralPath $libsodiumSource -Algorithm SHA256).Hash -ne $libsodiumHash) {
        throw 'The locked Windows x64 libsodium runtime is missing or has drifted.'
    }

    New-Item -ItemType Directory -Path $runtimeRoot | Out-Null
    foreach ($name in $managedFiles) {
        Copy-Item -LiteralPath (Join-Path $buildRoot $name) -Destination (Join-Path $runtimeRoot $name)
    }
    $libsodiumDestinationRoot = Join-Path $runtimeRoot 'runtimes\win-x64\native'
    New-Item -ItemType Directory -Path $libsodiumDestinationRoot | Out-Null
    foreach ($name in $nativeFiles) {
        $source = Join-Path $nativeRoot $name
        Copy-Item -LiteralPath $source -Destination (Join-Path $runtimeRoot $name)
    }
    Copy-Item -LiteralPath $libsodiumSource -Destination (Join-Path $libsodiumDestinationRoot 'libsodium.dll')

    return Join-Path $runtimeRoot 'FPVChaseAndTag.NetworkingDemo.exe'
}
