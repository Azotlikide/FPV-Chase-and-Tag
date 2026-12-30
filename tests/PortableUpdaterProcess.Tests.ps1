[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateNotNullOrEmpty()]
    [string] $UpdaterPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# SIMULATION / DEMO ONLY. Every package, process and archive created here is a
# synthetic fixture under artifacts/tests. None is product functionality or
# evidence of a real installed application update.
$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$testRoot = [IO.Path]::GetFullPath((Join-Path $root 'artifacts\tests\portable-updater-process'))
$probeProject = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot 'FPVChaseAndTag.UpdateRelaunchProbe\FPVChaseAndTag.UpdateRelaunchProbe.csproj'))
$probePublish = Join-Path $testRoot 'probe-publish'
$probeExecutable = Join-Path $probePublish 'FPVChaseAndTag.exe'
$readyLine = 'FPVCT_UPDATER_READY_V1'
$consumedResultFileName = 'consumed-portable-update-result.json'
$trackedProcesses = [Collections.Generic.List[Diagnostics.Process]]::new()
$localDotnet = Join-Path $root '.dotnet\dotnet.exe'
$dotnet = if (Test-Path -LiteralPath $localDotnet -PathType Leaf) { $localDotnet } else { 'dotnet' }

function Assert-True([bool] $Condition, [string] $Message) {
    if (-not $Condition) { throw $Message }
}

function Assert-Equal($Expected, $Actual, [string] $Message) {
    if ($Expected -ne $Actual) {
        throw "$Message Expected '$Expected', observed '$Actual'."
    }
}

function Get-Sha256([string] $Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
}

function Write-PackageManifest([string] $Directory, [string] $Version) {
    $files = @('FPVChaseAndTag.exe', 'probe-version.txt') | ForEach-Object {
        $path = Join-Path $Directory $_
        [ordered]@{
            name = $_
            bytes = (Get-Item -LiteralPath $path).Length
            sha256 = Get-Sha256 $path
        }
    }
    $document = [ordered]@{
        schemaVersion = 1
        version = $Version
        files = @($files)
    }
    $json = $document | ConvertTo-Json -Depth 6
    [IO.File]::WriteAllText(
        (Join-Path $Directory 'MANIFEST.json'),
        $json,
        [Text.UTF8Encoding]::new($false))
}

function New-PackageFixture(
    [string] $Directory,
    [string] $Version,
    [string] $ProbeSource
) {
    New-Item -ItemType Directory -Path $Directory -Force | Out-Null
    Copy-Item -LiteralPath $ProbeSource -Destination (Join-Path $Directory 'FPVChaseAndTag.exe')
    [IO.File]::WriteAllText(
        (Join-Path $Directory 'probe-version.txt'),
        $Version,
        [Text.UTF8Encoding]::new($false))
    Write-PackageManifest $Directory $Version
}

function New-PortableArchive([string] $PackageDirectory, [string] $ArchivePath) {
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $stream = [IO.File]::Open($ArchivePath, [IO.FileMode]::CreateNew, [IO.FileAccess]::ReadWrite)
    try {
        $archive = [IO.Compression.ZipArchive]::new(
            $stream,
            [IO.Compression.ZipArchiveMode]::Create,
            $false)
        try {
            $null = $archive.CreateEntry('FPV Chase & Tag/')
            foreach ($file in Get-ChildItem -LiteralPath $PackageDirectory -File | Sort-Object Name) {
                $entry = $archive.CreateEntry(
                    "FPV Chase & Tag/$($file.Name)",
                    [IO.Compression.CompressionLevel]::Optimal)
                $input = [IO.File]::OpenRead($file.FullName)
                try {
                    $output = $entry.Open()
                    try { $input.CopyTo($output) }
                    finally { $output.Dispose() }
                }
                finally { $input.Dispose() }
            }
        }
        finally { $archive.Dispose() }
    }
    finally { $stream.Dispose() }
}

function New-HostileArchive([string] $ArchivePath) {
    Add-Type -AssemblyName System.IO.Compression
    $stream = [IO.File]::Open($ArchivePath, [IO.FileMode]::CreateNew, [IO.FileAccess]::ReadWrite)
    try {
        $archive = [IO.Compression.ZipArchive]::new(
            $stream,
            [IO.Compression.ZipArchiveMode]::Create,
            $false)
        try {
            $null = $archive.CreateEntry('FPV Chase & Tag/')
            $entry = $archive.CreateEntry('FPV Chase & Tag/../escaped.txt')
            $writer = [IO.StreamWriter]::new($entry.Open(), [Text.UTF8Encoding]::new($false))
            try { $writer.Write('SIMULATION / DEMO hostile traversal fixture') }
            finally { $writer.Dispose() }
        }
        finally { $archive.Dispose() }
    }
    finally { $stream.Dispose() }
}

