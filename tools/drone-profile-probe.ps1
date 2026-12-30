[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('Status', 'Install', 'Capture', 'Remove')]
    [string] $Action,

    [string] $GameBinaryDirectory,

    [string] $StateRoot,

    [string] $ArtifactsRoot,

    [switch] $ConsentToModifyGame,

    # Test-only controls. They are accepted only when every writable target is
    # contained by a fresh fixture under artifacts/tests.
    [string] $TestFixtureRoot,

    [string] $TestProductionInstallManifest,

    [switch] $TestAssumeGameRunning
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$ExpectedGameBuildId = '26145167'
$ExpectedGameSha256 = '7ADECB40BA7D89829B5B280343C8BE0BBD27C29F6C6249EEE39975D14060A38C'
$ExpectedUe4ssArchiveSha256 = '4B47D4BCEDDD2F561A4E395BFA00924CCFC945AF576A2D0C613E6537846C57EC'
$ProbeModName = 'FPVChaseAndTagDroneProfileProbe'
$ProbeModLine = "$ProbeModName : 1"
$MaximumManifestBytes = 1MB
$MaximumReportBytes = 64KB
$MaximumPreviewBytes = 4MB
$MaximumImageDimension = 4096
$MaximumCaptureAge = [TimeSpan]::FromMinutes(10)
$Utf8 = [System.Text.UTF8Encoding]::new($false)

$ProjectRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$ModuleSource = Join-Path $ProjectRoot 'tools\drone-profile-probe\FPVChaseAndTagDroneProfileProbe\Scripts\main.lua'
$ProductionModuleSource = Join-Path $ProjectRoot 'mods\FPVChaseAndTagTelemetry\scripts\main.lua'
$PinnedArchivePath = Join-Path $ProjectRoot 'artifacts\downloads\UE4SS_v3.0.1.zip'
$AllowedFixtureRoot = [System.IO.Path]::GetFullPath((Join-Path $ProjectRoot 'artifacts\tests'))
$DefaultStateRoot = Join-Path $env:LOCALAPPDATA 'FPVChaseAndTag\Diagnostics\DroneProfileProbe'
$DefaultArtifactsRoot = Join-Path $ProjectRoot 'artifacts\test-results\drone-profile-probe'
$ProductionInstallManifest = Join-Path $env:LOCALAPPDATA 'FPVChaseAndTag\Install\install-manifest.json'

function Get-Sha256 {
    param([Parameter(Mandatory)] [string] $Path)

    $stream = [System.IO.File]::OpenRead($Path)
    try {
        return Get-Sha256FromStream -Stream $stream
    }
    finally {
        $stream.Dispose()
    }
}

function Get-Sha256FromStream {
    param([Parameter(Mandatory)] [System.IO.Stream] $Stream)

    $algorithm = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = $algorithm.ComputeHash($Stream)
        return -join ($bytes | ForEach-Object { $_.ToString('X2') })
    }
    finally {
        $algorithm.Dispose()
    }
}

function Test-SamePath {
    param(
        [Parameter(Mandatory)] [string] $Left,
        [Parameter(Mandatory)] [string] $Right
    )

    return [string]::Equals(
        [System.IO.Path]::GetFullPath($Left).TrimEnd([System.IO.Path]::DirectorySeparatorChar),
        [System.IO.Path]::GetFullPath($Right).TrimEnd([System.IO.Path]::DirectorySeparatorChar),
        [System.StringComparison]::OrdinalIgnoreCase)
}

function Test-ContainedPath {
    param(
        [Parameter(Mandatory)] [string] $Root,
        [Parameter(Mandatory)] [string] $Path
    )

    $rootPrefix = [System.IO.Path]::GetFullPath($Root).TrimEnd([System.IO.Path]::DirectorySeparatorChar) +
        [System.IO.Path]::DirectorySeparatorChar
    $candidate = [System.IO.Path]::GetFullPath($Path)
    return $candidate.StartsWith($rootPrefix, [System.StringComparison]::OrdinalIgnoreCase)
}

function Get-CanonicalAbsolutePath {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [string] $Role
    )

    if ([string]::IsNullOrWhiteSpace($Path) -or $Path -notmatch '^[A-Za-z]:[\\/]' -or
        $Path.StartsWith('\\', [System.StringComparison]::Ordinal)) {
        throw "$Role must be a local drive-qualified absolute path."
    }
    $segments = $Path.Replace([System.IO.Path]::AltDirectorySeparatorChar, [System.IO.Path]::DirectorySeparatorChar).
        Split([System.IO.Path]::DirectorySeparatorChar, [System.StringSplitOptions]::RemoveEmptyEntries)
    if ($segments | Where-Object { $_ -in @('.', '..') } | Select-Object -First 1) {
        throw "$Role contains traversal."
    }
    try {
        return [System.IO.Path]::GetFullPath($Path)
    }
    catch {
        throw "$Role is not a valid path."
    }
}

function Assert-RegularFile {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [string] $Role,
        [long] $MaximumBytes = 512MB,
        [switch] $AllowEmpty
    )

    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "$Role is missing."
    }
    $item = Get-Item -LiteralPath $Path -Force
    if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0 -or
        $item.Length -gt $MaximumBytes -or (-not $AllowEmpty -and $item.Length -le 0)) {
        throw "$Role is not a safe regular file."
    }
}

function Assert-SafeDirectoryTree {
    param(
        [Parameter(Mandatory)] [string] $Root,
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [string] $Role
    )

    $canonicalRoot = Get-CanonicalAbsolutePath -Path $Root -Role "$Role root"
    $canonicalPath = Get-CanonicalAbsolutePath -Path $Path -Role $Role
    if (-not (Test-SamePath -Left $canonicalRoot -Right $canonicalPath) -and
        -not (Test-ContainedPath -Root $canonicalRoot -Path $canonicalPath)) {
        throw "$Role escapes its approved root."
    }
    if (-not (Test-Path -LiteralPath $canonicalRoot -PathType Container)) {
        throw "$Role root is missing."
    }

    $rootItem = Get-Item -LiteralPath $canonicalRoot -Force
    if (($rootItem.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw "$Role root is a reparse point."
    }
    if (Test-SamePath -Left $canonicalRoot -Right $canonicalPath) {
        return
    }

    $prefix = $canonicalRoot.TrimEnd([System.IO.Path]::DirectorySeparatorChar) +
        [System.IO.Path]::DirectorySeparatorChar
    $relative = $canonicalPath.Substring($prefix.Length)
    $current = $canonicalRoot
    foreach ($segment in $relative.Split([System.IO.Path]::DirectorySeparatorChar,
            [System.StringSplitOptions]::RemoveEmptyEntries)) {
        if ($segment -in @('.', '..')) {
            throw "$Role contains traversal."
        }
        $current = Join-Path $current $segment
        if (Test-Path -LiteralPath $current) {
            $item = Get-Item -LiteralPath $current -Force
            if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "$Role contains a reparse point."
            }
        }
    }
}

