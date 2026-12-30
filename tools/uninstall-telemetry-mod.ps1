[CmdletBinding()]
param(
    [string] $ManifestPath = (Join-Path $env:LOCALAPPDATA 'FPVChaseAndTag\Install\install-manifest.json'),
    [switch] $ConsentToModifyGame
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$modEntryPattern = '(?m)^FPVChaseAndTagTelemetry[ \t]*:[ \t]*[01][ \t]*(?:\r?\n|\z)'
$utf8 = [System.Text.UTF8Encoding]::new($false)

if (-not $ConsentToModifyGame) {
    throw 'Explicit consent is required. Re-run with -ConsentToModifyGame after closing Uncrashed.'
}

function Get-Sha256 {
    param([Parameter(Mandatory)] [string] $Path)
    $stream = [System.IO.File]::OpenRead($Path)
    $algorithm = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = $algorithm.ComputeHash($stream)
        return -join ($bytes | ForEach-Object { $_.ToString('X2') })
    }
    finally {
        $algorithm.Dispose()
        $stream.Dispose()
    }
}

function Assert-Property {
    param(
        [Parameter(Mandatory)] $Object,
        [Parameter(Mandatory)] [string] $Name
    )

    if (-not ($Object.PSObject.Properties.Name -contains $Name)) {
        throw "Install manifest is missing the required '$Name' property."
    }
}

function Get-CanonicalAbsolutePath {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [string] $Role
    )

    # Path.IsPathFullyQualified is unavailable on the .NET Framework runtime
    # used by Windows PowerShell 5.1. Only local drive-qualified paths are
    # valid for the game and state roots, so reject UNC, rooted-relative and
    # drive-relative forms explicitly before canonicalizing the value.
    if ([string]::IsNullOrWhiteSpace($Path) -or $Path -notmatch '^[A-Za-z]:[\\/]' -or
        $Path.StartsWith('\\', [System.StringComparison]::Ordinal)) {
        throw "Install manifest contains a non-absolute $Role path."
    }
    $segments = $Path.Replace([System.IO.Path]::AltDirectorySeparatorChar, [System.IO.Path]::DirectorySeparatorChar).
        Split([System.IO.Path]::DirectorySeparatorChar, [System.StringSplitOptions]::RemoveEmptyEntries)
    if ($segments | Where-Object { $_ -in @('.', '..') } | Select-Object -First 1) {
        throw "Install manifest $Role path contains traversal."
    }
    try {
        return [System.IO.Path]::GetFullPath($Path)
    }
    catch {
        throw "Install manifest contains an invalid $Role path."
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

    $normalizedRoot = [System.IO.Path]::GetFullPath($Root).TrimEnd([System.IO.Path]::DirectorySeparatorChar) +
        [System.IO.Path]::DirectorySeparatorChar
    $normalizedPath = [System.IO.Path]::GetFullPath($Path)
    return $normalizedPath.StartsWith($normalizedRoot, [System.StringComparison]::OrdinalIgnoreCase)
}

function Assert-SafePathTree {
    param(
        [Parameter(Mandatory)] [string] $Root,
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [string] $Role
    )

    $canonicalRoot = [System.IO.Path]::GetFullPath($Root)
    $canonicalPath = [System.IO.Path]::GetFullPath($Path)
    if (-not (Test-SamePath -Left $canonicalRoot -Right $canonicalPath) -and
        -not (Test-ContainedPath -Root $canonicalRoot -Path $canonicalPath)) {
        throw "Install manifest $Role path escapes its approved root."
    }

    if (-not (Test-Path -LiteralPath $canonicalRoot -PathType Container)) {
        throw "The approved $Role root does not exist."
    }
    $rootItem = Get-Item -LiteralPath $canonicalRoot -Force
    if (($rootItem.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw "Refusing a reparse-point $Role root."
    }

    if (Test-SamePath -Left $canonicalRoot -Right $canonicalPath) {
        return
    }

    $current = $canonicalRoot
    # The desktop application intentionally invokes Windows PowerShell 5.1,
    # whose .NET Framework runtime does not expose Path.GetRelativePath.
    # Containment was proven above, so taking the suffix after the canonical
    # root is both compatible with that host and keeps the path walk bounded.
    $rootPrefix = $canonicalRoot.TrimEnd([System.IO.Path]::DirectorySeparatorChar) +
        [System.IO.Path]::DirectorySeparatorChar
    $relative = $canonicalPath.Substring($rootPrefix.Length)
    foreach ($segment in $relative.Split([System.IO.Path]::DirectorySeparatorChar, [System.StringSplitOptions]::RemoveEmptyEntries)) {
        if ($segment -in @('.', '..')) {
            throw "Install manifest $Role path contains traversal."
        }
        $current = Join-Path $current $segment
        if (Test-Path -LiteralPath $current) {
            $item = Get-Item -LiteralPath $current -Force
            if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "Refusing a reparse point in the $Role path."
            }
        }
    }
}