function Start-HeldApplication([string] $Executable, [string] $ReleasePath) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Executable
    $start.WorkingDirectory = Split-Path -Parent $Executable
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.ArgumentList.Add('--hold-for-update-test')
    $start.ArgumentList.Add($ReleasePath)
    $process = [Diagnostics.Process]::Start($start)
    if ($null -eq $process) { throw 'The SIMULATION / DEMO parent process did not start.' }
    $trackedProcesses.Add($process)
    Start-Sleep -Milliseconds 150
    Assert-True (-not $process.HasExited) 'The SIMULATION / DEMO parent exited before the updater started.'
    return $process
}

function Start-TransientLockHolder(
    [string] $Executable,
    [string] $LockedPath,
    [string] $ReadyPath,
    [string] $ReleasePath
) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Executable
    $start.WorkingDirectory = Split-Path -Parent $Executable
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    foreach ($argument in @(
        '--hold-transient-lock-for-update-test',
        $LockedPath,
        $ReadyPath,
        $ReleasePath
    )) {
        $start.ArgumentList.Add($argument)
    }
    $process = [Diagnostics.Process]::Start($start)
    if ($null -eq $process) { throw 'The SIMULATION / DEMO transient lock holder did not start.' }
    $trackedProcesses.Add($process)
    return $process
}

function Copy-IsolatedUpdater([string] $ScenarioRoot) {
    $helperDirectory = Join-Path $ScenarioRoot 'isolated-helper'
    New-Item -ItemType Directory -Path $helperDirectory -Force | Out-Null
    $helperPath = Join-Path $helperDirectory 'FPVChaseAndTag.Updater.exe'
    Copy-Item -LiteralPath $UpdaterPath -Destination $helperPath
    $helperEntries = @(Get-ChildItem -LiteralPath $helperDirectory -Force)
    Assert-Equal 1 $helperEntries.Count 'The helper startup fixture must contain only the updater executable.'
    return $helperPath
}

function Start-IsolatedUpdater(
    [string] $HelperPath,
    [string] $ArchivePath,
    [string] $Digest,
    [string] $Version,
    [string] $Target,
    [int] $ParentPid,
    [string] $ResultPath
) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $HelperPath
    $start.WorkingDirectory = Split-Path -Parent $HelperPath
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    # SIMULATION / DEMO: only the relaunched probe reads this inherited value.
    # It atomically consumes the journal before emitting its relaunch marker so
    # the harness detects any terminal-result rewrite after Process.Start.
    $start.Environment['FPVCT_SIMULATION_DEMO_UPDATE_RESULT'] = $ResultPath
    foreach ($argument in @(
        '--apply-portable-update',
        $ArchivePath,
        $Digest,
        $Version,
        $Target,
        $ParentPid.ToString([Globalization.CultureInfo]::InvariantCulture),
        $ResultPath
    )) {
        $start.ArgumentList.Add($argument)
    }

    $process = [Diagnostics.Process]::Start($start)
    if ($null -eq $process) { throw 'The isolated updater process did not start.' }
    $trackedProcesses.Add($process)
    $readyTask = $process.StandardOutput.ReadLineAsync()
    if (-not $readyTask.Wait([TimeSpan]::FromSeconds(15))) {
        if (-not $process.HasExited) { $process.Kill($true) }
        throw 'The isolated updater did not complete its readiness handshake.'
    }
    $observed = $readyTask.GetAwaiter().GetResult()
    if ($observed -ne $readyLine) {
        $stderr = if ($process.HasExited) { $process.StandardError.ReadToEnd() } else { '' }
        throw "The updater readiness handshake was invalid. Observed '$observed'. Error: $stderr"
    }
    return $process
}

function Complete-Process([Diagnostics.Process] $Process, [int] $TimeoutSeconds) {
    if (-not $Process.WaitForExit([TimeSpan]::FromSeconds($TimeoutSeconds))) {
        $Process.Kill($true)
        throw "Process $($Process.Id) did not exit within $TimeoutSeconds seconds."
    }
    $Process.WaitForExit()
    return $Process.ExitCode
}

