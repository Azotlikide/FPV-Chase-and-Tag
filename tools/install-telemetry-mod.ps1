[CmdletBinding()]
param(
    [string] $GameBinaryDirectory = 'C:\Program Files (x86)\Steam\steamapps\common\Uncrashed FPV Drone Sim\Uncrashed\Binaries\Win64',
    [string] $Ue4ssArchive = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts\downloads\UE4SS_v3.0.1.zip'),
    [string] $InstallStateRoot = (Join-Path $env:LOCALAPPDATA 'FPVChaseAndTag\Install'),
    [switch] $ConsentToModifyGame
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$expectedArchiveSha256 = '4B47D4BCEDDD2F561A4E395BFA00924CCFC945AF576A2D0C613E6537846C57EC'
$expectedGameSha256 = '7ADECB40BA7D89829B5B280343C8BE0BBD27C29F6C6249EEE39975D14060A38C'
$expectedGameBuildId = '26145167'
$projectRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$moduleSource = Join-Path $projectRoot 'mods\FPVChaseAndTagTelemetry\scripts\main.lua'
$manifestDirectory = [System.IO.Path]::GetFullPath($InstallStateRoot)
$manifestPath = Join-Path $manifestDirectory 'install-manifest.json'
$telemetryFileSize = 1024
$modLine = 'FPVChaseAndTagTelemetry : 1'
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

function Assert-DirectoryIsNotReparsePoint {
    param([Parameter(Mandatory)] [string] $Path)

    $item = Get-Item -LiteralPath $Path -Force
    if (-not $item.PSIsContainer) {
        throw 'Expected a directory.'
    }
    if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw 'Refusing a reparse-point directory.'
    }
}

function Assert-GameIsClosed {
    $running = @(Get-Process -ErrorAction SilentlyContinue | Where-Object {
        $_.ProcessName -match '^(Uncrashed|Uncrashed-Win64-Shipping|UE4SS)$'
    })
    if ($running.Count -gt 0) {
        throw "Uncrashed or UE4SS is running (PID $($running.Id -join ', ')). Close the game before installation."
    }
}

function Add-CreatedDirectory {
    param([Parameter(Mandatory)] [string] $Path)

    if (Test-Path -LiteralPath $Path) {
        Assert-DirectoryIsNotReparsePoint -Path $Path
        return
    }

    [System.IO.Directory]::CreateDirectory($Path) | Out-Null
    $script:createdDirectories.Add([System.IO.Path]::GetFullPath($Path))
}

function Add-CreatedFileRecord {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [string] $Role
    )

    $script:createdFiles.Add([ordered]@{
        path = [System.IO.Path]::GetFullPath($Path)
        role = $Role
        sha256 = Get-Sha256 -Path $Path
    })
}