function Assert-Sha256Text {
    param(
        [Parameter(Mandatory)] [string] $Value,
        [Parameter(Mandatory)] [string] $Role
    )

    if ($Value -notmatch '^[A-Fa-f0-9]{64}$') {
        throw "Install manifest contains an invalid $Role SHA-256."
    }
}

function Assert-RemovalFileAvailable {
    param(
        [Parameter(Mandatory)][string] $Path,
        [IO.FileAccess] $Access = [IO.FileAccess]::Read
    )

    try {
        $handle = [IO.File]::Open($Path, [IO.FileMode]::Open, $Access, [IO.FileShare]::None)
        $handle.Dispose()
    }
    catch {
        throw 'A file needed for telemetry removal is locked or inaccessible. Close the other program and retry.'
    }
}

$running = @(Get-Process -ErrorAction SilentlyContinue | Where-Object {
    $_.ProcessName -match '^(Uncrashed|Uncrashed-Win64-Shipping|UE4SS)$'
})
if ($running.Count -gt 0) {
    throw "Uncrashed or UE4SS is running (PID $($running.Id -join ', ')). Close the game before removal."
}

$resolvedManifest = Get-CanonicalAbsolutePath -Path $ManifestPath -Role 'manifest'
if (-not (Test-Path -LiteralPath $resolvedManifest -PathType Leaf)) {
    Write-Host 'FPV Chase & Tag telemetry is not installed (no active manifest).'
    exit 0
}

