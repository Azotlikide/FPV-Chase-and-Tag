[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$installScript = Join-Path $projectRoot 'tools\install-telemetry-mod.ps1'
$uninstallScript = Join-Path $projectRoot 'tools\uninstall-telemetry-mod.ps1'
$archivePath = Join-Path $projectRoot 'artifacts\downloads\UE4SS_v3.0.1.zip'
$realExecutable = 'C:\Program Files (x86)\Steam\steamapps\common\Uncrashed FPV Drone Sim\Uncrashed\Binaries\Win64\Uncrashed-Win64-Shipping.exe'
$fixtureRoot = Join-Path $projectRoot ('artifacts\tests\installer Été 東京-' + [guid]::NewGuid().ToString('N'))
$binaryRoot = Join-Path $fixtureRoot 'Uncrashed\Binaries\Win64'
$stateRoot = Join-Path $fixtureRoot 'state'
$manifestPath = Join-Path $stateRoot 'install-manifest.json'
$managerSourcePath = Join-Path $projectRoot 'src\FPVChaseAndTag.Installation\TelemetryInstallationManager.cs'
$moduleSourcePath = Join-Path $projectRoot 'mods\FPVChaseAndTagTelemetry\scripts\main.lua'

function Assert-True {
    param([bool] $Condition, [string] $Message)
    if (-not $Condition) {
        throw $Message
    }
}

$managerSource = Get-Content -LiteralPath $managerSourcePath -Raw
$installSource = Get-Content -LiteralPath $installScript -Raw
$uninstallSource = Get-Content -LiteralPath $uninstallScript -Raw
$moduleInfo = Get-Item -LiteralPath $moduleSourcePath
$moduleHash = (Get-FileHash -LiteralPath $moduleSourcePath -Algorithm SHA256).Hash
Assert-True ($managerSource.Contains('public const string CurrentInstallerVersion = "0.8.10";', [StringComparison]::Ordinal)) `
    'The installation manager does not identify telemetry component 0.8.10 as current.'
Assert-True ($managerSource -match '(?s)private const string ApprovedTelemetryModuleSha256\s*=\s*"C025B47BBA7ECB7BCA652FCF84223474734AF330C03D0ABB22D1BC36A058E889";') `
    'The installation manager does not approve the exact telemetry 0.8.10 module hash.'
Assert-True ($managerSource -match [regex]::Escape('["EA2E9DE8E3FB8263AAC12AE68F19645ADD567ACA1968DE5D084963B0F2382270"] = "0.8.6"')) `
    'The installation manager does not retain the released telemetry 0.8.6 payload.'
Assert-True ($managerSource -match [regex]::Escape('["2AF0BB5F5083B23372A97F433EE7B2138B3673738A6906C518D17FD72290D6BE"] = "0.8.7"')) `
    'The installation manager does not retain the exact telemetry 0.8.7 candidate payload.'
Assert-True ($managerSource -match [regex]::Escape('["CA84D8847E45181DAB61A401E66E59149218E243A3B92910616177615A235343"] = "0.8.8"')) `
    'The installation manager does not retain the released telemetry 0.8.8 payload.'
Assert-True ($managerSource -match [regex]::Escape('["5B36983F22019E3EB5B232D14B163268F56488369EEB8C6ADF2AB3571E48D4C7"] = "0.8.9"')) `
    'The installation manager does not retain the exact telemetry 0.8.9 payload.'
Assert-True ($managerSource.Contains(
    'new("mods/FPVChaseAndTagTelemetry/scripts/main.lua", 24_426, "C025B47BBA7ECB7BCA652FCF84223474734AF330C03D0ABB22D1BC36A058E889");',
    [StringComparison]::Ordinal)) `
    'The installation manager payload descriptor does not bind telemetry 0.8.10 to its exact bytes.'
Assert-True ($moduleInfo.Length -eq 24426 -and
    $moduleHash -eq 'C025B47BBA7ECB7BCA652FCF84223474734AF330C03D0ABB22D1BC36A058E889') `
    'The telemetry 0.8.10 source bytes do not match the approved payload contract.'
Assert-True ($installSource -match "installerVersion = '0\.8\.10'") `
    'The manifest-writing script does not record telemetry component 0.8.10.'
Assert-True ($uninstallSource -notmatch '\[System\.IO\.File\]::ReadAllBytes\(\$telemetryFile\)') `
    'The uninstaller reads the mutable telemetry IPC file without a fixed-size bound.'

function Assert-UninstallRejected {
    param(
        [Parameter(Mandatory)] [string] $Manifest,
        [Parameter(Mandatory)] [string] $Message
    )

    $rejected = $false
    try {
        & $uninstallScript -ManifestPath $Manifest -ConsentToModifyGame
    }
    catch {
        $rejected = $true
    }
    Assert-True $rejected $Message
}

function Write-JsonFile {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] $Value
    )

    [System.IO.File]::WriteAllText(
        $Path,
        (($Value | ConvertTo-Json -Depth 12) + [Environment]::NewLine),
        [System.Text.UTF8Encoding]::new($false))
}

