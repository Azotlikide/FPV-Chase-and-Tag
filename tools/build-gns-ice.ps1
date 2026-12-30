[CmdletBinding()]
param(
    [switch] $BootstrapSource,
    [string] $VcpkgRoot = (Join-Path ([IO.Path]::GetTempPath()) 'fpvct-vcpkg'),
    [string] $VcpkgCommit = $env:FPVCT_VCPKG_COMMIT
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$bindingCommit = '74dae4f37e42f7fc494c92e56ccd3c7ad922d461'
$gnsCommit = '9c5ae2628e03eca65a847d6061a60c171dc437cb'

function Find-DumpbinInVisualStudioInstallation {
    param([Parameter(Mandatory)][string] $InstallationPath)

    $msvcRoot = Join-Path $InstallationPath 'VC\Tools\MSVC'
    if (-not (Test-Path -LiteralPath $msvcRoot -PathType Container)) {
        return $null
    }

    $toolVersions = @(Get-ChildItem -LiteralPath $msvcRoot -Directory -ErrorAction SilentlyContinue |
        Sort-Object Name -Descending)
    foreach ($toolVersion in $toolVersions) {
        foreach ($relativePath in @(
            'bin\Hostx64\x64\dumpbin.exe',
            'bin\Hostx86\x64\dumpbin.exe'
        )) {
            $candidate = Join-Path $toolVersion.FullName $relativePath
            if (Test-Path -LiteralPath $candidate -PathType Leaf) {
                return $candidate
            }
        }
    }

    return $null
}

function Find-Dumpbin {
    $command = Get-Command dumpbin.exe -ErrorAction SilentlyContinue
    if ($null -ne $command) {
        return $command.Source
    }

    $visualStudioRoots = @(
        (Join-Path $env:ProgramFiles 'Microsoft Visual Studio'),
        (Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio')
    ) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }

    $vswhereCandidates = @(
        (Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'),
        (Join-Path $env:ProgramFiles 'Microsoft Visual Studio\Installer\vswhere.exe')
    ) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }

    foreach ($vswhere in $vswhereCandidates | Select-Object -Unique) {
        if (-not (Test-Path -LiteralPath $vswhere -PathType Leaf)) {
            continue
        }

        $installations = @(& $vswhere -products * `
            -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 `
            -property installationPath)
        foreach ($installation in $installations) {
            if ([string]::IsNullOrWhiteSpace($installation)) {
                continue
            }

            $candidate = Find-DumpbinInVisualStudioInstallation -InstallationPath $installation.Trim()
            if ($null -ne $candidate) {
                return $candidate
            }
        }
    }

    # vswhere is the authoritative discovery mechanism. The fallback covers
    # stripped-down build agents while supporting both modern 64-bit and older
    # 32-bit Visual Studio installation roots.
    foreach ($visualStudioRoot in $visualStudioRoots | Select-Object -Unique) {
        if (-not (Test-Path -LiteralPath $visualStudioRoot -PathType Container)) {
            continue
        }

        $candidate = Get-ChildItem -LiteralPath $visualStudioRoot -Recurse `
            -Filter dumpbin.exe -File -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '[\\/]bin[\\/]Hostx(?:64|86)[\\/]x64[\\/]dumpbin\.exe$' } |
            Sort-Object FullName -Descending |
            Select-Object -First 1
        if ($null -ne $candidate) {
            return $candidate.FullName
        }
    }

    return $null
}

if ($VcpkgCommit -notmatch '^[A-Fa-f0-9]{40}$') {
    throw 'A reviewed 40-character vcpkg commit is required through -VcpkgCommit or FPVCT_VCPKG_COMMIT. No moving vcpkg branch is accepted.'
}
$VcpkgCommit = $VcpkgCommit.ToLowerInvariant()
$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$sourceRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\research\GameNetworkingSockets.Net'))
$researchRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\research'))
if (-not $sourceRoot.StartsWith($researchRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Refusing to prepare native sources outside artifacts/research.'
}

if (-not (Test-Path -LiteralPath (Join-Path $sourceRoot '.git') -PathType Container)) {
    if (-not $BootstrapSource) {
        throw 'The locked binding source is absent. Re-run with -BootstrapSource to clone it.'
    }
    New-Item -ItemType Directory -Path $researchRoot -Force | Out-Null
    git clone https://github.com/vrimar/GameNetworkingSockets.Net.git $sourceRoot
    if ($LASTEXITCODE -ne 0) { throw 'Unable to clone GameNetworkingSockets.Net.' }
    git -C $sourceRoot checkout --detach $bindingCommit
    if ($LASTEXITCODE -ne 0) { throw 'Unable to check out the locked binding commit.' }
    git -C $sourceRoot submodule update --init --recursive
    if ($LASTEXITCODE -ne 0) { throw 'Unable to initialize the locked native submodules.' }
}

$actualBindingCommit = (git -C $sourceRoot rev-parse HEAD).Trim()
$gnsRoot = Join-Path $sourceRoot 'external\GameNetworkingSockets'
$actualGnsCommit = (git -C $gnsRoot rev-parse HEAD).Trim()
if ($actualBindingCommit -ne $bindingCommit -or $actualGnsCommit -ne $gnsCommit) {
    throw "Unexpected native source revisions: binding=$actualBindingCommit, GNS=$actualGnsCommit."
}

$buildScript = Join-Path $sourceRoot 'build\build-native-win.ps1'
$buildText = [IO.File]::ReadAllText($buildScript)
$buildChanged = $false
$iceOff = '-DENABLE_ICE=OFF `'
$firstIce = $buildText.IndexOf($iceOff, [StringComparison]::Ordinal)
if ($firstIce -ge 0) {
    $buildText = $buildText.Remove($firstIce, $iceOff.Length).Insert($firstIce, '-DENABLE_ICE=ON `')
    $buildChanged = $true
}

# The manifest needs protoc as a host tool. Without an explicit host triplet,
# vcpkg silently builds a second x64-windows dependency graph containing both
# Debug and Release variants. Use the reviewed release-only overlay triplet for
# host tools as well as target libraries.
$targetTripletArgument = '    "-DVCPKG_TARGET_TRIPLET=$targetTriplet" `'
$hostTripletArgument = '    "-DVCPKG_HOST_TRIPLET=$targetTriplet" `'
$targetTripletCount = [regex]::Matches($buildText, [regex]::Escape($targetTripletArgument)).Count
if ($targetTripletCount -ne 2) {
    throw "Expected two native CMake target-triplet arguments, found $targetTripletCount."
}
if (-not $buildText.Contains($hostTripletArgument, [StringComparison]::Ordinal)) {
    $newline = if ($buildText.Contains("`r`n", [StringComparison]::Ordinal)) { "`r`n" } else { "`n" }
    $buildText = $buildText.Replace(
        $targetTripletArgument,
        $targetTripletArgument + $newline + $hostTripletArgument)
    $buildChanged = $true
}
if ($buildChanged) {
    [IO.File]::WriteAllText($buildScript, $buildText, [Text.UTF8Encoding]::new($false))
}

$iceHeader = Join-Path $gnsRoot 'src\steamnetworkingsockets\clientlib\steamnetworkingsockets_ice_client.h'
$headerText = [IO.File]::ReadAllText($iceHeader)
$headerText = $headerText.Replace(
    'class CSteamNetworkingSocketsSTUNRequest final : private IThinker',
    'class CSteamNetworkingSocketsSTUNRequest final : public IThinker')
$headerText = $headerText.Replace(
    'class CSteamNetworkingICESession : private IThinker',
    'class CSteamNetworkingICESession : public IThinker')
[IO.File]::WriteAllText($iceHeader, $headerText, [Text.UTF8Encoding]::new($false))

$cmake = Get-Command cmake.exe -ErrorAction SilentlyContinue
if ($null -eq $cmake) {
    $cmake = Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Packages\Kitware.CMake_*') `
        -Recurse -Filter cmake.exe -ErrorAction SilentlyContinue | Select-Object -First 1
}
if ($null -eq $cmake) {
    throw 'CMake is required. Install Kitware.CMake and restart the shell.'
}
$cmakePath = if ($cmake -is [Management.Automation.CommandInfo]) { $cmake.Source } else { $cmake.FullName }
$env:Path = (Split-Path -Parent $cmakePath) + [IO.Path]::PathSeparator + $env:Path

if (-not (Test-Path -LiteralPath (Join-Path $VcpkgRoot '.git') -PathType Container)) {
    if (-not $BootstrapSource) {
        throw "The reviewed vcpkg source is absent from '$VcpkgRoot'. Re-run with -BootstrapSource and the pinned commit."
    }
    if (Test-Path -LiteralPath $VcpkgRoot) {
        throw "Refusing to reuse a non-Git vcpkg directory: $VcpkgRoot"
    }
    git clone https://github.com/microsoft/vcpkg.git $VcpkgRoot
    if ($LASTEXITCODE -ne 0) { throw 'Unable to clone vcpkg.' }
}

$vcpkgOrigin = (git -C $VcpkgRoot remote get-url origin).Trim()
if ($LASTEXITCODE -ne 0 -or $vcpkgOrigin -notmatch '^https://github\.com/microsoft/vcpkg(?:\.git)?$') {
    throw "Unexpected vcpkg origin: $vcpkgOrigin"
}
git -C $VcpkgRoot checkout --detach $VcpkgCommit
if ($LASTEXITCODE -ne 0) { throw 'Unable to check out the reviewed vcpkg commit.' }
$actualVcpkgCommit = (git -C $VcpkgRoot rev-parse HEAD).Trim().ToLowerInvariant()
if ($LASTEXITCODE -ne 0 -or $actualVcpkgCommit -ne $VcpkgCommit) {
    throw "Unexpected vcpkg revision: $actualVcpkgCommit"
}

if (-not (Test-Path -LiteralPath (Join-Path $VcpkgRoot 'vcpkg.exe') -PathType Leaf)) {
    if (-not $BootstrapSource) {
        throw "vcpkg is not bootstrapped at '$VcpkgRoot'. Re-run with -BootstrapSource."
    }
    & (Join-Path $VcpkgRoot 'bootstrap-vcpkg.bat') -disableMetrics
    if ($LASTEXITCODE -ne 0) { throw 'Unable to bootstrap vcpkg.' }
}

& $buildScript -Configuration Release -VcpkgRoot $VcpkgRoot
if ($LASTEXITCODE -ne 0) { throw "Native ICE build failed with exit code $LASTEXITCODE." }

$cache = Join-Path $sourceRoot 'build\build-win-x64\CMakeCache.txt'
if (-not (Select-String -LiteralPath $cache -SimpleMatch 'ENABLE_ICE:BOOL=ON' -Quiet)) {
    throw 'The generated native build does not report ENABLE_ICE=ON.'
}

$dll = Join-Path $sourceRoot 'artifacts\native\win-x64\GameNetworkingSockets.dll'
$dumpbinPath = Find-Dumpbin
if ($null -eq $dumpbinPath) { throw 'dumpbin.exe is required to verify the native exports.' }
Write-Host "Verifying native exports with $dumpbinPath"
$exports = & $dumpbinPath /exports $dll
foreach ($symbol in @(
    'GameNetworkingSockets_Init',
    'SteamAPI_ISteamNetworkingSockets_ConnectP2PCustomSignaling',
    'SteamAPI_ISteamNetworkingSockets_CreateCustomSignaling',
    'SteamAPI_ISteamNetworkingSockets_ReceivedP2PCustomSignal2')) {
    if (-not ($exports -match [Regex]::Escape($symbol))) {
        throw "Required native export is missing: $symbol"
    }
}

$hash = (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash
Write-Host "PASS native GNS ICE build: binding=$bindingCommit GNS=$gnsCommit SHA256=$hash"