$manifestInfo = Get-Item -LiteralPath $resolvedManifest -Force
if ($manifestInfo.Length -le 0 -or $manifestInfo.Length -gt 1MB -or
    ($manifestInfo.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
    throw 'The active install manifest is empty, oversized, or a reparse point.'
}
$manifestDirectory = Split-Path -Parent $resolvedManifest
Assert-SafePathTree -Root $manifestDirectory -Path $resolvedManifest -Role 'manifest'

$manifest = Get-Content -LiteralPath $resolvedManifest -Raw -Encoding UTF8 | ConvertFrom-Json
if ($manifest.schemaVersion -ne 1 -or $manifest.application -ne 'FPV Chase & Tag') {
    throw 'Unsupported or foreign install manifest.'
}

foreach ($property in @('game', 'telemetry', 'createdFiles', 'modifiedFiles', 'createdDirectories')) {
    Assert-Property -Object $manifest -Name $property
}
foreach ($property in @('binaryDirectory', 'executableSha256')) {
    Assert-Property -Object $manifest.game -Name $property
}
foreach ($property in @('outputPath', 'ownedMutableFile')) {
    Assert-Property -Object $manifest.telemetry -Name $property
}

$binaryDirectory = Get-CanonicalAbsolutePath -Path ([string] $manifest.game.binaryDirectory) -Role 'game binary directory'
if ([System.IO.Path]::GetFileName($binaryDirectory) -ne 'Win64' -or
    [System.IO.Path]::GetFileName((Split-Path -Parent $binaryDirectory)) -ne 'Binaries' -or
    [System.IO.Path]::GetFileName((Split-Path -Parent (Split-Path -Parent $binaryDirectory))) -ne 'Uncrashed') {
    throw 'The recorded game target is not an Uncrashed/Binaries/Win64 directory.'
}
foreach ($gameDirectoryComponent in @(
    $binaryDirectory,
    (Split-Path -Parent $binaryDirectory),
    (Split-Path -Parent (Split-Path -Parent $binaryDirectory)))) {
    $componentItem = Get-Item -LiteralPath $gameDirectoryComponent -Force
    if (-not $componentItem.PSIsContainer -or
        ($componentItem.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw 'The recorded Uncrashed directory tree contains an unsafe component.'
    }
}
Assert-SafePathTree -Root $binaryDirectory -Path $binaryDirectory -Role 'game binary directory'
Assert-Sha256Text -Value ([string] $manifest.game.executableSha256) -Role 'game executable'
$shippingExecutable = Join-Path $binaryDirectory 'Uncrashed-Win64-Shipping.exe'
if (-not (Test-Path -LiteralPath $shippingExecutable -PathType Leaf)) {
    throw 'The recorded Uncrashed target no longer exists.'
}
$shippingItem = Get-Item -LiteralPath $shippingExecutable -Force
if ($shippingItem.Length -le 0 -or $shippingItem.Length -gt 512MB -or
    ($shippingItem.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
    throw 'The recorded Uncrashed executable is not a safe regular file.'
}

$modsDirectory = Join-Path $binaryDirectory 'Mods'
$moduleDirectory = Join-Path $modsDirectory 'FPVChaseAndTagTelemetry'
$scriptsDirectory = Join-Path $moduleDirectory 'Scripts'
$protocolProperty = $manifest.telemetry.PSObject.Properties['protocol']
$telemetryProtocol = if ($null -ne $protocolProperty) {
    if ($protocolProperty.Value -isnot [int] -and $protocolProperty.Value -isnot [long]) {
        throw 'Install manifest telemetry protocol must be a JSON integer.'
    }
    [int] $protocolProperty.Value
}
elseif ([System.IO.Path]::GetFileName([string] $manifest.telemetry.outputPath) -eq 'uncrashed-v1.bin') {
    # Manifests created before protocol v2 did not require an explicit protocol
    # property. The exact allowlisted v1 leaf is the only safe inference.
    1
}
else {
    throw 'Install manifest does not identify its telemetry protocol.'
}
if ($telemetryProtocol -notin @(1, 2)) {
    throw 'Install manifest contains an unsupported telemetry protocol.'
}
$expectedTelemetrySize = if ($telemetryProtocol -eq 1) { 256 } else { 1024 }
$fileSizeProperty = $manifest.telemetry.PSObject.Properties['fileSize']
if ($null -eq $fileSizeProperty) {
    if ($telemetryProtocol -ne 1) {
        throw 'Install manifest does not identify the telemetry file size.'
    }
}
elseif (($fileSizeProperty.Value -isnot [int] -and $fileSizeProperty.Value -isnot [long]) -or
    [long] $fileSizeProperty.Value -ne $expectedTelemetrySize) {
    throw 'Install manifest telemetry file size is incoherent with its protocol.'
}
$expectedTelemetryFile = Join-Path $scriptsDirectory $(if ($telemetryProtocol -eq 1) {
    'uncrashed-v1.bin'
}
else {
    'uncrashed-v2.bin'
})
$expectedModuleFile = Join-Path $scriptsDirectory 'main.lua'
$expectedModsFile = Join-Path $modsDirectory 'mods.txt'
$expectedBackupFile = Join-Path $manifestDirectory 'mods.txt.before-install.bin'

$allowedCreatedFiles = [System.Collections.Generic.Dictionary[string, string]]::new(
    [System.StringComparer]::OrdinalIgnoreCase)
$allowedCreatedFiles.Add((Join-Path $binaryDirectory 'dwmapi.dll'), 'UE4SS dwmapi.dll')
$allowedCreatedFiles.Add((Join-Path $binaryDirectory 'UE4SS.dll'), 'UE4SS UE4SS.dll')
$allowedCreatedFiles.Add((Join-Path $binaryDirectory 'UE4SS-settings.ini'), 'UE4SS UE4SS-settings.ini')
$allowedCreatedFiles.Add($expectedModuleFile, 'FPV Chase & Tag telemetry module')
$allowedCreatedFiles.Add($expectedModsFile, 'UE4SS mod registry')

$createdFiles = @($manifest.createdFiles)
$modifiedFiles = @($manifest.modifiedFiles)
$createdDirectories = @($manifest.createdDirectories)
if ($createdFiles.Count -lt 1 -or $createdFiles.Count -gt $allowedCreatedFiles.Count -or
    $modifiedFiles.Count -gt 1 -or $createdDirectories.Count -gt 4) {
    throw 'Install manifest contains an impossible number of owned records.'
}

$seenCreatedFiles = [System.Collections.Generic.HashSet[string]]::new(
    [System.StringComparer]::OrdinalIgnoreCase)
foreach ($file in $createdFiles) {
    foreach ($property in @('path', 'role', 'sha256')) {
        Assert-Property -Object $file -Name $property
    }
    $path = Get-CanonicalAbsolutePath -Path ([string] $file.path) -Role 'created file'
    if (-not $allowedCreatedFiles.ContainsKey($path) -or
        $allowedCreatedFiles[$path] -ne [string] $file.role -or
        -not $seenCreatedFiles.Add($path)) {
        throw 'Install manifest contains an unexpected, duplicated, or incoherent created file.'
    }
    Assert-Sha256Text -Value ([string] $file.sha256) -Role 'created file'
    Assert-SafePathTree -Root $binaryDirectory -Path $path -Role 'created file'
    if (Test-Path -LiteralPath $path -PathType Leaf) {
        $item = Get-Item -LiteralPath $path -Force
        if ($item.Length -gt 256MB -or ($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw 'An owned created file is oversized or unsafe.'
        }
    }
}

if (-not $seenCreatedFiles.Contains($expectedModuleFile)) {
    throw 'Install manifest does not own the FPV Chase & Tag telemetry module.'
}
$ownedCoreCount = @('dwmapi.dll', 'UE4SS.dll', 'UE4SS-settings.ini').Where({
    $seenCreatedFiles.Contains((Join-Path $binaryDirectory $_))
}).Count
if ($ownedCoreCount -notin @(0, 3)) {
    throw 'Install manifest contains only part of the UE4SS core ownership set.'
}

$modsRegistryIsCreated = $seenCreatedFiles.Contains($expectedModsFile)
if ($modifiedFiles.Count -eq 1) {
    $change = $modifiedFiles[0]
    foreach ($property in @('path', 'role', 'beforeSha256', 'afterSha256', 'backupPath')) {
        Assert-Property -Object $change -Name $property
    }
    $changePath = Get-CanonicalAbsolutePath -Path ([string] $change.path) -Role 'modified file'
    $backupPath = Get-CanonicalAbsolutePath -Path ([string] $change.backupPath) -Role 'backup file'
    $uniqueBackup = (Test-SamePath -Left ([IO.Path]::GetDirectoryName($backupPath)) -Right $manifestDirectory) -and
        [IO.Path]::GetFileName($backupPath) -cmatch '^mods\.txt\.[a-f0-9]{32}\.bin\z'
    if (-not (Test-SamePath -Left $changePath -Right $expectedModsFile) -or
        (-not $uniqueBackup -and -not (Test-SamePath -Left $backupPath -Right $expectedBackupFile)) -or
        [string] $change.role -ne 'UE4SS mod registry' -or $modsRegistryIsCreated) {
        throw 'Install manifest contains an unexpected or incoherent modified file.'
    }
    Assert-Sha256Text -Value ([string] $change.beforeSha256) -Role 'modified-file before'
    Assert-Sha256Text -Value ([string] $change.afterSha256) -Role 'modified-file after'
    Assert-SafePathTree -Root $binaryDirectory -Path $changePath -Role 'modified file'
    Assert-SafePathTree -Root $manifestDirectory -Path $backupPath -Role 'backup file'
    foreach ($candidate in @($changePath, $backupPath)) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            $item = Get-Item -LiteralPath $candidate -Force
            if ($item.Length -gt 1MB -or ($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw 'The mod registry or its backup is oversized or unsafe.'
            }
        }
    }
}
elseif (-not $modsRegistryIsCreated) {
    throw 'Install manifest does not record ownership of the UE4SS mod registry change.'
}

$allowedDirectories = [System.Collections.Generic.HashSet[string]]::new(
    [System.StringComparer]::OrdinalIgnoreCase)
$null = $allowedDirectories.Add([System.IO.Path]::GetFullPath($modsDirectory))
$null = $allowedDirectories.Add([System.IO.Path]::GetFullPath($moduleDirectory))
$null = $allowedDirectories.Add([System.IO.Path]::GetFullPath($scriptsDirectory))
$null = $allowedDirectories.Add([System.IO.Path]::GetFullPath($manifestDirectory))
$seenDirectories = [System.Collections.Generic.HashSet[string]]::new(
    [System.StringComparer]::OrdinalIgnoreCase)
foreach ($directory in $createdDirectories) {
    $path = Get-CanonicalAbsolutePath -Path ([string] $directory) -Role 'created directory'
    if (-not $allowedDirectories.Contains($path) -or -not $seenDirectories.Add($path)) {
        throw 'Install manifest contains an unexpected or duplicated created directory.'
    }
    $root = if (Test-SamePath -Left $path -Right $manifestDirectory) { $manifestDirectory } else { $binaryDirectory }
    Assert-SafePathTree -Root $root -Path $path -Role 'created directory'
}

$telemetryFile = Get-CanonicalAbsolutePath -Path ([string] $manifest.telemetry.outputPath) -Role 'telemetry output'
if (-not (Test-SamePath -Left $telemetryFile -Right $expectedTelemetryFile) -or
    $manifest.telemetry.ownedMutableFile -isnot [bool]) {
    throw 'Install manifest contains an unexpected telemetry output record.'
}
Assert-SafePathTree -Root $binaryDirectory -Path $telemetryFile -Role 'telemetry output'

# Check all known locks and the backup before the first mutation. Keep the
# checks at the point of use too, as another process may change a file.
Assert-RemovalFileAvailable -Path $resolvedManifest
foreach ($file in $createdFiles) {
    if (Test-Path -LiteralPath $file.path -PathType Leaf) {
        Assert-RemovalFileAvailable -Path $file.path
    }
}
foreach ($change in $modifiedFiles) {
    if (Test-Path -LiteralPath $change.path -PathType Leaf) {
        Assert-RemovalFileAvailable -Path $change.path -Access ReadWrite
        if ((Get-Sha256 -Path $change.path) -eq $change.afterSha256 -and
            (Test-Path -LiteralPath $change.backupPath -PathType Leaf)) {
            Assert-RemovalFileAvailable -Path $change.backupPath
            if ((Get-Sha256 -Path $change.backupPath) -ne $change.beforeSha256) {
                throw 'Recorded backup integrity check failed.'
            }
        }
    }
}

$preserved = [System.Collections.Generic.List[string]]::new()
$telemetryIsOwned = $manifest.telemetry.ownedMutableFile -eq $true

if ($telemetryIsOwned) {
    $telemetryDirectory = [System.IO.Path]::GetDirectoryName($telemetryFile)
    # An in-place update can own the exact mutable IPC file while reusing the
    # module's pre-existing Scripts directory, so createdDirectories is empty.
    # The exact allowlisted output path was already proven above; retain an
    # explicit parent check without requiring ownership of that directory.
    if (-not (Test-SamePath -Left $telemetryDirectory -Right $scriptsDirectory)) {
        throw 'The mutable telemetry file is outside the telemetry scripts directory.'
    }

    if (Test-Path -LiteralPath $telemetryFile -PathType Leaf) {
        $item = Get-Item -LiteralPath $telemetryFile -Force
        $expectedLength = $expectedTelemetrySize
        if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0 -or
            $item.Length -ne $expectedLength) {
            $preserved.Add('The changed telemetry file was preserved.')
        }
        else {
            # The mutable IPC file is hostile input. Its metadata must match the
            # fixed protocol size before allocating or reading any payload bytes.
            $bytes = [byte[]]::new($expectedLength)
            $bytesRead = 0
            $streamLengthIsValid = $false
            $stream = [System.IO.FileStream]::new(
                $telemetryFile,
                [System.IO.FileMode]::Open,
                [System.IO.FileAccess]::Read,
                [System.IO.FileShare]::ReadWrite)
            try {
                if ($stream.Length -eq $expectedLength) {
                    while ($bytesRead -lt $expectedLength) {
                        $read = $stream.Read($bytes, $bytesRead, $expectedLength - $bytesRead)
                        if ($read -le 0) {
                            break
                        }
                        $bytesRead += $read
                    }
                    $streamLengthIsValid = $stream.Length -eq $expectedLength
                }
            }
            finally {
                $stream.Dispose()
            }

            $allBytesRead = $bytesRead -eq $expectedLength -and $streamLengthIsValid
            $allZero = $allBytesRead -and
                -not ($bytes | Where-Object { $_ -ne 0 } | Select-Object -First 1)
            $frameSize = if ($telemetryProtocol -eq 1) { 128 } else { 512 }
            $magicVersion = if ($telemetryProtocol -eq 1) { 0x31 } else { 0x32 }
            $hasFrameMagic = $allBytesRead -and
                (($bytes[0] -eq 0x46 -and $bytes[1] -eq 0x43 -and $bytes[2] -eq 0x54 -and $bytes[3] -eq $magicVersion) -or
                 ($bytes[$frameSize] -eq 0x46 -and $bytes[$frameSize + 1] -eq 0x43 -and
                  $bytes[$frameSize + 2] -eq 0x54 -and $bytes[$frameSize + 3] -eq $magicVersion))
            if ($allZero -or $hasFrameMagic) {
                Remove-Item -LiteralPath $telemetryFile -Force
            }
            else {
                $preserved.Add('The changed telemetry file was preserved.')
            }
        }
    }
}

foreach ($change in $modifiedFiles) {
    if (-not (Test-Path -LiteralPath $change.path -PathType Leaf)) {
        continue
    }

    $currentHash = Get-Sha256 -Path $change.path
    if ($currentHash -eq $change.afterSha256 -and (Test-Path -LiteralPath $change.backupPath -PathType Leaf)) {
        $backupHash = Get-Sha256 -Path $change.backupPath
        if ($backupHash -ne $change.beforeSha256) {
            throw 'Recorded backup integrity check failed.'
        }
        [System.IO.File]::WriteAllBytes($change.path, [System.IO.File]::ReadAllBytes($change.backupPath))
    }
    else {
        $content = [System.IO.File]::ReadAllText($change.path)
        $updated = [regex]::Replace($content, $modEntryPattern, '')
        if ($updated -ne $content) {
            [System.IO.File]::WriteAllText($change.path, $updated, $utf8)
        }
        $preserved.Add('The mod registry changed after installation. Other entries were preserved.')
    }
}

foreach ($file in $createdFiles | Sort-Object { $_.path.Length } -Descending) {
    if (-not (Test-Path -LiteralPath $file.path -PathType Leaf)) {
        continue
    }

    $currentHash = Get-Sha256 -Path $file.path
    if ($currentHash -eq $file.sha256) {
        Remove-Item -LiteralPath $file.path -Force
        continue
    }

    if ([System.IO.Path]::GetFileName($file.path) -eq 'mods.txt') {
        $content = [System.IO.File]::ReadAllText($file.path)
        $updated = [regex]::Replace($content, $modEntryPattern, '')
        if ([string]::IsNullOrWhiteSpace($updated)) {
            Remove-Item -LiteralPath $file.path -Force
        }
        elseif ($updated -ne $content) {
            [System.IO.File]::WriteAllText($file.path, $updated, $utf8)
        }
        $preserved.Add('The mod registry changed after installation. Other entries were preserved.')
    }
    else {
        $preserved.Add('A file changed after installation and was preserved.')
    }
}

foreach ($directory in $createdDirectories | Sort-Object Length -Descending) {
    if ((Test-Path -LiteralPath $directory -PathType Container) -and @(Get-ChildItem -LiteralPath $directory -Force).Count -eq 0) {
        Remove-Item -LiteralPath $directory
    }
}

$archiveDirectory = $manifestDirectory
$archiveStem = 'install-manifest.uninstalled.' + [DateTimeOffset]::UtcNow.ToString('yyyyMMddTHHmmssfffZ')
$archivedManifest = Join-Path $archiveDirectory ($archiveStem + '.json')
$archiveSuffix = 1
while (Test-Path -LiteralPath $archivedManifest) {
    $archivedManifest = Join-Path $archiveDirectory ($archiveStem + '.' + $archiveSuffix + '.json')
    $archiveSuffix++
}
[System.IO.File]::Move($resolvedManifest, $archivedManifest)

Write-Host 'FPV Chase & Tag telemetry was removed. Files belonging to other mods were not deleted.'
Write-Host 'The install manifest was archived.'
foreach ($message in $preserved) {
    Write-Warning $message
}
