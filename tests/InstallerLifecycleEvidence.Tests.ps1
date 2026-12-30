#requires -Version 7.4

[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
. (Join-Path $root 'tools\InstallerLifecycleEvidence.ps1')

$testRoot = [IO.Path]::GetFullPath((Join-Path $root "artifacts\tests\installer-evidence-$([Guid]::NewGuid().ToString('N'))"))
$allowedRoot = [IO.Path]::GetFullPath((Join-Path $root 'artifacts\tests')) + [IO.Path]::DirectorySeparatorChar
if (-not $testRoot.StartsWith($allowedRoot, [StringComparison]::OrdinalIgnoreCase) -or
    -not [IO.Path]::GetFileName($testRoot).StartsWith('installer-evidence-', [StringComparison]::Ordinal)) {
    throw 'Installer evidence test root escaped artifacts/tests.'
}

try {
    New-Item -ItemType Directory -Path $testRoot -Force | Out-Null
    $installLog = Join-Path $testRoot 'install.log'
    $upgradeLog = Join-Path $testRoot 'upgrade.log'
    $uninstallLog = Join-Path $testRoot 'uninstall.log'
    $fixturePath = 'C:\ProgramData\FPVCT-Fixture\file.bin'
    [IO.File]::WriteAllLines($installLog, @($fixturePath) + @(0..220 | ForEach-Object { "install-$_" }))
    [IO.File]::WriteAllLines($upgradeLog, @(0..220 | ForEach-Object { "upgrade-$_" }))
    [IO.File]::WriteAllLines($uninstallLog, @(0..220 | ForEach-Object { "uninstall-$_" }))

    $missing = Read-BoundedInstallerLog -Path (Join-Path $testRoot 'missing.log')
    if ($missing.Present -or -not $missing.Available -or $missing.Text -ne '') {
        throw 'Missing installer logs must produce a safe empty result.'
    }

    $lockedStream = [IO.FileStream]::new(
        $uninstallLog,
        [IO.FileMode]::Open,
        [IO.FileAccess]::ReadWrite,
        [IO.FileShare]::None)
    try {
        $timer = [Diagnostics.Stopwatch]::StartNew()
        $locked = Read-BoundedInstallerLog `
            -Path $uninstallLog `
            -RetryMilliseconds 120 `
            -RetryDelayMilliseconds 25
        $timer.Stop()
        if (-not $locked.Present -or $locked.Available -or $locked.Text -ne '' -or $timer.ElapsedMilliseconds -gt 1000) {
            throw 'Locked installer logs must fail closed within the bounded retry.'
        }

        $partial = Get-RedactedInstallerLogEvidence -Logs @(
            [pscustomobject]@{ Label = 'install'; Path = $installLog }
            [pscustomobject]@{ Label = 'upgrade'; Path = $upgradeLog }
            [pscustomobject]@{ Label = 'uninstall'; Path = $uninstallLog }
        ) -MaximumLinesPerLog 20 -RetryMilliseconds 120
        if ($partial.Complete -or
            $partial.StatusCodes -notcontains 'uninstall-unavailable' -or
            $partial.Lines -notcontains 'LOG_UNAVAILABLE_AFTER_BOUNDED_RETRY') {
            throw 'A locked phase log must remain explicit without throwing or hiding other phases.'
        }
    }
    finally {
        $lockedStream.Dispose()
    }

    $complete = Get-RedactedInstallerLogEvidence -Logs @(
        [pscustomobject]@{ Label = 'install'; Path = $installLog }
        [pscustomobject]@{ Label = 'upgrade'; Path = $upgradeLog }
        [pscustomobject]@{ Label = 'uninstall'; Path = $uninstallLog }
    ) -MaximumLinesPerLog 20
    $completeText = $complete.Lines -join [Environment]::NewLine
    if (-not $complete.Complete -or
        $complete.StatusCodes.Count -ne 3 -or
        $completeText.Contains('FPVCT-Fixture', [StringComparison]::OrdinalIgnoreCase) -or
        -not $completeText.Contains('<path>', [StringComparison]::Ordinal) -or
        -not $completeText.Contains('install-220', [StringComparison]::Ordinal) -or
        -not $completeText.Contains('upgrade-220', [StringComparison]::Ordinal) -or
        -not $completeText.Contains('uninstall-220', [StringComparison]::Ordinal) -or
        $complete.Lines.Count -gt 70) {
        throw 'Installer evidence must redact paths and preserve bounded head/tail context for every phase.'
    }

    $truncated = Read-BoundedInstallerLog -Path $installLog -MaximumCharacters 16
    if (-not $truncated.Available -or -not $truncated.Truncated -or $truncated.Text.Length -ne 16) {
        throw 'Oversized installer logs must be read only to the configured bound.'
    }

    $missingPayload = Join-Path $testRoot 'already-removed'
    if (-not (Wait-InstallerPayloadRemoved -Path $missingPayload -TimeoutMilliseconds 0)) {
        throw 'An absent installer payload must be accepted immediately.'
    }

    $emptyPayload = Join-Path $testRoot 'empty-payload'
    New-Item -ItemType Directory -Path $emptyPayload | Out-Null
    if (-not (Wait-InstallerPayloadRemoved -Path $emptyPayload -TimeoutMilliseconds 500 -PollMilliseconds 25)) {
        throw 'A stably empty installer directory must be accepted.'
    }

    $nonDirectoryPayload = Join-Path $testRoot 'payload-is-file'
    [IO.File]::WriteAllText($nonDirectoryPayload, 'not a directory')
    if (Wait-InstallerPayloadRemoved -Path $nonDirectoryPayload -TimeoutMilliseconds 100 -PollMilliseconds 25) {
        throw 'A payload root replaced by a file must fail closed.'
    }

    $delayedPayload = Join-Path $testRoot 'delayed payload Été 東京'
    New-Item -ItemType Directory -Path $delayedPayload | Out-Null
    $delayedEntry = Join-Path $delayedPayload '_unins-done.tmp'
    [IO.File]::WriteAllText($delayedEntry, 'deferred self-cleanup')
    $workerScript = Join-Path $testRoot 'delayed cleanup worker.ps1'
    $workerSource = @'
param(
    [Parameter(Mandatory)][string] $Target,
    [Parameter(Mandatory)][string] $DirectoryArgument,
    [Parameter(Mandatory)][string] $LogArgument
)
$ErrorActionPreference = 'Stop'
if ($DirectoryArgument -cne '/DIR=R:\Jeux été 東京\Pilot' -or $LogArgument -cne '/LOG=D:\Release checks\install.log') {
    throw 'An installer argument was split or altered.'
}
if (-not [IO.Path]::GetFullPath($Target).StartsWith($PSScriptRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or
    [IO.Path]::GetFileName($Target) -cne '_unins-done.tmp') { throw 'Unsafe test worker target.' }
Start-Sleep -Milliseconds 250
Remove-Item -LiteralPath $Target -Force -ErrorAction Stop
'@
    [IO.File]::WriteAllText($workerScript, $workerSource, [Text.UTF8Encoding]::new($false))
    $shell = Join-Path $PSHOME 'pwsh.exe'
    if (-not (Test-Path -LiteralPath $shell -PathType Leaf)) {
        $shell = (Get-Process -Id $PID).Path
    }
    $worker = Start-InstallerLifecycleProcess `
        -FilePath $shell `
        -Arguments @('-NoProfile', '-NonInteractive', '-File', $workerScript, '-Target', $delayedEntry,
            '-DirectoryArgument', '/DIR=R:\Jeux été 東京\Pilot', '-LogArgument', '/LOG=D:\Release checks\install.log')
    try {
        $delayedTimer = [Diagnostics.Stopwatch]::StartNew()
        $delayedRemoved = Wait-InstallerPayloadRemoved `
            -Path $delayedPayload `
            -TimeoutMilliseconds 5000 `
            -PollMilliseconds 25
        $delayedTimer.Stop()
        if (-not $delayedRemoved -or $delayedTimer.ElapsedMilliseconds -lt 200 -or $delayedTimer.ElapsedMilliseconds -gt 4500) {
            throw 'Deferred uninstaller self-cleanup must be observed within the bounded wait.'
        }
        if (-not $worker.WaitForExit(5000)) {
            throw 'Deferred cleanup worker exceeded its bounded exit wait.'
        }
        $worker.WaitForExit()
        if ($worker.ExitCode -ne 0) {
            throw 'Deferred cleanup worker failed.'
        }
    }
    finally {
        if (-not $worker.HasExited) {
            Stop-Process -Id $worker.Id -Force -ErrorAction SilentlyContinue
            $null = $worker.WaitForExit(5000)
        }
        $worker.Dispose()
    }

    $persistentPayload = Join-Path $testRoot 'persistent-payload'
    New-Item -ItemType Directory -Path $persistentPayload | Out-Null
    $persistentEntry = Join-Path $persistentPayload 'leftover.bin'
    [IO.File]::WriteAllText($persistentEntry, 'must remain observable')
    $sentinel = Join-Path $persistentPayload 'local notes.txt'
    [IO.File]::WriteAllText($sentinel, 'disposable CI sentinel')
    if (-not (Test-InstallerSentinel -Path $sentinel) -or
        (Wait-InstallerPayloadRemoved -Path $persistentPayload -PreservedFileName 'local notes.txt' -TimeoutMilliseconds 50 -PollMilliseconds 10)) {
        throw 'A foreign file must not hide a managed leftover.'
    }
    $persistentTimer = [Diagnostics.Stopwatch]::StartNew()
    $persistentRemoved = Wait-InstallerPayloadRemoved `
        -Path $persistentPayload `
        -TimeoutMilliseconds 150 `
        -PollMilliseconds 25
    $persistentTimer.Stop()
    if ($persistentRemoved -or
        -not (Test-Path -LiteralPath $persistentEntry -PathType Leaf) -or
        $persistentTimer.ElapsedMilliseconds -gt 1000) {
        throw 'A persistent payload must fail closed within the bounded wait.'
    }
    Remove-Item -LiteralPath $persistentEntry
    if (-not (Wait-InstallerPayloadRemoved -Path $persistentPayload -PreservedFileName 'local notes.txt' -TimeoutMilliseconds 500 -PollMilliseconds 25) -or
        -not (Test-InstallerSentinel -Path $sentinel)) {
        throw 'Only the expected surviving local file may remain.'
    }
    [IO.File]::WriteAllText($sentinel, 'disposable CI sentineX')
    if (Test-InstallerSentinel -Path $sentinel) { throw 'Same-length sentinel drift was accepted.' }
    Write-Host 'PASS SIMULATION / DEMO spaced Unicode arguments, alternate drive strings and surviving user files.'

    $cleanupRoot = Join-Path $testRoot 'cleanup'
    New-Item -ItemType Directory -Path $cleanupRoot | Out-Null
    $cleanupEntry = Join-Path $cleanupRoot 'entry.txt'
    [IO.File]::WriteAllText($cleanupEntry, 'bounded cleanup')
    $cleanupLock = [IO.FileStream]::new(
        $cleanupEntry,
        [IO.FileMode]::Open,
        [IO.FileAccess]::ReadWrite,
        [IO.FileShare]::None)
    try {
        $cleanupOutput = @(Remove-InstallerDirectoryWithRetry `
            -Path $cleanupRoot `
            -RetryMilliseconds 0 `
            -ErrorAction Continue `
            2>&1)
        if ($cleanupOutput.Count -ne 1 -or
            $cleanupOutput[0] -is [Management.Automation.ErrorRecord] -or
            [bool] $cleanupOutput[0]) {
            throw 'A locked disposable directory must report incomplete cleanup without throwing.'
        }
    }
    finally {
        $cleanupLock.Dispose()
    }
    if (-not (Remove-InstallerDirectoryWithRetry -Path $cleanupRoot) -or (Test-Path -LiteralPath $cleanupRoot)) {
        throw 'Disposable installer evidence cleanup did not remove its exact bounded target.'
    }

    Write-Host 'PASS installer lifecycle evidence: locked logs retry safely, redact paths, and retain every bounded phase.'
}
finally {
    if (Test-Path -LiteralPath $testRoot -PathType Container) {
        $resolved = [IO.Path]::GetFullPath($testRoot)
        if ($resolved.StartsWith($allowedRoot, [StringComparison]::OrdinalIgnoreCase) -and
            [IO.Path]::GetFileName($resolved).StartsWith('installer-evidence-', [StringComparison]::Ordinal)) {
            Remove-Item -LiteralPath $resolved -Recurse -Force
        }
    }
}

$global:LASTEXITCODE = 0