function Wait-ForFileText([string] $Path, [string] $Expected, [int] $TimeoutSeconds = 15) {
    $stopwatch = [Diagnostics.Stopwatch]::StartNew()
    $timeout = [TimeSpan]::FromSeconds($TimeoutSeconds)
    while ($stopwatch.Elapsed -lt $timeout) {
        if (Test-Path -LiteralPath $Path -PathType Leaf) {
            $actual = [IO.File]::ReadAllText($Path).Trim()
            if ($actual -eq $Expected) { return }
        }
        Start-Sleep -Milliseconds 50
    }
    throw "Timed out waiting for '$Expected' in $Path."
}

function Get-BoundedUpdaterFailureReason(
    [string] $ResultPath,
    [string] $ConsumedResultPath,
    [int] $TimeoutSeconds = 5
) {
    $stopwatch = [Diagnostics.Stopwatch]::StartNew()
    $timeout = [TimeSpan]::FromSeconds($TimeoutSeconds)
    do {
        foreach ($path in @($ResultPath, $ConsumedResultPath)) {
            if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { continue }
            $info = Get-Item -LiteralPath $path
            if ($info.Length -lt 1 -or $info.Length -gt 4096) { continue }
            try {
                $result = [IO.File]::ReadAllText($path) | ConvertFrom-Json
                if ($result.PSObject.Properties.Name -contains 'reasonCode') {
                    $reason = [string] $result.reasonCode
                    if ($reason -match '^[a-z0-9-]{1,128}$') { return $reason }
                }
            }
            catch { continue }
        }
        Start-Sleep -Milliseconds 25
    } while ($stopwatch.Elapsed -lt $timeout)
    return 'unavailable'
}

function Assert-ResultJournal([string] $Path, [bool] $Succeeded, [string] $ForbiddenPath) {
    Assert-True (Test-Path -LiteralPath $Path -PathType Leaf) 'The updater did not persist its result journal.'
    $info = Get-Item -LiteralPath $Path
    Assert-True ($info.Length -gt 0 -and $info.Length -le 4096) 'The updater result journal is empty or unbounded.'
    $raw = [IO.File]::ReadAllText($Path)
    Assert-True (-not $raw.Contains($ForbiddenPath, [StringComparison]::OrdinalIgnoreCase)) 'The updater result journal disclosed a local path.'
    $result = $raw | ConvertFrom-Json
    if ($result.PSObject.Properties.Name -contains 'state') {
        $expectedState = if ($Succeeded) { 'installed' } else { 'installFailed' }
        Assert-Equal $expectedState ([string] $result.state) 'The updater journal state is incorrect.'
    }
    elseif ($result.PSObject.Properties.Name -contains 'succeeded') {
        Assert-Equal $Succeeded ([bool] $result.succeeded) 'The updater journal success state is incorrect.'
    }
    elseif ($result.PSObject.Properties.Name -contains 'status') {
        $expectedStatus = if ($Succeeded) { 'success' } else { 'failure' }
        Assert-Equal $expectedStatus ([string] $result.status).ToLowerInvariant() 'The updater journal status is incorrect.'
    }
    else {
        throw 'The updater result journal has no bounded success state.'
    }
    Assert-True ($result.PSObject.Properties.Name -contains 'relaunchAttempted') 'The updater journal omits the relaunch-attempt state.'
    Assert-True ($result.PSObject.Properties.Name -contains 'relaunchSucceeded') 'The updater journal omits the relaunch result.'
    Assert-Equal $true ([bool] $result.relaunchAttempted) 'The updater journal did not record its relaunch attempt.'
    Assert-Equal $true ([bool] $result.relaunchSucceeded) 'The updater journal did not record its successful relaunch.'
    if (-not $Succeeded) {
        $reasonProperty = @('reasonCode', 'technicalReason', 'reason', 'errorCode') |
            Where-Object { $result.PSObject.Properties.Name -contains $_ } |
            Select-Object -First 1
        Assert-True ($null -ne $reasonProperty) 'The failed updater journal has no technical reason code.'
        $reason = [string] $result.$reasonProperty
        Assert-True ($reason.Length -gt 0 -and $reason.Length -le 128) 'The updater failure reason is empty or unbounded.'
    }
}