function Invoke-WindowsPowerShellUninstallCompatibilityTest {
    $legacyPowerShell = Get-Command 'powershell.exe' -ErrorAction Stop
    $compatibilityRoot = Join-Path $projectRoot ('artifacts\tests\ps51 Été 東京-' + [guid]::NewGuid().ToString('N'))
    $compatibilityBinaryRoot = Join-Path $compatibilityRoot 'Uncrashed\Binaries\Win64'
    $compatibilityModsRoot = Join-Path $compatibilityBinaryRoot 'Mods'
    $compatibilityModuleRoot = Join-Path $compatibilityModsRoot 'FPVChaseAndTagTelemetry'
    $compatibilityScriptsRoot = Join-Path $compatibilityModuleRoot 'Scripts'
    $compatibilityStateRoot = Join-Path $compatibilityRoot 'state'
    $compatibilityManifest = Join-Path $compatibilityStateRoot 'install-manifest.json'

    try {
        New-Item -ItemType Directory -Path $compatibilityScriptsRoot -Force | Out-Null
        New-Item -ItemType Directory -Path $compatibilityStateRoot -Force | Out-Null

        $shippingExecutable = Join-Path $compatibilityBinaryRoot 'Uncrashed-Win64-Shipping.exe'
        [System.IO.File]::WriteAllBytes($shippingExecutable, [byte[]] @(0x46, 0x50, 0x56, 0x43, 0x54))

        $moduleFile = Join-Path $compatibilityScriptsRoot 'main.lua'
        [System.IO.File]::WriteAllText($moduleFile, 'return {}', [System.Text.UTF8Encoding]::new($false))
        $modsFile = Join-Path $compatibilityModsRoot 'mods.txt'
        [System.IO.File]::WriteAllText(
            $modsFile,
            "FPVChaseAndTagTelemetry : 1$([Environment]::NewLine)",
            [System.Text.UTF8Encoding]::new($false))
        $telemetryFile = Join-Path $compatibilityScriptsRoot 'uncrashed-v1.bin'
        [System.IO.File]::WriteAllBytes($telemetryFile, [byte[]]::new(256))

        $manifest = [ordered] @{
            schemaVersion = 1
            application = 'FPV Chase & Tag'
            game = [ordered] @{
                binaryDirectory = $compatibilityBinaryRoot
                executableSha256 = ('0' * 64)
            }
            telemetry = [ordered] @{
                outputPath = $telemetryFile
                ownedMutableFile = $true
            }
            createdFiles = @(
                [ordered] @{
                    path = $moduleFile
                    role = 'FPV Chase & Tag telemetry module'
                    sha256 = (Get-FileHash -LiteralPath $moduleFile -Algorithm SHA256).Hash
                },
                [ordered] @{
                    path = $modsFile
                    role = 'UE4SS mod registry'
                    sha256 = (Get-FileHash -LiteralPath $modsFile -Algorithm SHA256).Hash
                }
            )
            modifiedFiles = @()
            createdDirectories = @(
                $compatibilityModsRoot,
                $compatibilityModuleRoot,
                $compatibilityScriptsRoot
            )
        }
        Write-JsonFile -Path $compatibilityManifest -Value $manifest

        $output = & $legacyPowerShell.Source `
            -NoLogo `
            -NoProfile `
            -NonInteractive `
            -ExecutionPolicy RemoteSigned `
            -File $uninstallScript `
            -ManifestPath $compatibilityManifest `
            -ConsentToModifyGame
        Assert-True ($LASTEXITCODE -eq 0) 'The telemetry uninstaller failed under Windows PowerShell 5.1.'
        Assert-True (-not (($output -join ' ') -match '[A-Za-z]:[\\/]')) 'Uninstall output disclosed a local path.'
        Assert-True (-not (Test-Path -LiteralPath $compatibilityManifest)) `
            'Windows PowerShell 5.1 left the active compatibility manifest in place.'
        Assert-True (-not (Test-Path -LiteralPath $moduleFile)) `
            'Windows PowerShell 5.1 left the owned compatibility module in place.'
        Assert-True (@(Get-ChildItem -LiteralPath $compatibilityStateRoot -Filter 'install-manifest.uninstalled.*.json').Count -eq 1) `
            'Windows PowerShell 5.1 did not archive the compatibility manifest.'
    }
    finally {
        $resolvedCompatibilityRoot = [System.IO.Path]::GetFullPath($compatibilityRoot)
        $allowedCompatibilityRoot = [System.IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\tests')).TrimEnd(
            [System.IO.Path]::DirectorySeparatorChar) + [System.IO.Path]::DirectorySeparatorChar
        if ($resolvedCompatibilityRoot.StartsWith($allowedCompatibilityRoot, [System.StringComparison]::OrdinalIgnoreCase) -and
            (Test-Path -LiteralPath $resolvedCompatibilityRoot)) {
            Remove-Item -LiteralPath $resolvedCompatibilityRoot -Recurse -Force
        }
    }
}