function Write-AtomicBytes {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [byte[]] $Bytes
    )

    $temporary = "$Path.$([guid]::NewGuid().ToString('N')).tmp"
    $replacementBackup = "$Path.$([guid]::NewGuid().ToString('N')).replace.bak"
    try {
        [System.IO.File]::WriteAllBytes($temporary, $Bytes)
        if (Test-Path -LiteralPath $Path -PathType Leaf) {
            [System.IO.File]::Replace($temporary, $Path, $replacementBackup, $true)
            Remove-Item -LiteralPath $replacementBackup -Force
        }
        else {
            [System.IO.File]::Move($temporary, $Path)
        }
    }
    finally {
        if (Test-Path -LiteralPath $temporary) {
            Remove-Item -LiteralPath $temporary -Force
        }
        if (Test-Path -LiteralPath $replacementBackup) {
            Remove-Item -LiteralPath $replacementBackup -Force
        }
    }
}

function Write-AtomicUtf8 {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [string] $Content
    )

    Write-AtomicBytes -Path $Path -Bytes $Utf8.GetBytes($Content)
}

function Assert-Property {
    param(
        [Parameter(Mandatory)] $Object,
        [Parameter(Mandatory)] [string] $Name
    )

    if (-not ($Object.PSObject.Properties.Name -contains $Name)) {
        throw "Required property '$Name' is missing."
    }
}

function Test-GameRunning {
    if ($script:IsFixture) {
        return [bool] $TestAssumeGameRunning
    }
    return @(Get-Process -ErrorAction SilentlyContinue | Where-Object {
        $_.ProcessName -match '^(Uncrashed|Uncrashed-Win64-Shipping|UE4SS)$'
    }).Count -gt 0
}

function Assert-GameClosed {
    if (Test-GameRunning) {
        throw 'Uncrashed or UE4SS is running. Close the game before changing the diagnostic installation.'
    }
}