if (-not $testRoot.StartsWith($root + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Refusing to create updater process fixtures outside the repository: $testRoot"
}
$UpdaterPath = [IO.Path]::GetFullPath($UpdaterPath)
Assert-True (Test-Path -LiteralPath $UpdaterPath -PathType Leaf) "Dedicated updater executable not found: $UpdaterPath"
if (Test-Path -LiteralPath $testRoot) {
    Remove-Item -LiteralPath $testRoot -Recurse -Force
}
New-Item -ItemType Directory -Path $testRoot -Force | Out-Null

try {
    & $dotnet publish $probeProject -c Release -r win-x64 --self-contained true --nologo --disable-build-servers -m:2 -o $probePublish
    if ($LASTEXITCODE -ne 0) { throw "SIMULATION / DEMO relaunch probe publish failed with exit code $LASTEXITCODE." }
    Assert-True (Test-Path -LiteralPath $probeExecutable -PathType Leaf) 'The relaunch probe executable was not published.'

    # Success path: the isolated helper must become ready, wait for the old app,
    # atomically replace it, preserve a user file, and relaunch the new probe.
    $successRoot = Join-Path $testRoot 'success Été 東京'
    $successTarget = Join-Path $successRoot 'FPV Chase & Tag'
    $successPackage = Join-Path $successRoot 'new-package'
    $successArchive = Join-Path $successRoot 'release.zip'
    $successGate = Join-Path $successRoot 'allow-parent-exit'
    $successLockReady = Join-Path $successRoot 'transient-lock-ready'
    $successLockRelease = Join-Path $successRoot 'release-transient-lock'
    $successResult = Join-Path $successRoot 'portable-update-result.json'
    $successConsumedResult = Join-Path $successRoot $consumedResultFileName
    New-PackageFixture $successTarget '1.0.0' $probeExecutable
    [IO.File]::WriteAllText((Join-Path $successTarget 'personal-note.txt'), 'keep me')
    New-PackageFixture $successPackage '1.1.0' $probeExecutable
    New-PortableArchive $successPackage $successArchive
    $successParent = Start-HeldApplication (Join-Path $successTarget 'FPVChaseAndTag.exe') $successGate
    $successLockHolder = Start-TransientLockHolder `
        $probeExecutable `
        (Join-Path $successTarget 'probe-version.txt') `
        $successLockReady `
        $successLockRelease
    Wait-ForFileText $successLockReady 'ready'
    $successHelper = Copy-IsolatedUpdater $successRoot
    $successUpdater = Start-IsolatedUpdater $successHelper $successArchive (Get-Sha256 $successArchive) '1.1.0' $successTarget $successParent.Id $successResult

    Start-Sleep -Milliseconds 250
    Assert-True (-not $successUpdater.HasExited) 'The updater did not wait for the running application to close.'
    $preSwapManifest = Get-Content -LiteralPath (Join-Path $successTarget 'MANIFEST.json') -Raw | ConvertFrom-Json
    Assert-Equal '1.0.0' $preSwapManifest.version 'The target changed before the parent application exited.'
    New-Item -ItemType File -Path $successGate | Out-Null
    Assert-Equal 0 (Complete-Process $successParent 10) 'The synthetic parent did not exit cleanly.'
    Start-Sleep -Milliseconds 2000
    Assert-True (-not $successLockHolder.HasExited) 'The transient lock holder exited before its bounded release.'
    Assert-True (-not $successUpdater.HasExited) 'The updater did not retry while the transient file lock remained active.'
    New-Item -ItemType File -Path $successLockRelease | Out-Null
    Assert-Equal 0 (Complete-Process $successLockHolder 10) 'The transient lock holder did not exit cleanly.'
    $successUpdaterExitCode = Complete-Process $successUpdater 60
    if ($successUpdaterExitCode -ne 0) {
        $reasonCode = Get-BoundedUpdaterFailureReason $successResult $successConsumedResult
        throw "The dedicated updater did not complete successfully. Expected '0', observed '$successUpdaterExitCode'. Reason code '$reasonCode'."
    }
    Wait-ForFileText (Join-Path $successTarget 'relaunch-result.txt') '1.1.0'
    Assert-Equal 'keep me' ([IO.File]::ReadAllText((Join-Path $successTarget 'personal-note.txt'))) 'The updater did not preserve the unmanaged user file.'
    $postSwapManifest = Get-Content -LiteralPath (Join-Path $successTarget 'MANIFEST.json') -Raw | ConvertFrom-Json
    Assert-Equal '1.1.0' $postSwapManifest.version 'The updater did not install the expected manifest version.'
    Assert-ResultJournal $successConsumedResult $true $testRoot
    Assert-True (-not (Test-Path -LiteralPath $successResult)) 'The updater rewrote a consumed success journal after relaunch.'

    # Failure path: a hostile archive must leave the old package byte-identical,
    # escape nowhere, journal a redacted failure, and safely relaunch the old app.
    $failureRoot = Join-Path $testRoot 'failure'
    $failureTarget = Join-Path $failureRoot 'FPV Chase & Tag'
    $failureArchive = Join-Path $failureRoot 'hostile.zip'
    $failureGate = Join-Path $failureRoot 'allow-parent-exit'
    $failureResult = Join-Path $failureRoot 'portable-update-result.json'
    $failureConsumedResult = Join-Path $failureRoot $consumedResultFileName
    New-PackageFixture $failureTarget '1.0.0' $probeExecutable
    [IO.File]::WriteAllText((Join-Path $failureTarget 'personal-note.txt'), 'keep me')
    $oldExecutableSha256 = Get-Sha256 (Join-Path $failureTarget 'FPVChaseAndTag.exe')
    New-HostileArchive $failureArchive
    $failureParent = Start-HeldApplication (Join-Path $failureTarget 'FPVChaseAndTag.exe') $failureGate
    New-Item -ItemType File -Path $failureGate | Out-Null
    Assert-Equal 0 (Complete-Process $failureParent 10) 'The failure-scenario parent did not exit cleanly.'
    $failureHelper = Copy-IsolatedUpdater $failureRoot
    $failureUpdater = Start-IsolatedUpdater $failureHelper $failureArchive (Get-Sha256 $failureArchive) '1.1.0' $failureTarget $failureParent.Id $failureResult
    $failureExitCode = Complete-Process $failureUpdater 30
    Assert-True ($failureExitCode -ne 0) 'The updater accepted the hostile archive.'
    Wait-ForFileText (Join-Path $failureTarget 'relaunch-result.txt') '1.0.0'
    Assert-Equal $oldExecutableSha256 (Get-Sha256 (Join-Path $failureTarget 'FPVChaseAndTag.exe')) 'The failed update changed the old executable.'
    Assert-Equal 'keep me' ([IO.File]::ReadAllText((Join-Path $failureTarget 'personal-note.txt'))) 'The failed update changed the user file.'
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $failureRoot 'escaped.txt'))) 'The hostile archive escaped its staging directory.'
    $failureManifest = Get-Content -LiteralPath (Join-Path $failureTarget 'MANIFEST.json') -Raw | ConvertFrom-Json
    Assert-Equal '1.0.0' $failureManifest.version 'The failed update changed the installed manifest.'
    Assert-ResultJournal $failureConsumedResult $false $testRoot
    Assert-True (-not (Test-Path -LiteralPath $failureResult)) 'The updater rewrote a consumed failure journal after relaunch.'

    # A valid archive must not replace a managed file that changed after
    # launcher verification. A drifted installation must not be relaunched.
    $driftRoot = Join-Path $testRoot 'drift'
    $driftTarget = Join-Path $driftRoot 'FPV Chase & Tag'
    $driftArchive = Join-Path $driftRoot 'release.zip'
    $driftResult = Join-Path $driftRoot 'portable-update-result.json'
    New-PackageFixture $driftTarget '1.0.0' $probeExecutable
    Copy-Item -LiteralPath $successArchive -Destination $driftArchive
    $driftPath = Join-Path $driftTarget 'probe-version.txt'
    [IO.File]::WriteAllText($driftPath, '9.9.9')
    $driftUpdater = Start-IsolatedUpdater $failureHelper $driftArchive (Get-Sha256 $driftArchive) '1.1.0' $driftTarget $failureParent.Id $driftResult
    Assert-Equal 4 (Complete-Process $driftUpdater 30) 'The updater replaced a changed managed file.'
    Assert-Equal '9.9.9' ([IO.File]::ReadAllText($driftPath)) 'Rollback did not retain the exact original bytes.'
    $driftJournal = Get-Content -LiteralPath $driftResult -Raw | ConvertFrom-Json
    Assert-Equal 'installFailed' $driftJournal.state 'The drifted installation was reported as updated.'
    Assert-Equal 'package-validation-failed' $driftJournal.reasonCode 'The failed verification was not reported.'
    Assert-Equal $false $driftJournal.relaunchSucceeded 'The updater relaunched an unverified package.'
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $driftTarget 'relaunch-result.txt'))) 'A drifted probe ran.'

    Write-Host 'PASS SIMULATION / DEMO portable updater process lifecycle: readiness, parent wait, lock retry, Unicode path, replacement, relaunch, rollback, drift refusal and journal.'
}
finally {
    foreach ($process in $trackedProcesses) {
        try {
            if (-not $process.HasExited) { $process.Kill($true) }
        }
        catch [InvalidOperationException] { }
        finally { $process.Dispose() }
    }
}