function Invoke-PreexistingDirectoryUpdateUninstallTest {
    param([switch] $OversizedTelemetry)

    $scenarioName = if ($OversizedTelemetry) { 'oversized-ipc' } else { 'expected-ipc' }
    $updateRoot = Join-Path $projectRoot (
        'artifacts\tests\updated-install-uninstall-' + $scenarioName + '-' + [guid]::NewGuid().ToString('N'))
    $updateBinaryRoot = Join-Path $updateRoot 'Uncrashed\Binaries\Win64'
    $updateModsRoot = Join-Path $updateBinaryRoot 'Mods'
    $updateModuleRoot = Join-Path $updateModsRoot 'FPVChaseAndTagTelemetry'
    $updateScriptsRoot = Join-Path $updateModuleRoot 'Scripts'
    $updateStateRoot = Join-Path $updateRoot 'state'
    $updateManifest = Join-Path $updateStateRoot 'install-manifest.json'

    try {
        # Model an in-place component update: all directories already existed,
        # so the new manifest owns the exact files but records no directories.
        New-Item -ItemType Directory -Path $updateScriptsRoot -Force | Out-Null
        New-Item -ItemType Directory -Path $updateStateRoot -Force | Out-Null

        $shippingExecutable = Join-Path $updateBinaryRoot 'Uncrashed-Win64-Shipping.exe'
        [System.IO.File]::WriteAllBytes($shippingExecutable, [byte[]] @(0x46, 0x50, 0x56, 0x43, 0x54))

        $moduleFile = Join-Path $updateScriptsRoot 'main.lua'
        [System.IO.File]::WriteAllText($moduleFile, 'return {}', [System.Text.UTF8Encoding]::new($false))
        $sentinelFile = Join-Path $updateScriptsRoot 'third-party.keep'
        [System.IO.File]::WriteAllText(
            $sentinelFile,
            'pre-existing third-party content',
            [System.Text.UTF8Encoding]::new($false))
        $sentinelHash = (Get-FileHash -LiteralPath $sentinelFile -Algorithm SHA256).Hash
        $telemetryFile = Join-Path $updateScriptsRoot 'uncrashed-v2.bin'
        if ($OversizedTelemetry) {
            $telemetryStream = [System.IO.FileStream]::new(
                $telemetryFile,
                [System.IO.FileMode]::CreateNew,
                [System.IO.FileAccess]::Write,
                [System.IO.FileShare]::None)
            try {
                $telemetryStream.SetLength(16MB)
            }
            finally {
                $telemetryStream.Dispose()
            }
            $oversizedTelemetryHash = (Get-FileHash -LiteralPath $telemetryFile -Algorithm SHA256).Hash
        }
        else {
            [System.IO.File]::WriteAllBytes($telemetryFile, [byte[]]::new(1024))
        }

        $modsFile = Join-Path $updateModsRoot 'mods.txt'
        $modsBefore = "ExampleOtherMod : 1$([Environment]::NewLine)"
        $modsAfter = $modsBefore + "FPVChaseAndTagTelemetry : 1$([Environment]::NewLine)"
        [System.IO.File]::WriteAllText($modsFile, $modsAfter, [System.Text.UTF8Encoding]::new($false))
        $backupFile = Join-Path $updateStateRoot 'mods.txt.before-install.bin'
        [System.IO.File]::WriteAllText($backupFile, $modsBefore, [System.Text.UTF8Encoding]::new($false))

        $manifest = [ordered] @{
            schemaVersion = 1
            application = 'FPV Chase & Tag'
            game = [ordered] @{
                binaryDirectory = $updateBinaryRoot
                executableSha256 = (Get-FileHash -LiteralPath $shippingExecutable -Algorithm SHA256).Hash
            }
            telemetry = [ordered] @{
                protocol = 2
                outputPath = $telemetryFile
                fileSize = 1024
                ownedMutableFile = $true
            }
            createdFiles = @(
                [ordered] @{
                    path = $moduleFile
                    role = 'FPV Chase & Tag telemetry module'
                    sha256 = (Get-FileHash -LiteralPath $moduleFile -Algorithm SHA256).Hash
                }
            )
            modifiedFiles = @(
                [ordered] @{
                    path = $modsFile
                    role = 'UE4SS mod registry'
                    beforeSha256 = (Get-FileHash -LiteralPath $backupFile -Algorithm SHA256).Hash
                    afterSha256 = (Get-FileHash -LiteralPath $modsFile -Algorithm SHA256).Hash
                    backupPath = $backupFile
                }
            )
            createdDirectories = @()
        }
        Write-JsonFile -Path $updateManifest -Value $manifest

        if (-not $OversizedTelemetry) {
            $snapshots = @{}
            foreach ($path in @($moduleFile, $telemetryFile, $modsFile, $backupFile, $updateManifest, $sentinelFile)) {
                $snapshots[$path] = (Get-FileHash -LiteralPath $path).Hash
            }
            foreach ($path in @($moduleFile, $modsFile, $backupFile, $updateManifest, $telemetryFile)) {
                $share = if ($path -eq $updateManifest) { [IO.FileShare]::Read } else { [IO.FileShare]::None }
                $held = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, $share)
                try {
                    Assert-UninstallRejected -Manifest $updateManifest -Message 'Removal ignored a locked file.'
                }
                finally {
                    $held.Dispose()
                }
                foreach ($file in $snapshots.Keys) {
                    Assert-True ((Test-Path -LiteralPath $file -PathType Leaf) -and
                        (Get-FileHash -LiteralPath $file).Hash -eq $snapshots[$file]) `
                        'A locked file left the installation partially removed.'
                }
            }
            [IO.File]::WriteAllText($backupFile, 'unexpected backup')
            Assert-UninstallRejected -Manifest $updateManifest -Message 'Removal used a changed registry backup.'
            [IO.File]::WriteAllText($backupFile, $modsBefore, [Text.UTF8Encoding]::new($false))
            foreach ($file in $snapshots.Keys) {
                Assert-True ((Test-Path -LiteralPath $file -PathType Leaf) -and
                    (Get-FileHash -LiteralPath $file).Hash -eq $snapshots[$file]) `
                    'A modified backup left the installation partially removed.'
            }
            Write-Host 'PASS SIMULATION / DEMO uninstall preflight preserved all files across five locks and a changed backup.'
        }

        & $uninstallScript -ManifestPath $updateManifest -ConsentToModifyGame

        Assert-True (-not (Test-Path -LiteralPath $moduleFile)) `
            'Updated-install removal left the owned telemetry module in place.'
        if ($OversizedTelemetry) {
            Assert-True ((Test-Path -LiteralPath $telemetryFile -PathType Leaf) -and
                (Get-Item -LiteralPath $telemetryFile).Length -eq 16MB -and
                (Get-FileHash -LiteralPath $telemetryFile -Algorithm SHA256).Hash -eq $oversizedTelemetryHash) `
                'Updated-install removal changed or deleted the oversized hostile telemetry file.'
        }
        else {
            Assert-True (-not (Test-Path -LiteralPath $telemetryFile)) `
                'Updated-install removal left the owned mutable telemetry file in place.'
        }
        Assert-True ([System.IO.File]::ReadAllText($modsFile) -eq $modsBefore) `
            'Updated-install removal did not restore the pre-update mod registry.'
        Assert-True (-not (Test-Path -LiteralPath $updateManifest)) `
            'Updated-install removal left the active manifest in place.'
        Assert-True (@(Get-ChildItem -LiteralPath $updateStateRoot -Filter 'install-manifest.uninstalled.*.json').Count -eq 1) `
            'Updated-install removal did not archive the active manifest.'
        Assert-True (Test-Path -LiteralPath $updateScriptsRoot -PathType Container) `
            'Updated-install removal deleted a pre-existing telemetry directory.'
        Assert-True ((Test-Path -LiteralPath $sentinelFile -PathType Leaf) -and
            (Get-FileHash -LiteralPath $sentinelFile -Algorithm SHA256).Hash -eq $sentinelHash) `
            'Updated-install removal changed or deleted a third-party file in the pre-existing directory.'
    }
    finally {
        $resolvedUpdateRoot = [System.IO.Path]::GetFullPath($updateRoot)
        $allowedUpdateRoot = [System.IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\tests')).TrimEnd(
            [System.IO.Path]::DirectorySeparatorChar) + [System.IO.Path]::DirectorySeparatorChar
        if ($resolvedUpdateRoot.StartsWith($allowedUpdateRoot, [System.StringComparison]::OrdinalIgnoreCase) -and
            (Test-Path -LiteralPath $resolvedUpdateRoot)) {
            Remove-Item -LiteralPath $resolvedUpdateRoot -Recurse -Force
        }
    }
}