function Write-AtomicUtf8 {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [string] $Content
    )

    $operationId = [guid]::NewGuid().ToString('N')
    $temporary = "$Path.$operationId.tmp"
    $replacementBackup = "$Path.$operationId.replace.bak"
    try {
        [System.IO.File]::WriteAllText($temporary, $Content, $utf8)
        if (Test-Path -LiteralPath $Path -PathType Leaf) {
            [System.IO.File]::Replace($temporary, $Path, $replacementBackup)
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

function Initialize-TelemetryFile {
    param([Parameter(Mandatory)] [string] $Path)

    if (Test-Path -LiteralPath $Path) {
        $item = Get-Item -LiteralPath $Path -Force
        if (-not ($item -is [System.IO.FileInfo]) -or
            ($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw 'Refusing a non-regular telemetry file.'
        }
        if ($item.Length -ne $script:telemetryFileSize) {
            throw "Telemetry file has an unexpected size. Expected $($script:telemetryFileSize), observed $($item.Length)."
        }
        return $false
    }

    $stream = [System.IO.File]::Open($Path, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::Write, [System.IO.FileShare]::ReadWrite)
    try {
        $stream.SetLength($script:telemetryFileSize)
        $stream.Flush($true)
    }
    finally {
        $stream.Dispose()
    }
    return $true
}

function Test-ExistingInstallIsHealthy {
    param([Parameter(Mandatory)] $Manifest)

    if ($Manifest.schemaVersion -ne 1 -or $Manifest.application -ne 'FPV Chase & Tag' -or
        [System.IO.Path]::GetFullPath($Manifest.game.binaryDirectory) -ne $script:binaryDirectory) {
        return $false
    }

    $allowed = @('dwmapi.dll', 'UE4SS.dll', 'UE4SS-settings.ini', 'Mods\mods.txt',
        'Mods\FPVChaseAndTagTelemetry\Scripts\main.lua') | ForEach-Object { Join-Path $script:binaryDirectory $_ }
    if (@($Manifest.createdFiles).Count -gt $allowed.Count) { return $false }
    foreach ($component in @('Mods', 'Mods\FPVChaseAndTagTelemetry', 'Mods\FPVChaseAndTagTelemetry\Scripts')) {
        Assert-DirectoryIsNotReparsePoint -Path (Join-Path $script:binaryDirectory $component)
    }
    foreach ($file in @($Manifest.createdFiles)) {
        if ($file.path -notin $allowed -or -not (Test-Path -LiteralPath $file.path -PathType Leaf)) {
            return $false
        }
        $info = Get-Item -LiteralPath $file.path -Force
        if ($info.Length -gt 256MB -or ($info.Attributes -band [IO.FileAttributes]::ReparsePoint)) { return $false }
        if ((Get-Sha256 -Path $file.path) -ne $file.sha256) {
            return $false
        }
    }

    $moduleRecord = @($Manifest.createdFiles | Where-Object { $_.role -eq 'FPV Chase & Tag telemetry module' })
    if ($moduleRecord.Count -ne 1 -or $moduleRecord[0].path -ne (Join-Path $script:telemetryDirectory 'main.lua') -or
        $moduleRecord[0].sha256 -ne (Get-Sha256 -Path $script:moduleSource)) {
        return $false
    }

    $modsFile = Join-Path $script:binaryDirectory 'Mods\mods.txt'
    return (Test-Path -LiteralPath $modsFile -PathType Leaf) -and
        ((Get-Item -LiteralPath $modsFile -Force).Length -le 1MB) -and
        -not ((Get-Item -LiteralPath $modsFile -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -and
        ((Get-Content -LiteralPath $modsFile -Raw -Encoding UTF8) -match '(?m)^FPVChaseAndTagTelemetry\s*:\s*1\s*$')
}

Assert-GameIsClosed

$binaryDirectory = [System.IO.Path]::GetFullPath($GameBinaryDirectory)
if (-not (Test-Path -LiteralPath $binaryDirectory -PathType Container)) {
    throw 'Uncrashed binary directory not found.'
}
if ([System.IO.Path]::GetFileName($binaryDirectory) -ne 'Win64') {
    throw "The target must be Uncrashed's Win64 directory."
}
Assert-DirectoryIsNotReparsePoint -Path $binaryDirectory
$telemetryDirectory = Join-Path $binaryDirectory 'Mods\FPVChaseAndTagTelemetry\Scripts'
$telemetryFile = Join-Path $telemetryDirectory 'uncrashed-v2.bin'

$shippingExecutable = Join-Path $binaryDirectory 'Uncrashed-Win64-Shipping.exe'
if (-not (Test-Path -LiteralPath $shippingExecutable -PathType Leaf)) {
    throw 'Shipping executable not found.'
}
$gameSha256 = Get-Sha256 -Path $shippingExecutable
if ($gameSha256 -ne $expectedGameSha256) {
    throw "Unknown Uncrashed build. Expected executable SHA-256 $expectedGameSha256, observed $gameSha256. Compatibility must be reviewed before loading a module."
}
if (Test-Path -LiteralPath (Join-Path $binaryDirectory 'xinput1_3.dll')) {
    throw 'An xinput1_3.dll proxy is present. UE4SS 3.0.1 release notes identify the old proxy as a crash risk; remove or migrate it deliberately before installation.'
}

if (-not (Test-Path -LiteralPath $moduleSource -PathType Leaf)) {
    throw 'Telemetry module source not found.'
}
$archivePath = if ([System.IO.Path]::IsPathRooted($Ue4ssArchive)) {
    [System.IO.Path]::GetFullPath($Ue4ssArchive)
}
else {
    [System.IO.Path]::GetFullPath((Join-Path $projectRoot $Ue4ssArchive))
}
if (-not (Test-Path -LiteralPath $archivePath -PathType Leaf)) {
    throw 'Pinned UE4SS archive not found.'
}
$archiveSha256 = Get-Sha256 -Path $archivePath
if ($archiveSha256 -ne $expectedArchiveSha256) {
    throw "UE4SS archive integrity check failed. Expected $expectedArchiveSha256, observed $archiveSha256."
}

if (Test-Path -LiteralPath $manifestDirectory) {
    Assert-DirectoryIsNotReparsePoint -Path $manifestDirectory
}
if (Test-Path -LiteralPath $manifestPath) {
    $info = Get-Item -LiteralPath $manifestPath -Force
    if ($info.PSIsContainer -or $info.Length -le 0 -or $info.Length -gt 1MB -or
        ($info.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'The active manifest is not a bounded regular file.'
    }
    $existingManifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if (Test-ExistingInstallIsHealthy -Manifest $existingManifest) {
        $recordedTelemetryFile = [System.IO.Path]::GetFullPath($existingManifest.telemetry.outputPath)
        if ($recordedTelemetryFile -ne $telemetryFile) {
            throw 'The existing manifest targets a different telemetry path.'
        }
        Assert-DirectoryIsNotReparsePoint -Path $telemetryDirectory
        $null = Initialize-TelemetryFile -Path $telemetryFile
        Write-Host 'FPV Chase & Tag telemetry is already installed and its recorded files are intact.'
        exit 0
    }
    throw 'The installation differs from its manifest. Inspect or uninstall it before reinstalling.'
}

$coreNames = @('dwmapi.dll', 'UE4SS.dll', 'UE4SS-settings.ini')
$existingCore = @($coreNames | Where-Object { Test-Path -LiteralPath (Join-Path $binaryDirectory $_) })
if ($existingCore.Count -gt 0 -and $existingCore.Count -ne $coreNames.Count) {
    throw "A partial UE4SS installation was detected ($($existingCore -join ', ')). Refusing to overwrite or complete an installation not owned by this project."
}

$createdFiles = [System.Collections.Generic.List[object]]::new()
$createdDirectories = [System.Collections.Generic.List[string]]::new()
$modifiedFiles = [System.Collections.Generic.List[object]]::new()
$preexistingCore = [System.Collections.Generic.List[object]]::new()
$modsFileBackup = $null
$createdBackupHash = $null
$modsFileRollbackBytes = $null
$telemetryFileCreated = $false
$adoptedExistingModule = $false
$targetModule = $null

try {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::OpenRead($archivePath)
    try {
        if ($existingCore.Count -eq 0) {
            foreach ($name in $coreNames) {
                $entry = $zip.GetEntry($name)
                if (-not $entry -or $entry.FullName -ne $name) {
                    throw "Pinned UE4SS archive is missing the exact entry: $name"
                }

                $destination = Join-Path $binaryDirectory $name
                if (Test-Path -LiteralPath $destination) {
                    throw 'Refusing to overwrite an existing file.'
                }
                $input = $entry.Open()
                $output = [System.IO.File]::Open($destination, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
                try {
                    $input.CopyTo($output)
                }
                finally {
                    $output.Dispose()
                    $input.Dispose()
                }
                Add-CreatedFileRecord -Path $destination -Role "UE4SS $name"
            }
        }
        else {
            foreach ($name in $coreNames) {
                $path = Join-Path $binaryDirectory $name
                $preexistingCore.Add([ordered]@{ path = $path; sha256 = Get-Sha256 -Path $path })
            }
        }
    }
    finally {
        $zip.Dispose()
    }

    $modsDirectory = Join-Path $binaryDirectory 'Mods'
    $moduleDirectory = Join-Path $modsDirectory 'FPVChaseAndTagTelemetry'
    $scriptsDirectory = Join-Path $moduleDirectory 'Scripts'
    Add-CreatedDirectory -Path $modsDirectory
    Add-CreatedDirectory -Path $moduleDirectory
    Add-CreatedDirectory -Path $scriptsDirectory

    $targetModule = Join-Path $scriptsDirectory 'main.lua'
    if (Test-Path -LiteralPath $targetModule) {
        $targetModuleItem = Get-Item -LiteralPath $targetModule -Force
        if (-not ($targetModuleItem -is [System.IO.FileInfo]) -or
            ($targetModuleItem.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0 -or
            (Get-Sha256 -Path $targetModule) -ne (Get-Sha256 -Path $moduleSource)) {
            throw "A different or unsafe telemetry module exists without this installer's manifest. Refusing to overwrite it."
        }
        $adoptedExistingModule = $true
    }
    else {
        [System.IO.File]::Copy($moduleSource, $targetModule, $false)
    }
    Add-CreatedFileRecord -Path $targetModule -Role 'FPV Chase & Tag telemetry module'

    $modsFile = Join-Path $modsDirectory 'mods.txt'
    if (Test-Path -LiteralPath $modsFile -PathType Leaf) {
        $registry = Get-Item -LiteralPath $modsFile -Force
        if ($registry.Length -gt 1MB -or ($registry.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'The mod registry is oversized or redirected.'
        }
        $originalBytes = [System.IO.File]::ReadAllBytes($modsFile)
        $content = [System.IO.File]::ReadAllText($modsFile)
        $backupBytes = $originalBytes
        if ($content -notmatch '(?m)^FPVChaseAndTagTelemetry\s*:') {
            $separator = if ($content.Length -eq 0 -or $content.EndsWith("`n")) { '' } else { [Environment]::NewLine }
            Write-AtomicUtf8 -Path $modsFile -Content ($content + $separator + $modLine + [Environment]::NewLine)
            # A failed replacement leaves the locked original untouched. Do
            # not attempt to rewrite it and interrupt cleanup of owned files.
            $modsFileRollbackBytes = $originalBytes
        }
        elseif ($content -notmatch '(?m)^FPVChaseAndTagTelemetry\s*:\s*1\s*$') {
            throw 'An existing FPVChaseAndTagTelemetry entry is present but is not enabled. Refusing to change an unowned configuration.'
        }
        elseif (-not $adoptedExistingModule) {
            throw 'An enabled FPVChaseAndTagTelemetry entry exists without its module or manifest. Refusing to adopt an incoherent installation.'
        }
        else {
            $contentWithoutOwnedEntry = [regex]::Replace(
                $content,
                '(?m)^FPVChaseAndTagTelemetry[ \t]*:[ \t]*1[ \t]*(?:\r?\n|\z)',
                '')
            $backupBytes = $utf8.GetBytes($contentWithoutOwnedEntry)
        }

        Add-CreatedDirectory -Path $manifestDirectory
        $modsFileBackup = Join-Path $manifestDirectory 'mods.txt.before-install.bin'
        if (Test-Path -LiteralPath $modsFileBackup) {
            # A previous installation or another program may already own
            # the legacy name. Keep it with its original manifest.
            $modsFileBackup = Join-Path $manifestDirectory ('mods.txt.' + [guid]::NewGuid().ToString('N') + '.bin')
        }
        $backupStream = [IO.File]::Open($modsFileBackup, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try {
            $backupStream.Write($backupBytes, 0, $backupBytes.Length)
            $backupStream.Flush($true)
        }
        finally { $backupStream.Dispose() }
        $createdBackupHash = Get-Sha256 -Path $modsFileBackup
        $modifiedFiles.Add([ordered]@{
            path = $modsFile
            role = 'UE4SS mod registry'
            beforeSha256 = $createdBackupHash
            afterSha256 = Get-Sha256 -Path $modsFile
            backupPath = $modsFileBackup
        })
    }
    else {
        Write-AtomicUtf8 -Path $modsFile -Content ($modLine + [Environment]::NewLine)
        Add-CreatedFileRecord -Path $modsFile -Role 'UE4SS mod registry'
    }

    $telemetryFileCreated = Initialize-TelemetryFile -Path $telemetryFile
    Add-CreatedDirectory -Path $manifestDirectory

    $manifest = [ordered]@{
        schemaVersion = 1
        application = 'FPV Chase & Tag'
        installerVersion = '0.8.10'
        installedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
        mode = 'consensual companion match using the approved validation boundary'
        game = [ordered]@{
            appId = '1682970'
            buildId = $expectedGameBuildId
            binaryDirectory = $binaryDirectory
            executableSha256 = $gameSha256
        }
        ue4ss = [ordered]@{
            version = '3.0.1'
            source = 'https://github.com/UE4SS-RE/RE-UE4SS/releases/download/v3.0.1/UE4SS_v3.0.1.zip'
            archiveSha256 = $archiveSha256
            authenticode = 'NotSigned'
            installedByThisProject = ($existingCore.Count -eq 0)
            preexistingCoreFiles = @($preexistingCore)
        }
        telemetry = [ordered]@{
            protocol = 2
            outputPath = $telemetryFile
            fileSize = $telemetryFileSize
            ownedMutableFile = $telemetryFileCreated
            location = 'module-private-runtime-file'
            networkAccess = $false
            controlsDrone = $false
        }
        createdFiles = @($createdFiles)
        modifiedFiles = @($modifiedFiles)
        createdDirectories = @($createdDirectories)
    }

    Write-AtomicUtf8 -Path $manifestPath -Content (($manifest | ConvertTo-Json -Depth 10) + [Environment]::NewLine)
    Write-Host 'FPV Chase & Tag telemetry installed for the audited Uncrashed build.'
}
catch {
    if ($null -ne $modsFileRollbackBytes) {
        [System.IO.File]::WriteAllBytes((Join-Path $binaryDirectory 'Mods\mods.txt'), $modsFileRollbackBytes)
    }
    if ($createdBackupHash -and (Test-Path -LiteralPath $modsFileBackup -PathType Leaf) -and
        (Get-Sha256 -Path $modsFileBackup) -eq $createdBackupHash) {
        Remove-Item -LiteralPath $modsFileBackup -Force
    }
    foreach ($file in @($createdFiles) | Sort-Object { $_.path.Length } -Descending) {
        if ($adoptedExistingModule -and $targetModule -and
            [string]::Equals($file.path, $targetModule, [System.StringComparison]::OrdinalIgnoreCase)) {
            continue
        }
        if ((Test-Path -LiteralPath $file.path -PathType Leaf) -and (Get-Sha256 -Path $file.path) -eq $file.sha256) {
            Remove-Item -LiteralPath $file.path -Force
        }
    }
    if ($telemetryFileCreated -and (Test-Path -LiteralPath $telemetryFile -PathType Leaf)) {
        $item = Get-Item -LiteralPath $telemetryFile -Force
        if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -eq 0 -and $item.Length -eq $telemetryFileSize) {
            Remove-Item -LiteralPath $telemetryFile -Force
        }
    }
    foreach ($directory in @($createdDirectories) | Sort-Object Length -Descending) {
        if ((Test-Path -LiteralPath $directory -PathType Container) -and @(Get-ChildItem -LiteralPath $directory -Force).Count -eq 0) {
            Remove-Item -LiteralPath $directory
        }
    }
    throw
}