function Find-UncrashedBinaryDirectory {
    if (-not [string]::IsNullOrWhiteSpace($GameBinaryDirectory)) {
        return Get-CanonicalAbsolutePath -Path $GameBinaryDirectory -Role 'Game binary directory'
    }

    if (Test-Path -LiteralPath $ProductionInstallManifest -PathType Leaf) {
        try {
            $installInfo = Get-Item -LiteralPath $ProductionInstallManifest -Force
            if ($installInfo.Length -gt 0 -and $installInfo.Length -le $MaximumManifestBytes -and
                ($installInfo.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -eq 0) {
                $productionManifest = Get-Content -LiteralPath $ProductionInstallManifest -Raw | ConvertFrom-Json
                if ($productionManifest.game.binaryDirectory) {
                    return Get-CanonicalAbsolutePath -Path ([string] $productionManifest.game.binaryDirectory) `
                        -Role 'Game binary directory'
                }
            }
        }
        catch {
            # Steam discovery remains available when the production manifest is
            # absent or unreadable. No value from the failed manifest is used.
        }
    }

    $steamRoot = $null
    foreach ($registryPath in @('HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam')) {
        try {
            $properties = Get-ItemProperty -LiteralPath $registryPath -ErrorAction Stop
            $steamRoot = if ($properties.SteamPath) { $properties.SteamPath } else { $properties.InstallPath }
            if ($steamRoot) { break }
        }
        catch {
        }
    }
    if (-not $steamRoot) {
        throw 'Uncrashed installation was not found. Supply -GameBinaryDirectory explicitly.'
    }

    $libraries = [System.Collections.Generic.List[string]]::new()
    $libraries.Add([System.IO.Path]::GetFullPath($steamRoot))
    $libraryFile = Join-Path $steamRoot 'steamapps\libraryfolders.vdf'
    if (Test-Path -LiteralPath $libraryFile -PathType Leaf) {
        $content = Get-Content -LiteralPath $libraryFile -Raw
        foreach ($match in [regex]::Matches($content, '"path"\s+"([^"]+)"')) {
            $path = $match.Groups[1].Value -replace '\\\\', '\'
            if ($path -and -not $libraries.Contains($path)) {
                $libraries.Add([System.IO.Path]::GetFullPath($path))
            }
        }
    }

    foreach ($library in $libraries) {
        $appManifest = Join-Path $library 'steamapps\appmanifest_1682970.acf'
        if (-not (Test-Path -LiteralPath $appManifest -PathType Leaf)) {
            continue
        }
        $manifestText = Get-Content -LiteralPath $appManifest -Raw
        $directoryMatch = [regex]::Match($manifestText, '"installdir"\s+"([^"]+)"')
        if (-not $directoryMatch.Success) {
            continue
        }
        $candidate = Join-Path (Join-Path (Join-Path $library 'steamapps\common') $directoryMatch.Groups[1].Value) `
            'Uncrashed\Binaries\Win64'
        if (Test-Path -LiteralPath $candidate -PathType Container) {
            return [System.IO.Path]::GetFullPath($candidate)
        }
    }
    throw 'Uncrashed installation was not found. Supply -GameBinaryDirectory explicitly.'
}

function Assert-GameTarget {
    param([Parameter(Mandatory)] [string] $BinaryDirectory)

    if ([System.IO.Path]::GetFileName($BinaryDirectory) -ne 'Win64' -or
        [System.IO.Path]::GetFileName((Split-Path -Parent $BinaryDirectory)) -ne 'Binaries' -or
        [System.IO.Path]::GetFileName((Split-Path -Parent (Split-Path -Parent $BinaryDirectory))) -ne 'Uncrashed') {
        throw 'The target must be an Uncrashed/Binaries/Win64 directory.'
    }
    foreach ($component in @(
            $BinaryDirectory,
            (Split-Path -Parent $BinaryDirectory),
            (Split-Path -Parent (Split-Path -Parent $BinaryDirectory)))) {
        if (-not (Test-Path -LiteralPath $component -PathType Container)) {
            throw 'The Uncrashed directory tree is incomplete.'
        }
        $item = Get-Item -LiteralPath $component -Force
        if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw 'The Uncrashed directory tree contains a reparse point.'
        }
    }

    $shippingExecutable = Join-Path $BinaryDirectory 'Uncrashed-Win64-Shipping.exe'
    Assert-RegularFile -Path $shippingExecutable -Role 'Uncrashed executable'
    $actualHash = Get-Sha256 -Path $shippingExecutable
    $requiredHash = if ($script:IsFixture) { $actualHash } else { $ExpectedGameSha256 }
    if ($actualHash -ne $requiredHash) {
        throw 'Unknown Uncrashed build. Compatibility must be reviewed before loading the diagnostic module.'
    }
    return $actualHash
}

function Get-PinnedCoreHashesFromArchive {
    if (-not (Test-Path -LiteralPath $PinnedArchivePath -PathType Leaf) -or
        (Get-Sha256 -Path $PinnedArchivePath) -ne $ExpectedUe4ssArchiveSha256) {
        return $null
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::OpenRead($PinnedArchivePath)
    try {
        $result = @{}
        foreach ($name in @('dwmapi.dll', 'UE4SS.dll', 'UE4SS-settings.ini')) {
            $entry = $zip.GetEntry($name)
            if (-not $entry -or $entry.FullName -ne $name) {
                return $null
            }
            $stream = $entry.Open()
            try {
                $result[$name] = Get-Sha256FromStream -Stream $stream
            }
            finally {
                $stream.Dispose()
            }
        }
        return $result
    }
    finally {
        $zip.Dispose()
    }
}

function Get-PinnedCoreHashesFromProductionManifest {
    param([Parameter(Mandatory)] [string] $BinaryDirectory)

    if (-not (Test-Path -LiteralPath $ProductionInstallManifest -PathType Leaf)) {
        return $null
    }
    try {
        Assert-RegularFile -Path $ProductionInstallManifest -Role 'Production install manifest' `
            -MaximumBytes $MaximumManifestBytes
        $manifest = Get-Content -LiteralPath $ProductionInstallManifest -Raw | ConvertFrom-Json
        if ($manifest.schemaVersion -ne 1 -or $manifest.application -ne 'FPV Chase & Tag' -or
            -not (Test-SamePath -Left ([string] $manifest.game.binaryDirectory) -Right $BinaryDirectory) -or
            [string] $manifest.game.executableSha256 -ne $ExpectedGameSha256) {
            return $null
        }

        $result = @{}
        foreach ($record in @($manifest.createdFiles)) {
            $leaf = [System.IO.Path]::GetFileName([string] $record.path)
            if ($leaf -in @('dwmapi.dll', 'UE4SS.dll', 'UE4SS-settings.ini')) {
                $result[$leaf] = [string] $record.sha256
            }
        }
        foreach ($record in @($manifest.ue4ss.preexistingCoreFiles)) {
            $leaf = [System.IO.Path]::GetFileName([string] $record.path)
            if ($leaf -in @('dwmapi.dll', 'UE4SS.dll', 'UE4SS-settings.ini')) {
                $result[$leaf] = [string] $record.sha256
            }
        }
        if ($result.Count -ne 3) {
            return $null
        }
        return $result
    }
    catch {
        return $null
    }
}

function Get-IntegrationManifestPath {
    if ($script:IsFixture -and -not [string]::IsNullOrWhiteSpace($TestProductionInstallManifest)) {
        return Get-CanonicalAbsolutePath -Path $TestProductionInstallManifest `
            -Role 'Fixture production install manifest'
    }
    return $ProductionInstallManifest
}

function Read-AuditedIntegrationManifest {
    param([Parameter(Mandatory)] [string] $BinaryDirectory)

    $integrationManifestPath = Get-IntegrationManifestPath
    Assert-RegularFile -Path $integrationManifestPath -Role 'Production install manifest' `
        -MaximumBytes $MaximumManifestBytes
    try {
        $manifest = Get-Content -LiteralPath $integrationManifestPath -Raw | ConvertFrom-Json
    }
    catch {
        throw 'Production install manifest is malformed.'
    }
    foreach ($property in @('schemaVersion', 'application', 'game', 'createdFiles')) {
        Assert-Property -Object $manifest -Name $property
    }
    foreach ($property in @('buildId', 'binaryDirectory', 'executableSha256')) {
        Assert-Property -Object $manifest.game -Name $property
    }
    $expectedBuildId = if ($script:IsFixture) { 'fixture' } else { $ExpectedGameBuildId }
    $expectedExecutableHash = Get-Sha256 -Path (Join-Path $BinaryDirectory 'Uncrashed-Win64-Shipping.exe')
    if ($manifest.schemaVersion -ne 1 -or $manifest.application -ne 'FPV Chase & Tag' -or
        [string] $manifest.game.buildId -ne $expectedBuildId -or
        -not (Test-SamePath -Left ([string] $manifest.game.binaryDirectory) -Right $BinaryDirectory) -or
        [string] $manifest.game.executableSha256 -ne $expectedExecutableHash) {
        throw 'Production install manifest does not match the audited game target.'
    }
    return $manifest
}

function Assert-AuditedProductionTelemetryModule {
    param([Parameter(Mandatory)] [string] $BinaryDirectory)

    $manifest = Read-AuditedIntegrationManifest -BinaryDirectory $BinaryDirectory
    $records = @($manifest.createdFiles | Where-Object {
        $_.PSObject.Properties.Name -contains 'role' -and
        [string] $_.role -eq 'FPV Chase & Tag telemetry module'
    })
    if ($records.Count -ne 1) {
        throw 'Production install manifest must contain exactly one telemetry module record.'
    }
    $record = $records[0]
    foreach ($property in @('path', 'sha256')) {
        Assert-Property -Object $record -Name $property
    }
    if ([string] $record.sha256 -notmatch '^[A-Fa-f0-9]{64}$') {
        throw 'Production telemetry module record contains an invalid SHA-256.'
    }

    $expectedModule = Join-Path $BinaryDirectory 'Mods\FPVChaseAndTagTelemetry\Scripts\main.lua'
    $recordedModule = Get-CanonicalAbsolutePath -Path ([string] $record.path) `
        -Role 'Production telemetry module record'
    if (-not (Test-SamePath -Left $recordedModule -Right $expectedModule)) {
        throw 'Production install manifest records an unexpected telemetry module path.'
    }
    Assert-SafeDirectoryTree -Root $BinaryDirectory -Path $recordedModule `
        -Role 'Production telemetry module'
    Assert-RegularFile -Path $recordedModule -Role 'Installed production telemetry module' -MaximumBytes 1MB
    if ((Get-Sha256 -Path $recordedModule) -ne ([string] $record.sha256).ToUpperInvariant()) {
        throw 'Installed production telemetry module does not match its audited manifest record.'
    }
}

function Assert-ExistingIntegration {
    param([Parameter(Mandatory)] [string] $BinaryDirectory)

    $coreNames = @('dwmapi.dll', 'UE4SS.dll', 'UE4SS-settings.ini')
    $expectedCoreHashes = if ($script:IsFixture) { $null } else {
        Get-PinnedCoreHashesFromProductionManifest -BinaryDirectory $BinaryDirectory
    }
    if (-not $script:IsFixture -and $null -eq $expectedCoreHashes) {
        $expectedCoreHashes = Get-PinnedCoreHashesFromArchive
    }
    if (-not $script:IsFixture -and $null -eq $expectedCoreHashes) {
        throw 'Pinned UE4SS integrity evidence is unavailable.'
    }

    foreach ($name in $coreNames) {
        $path = Join-Path $BinaryDirectory $name
        Assert-RegularFile -Path $path -Role "UE4SS $name" -MaximumBytes 64MB
        if (-not $script:IsFixture -and (Get-Sha256 -Path $path) -ne $expectedCoreHashes[$name]) {
            throw "Installed UE4SS $name does not match the pinned integration."
        }
    }

    if ($script:IsFixture -and [string]::IsNullOrWhiteSpace($TestProductionInstallManifest)) {
        Assert-RegularFile -Path $ProductionModuleSource -Role 'Production telemetry module source' -MaximumBytes 1MB
        $installedProductionModule = Join-Path $BinaryDirectory 'Mods\FPVChaseAndTagTelemetry\Scripts\main.lua'
        Assert-RegularFile -Path $installedProductionModule -Role 'Installed production telemetry module' -MaximumBytes 1MB
        if ((Get-Sha256 -Path $installedProductionModule) -ne (Get-Sha256 -Path $ProductionModuleSource)) {
            throw 'The fixture production telemetry module has drifted.'
        }
    }
    else {
        Assert-AuditedProductionTelemetryModule -BinaryDirectory $BinaryDirectory
    }
    $modsFile = Join-Path $BinaryDirectory 'Mods\mods.txt'
    Assert-RegularFile -Path $modsFile -Role 'UE4SS mod registry' -MaximumBytes 1MB -AllowEmpty
    if ((Get-Content -LiteralPath $modsFile -Raw) -notmatch '(?m)^FPVChaseAndTagTelemetry\s*:\s*1\s*$') {
        throw 'The production telemetry module is not enabled.'
    }
}

function Get-ProbePaths {
    param([Parameter(Mandatory)] [string] $BinaryDirectory)

    $modsDirectory = Join-Path $BinaryDirectory 'Mods'
    $moduleDirectory = Join-Path $modsDirectory $ProbeModName
    $scriptsDirectory = Join-Path $moduleDirectory 'Scripts'
    return [ordered]@{
        ModsDirectory = $modsDirectory
        ModsFile = Join-Path $modsDirectory 'mods.txt'
        ModuleDirectory = $moduleDirectory
        ScriptsDirectory = $scriptsDirectory
        ModuleFile = Join-Path $scriptsDirectory 'main.lua'
        ReportFile = Join-Path $scriptsDirectory 'drone-profile-v1.json'
        PreviewPng = Join-Path $scriptsDirectory 'drone-profile-preview.png'
        PreviewHdr = Join-Path $scriptsDirectory 'drone-profile-preview.hdr'
        # UE 4.27 writes exactly the supplied filename. Builds of this probe
        # installed before the explicit-extension fix can therefore leave this
        # exact module-owned file behind. It is intentionally not added to the
        # v1 manifest so an already-installed manifest remains removable.
        LegacyPreview = Join-Path $scriptsDirectory 'drone-profile-preview'
    }
}

function Read-ProbeManifest {
    param([Parameter(Mandatory)] [string] $ManifestPath)

    Assert-RegularFile -Path $ManifestPath -Role 'Probe install manifest' -MaximumBytes $MaximumManifestBytes
    try {
        $manifest = Get-Content -LiteralPath $ManifestPath -Raw | ConvertFrom-Json
    }
    catch {
        throw 'Probe install manifest is malformed.'
    }
    foreach ($property in @('schemaVersion', 'application', 'component', 'installedAtUtc', 'game', 'paths', 'hashes')) {
        Assert-Property -Object $manifest -Name $property
    }
    if ($manifest.schemaVersion -ne 1 -or $manifest.application -ne 'FPV Chase & Tag' -or
        $manifest.component -ne $ProbeModName) {
        throw 'Probe install manifest has an unsupported identity.'
    }
    foreach ($property in @('buildId', 'binaryDirectory')) {
        Assert-Property -Object $manifest.game -Name $property
    }
    foreach ($property in @('moduleFile', 'modsFile', 'modsBackup', 'reportFile', 'previewPng', 'previewHdr')) {
        Assert-Property -Object $manifest.paths -Name $property
    }
    foreach ($property in @('gameExecutableSha256', 'moduleSha256', 'modsOriginalSha256', 'modsAfterSha256')) {
        Assert-Property -Object $manifest.hashes -Name $property
        if ([string] $manifest.hashes.$property -notmatch '^[A-Fa-f0-9]{64}$') {
            throw "Probe install manifest contains an invalid $property."
        }
    }
    return $manifest
}

function Assert-ManifestCoherence {
    param(
        [Parameter(Mandatory)] $Manifest,
        [Parameter(Mandatory)] [string] $BinaryDirectory,
        [Parameter(Mandatory)] $Paths,
        [Parameter(Mandatory)] [string] $ManifestPath,
        [Parameter(Mandatory)] [string] $BackupPath
    )

    if (-not (Test-SamePath -Left ([string] $Manifest.game.binaryDirectory) -Right $BinaryDirectory) -or
        [string] $Manifest.game.buildId -ne $(if ($script:IsFixture) { 'fixture' } else { $ExpectedGameBuildId })) {
        throw 'Probe install manifest targets a different game installation.'
    }
    $expectedPaths = @{
        moduleFile = $Paths.ModuleFile
        modsFile = $Paths.ModsFile
        modsBackup = $BackupPath
        reportFile = $Paths.ReportFile
        previewPng = $Paths.PreviewPng
        previewHdr = $Paths.PreviewHdr
    }
    foreach ($name in $expectedPaths.Keys) {
        $recorded = Get-CanonicalAbsolutePath -Path ([string] $Manifest.paths.$name) -Role "Manifest $name"
        if (-not (Test-SamePath -Left $recorded -Right $expectedPaths[$name])) {
            throw "Probe install manifest contains an unexpected $name path."
        }
    }

    Assert-SafeDirectoryTree -Root $BinaryDirectory -Path $Paths.ModuleFile -Role 'Probe module path'
    Assert-SafeDirectoryTree -Root $script:ResolvedStateRoot -Path $ManifestPath -Role 'Probe manifest path'
    Assert-SafeDirectoryTree -Root $script:ResolvedStateRoot -Path $BackupPath -Role 'Probe backup path'
}

function Install-Probe {
    param(
        [Parameter(Mandatory)] [string] $BinaryDirectory,
        [Parameter(Mandatory)] $Paths,
        [Parameter(Mandatory)] [string] $ManifestPath,
        [Parameter(Mandatory)] [string] $BackupPath,
        [Parameter(Mandatory)] [string] $GameHash
    )

    if (-not $ConsentToModifyGame) {
        throw 'Explicit consent is required for probe installation.'
    }
    Assert-GameClosed
    Assert-RegularFile -Path $ModuleSource -Role 'Probe module source' -MaximumBytes 1MB
    $moduleSourceHash = Get-Sha256 -Path $ModuleSource

    if (Test-Path -LiteralPath $ManifestPath -PathType Leaf) {
        $manifest = Read-ProbeManifest -ManifestPath $ManifestPath
        Assert-ManifestCoherence -Manifest $manifest -BinaryDirectory $BinaryDirectory -Paths $Paths `
            -ManifestPath $ManifestPath -BackupPath $BackupPath
        Assert-RegularFile -Path $Paths.ModuleFile -Role 'Installed probe module' -MaximumBytes 1MB
        Assert-RegularFile -Path $BackupPath -Role 'Probe registry backup' -MaximumBytes 1MB -AllowEmpty
        if ([string] $manifest.hashes.gameExecutableSha256 -ne $GameHash -or
            (Get-Sha256 -Path $Paths.ModuleFile) -ne [string] $manifest.hashes.moduleSha256 -or
            [string] $manifest.hashes.moduleSha256 -ne $moduleSourceHash -or
            (Get-Sha256 -Path $Paths.ModsFile) -ne [string] $manifest.hashes.modsAfterSha256 -or
            (Get-Sha256 -Path $BackupPath) -ne [string] $manifest.hashes.modsOriginalSha256) {
            throw 'The existing probe installation has drifted; no file was overwritten.'
        }
        Write-Host 'Drone profile probe is already installed and intact.'
        return
    }
    if ((Test-Path -LiteralPath $Paths.ModuleDirectory) -or
        (Get-Content -LiteralPath $Paths.ModsFile -Raw) -match '(?m)^FPVChaseAndTagDroneProfileProbe\s*:') {
        throw 'An unmanaged drone profile probe already exists; refusing to overwrite it.'
    }

    [System.IO.Directory]::CreateDirectory($script:ResolvedStateRoot) | Out-Null
    Assert-SafeDirectoryTree -Root $script:ResolvedStateRoot -Path $script:ResolvedStateRoot -Role 'Probe state'
    if (Test-Path -LiteralPath $BackupPath) {
        throw 'A stale probe registry backup exists; refusing to overwrite it.'
    }

    $originalModsBytes = [System.IO.File]::ReadAllBytes($Paths.ModsFile)
    [System.IO.File]::WriteAllBytes($BackupPath, $originalModsBytes)
    $moduleDirectoryCreated = $false
    $modsChanged = $false
    try {
        [System.IO.Directory]::CreateDirectory($Paths.ScriptsDirectory) | Out-Null
        $moduleDirectoryCreated = $true
        [System.IO.File]::Copy($ModuleSource, $Paths.ModuleFile, $false)

        $originalText = $Utf8.GetString($originalModsBytes)
        $separator = if ($originalText.Length -eq 0 -or $originalText.EndsWith("`n")) { '' } else { [Environment]::NewLine }
        $newText = $originalText + $separator + $ProbeModLine + [Environment]::NewLine
        Write-AtomicUtf8 -Path $Paths.ModsFile -Content $newText
        $modsChanged = $true

        $manifest = [ordered]@{
            schemaVersion = 1
            application = 'FPV Chase & Tag'
            component = $ProbeModName
            installedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
            mode = 'developer diagnostic; local read-only inspection; not product functionality'
            game = [ordered]@{
                buildId = if ($script:IsFixture) { 'fixture' } else { $ExpectedGameBuildId }
                binaryDirectory = $BinaryDirectory
            }
            paths = [ordered]@{
                moduleFile = $Paths.ModuleFile
                modsFile = $Paths.ModsFile
                modsBackup = $BackupPath
                reportFile = $Paths.ReportFile
                previewPng = $Paths.PreviewPng
                previewHdr = $Paths.PreviewHdr
            }
            hashes = [ordered]@{
                gameExecutableSha256 = $GameHash
                moduleSha256 = Get-Sha256 -Path $Paths.ModuleFile
                modsOriginalSha256 = Get-Sha256 -Path $BackupPath
                modsAfterSha256 = Get-Sha256 -Path $Paths.ModsFile
            }
            networkAccess = $false
            controlsDrone = $false
        }
        Write-AtomicUtf8 -Path $ManifestPath -Content (($manifest | ConvertTo-Json -Depth 8) + [Environment]::NewLine)
        Write-Host 'Drone profile probe installed for the audited local diagnostic.'
    }
    catch {
        if ($modsChanged) {
            Write-AtomicBytes -Path $Paths.ModsFile -Bytes $originalModsBytes
        }
        if ($moduleDirectoryCreated -and (Test-Path -LiteralPath $Paths.ModuleDirectory -PathType Container)) {
            Remove-Item -LiteralPath $Paths.ModuleDirectory -Recurse -Force
        }
        if (Test-Path -LiteralPath $BackupPath -PathType Leaf) {
            Remove-Item -LiteralPath $BackupPath -Force
        }
        throw
    }
}

function Assert-BoundedText {
    param(
        [AllowNull()] [object] $Value,
        [Parameter(Mandatory)] [string] $Role,
        [Parameter(Mandatory)] [int] $MaximumLength,
        [switch] $AllowNull
    )

    if ($null -eq $Value) {
        if ($AllowNull) { return $null }
        throw "$Role is missing."
    }
    if ($Value -isnot [string] -or $Value.Length -gt $MaximumLength -or $Value -match '[\x00-\x1F\x7F]') {
        throw "$Role is invalid."
    }
    return [string] $Value
}

function Read-AndValidateReport {
    param(
        [Parameter(Mandatory)] [string] $ReportPath,
        [Parameter(Mandatory)] [DateTimeOffset] $InstalledAt
    )

    Assert-RegularFile -Path $ReportPath -Role 'Drone profile report' -MaximumBytes $MaximumReportBytes
    $reportInfo = Get-Item -LiteralPath $ReportPath -Force
    $now = [DateTimeOffset]::UtcNow
    $modified = [DateTimeOffset]::new($reportInfo.LastWriteTimeUtc)
    if ($modified -lt $InstalledAt.AddSeconds(-2) -or $now - $modified -gt $MaximumCaptureAge) {
        throw 'Drone profile report is stale.'
    }
    try {
        $report = Get-Content -LiteralPath $ReportPath -Raw | ConvertFrom-Json
    }
    catch {
        throw 'Drone profile report is malformed.'
    }
    foreach ($property in @('schemaVersion', 'status', 'model', 'thumbnail')) {
        Assert-Property -Object $report -Name $property
    }
    if ($report.schemaVersion -ne 1 -or
        [string] $report.status -notin @('captured', 'anchor-not-found', 'model-not-found', 'image-not-found', 'error')) {
        throw 'Drone profile report has an unsupported status.'
    }
    foreach ($property in @('displayName', 'widgetClass')) {
        Assert-Property -Object $report.model -Name $property
    }
    foreach ($property in @('status', 'resourceClass', 'assetPath', 'width', 'height', 'exportStatus', 'exportFile', 'exportSha256')) {
        Assert-Property -Object $report.thumbnail -Name $property
    }

    $displayName = Assert-BoundedText -Value $report.model.displayName -Role 'Model display name' -MaximumLength 128 -AllowNull
    $widgetClass = Assert-BoundedText -Value $report.model.widgetClass -Role 'Widget class' -MaximumLength 256 -AllowNull
    $resourceClass = Assert-BoundedText -Value $report.thumbnail.resourceClass -Role 'Thumbnail resource class' `
        -MaximumLength 128 -AllowNull
    $assetPath = Assert-BoundedText -Value $report.thumbnail.assetPath -Role 'Thumbnail asset path' `
        -MaximumLength 512 -AllowNull
    if ($null -ne $assetPath -and ($assetPath -notmatch '^/Game/[A-Za-z0-9_./-]+$' -or $assetPath -match '(?:^|/)\.\.(?:/|$)')) {
        throw 'Thumbnail asset path is not a sanitized virtual Unreal path.'
    }

    $width = $null
    $height = $null
    if ($null -ne $report.thumbnail.width) {
        if ($report.thumbnail.width -is [bool] -or $report.thumbnail.width -is [string]) {
            throw 'Thumbnail width must be a JSON number or null.'
        }
        $width = [int] $report.thumbnail.width
    }
    if ($null -ne $report.thumbnail.height) {
        if ($report.thumbnail.height -is [bool] -or $report.thumbnail.height -is [string]) {
            throw 'Thumbnail height must be a JSON number or null.'
        }
        $height = [int] $report.thumbnail.height
    }
    if (($null -ne $width -and ($width -lt 0 -or $width -gt $MaximumImageDimension)) -or
        ($null -ne $height -and ($height -lt 0 -or $height -gt $MaximumImageDimension))) {
        throw 'Thumbnail dimensions are outside the diagnostic bounds.'
    }
    $thumbnailStatus = [string] $report.thumbnail.status
    $exportStatus = [string] $report.thumbnail.exportStatus
    if ($thumbnailStatus -notin @('found', 'not-found') -or
        $exportStatus -notin @('not-attempted', 'exported', 'export-unsupported', 'export-failed')) {
        throw 'Thumbnail report status is invalid.'
    }
    $exportFile = Assert-BoundedText -Value $report.thumbnail.exportFile -Role 'Thumbnail export file' `
        -MaximumLength 64 -AllowNull
    $exportSha256 = Assert-BoundedText -Value $report.thumbnail.exportSha256 -Role 'Thumbnail export SHA-256' `
        -MaximumLength 64 -AllowNull
    if ([string] $report.status -eq 'captured' -and $null -eq $displayName) {
        throw 'Captured drone profile is missing its model display name.'
    }
    if ($null -ne $exportFile -and $exportFile -notin @('drone-profile-preview.png', 'drone-profile-preview.hdr')) {
        throw 'Thumbnail export file is not allowlisted.'
    }
    if ($null -ne $exportSha256 -and $exportSha256 -notmatch '^[A-Fa-f0-9]{64}$') {
        throw 'Thumbnail export SHA-256 is invalid.'
    }
    if ($thumbnailStatus -eq 'found' -and $null -eq $resourceClass) {
        throw 'Found thumbnail metadata is incomplete.'
    }
    if ($thumbnailStatus -eq 'not-found' -and
        ($null -ne $resourceClass -or $null -ne $assetPath -or $null -ne $width -or $null -ne $height)) {
        throw 'Missing thumbnail metadata is incoherent.'
    }
    if ($exportStatus -eq 'exported' -and
        ($null -eq $exportFile -or $null -eq $width -or $null -eq $height -or $width -le 0 -or $height -le 0)) {
        throw 'Exported thumbnail metadata is incomplete.'
    }
    if ($exportStatus -ne 'exported' -and ($null -ne $exportFile -or $null -ne $exportSha256)) {
        throw 'Non-exported thumbnail unexpectedly names an output file.'
    }

    return [ordered]@{
        schemaVersion = 1
        status = [string] $report.status
        model = [ordered]@{
            displayName = $displayName
            widgetClass = $widgetClass
        }
        thumbnail = [ordered]@{
            status = $thumbnailStatus
            resourceClass = $resourceClass
            assetPath = $assetPath
            width = $width
            height = $height
            exportStatus = $exportStatus
            exportFile = $exportFile
            exportSha256 = if ($null -eq $exportSha256) { $null } else { $exportSha256.ToUpperInvariant() }
        }
    }
}

function Assert-PreviewFile {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [string] $ExpectedSha256,
        [Parameter(Mandatory)] [int] $ExpectedWidth,
        [Parameter(Mandatory)] [int] $ExpectedHeight
    )

    Assert-RegularFile -Path $Path -Role 'Drone thumbnail preview' -MaximumBytes $MaximumPreviewBytes
    if ((Get-Sha256 -Path $Path) -ne $ExpectedSha256) {
        throw 'Drone thumbnail preview hash does not match the report.'
    }
    $bytes = [System.IO.File]::ReadAllBytes($Path)
    $extension = [System.IO.Path]::GetExtension($Path).ToLowerInvariant()
    if ($extension -eq '.png') {
        if ($bytes.Length -lt 24 -or $bytes[0] -ne 0x89 -or $bytes[1] -ne 0x50 -or
            $bytes[2] -ne 0x4E -or $bytes[3] -ne 0x47 -or $bytes[4] -ne 0x0D -or
            $bytes[5] -ne 0x0A -or $bytes[6] -ne 0x1A -or $bytes[7] -ne 0x0A) {
            throw 'Drone thumbnail preview is not a PNG file.'
        }
        Add-Type -AssemblyName PresentationCore
        $stream = [System.IO.MemoryStream]::new($bytes, $false)
        try {
            $decoder = [System.Windows.Media.Imaging.PngBitmapDecoder]::new(
                $stream,
                [System.Windows.Media.Imaging.BitmapCreateOptions]::PreservePixelFormat,
                [System.Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
            if ($decoder.Frames.Count -ne 1 -or $decoder.Frames[0].PixelWidth -ne $ExpectedWidth -or
                $decoder.Frames[0].PixelHeight -ne $ExpectedHeight) {
                throw 'Drone thumbnail PNG dimensions do not match the report.'
            }
        }
        finally {
            $stream.Dispose()
        }
    }
    elseif ($extension -eq '.hdr') {
        $prefix = [System.Text.Encoding]::ASCII.GetString($bytes, 0, [Math]::Min($bytes.Length, 1024))
        if (-not $prefix.StartsWith('#?RADIANCE', [System.StringComparison]::Ordinal)) {
            throw 'Drone thumbnail preview is not a Radiance HDR file.'
        }
        $resolution = [regex]::Match(
            $prefix,
            '(?m)^[+-]Y[ \t]+([0-9]+)[ \t]+[+-]X[ \t]+([0-9]+)[ \t]*\r?$')
        if (-not $resolution.Success -or
            [int] $resolution.Groups[1].Value -ne $ExpectedHeight -or
            [int] $resolution.Groups[2].Value -ne $ExpectedWidth -or
            $ExpectedWidth -le 0 -or $ExpectedHeight -le 0) {
            throw 'Drone thumbnail HDR dimensions do not match the report.'
        }
    }
    else {
        throw 'Drone thumbnail preview extension is not allowlisted.'
    }
}

function Capture-Probe {
    param(
        [Parameter(Mandatory)] [string] $BinaryDirectory,
        [Parameter(Mandatory)] $Paths,
        [Parameter(Mandatory)] [string] $ManifestPath,
        [Parameter(Mandatory)] [string] $BackupPath
    )

    if (-not (Test-GameRunning)) {
        throw 'Uncrashed must be running for a fresh drone profile capture.'
    }
    $manifest = Read-ProbeManifest -ManifestPath $ManifestPath
    Assert-ManifestCoherence -Manifest $manifest -BinaryDirectory $BinaryDirectory -Paths $Paths `
        -ManifestPath $ManifestPath -BackupPath $BackupPath
    $installedAt = [DateTimeOffset]::Parse(
        [string] $manifest.installedAtUtc,
        [System.Globalization.CultureInfo]::InvariantCulture,
        [System.Globalization.DateTimeStyles]::RoundtripKind)
    $sanitized = Read-AndValidateReport -ReportPath $Paths.ReportFile -InstalledAt $installedAt

    $previewPath = $null
    if ($sanitized.thumbnail.exportStatus -eq 'exported') {
        $previewPath = if ($sanitized.thumbnail.exportFile -eq 'drone-profile-preview.png') {
            $Paths.PreviewPng
        }
        else {
            $Paths.PreviewHdr
        }
        $actualPreviewHash = Get-Sha256 -Path $previewPath
        if ($null -ne $sanitized.thumbnail.exportSha256 -and
            $sanitized.thumbnail.exportSha256 -ne $actualPreviewHash) {
            throw 'Drone thumbnail preview hash does not match the report.'
        }
        Assert-PreviewFile -Path $previewPath -ExpectedSha256 $actualPreviewHash `
            -ExpectedWidth $sanitized.thumbnail.width -ExpectedHeight $sanitized.thumbnail.height
        $sanitized.thumbnail.exportSha256 = $actualPreviewHash
    }

    [System.IO.Directory]::CreateDirectory($script:ResolvedArtifactsRoot) | Out-Null
    Assert-SafeDirectoryTree -Root $script:ResolvedArtifactsRoot -Path $script:ResolvedArtifactsRoot `
        -Role 'Probe artifact directory'
    $artifactReport = Join-Path $script:ResolvedArtifactsRoot 'drone-profile-v1.json'
    if ($null -ne $previewPath) {
        $artifactPreview = Join-Path $script:ResolvedArtifactsRoot $sanitized.thumbnail.exportFile
        [System.IO.File]::Copy($previewPath, $artifactPreview, $true)
    }
    Write-AtomicUtf8 -Path $artifactReport -Content (($sanitized | ConvertTo-Json -Depth 6) + [Environment]::NewLine)
    Write-Host "Drone profile capture validated: $($sanitized.status); thumbnail export $($sanitized.thumbnail.exportStatus)."
}

function Remove-Probe {
    param(
        [Parameter(Mandatory)] [string] $BinaryDirectory,
        [Parameter(Mandatory)] $Paths,
        [Parameter(Mandatory)] [string] $ManifestPath,
        [Parameter(Mandatory)] [string] $BackupPath
    )

    if (-not $ConsentToModifyGame) {
        throw 'Explicit consent is required for probe removal.'
    }
    Assert-GameClosed
    if (-not (Test-Path -LiteralPath $ManifestPath -PathType Leaf)) {
        Write-Host 'Drone profile probe is not installed.'
        return
    }

    $manifest = Read-ProbeManifest -ManifestPath $ManifestPath
    Assert-ManifestCoherence -Manifest $manifest -BinaryDirectory $BinaryDirectory -Paths $Paths `
        -ManifestPath $ManifestPath -BackupPath $BackupPath
    Assert-RegularFile -Path $BackupPath -Role 'Probe registry backup' -MaximumBytes 1MB -AllowEmpty
    Assert-RegularFile -Path $Paths.ModuleFile -Role 'Installed probe module' -MaximumBytes 1MB
    if ((Get-Sha256 -Path (Join-Path $BinaryDirectory 'Uncrashed-Win64-Shipping.exe')) -ne
        [string] $manifest.hashes.gameExecutableSha256 -or
        (Get-Sha256 -Path $Paths.ModuleFile) -ne [string] $manifest.hashes.moduleSha256 -or
        (Get-Sha256 -Path $Paths.ModsFile) -ne [string] $manifest.hashes.modsAfterSha256 -or
        (Get-Sha256 -Path $BackupPath) -ne [string] $manifest.hashes.modsOriginalSha256) {
        throw 'Probe installation has drifted; removal made no changes.'
    }

    $allowedFiles = @(
        $Paths.ModuleFile,
        $Paths.ReportFile,
        $Paths.PreviewPng,
        $Paths.PreviewHdr,
        $Paths.LegacyPreview)
    $unexpected = @(Get-ChildItem -LiteralPath $Paths.ModuleDirectory -Recurse -Force | Where-Object {
        $_.PSIsContainer -and -not (Test-SamePath -Left $_.FullName -Right $Paths.ScriptsDirectory) -or
        -not $_.PSIsContainer -and $allowedFiles -notcontains $_.FullName
    })
    if ($unexpected.Count -gt 0) {
        throw 'Probe directory contains unowned content; removal made no changes.'
    }
    foreach ($runtimePath in @(
        $Paths.ReportFile,
        $Paths.PreviewPng,
        $Paths.PreviewHdr,
        $Paths.LegacyPreview)) {
        if (Test-Path -LiteralPath $runtimePath) {
            # A crash or a stopped game can leave the module-owned output at
            # zero bytes between create and publish. It is still safe to remove
            # when its exact path is allowlisted, regular, non-reparse and
            # bounded; Capture continues to reject empty reports.
            Assert-RegularFile -Path $runtimePath -Role 'Probe runtime output' `
                -MaximumBytes $MaximumPreviewBytes -AllowEmpty
        }
    }

    $originalModsBytes = [System.IO.File]::ReadAllBytes($BackupPath)
    Write-AtomicBytes -Path $Paths.ModsFile -Bytes $originalModsBytes
    foreach ($file in $allowedFiles) {
        if (Test-Path -LiteralPath $file -PathType Leaf) {
            Remove-Item -LiteralPath $file -Force
        }
    }
    if ((Test-Path -LiteralPath $Paths.ScriptsDirectory -PathType Container) -and
        @(Get-ChildItem -LiteralPath $Paths.ScriptsDirectory -Force).Count -eq 0) {
        Remove-Item -LiteralPath $Paths.ScriptsDirectory
    }
    if ((Test-Path -LiteralPath $Paths.ModuleDirectory -PathType Container) -and
        @(Get-ChildItem -LiteralPath $Paths.ModuleDirectory -Force).Count -eq 0) {
        Remove-Item -LiteralPath $Paths.ModuleDirectory
    }

    $archiveName = 'install-manifest.removed.' + [DateTimeOffset]::UtcNow.ToString('yyyyMMddTHHmmssfffZ') + '.json'
    $archivePath = Join-Path $script:ResolvedStateRoot $archiveName
    [System.IO.File]::Move($ManifestPath, $archivePath)
    Remove-Item -LiteralPath $BackupPath -Force
    Write-Host 'Drone profile probe removed; the original UE4SS registry bytes were restored.'
}

function Initialize-ExecutionContext {
    $script:IsFixture = -not [string]::IsNullOrWhiteSpace($TestFixtureRoot)
    if ($script:IsFixture) {
        if ($env:FPVCT_DRONE_PROBE_TEST_MODE -ne '1') {
            throw 'Test fixture mode is available only to the deterministic test harness.'
        }
        $resolvedFixture = Get-CanonicalAbsolutePath -Path $TestFixtureRoot -Role 'Test fixture root'
        if (-not (Test-ContainedPath -Root $AllowedFixtureRoot -Path $resolvedFixture)) {
            throw 'Test fixture root must stay under artifacts/tests.'
        }
        if ([string]::IsNullOrWhiteSpace($GameBinaryDirectory) -or [string]::IsNullOrWhiteSpace($StateRoot) -or
            [string]::IsNullOrWhiteSpace($ArtifactsRoot)) {
            throw 'Fixture mode requires explicit game, state, and artifact roots.'
        }
        foreach ($target in @($GameBinaryDirectory, $StateRoot, $ArtifactsRoot)) {
            $resolvedTarget = Get-CanonicalAbsolutePath -Path $target -Role 'Fixture target'
            if (-not (Test-ContainedPath -Root $resolvedFixture -Path $resolvedTarget)) {
                throw 'Every fixture target must stay inside the declared fixture root.'
            }
        }
        if (-not [string]::IsNullOrWhiteSpace($TestProductionInstallManifest)) {
            $resolvedIntegrationManifest = Get-CanonicalAbsolutePath -Path $TestProductionInstallManifest `
                -Role 'Fixture production install manifest'
            if (-not (Test-ContainedPath -Root $resolvedFixture -Path $resolvedIntegrationManifest)) {
                throw 'Fixture production install manifest must stay inside the declared fixture root.'
            }
        }
    }
    elseif ($TestAssumeGameRunning -or -not [string]::IsNullOrWhiteSpace($TestProductionInstallManifest)) {
        throw 'Test-only process controls cannot be used outside a contained fixture.'
    }
    else {
        if ($StateRoot -and -not (Test-SamePath -Left $StateRoot -Right $DefaultStateRoot)) {
            throw 'A custom probe state root is allowed only inside the deterministic fixture.'
        }
        if ($ArtifactsRoot -and -not (Test-SamePath -Left $ArtifactsRoot -Right $DefaultArtifactsRoot)) {
            throw 'A custom probe artifact root is allowed only inside the deterministic fixture.'
        }
    }

    $script:ResolvedStateRoot = Get-CanonicalAbsolutePath `
        -Path $(if ($StateRoot) { $StateRoot } else { $DefaultStateRoot }) -Role 'Probe state root'
    $script:ResolvedArtifactsRoot = Get-CanonicalAbsolutePath `
        -Path $(if ($ArtifactsRoot) { $ArtifactsRoot } else { $DefaultArtifactsRoot }) -Role 'Probe artifacts root'
}

Initialize-ExecutionContext
$manifestPath = Join-Path $ResolvedStateRoot 'install-manifest.json'
$backupPath = Join-Path $ResolvedStateRoot 'mods.txt.before-probe.bin'

if ($Action -eq 'Status' -and -not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) {
    Write-Host 'DRONE_PROFILE_PROBE_STATUS=not-installed'
    return
}

$binaryDirectory = Find-UncrashedBinaryDirectory
$gameHash = Assert-GameTarget -BinaryDirectory $binaryDirectory
Assert-ExistingIntegration -BinaryDirectory $binaryDirectory
$paths = Get-ProbePaths -BinaryDirectory $binaryDirectory
Assert-SafeDirectoryTree -Root $binaryDirectory -Path $paths.ModuleFile -Role 'Probe module target'
Assert-SafeDirectoryTree -Root $binaryDirectory -Path $paths.ModsFile -Role 'UE4SS mod registry'

switch ($Action) {
    'Status' {
        try {
            $manifest = Read-ProbeManifest -ManifestPath $manifestPath
            Assert-ManifestCoherence -Manifest $manifest -BinaryDirectory $binaryDirectory -Paths $paths `
                -ManifestPath $manifestPath -BackupPath $backupPath
            if ([string] $manifest.hashes.gameExecutableSha256 -ne $gameHash -or
                (Get-Sha256 -Path $paths.ModuleFile) -ne [string] $manifest.hashes.moduleSha256 -or
                (Get-Sha256 -Path $paths.ModsFile) -ne [string] $manifest.hashes.modsAfterSha256) {
                throw 'drift'
            }
            Write-Host 'DRONE_PROFILE_PROBE_STATUS=installed'
        }
        catch {
            Write-Host 'DRONE_PROFILE_PROBE_STATUS=drifted'
        }
    }
    'Install' {
        Install-Probe -BinaryDirectory $binaryDirectory -Paths $paths -ManifestPath $manifestPath `
            -BackupPath $backupPath -GameHash $gameHash
    }
    'Capture' {
        Capture-Probe -BinaryDirectory $binaryDirectory -Paths $paths -ManifestPath $manifestPath `
            -BackupPath $backupPath
    }
    'Remove' {
        Remove-Probe -BinaryDirectory $binaryDirectory -Paths $paths -ManifestPath $manifestPath `
            -BackupPath $backupPath
    }
}