$runningGame = @(Get-Process -ErrorAction SilentlyContinue | Where-Object {
    $_.ProcessName -match '^(Uncrashed|Uncrashed-Win64-Shipping|UE4SS)$'
})
if ($runningGame.Count -gt 0) {
    Write-Host 'SKIP installer: Uncrashed is running; the safety gate forbids every installer or uninstaller fixture.'
    exit 0
}

Invoke-WindowsPowerShellUninstallCompatibilityTest
Invoke-PreexistingDirectoryUpdateUninstallTest
Invoke-PreexistingDirectoryUpdateUninstallTest -OversizedTelemetry
Write-Host 'PASS SIMULATION / DEMO Windows PowerShell 5.1 Unicode manifest, updated directory and hostile IPC removal.'

if (-not (Test-Path -LiteralPath $archivePath -PathType Leaf) -or
    -not (Test-Path -LiteralPath $realExecutable -PathType Leaf)) {
    Write-Host 'SKIP installer: pinned archive or audited local Uncrashed executable is unavailable.'
    exit 0
}

try {
    New-Item -ItemType Directory -Path (Join-Path $binaryRoot 'Mods') -Force | Out-Null
    Copy-Item -LiteralPath $realExecutable -Destination (Join-Path $binaryRoot 'Uncrashed-Win64-Shipping.exe')
    [System.IO.File]::WriteAllText(
        (Join-Path $binaryRoot 'Mods\mods.txt'),
        "ExampleOtherMod : 1$([Environment]::NewLine)",
        [System.Text.UTF8Encoding]::new($false))

    $modsFile = Join-Path $binaryRoot 'Mods\mods.txt'
    $originalHash = (Get-FileHash -LiteralPath $modsFile).Hash
    $heldRegistry = [IO.File]::Open($modsFile, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    $refused = $false
    try {
        & $installScript -GameBinaryDirectory $binaryRoot -Ue4ssArchive $archivePath `
            -InstallStateRoot $stateRoot -ConsentToModifyGame
    }
    catch { $refused = $true }
    finally { $heldRegistry.Dispose() }
    Assert-True ($refused -and (Get-FileHash -LiteralPath $modsFile).Hash -eq $originalHash -and
        -not (Test-Path -LiteralPath $manifestPath) -and
        -not (Test-Path -LiteralPath (Join-Path $binaryRoot 'Mods\FPVChaseAndTagTelemetry')) -and
        @(Get-ChildItem -LiteralPath $binaryRoot -File -Force).Count -eq 1) `
        'A read-locked mod registry left a partial installation.'
    Write-Host 'PASS SIMULATION / DEMO locked registry rollback and retry.'

    New-Item -ItemType Directory -Path $stateRoot -Force | Out-Null
    $priorBackup = Join-Path $stateRoot 'mods.txt.before-install.bin'
    [IO.File]::WriteAllText($priorBackup, 'unrelated prior content')
    $installOutput = & $installScript `
        -GameBinaryDirectory $binaryRoot `
        -Ue4ssArchive $archivePath `
        -InstallStateRoot $stateRoot `
        -ConsentToModifyGame 6>&1
    Assert-True (-not (($installOutput -join ' ') -match '[A-Za-z]:[\\/]')) 'Install output disclosed a local path.'

    Assert-True (Test-Path -LiteralPath (Join-Path $binaryRoot 'dwmapi.dll')) 'UE4SS proxy was not installed.'
    Assert-True (Test-Path -LiteralPath (Join-Path $binaryRoot 'UE4SS.dll')) 'UE4SS core was not installed.'
    Assert-True (Test-Path -LiteralPath (Join-Path $binaryRoot 'Mods\FPVChaseAndTagTelemetry\Scripts\main.lua')) 'Telemetry module was not installed.'
    Assert-True (Test-Path -LiteralPath $manifestPath) 'Install manifest was not written.'
    $installedManifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    Assert-True ([IO.File]::ReadAllText($priorBackup) -ceq 'unrelated prior content' -and
        $installedManifest.modifiedFiles[0].backupPath -ne $priorBackup) 'Setup overwrote a pre-existing state file.'
    Assert-True ($installedManifest.installerVersion -eq '0.8.10') 'Install manifest has the wrong telemetry component version.'
    Assert-True ($installedManifest.telemetry.protocol -eq 2) 'Install manifest has the wrong telemetry IPC protocol.'
    $telemetryFile = Join-Path $binaryRoot 'Mods\FPVChaseAndTagTelemetry\Scripts\uncrashed-v2.bin'
    Assert-True (Test-Path -LiteralPath $telemetryFile -PathType Leaf) 'Telemetry IPC file was not initialized.'
    Assert-True ((Get-Item -LiteralPath $telemetryFile).Length -eq 1024) 'Telemetry IPC file has the wrong size.'

    $mods = [System.IO.File]::ReadAllText($modsFile)
    Assert-True ($mods -match '(?m)^ExampleOtherMod\s*:\s*1\s*$') 'Pre-existing mod entry was not preserved.'
    Assert-True ($mods -match '(?m)^FPVChaseAndTagTelemetry\s*:\s*1\s*$') 'Telemetry mod entry was not enabled.'

    $initialManifestHash = (Get-FileHash -LiteralPath $manifestPath).Hash
    Remove-Item -LiteralPath $telemetryFile -Force
    $legacy = Get-Command powershell.exe -ErrorAction Stop
    $retryOutput = & $legacy.Source -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File $installScript `
        -GameBinaryDirectory $binaryRoot `
        -Ue4ssArchive $archivePath `
        -InstallStateRoot $stateRoot `
        -ConsentToModifyGame
    Assert-True ($LASTEXITCODE -eq 0 -and -not (($retryOutput -join ' ') -match '[A-Za-z]:[\\/]') -and
        (Get-FileHash -LiteralPath $manifestPath).Hash -eq $initialManifestHash) `
        'Windows PowerShell 5.1 changed the active manifest or disclosed a path on retry.'
    Assert-True (Test-Path -LiteralPath $telemetryFile -PathType Leaf) 'Idempotent install did not repair the missing telemetry file.'

    # Exercise the exact application-managed repair transition: a recorded
    # owned file disappears, removal archives the active manifest, and the
    # verified installer starts only after that active manifest is gone.
    $ownedCoreFile = Join-Path $binaryRoot 'UE4SS.dll'
    Remove-Item -LiteralPath $ownedCoreFile -Force
    & $uninstallScript -ManifestPath $manifestPath -ConsentToModifyGame
    Assert-True (-not (Test-Path -LiteralPath $manifestPath)) `
        'Drift cleanup left the active manifest in place before reinstall.'
    & $installScript `
        -GameBinaryDirectory $binaryRoot `
        -Ue4ssArchive $archivePath `
        -InstallStateRoot $stateRoot `
        -ConsentToModifyGame
    Assert-True (Test-Path -LiteralPath $manifestPath -PathType Leaf) `
        'Drift cleanup could not transition to a fresh active manifest.'
    Assert-True (Test-Path -LiteralPath $ownedCoreFile -PathType Leaf) `
        'Drift cleanup followed by reinstall did not restore the missing owned file.'

    $sentinelDirectory = Join-Path $fixtureRoot 'must-not-be-touched'
    New-Item -ItemType Directory -Path $sentinelDirectory -Force | Out-Null
    $sentinel = Join-Path $sentinelDirectory 'sentinel.bin'
    [System.IO.File]::WriteAllText($sentinel, 'preserve-me', [System.Text.UTF8Encoding]::new($false))
    $sentinelHash = (Get-FileHash -LiteralPath $sentinel -Algorithm SHA256).Hash
    $originalManifestJson = Get-Content -LiteralPath $manifestPath -Raw

    $traversalManifest = $originalManifestJson | ConvertFrom-Json
    $traversalManifest.createdFiles[0].path = Join-Path $binaryRoot '..\..\..\must-not-be-touched\sentinel.bin'
    $traversalManifest.createdFiles[0].sha256 = $sentinelHash
    $traversalManifestPath = Join-Path $stateRoot 'hostile-traversal.json'
    Write-JsonFile -Path $traversalManifestPath -Value $traversalManifest
    Assert-UninstallRejected -Manifest $traversalManifestPath `
        -Message 'Directory traversal in an owned-file record was not rejected.'
    Assert-True (Test-Path -LiteralPath $sentinel -PathType Leaf) 'Traversal rejection deleted the external sentinel.'
    Assert-True (Test-Path -LiteralPath (Join-Path $binaryRoot 'UE4SS.dll') -PathType Leaf) `
        'Traversal rejection mutated the installation before validation completed.'

    $absoluteManifest = $originalManifestJson | ConvertFrom-Json
    $absoluteManifest.modifiedFiles[0].backupPath = $sentinel
    $absoluteManifest.modifiedFiles[0].beforeSha256 = $sentinelHash
    $absoluteManifestPath = Join-Path $stateRoot 'hostile-absolute.json'
    Write-JsonFile -Path $absoluteManifestPath -Value $absoluteManifest
    Assert-UninstallRejected -Manifest $absoluteManifestPath `
        -Message 'An absolute backup path outside the install-state root was not rejected.'
    Assert-True (Test-Path -LiteralPath $sentinel -PathType Leaf) 'Absolute-path rejection deleted the external sentinel.'
    Assert-True (Test-Path -LiteralPath (Join-Path $binaryRoot 'UE4SS.dll') -PathType Leaf) `
        'Absolute-path rejection mutated the installation before validation completed.'

    $partialOwnershipManifest = $originalManifestJson | ConvertFrom-Json
    $partialOwnershipManifest.createdFiles = @($partialOwnershipManifest.createdFiles | Where-Object {
        [System.IO.Path]::GetFileName([string] $_.path) -ne 'UE4SS.dll'
    })
    $partialOwnershipManifestPath = Join-Path $stateRoot 'hostile-partial-ownership.json'
    Write-JsonFile -Path $partialOwnershipManifestPath -Value $partialOwnershipManifest
    Assert-UninstallRejected -Manifest $partialOwnershipManifestPath `
        -Message 'An incoherent partial UE4SS ownership set was not rejected.'
    Assert-True (Test-Path -LiteralPath (Join-Path $binaryRoot 'UE4SS.dll') -PathType Leaf) `
        'Incoherent-manifest rejection mutated the installation before validation completed.'

    $protocolDriftManifest = $originalManifestJson | ConvertFrom-Json
    $protocolDriftManifest.telemetry.fileSize = 256
    $protocolDriftManifestPath = Join-Path $stateRoot 'hostile-protocol-drift.json'
    Write-JsonFile -Path $protocolDriftManifestPath -Value $protocolDriftManifest
    Assert-UninstallRejected -Manifest $protocolDriftManifestPath `
        -Message 'An incoherent telemetry protocol/file-size pair was not rejected.'
    Assert-True (Test-Path -LiteralPath $telemetryFile -PathType Leaf) `
        'Protocol-drift rejection removed the mutable telemetry file.'
    Assert-True (Test-Path -LiteralPath (Join-Path $binaryRoot 'UE4SS.dll') -PathType Leaf) `
        'Protocol-drift rejection mutated the installation before validation completed.'

    $archiveCountBeforeRemoval = @(
        Get-ChildItem -LiteralPath $stateRoot -Filter 'install-manifest.uninstalled.*.json'
    ).Count
    $runtimeBytes = [System.IO.File]::ReadAllBytes($telemetryFile)
    [System.Text.Encoding]::ASCII.GetBytes('FCT2').CopyTo($runtimeBytes, 0)
    [System.IO.File]::WriteAllBytes($telemetryFile, $runtimeBytes)

    $laterEntry = "$([Environment]::NewLine)  LaterMod : 1$([Environment]::NewLine)"
    [System.IO.File]::AppendAllText($modsFile, $laterEntry, [System.Text.UTF8Encoding]::new($false))
    & $uninstallScript -ManifestPath $manifestPath -ConsentToModifyGame

    $modsAfterRemoval = [System.IO.File]::ReadAllText($modsFile)
    Assert-True ($modsAfterRemoval -match '(?m)^ExampleOtherMod\s*:\s*1\s*$') 'Pre-existing mod entry was removed.'
    Assert-True ($modsAfterRemoval.EndsWith($laterEntry, [StringComparison]::Ordinal)) 'A later mod entry or its whitespace was removed.'
    Assert-True ($modsAfterRemoval -notmatch '(?m)^FPVChaseAndTagTelemetry\s*:') 'Telemetry mod entry remains after removal.'
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $binaryRoot 'dwmapi.dll'))) 'Owned UE4SS proxy remains after removal.'
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $binaryRoot 'UE4SS.dll'))) 'Owned UE4SS core remains after removal.'
    Assert-True (-not (Test-Path -LiteralPath $telemetryFile)) 'Owned mutable telemetry file remains after removal.'
    Assert-True (Test-Path -LiteralPath (Join-Path $binaryRoot 'Uncrashed-Win64-Shipping.exe')) 'Game executable was removed.'
    Assert-True (-not (Test-Path -LiteralPath $manifestPath)) 'Active manifest remains after removal.'
    Assert-True (
        @(Get-ChildItem -LiteralPath $stateRoot -Filter 'install-manifest.uninstalled.*.json').Count -eq
            ($archiveCountBeforeRemoval + 1)) 'Archived uninstall manifest is missing.'

    & $uninstallScript -ManifestPath $manifestPath -ConsentToModifyGame

    & $installScript `
        -GameBinaryDirectory $binaryRoot `
        -Ue4ssArchive $archivePath `
        -InstallStateRoot $stateRoot `
        -ConsentToModifyGame
    Remove-Item -LiteralPath $manifestPath -Force

    & $installScript `
        -GameBinaryDirectory $binaryRoot `
        -Ue4ssArchive $archivePath `
        -InstallStateRoot $stateRoot `
        -ConsentToModifyGame
    Assert-True (Test-Path -LiteralPath $manifestPath -PathType Leaf) 'Exact orphaned module was not safely adopted.'
    & $uninstallScript -ManifestPath $manifestPath -ConsentToModifyGame
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $binaryRoot 'Mods\FPVChaseAndTagTelemetry\Scripts\main.lua'))) 'Adopted telemetry module remains after removal.'
    Assert-True ((Get-Content -LiteralPath (Join-Path $binaryRoot 'Mods\mods.txt') -Raw) -notmatch '(?m)^FPVChaseAndTagTelemetry\s*:') 'Adopted telemetry entry remains after removal.'
    Assert-True (Test-Path -LiteralPath (Join-Path $binaryRoot 'UE4SS.dll') -PathType Leaf) 'Pre-existing UE4SS core was removed after adoption.'
    Assert-True ([IO.File]::ReadAllText($priorBackup) -ceq 'unrelated prior content') 'A prior state file changed during repair or removal.'
    Write-Host 'PASS SIMULATION / DEMO previous state file preserved, Windows PowerShell 5.1 install retry kept the manifest byte-identical.'

    Write-Host 'PASS installer: pinned install, manifest, idempotence, drift preservation, removal, and exact orphan adoption.'
}
finally {
    $resolvedFixture = [System.IO.Path]::GetFullPath($fixtureRoot)
    $allowedRoot = [System.IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\tests')).TrimEnd([System.IO.Path]::DirectorySeparatorChar) + [System.IO.Path]::DirectorySeparatorChar
    if ($resolvedFixture.StartsWith($allowedRoot, [System.StringComparison]::OrdinalIgnoreCase) -and
        (Test-Path -LiteralPath $resolvedFixture)) {
        Remove-Item -LiteralPath $resolvedFixture -Recurse -Force
    }
}
