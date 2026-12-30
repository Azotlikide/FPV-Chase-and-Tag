[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $InstallerPath,

    [Parameter(Mandatory)]
    [string] $PackagePath,

    [Parameter(Mandatory)]
    [string] $OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ($env:CI -ne 'true' -or [string]::IsNullOrWhiteSpace($env:RUNNER_TEMP)) {
    throw 'Physical installer lifecycle is restricted to an explicitly disposable CI runner.'
}

$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$installer = [IO.Path]::GetFullPath($InstallerPath)
$package = [IO.Path]::GetFullPath($PackagePath)
$outputRoot = [IO.Path]::GetFullPath($OutputDirectory)
$allowedOutputRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\tests')) + [IO.Path]::DirectorySeparatorChar
if (-not $outputRoot.StartsWith($allowedOutputRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Installer lifecycle evidence must remain below artifacts/tests.'
}
if (-not (Test-Path -LiteralPath $installer -PathType Leaf) -or
    -not (Test-Path -LiteralPath $package -PathType Leaf)) {
    throw 'Installer lifecycle requires an existing installer and its exact portable package.'
}

$runId = [Guid]::NewGuid().ToString('N')
$runnerTemp = [IO.Path]::GetFullPath($env:RUNNER_TEMP).TrimEnd([IO.Path]::DirectorySeparatorChar)
$installRoot = [IO.Path]::GetFullPath((Join-Path $runnerTemp "FPVCT-installer-lifecycle-$runId Été 東京"))
if (-not $installRoot.StartsWith($runnerTemp + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or
    -not [IO.Path]::GetFileName($installRoot).StartsWith('FPVCT-installer-lifecycle-', [StringComparison]::Ordinal)) {
    throw 'Disposable installer target escaped RUNNER_TEMP.'
}

$logRoot = Join-Path $outputRoot 'private-logs'
$reportPath = Join-Path $outputRoot 'installer-lifecycle.json'
$redactedLogPath = Join-Path $outputRoot 'installer-lifecycle.redacted.log'
$installLog = Join-Path $logRoot 'install.log'
$upgradeLog = Join-Path $logRoot 'upgrade.log'
$uninstallLog = Join-Path $logRoot 'uninstall.log'
$settingsRoot = Join-Path $env:LOCALAPPDATA 'FPVChaseAndTag'
$sentinel = Join-Path $settingsRoot "installer-lifecycle-sentinel-$runId.txt"
$foreignFile = Join-Path $installRoot "local notes $runId.txt"
$foreignFilePreserved = $false
$uninstaller = Join-Path $installRoot 'unins000.exe'
$status = 'failed'
$failureCode = $null
$failurePhase = 'initialization'
$installProcessCompleted = $false
$installPayloadVerified = $false
$upgradeProcessCompleted = $false
$upgradePayloadVerified = $false
$uninstallProcessCompleted = $false
$uninstallPayloadRemoved = $false
$userStatePreserved = $false
$diagnosticLogsComplete = $false
$diagnosticLogStatus = @()
$disposableCleanupComplete = $true
$evidenceWriteFailure = $false
$gateFailureCode = $null
$stopwatch = [Diagnostics.Stopwatch]::StartNew()

$manifestValidator = Join-Path $PSScriptRoot 'InstallerLifecycleManifest.ps1'
if (-not (Test-Path -LiteralPath $manifestValidator -PathType Leaf)) {
    throw 'Installer lifecycle manifest validator is missing.'
}
. $manifestValidator

$evidenceHelper = Join-Path $PSScriptRoot 'InstallerLifecycleEvidence.ps1'
if (-not (Test-Path -LiteralPath $evidenceHelper -PathType Leaf)) {
    throw 'Installer lifecycle evidence helper is missing.'
}
. $evidenceHelper

function Invoke-BoundedInstallerProcess {
    param(
        [Parameter(Mandatory)][string] $FilePath,
        [Parameter(Mandatory)][string[]] $Arguments,
        [Parameter(Mandatory)][string] $FailureCode
    )

    $process = Start-InstallerLifecycleProcess -FilePath $FilePath -Arguments $Arguments
    try {
        if (-not $process.WaitForExit(180000)) {
            Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
            $null = $process.WaitForExit(5000)
            throw [InvalidOperationException]::new("${FailureCode}_TIMEOUT")
        }
        if ($process.ExitCode -ne 0) {
            throw [InvalidOperationException]::new($FailureCode)
        }
    }
    finally { $process.Dispose() }
}

New-Item -ItemType Directory -Path $logRoot -Force | Out-Null
New-Item -ItemType Directory -Path $settingsRoot -Force | Out-Null
[IO.File]::WriteAllText($sentinel, 'disposable CI sentinel', [Text.UTF8Encoding]::new($false))

try {
    $common = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/CURRENTUSER', "/DIR=$installRoot")
    $failurePhase = 'install'
    Invoke-BoundedInstallerProcess -FilePath $installer -Arguments ($common + "/LOG=$installLog") -FailureCode 'INSTALL_FAILED'
    $installProcessCompleted = $true
    $failurePhase = 'manifest-after-install'
    Assert-InstalledPayloadMatchesManifest -PackagePath $package -InstallRoot $installRoot
    $installPayloadVerified = $true
    [IO.File]::WriteAllText($foreignFile, 'disposable CI sentinel', [Text.UTF8Encoding]::new($false))

    $failurePhase = 'upgrade'
    Invoke-BoundedInstallerProcess -FilePath $installer -Arguments ($common + "/LOG=$upgradeLog") -FailureCode 'UPGRADE_FAILED'
    $upgradeProcessCompleted = $true
    $failurePhase = 'manifest-after-upgrade'
    Assert-InstalledPayloadMatchesManifest -PackagePath $package -InstallRoot $installRoot
    if (-not (Test-InstallerSentinel -Path $foreignFile)) {
        throw [InvalidOperationException]::new('UPGRADE_CHANGED_FOREIGN_FILE')
    }
    $upgradePayloadVerified = $true

    $failurePhase = 'uninstall'
    if (-not (Test-Path -LiteralPath $uninstaller -PathType Leaf)) {
        throw [InvalidOperationException]::new('UNINSTALLER_MISSING')
    }
    Invoke-BoundedInstallerProcess -FilePath $uninstaller `
        -Arguments @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=$uninstallLog") `
        -FailureCode 'UNINSTALL_FAILED'
    $uninstallProcessCompleted = $true

    $failurePhase = 'post-uninstall'
    if (-not (Wait-InstallerPayloadRemoved `
            -Path $installRoot `
            -PreservedFileName ([IO.Path]::GetFileName($foreignFile)) `
            -TimeoutMilliseconds 10000 `
            -PollMilliseconds 100)) {
        throw [InvalidOperationException]::new('UNINSTALL_LEFT_PAYLOAD')
    }
    $uninstallPayloadRemoved = $true
    if (-not (Test-InstallerSentinel -Path $foreignFile)) {
        throw [InvalidOperationException]::new('UNINSTALL_CHANGED_FOREIGN_FILE')
    }
    $foreignFilePreserved = $true
    if (-not (Test-InstallerSentinel -Path $sentinel)) {
        throw [InvalidOperationException]::new('UNINSTALL_REMOVED_USER_STATE')
    }
    $userStatePreserved = $true

    $status = 'passed'
    $failurePhase = 'complete'
}
catch {
    $failureCode = if ($_.Exception.Message -match '^[A-Z][A-Z0-9_]+$') {
        $_.Exception.Message
    }
    else {
        'INSTALLER_LIFECYCLE_FAILED'
    }
}
finally {
    $stopwatch.Stop()
    try {
        $logEvidence = Get-RedactedInstallerLogEvidence -Logs @(
            [pscustomobject]@{ Label = 'install'; Path = $installLog }
            [pscustomobject]@{ Label = 'upgrade'; Path = $upgradeLog }
            [pscustomobject]@{ Label = 'uninstall'; Path = $uninstallLog }
        )
        $diagnosticLogsComplete = $logEvidence.Complete
        $diagnosticLogStatus = $logEvidence.StatusCodes
        $redactedLogLines = $logEvidence.Lines
    }
    catch {
        $diagnosticLogsComplete = $false
        $diagnosticLogStatus = @('collection-failed')
        $redactedLogLines = @('LOG_COLLECTION_FAILED')
    }
    try {
        [IO.File]::WriteAllText(
            $redactedLogPath,
            (($redactedLogLines -join [Environment]::NewLine) + [Environment]::NewLine),
            [Text.UTF8Encoding]::new($false))
    }
    catch {
        $diagnosticLogsComplete = $false
        $diagnosticLogStatus = @($diagnosticLogStatus) + 'redacted-log-write-failed'
        try {
            [IO.File]::WriteAllText(
                $redactedLogPath,
                "REDACTED_LOG_WRITE_FAILED$([Environment]::NewLine)",
                [Text.UTF8Encoding]::new($false))
        }
        catch {
            $evidenceWriteFailure = $true
        }
    }

    try {
        if (Test-Path -LiteralPath $sentinel -PathType Leaf) {
            Remove-Item -LiteralPath $sentinel -Force
        }
    }
    catch {
        $disposableCleanupComplete = $false
    }
    try {
        if (Test-Path -LiteralPath $installRoot -PathType Container) {
            $resolved = [IO.Path]::GetFullPath($installRoot)
            if ($resolved.StartsWith($runnerTemp + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -and
                [IO.Path]::GetFileName($resolved).StartsWith('FPVCT-installer-lifecycle-', [StringComparison]::Ordinal)) {
                if (-not (Remove-InstallerDirectoryWithRetry -Path $resolved)) {
                    $disposableCleanupComplete = $false
                }
            }
        }
    }
    catch {
        $disposableCleanupComplete = $false
    }
    try {
        if (Test-Path -LiteralPath $logRoot -PathType Container) {
            if (-not (Remove-InstallerDirectoryWithRetry -Path $logRoot)) {
                $disposableCleanupComplete = $false
            }
        }
    }
    catch {
        $disposableCleanupComplete = $false
    }

    if ($status -eq 'passed' -and -not $diagnosticLogsComplete) {
        $gateFailureCode = 'INSTALLER_LOG_INCOMPLETE'
    }
    if ($status -eq 'passed' -and -not $disposableCleanupComplete) {
        $gateFailureCode = 'INSTALLER_CLEANUP_INCOMPLETE'
    }

    $report = [ordered]@{
        schemaVersion = 3
        status = $status
        failureCode = $failureCode
        failurePhase = $failurePhase
        durationMilliseconds = $stopwatch.ElapsedMilliseconds
        installProcessCompleted = $installProcessCompleted
        installPayloadVerified = $installPayloadVerified
        upgradeProcessCompleted = $upgradeProcessCompleted
        upgradePayloadVerified = $upgradePayloadVerified
        uninstallProcessCompleted = $uninstallProcessCompleted
        uninstallPayloadRemoved = $uninstallPayloadRemoved
        userStatePreserved = $userStatePreserved
        foreignFilePreserved = $foreignFilePreserved
        diagnosticLogsComplete = $diagnosticLogsComplete
        diagnosticLogStatus = $diagnosticLogStatus
        disposableCleanupComplete = $disposableCleanupComplete
        gateFailureCode = $gateFailureCode
        disposableCiRunner = $true
    }
    try {
        [IO.File]::WriteAllText($reportPath, (($report | ConvertTo-Json -Depth 3) + [Environment]::NewLine), [Text.UTF8Encoding]::new($false))
    }
    catch {
        $evidenceWriteFailure = $true
    }
}

if ($status -ne 'passed') {
    throw "Installer lifecycle failed with code $failureCode."
}
if ($evidenceWriteFailure) {
    throw 'Installer lifecycle passed, but bounded evidence could not be written.'
}
if ($null -ne $gateFailureCode) {
    throw "Installer lifecycle passed, but its publication gate failed with code $gateFailureCode."
}

Write-Host 'PASS disposable installer lifecycle: install, upgrade, uninstall and user-state preservation.'
