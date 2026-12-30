#requires -Version 7.4

[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release',

    [switch] $SkipBuild,

    [ValidateRange(60, 115)]
    [int] $ClientDurationSeconds = 60,

    [ValidateRange(65, 120)]
    [int] $HostDurationSeconds = 70
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Write-Host 'SIMULATION / DEMO — LOCAL TWO-PROCESS LOBBY SOAK — NO GAME DATA'
Write-Host 'This dedicated harness does not validate a real game or Internet multiplayer session.'

if ($HostDurationSeconds -lt $ClientDurationSeconds + 5) {
    throw 'The host probe must outlive the client probe by at least five seconds.'
}

$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$runId = '{0}-{1}' -f [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ'), [Guid]::NewGuid().ToString('N')
$artifactRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\tests\private-match-lobby-soak'))
$runRoot = [IO.Path]::GetFullPath((Join-Path $artifactRoot $runId))
$projectPrefix = $projectRoot + [IO.Path]::DirectorySeparatorChar
if (-not $runRoot.StartsWith($projectPrefix, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Refusing to write soak artifacts outside the repository: $runRoot"
}
New-Item -ItemType Directory -Path $runRoot -Force | Out-Null
Write-Host "ARTIFACTS=$runRoot"

$localDotnet = Join-Path $projectRoot '.dotnet\dotnet.exe'
$dotnet = if (Test-Path -LiteralPath $localDotnet -PathType Leaf) { $localDotnet } else { 'dotnet' }
$packageScript = Join-Path $PSScriptRoot 'package-private-match-test.ps1'
$signalingProject = Join-Path $projectRoot 'src\FPVChaseAndTag.Signaling\FPVChaseAndTag.Signaling.csproj'
$privateMatchRoot = Join-Path $projectRoot 'artifacts\package\private-match-test\publish'
$privateMatchExecutable = Join-Path $privateMatchRoot 'FPVChaseAndTag-PrivateMatchTest.exe'
$signalingExecutable = Join-Path $projectRoot "src\FPVChaseAndTag.Signaling\bin\$Configuration\net10.0\FPVChaseAndTag.Signaling.exe"

$serviceOutput = Join-Path $runRoot 'service.out.txt'
$serviceError = Join-Path $runRoot 'service.err.txt'
$hostOutput = Join-Path $runRoot 'host.out.txt'
$hostError = Join-Path $runRoot 'host.err.txt'
$clientOutput = Join-Path $runRoot 'client.out.txt'
$clientError = Join-Path $runRoot 'client.err.txt'
$hostReportPath = Join-Path $runRoot 'host.json'
$clientReportPath = Join-Path $runRoot 'client.json'
$invitationPath = Join-Path $runRoot 'invite.private'
$summaryPath = Join-Path $runRoot 'soak-summary.json'
$hostReportArgument = [IO.Path]::GetRelativePath($privateMatchRoot, $hostReportPath)
$clientReportArgument = [IO.Path]::GetRelativePath($privateMatchRoot, $clientReportPath)
$invitationArgument = [IO.Path]::GetRelativePath($privateMatchRoot, $invitationPath)

function Stop-OwnedProcess {
    param([Diagnostics.Process] $Process)

    if ($null -eq $Process) {
        return
    }
    try {
        if (-not $Process.HasExited) {
            $Process.Kill($true)
            [void] $Process.WaitForExit(5000)
        }
    }
    catch {
        # Best-effort cleanup is deliberately limited to the exact processes
        # created by this invocation.
    }
}

function Assert-SoakCondition {
    param(
        [bool] $Condition,
        [string] $Message
    )

    if (-not $Condition) {
        throw "SOAK_ASSERTION_FAILED: $Message"
    }
}

function Read-SoakReport {
    param([string] $Path)

    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "SOAK_ASSERTION_FAILED: expected report was not written: $Path"
    }
    try {
        return [IO.File]::ReadAllText($Path) | ConvertFrom-Json
    }
    catch {
        throw "SOAK_ASSERTION_FAILED: report is not valid JSON: $Path"
    }
}

function Get-OptionalJsonValue {
    param(
        [object] $InputObject,
        [string] $Name
    )

    $property = $InputObject.PSObject.Properties[$Name]
    if ($null -eq $property) {
        return $null
    }
    return $property.Value
}

function Wait-ForSignalingPort {
    param(
        [Diagnostics.Process] $Process,
        [string] $OutputPath
    )

    $readyWait = [Diagnostics.Stopwatch]::StartNew()
    while ($readyWait.Elapsed -lt [TimeSpan]::FromSeconds(30)) {
        if ($Process.HasExited) {
            throw "The local signaling service exited before becoming ready with code $($Process.ExitCode)."
        }
        if (Test-Path -LiteralPath $OutputPath -PathType Leaf) {
            $match = Select-String -LiteralPath $OutputPath -Pattern '^SIGNALING_READY_PORT=([0-9]{1,5})$' |
                Select-Object -Last 1
            if ($null -ne $match) {
                $port = [int] $match.Matches[0].Groups[1].Value
                if ($port -ge 1 -and $port -le 65535) {
                    return $port
                }
            }
        }
        Start-Sleep -Milliseconds 100
    }
    throw 'The local signaling service did not become ready within 30 seconds.'
}

function Wait-ForInvitation {
    param(
        [Diagnostics.Process] $Process,
        [string] $Path
    )

    $invitationWait = [Diagnostics.Stopwatch]::StartNew()
    while ($invitationWait.Elapsed -lt [TimeSpan]::FromSeconds(30)) {
        if ($Process.HasExited) {
            throw "The host probe exited before producing its invitation with code $($Process.ExitCode)."
        }
        if (Test-Path -LiteralPath $Path -PathType Leaf) {
            $length = (Get-Item -LiteralPath $Path).Length
            if ($length -gt 0) {
                return
            }
        }
        Start-Sleep -Milliseconds 100
    }
    throw 'The host probe did not produce an invitation within 30 seconds.'
}

$serviceProcess = $null
$hostProcess = $null
$clientProcess = $null
$passed = $false

try {
    if (-not $SkipBuild) {
        & $packageScript -Configuration $Configuration
        if ($LASTEXITCODE -ne 0) {
            throw "The private-match probe package failed with exit code $LASTEXITCODE."
        }
        & $dotnet build $signalingProject `
            --configuration $Configuration `
            --nologo `
            -p:NuGetAudit=false `
            -m:1
        if ($LASTEXITCODE -ne 0) {
            throw "The signaling service build failed with exit code $LASTEXITCODE."
        }
    }

    foreach ($requiredFile in @($privateMatchExecutable, $signalingExecutable)) {
        if (-not (Test-Path -LiteralPath $requiredFile -PathType Leaf)) {
            throw "Required local soak executable is missing: $requiredFile"
        }
    }

    $serviceProcess = Start-Process `
        -FilePath $signalingExecutable `
        -ArgumentList @('--urls', 'http://127.0.0.1:0', '--allow-insecure-loopback') `
        -WorkingDirectory (Split-Path -Parent $signalingExecutable) `
        -RedirectStandardOutput $serviceOutput `
        -RedirectStandardError $serviceError `
        -WindowStyle Hidden `
        -PassThru
    $port = Wait-ForSignalingPort -Process $serviceProcess -OutputPath $serviceOutput
    $endpoint = "http://127.0.0.1:$port"

    $runClock = [Diagnostics.Stopwatch]::StartNew()
    $hostStartedAtMilliseconds = $runClock.Elapsed.TotalMilliseconds
    $hostProcess = Start-Process `
        -FilePath $privateMatchExecutable `
        -ArgumentList @(
            'connection-host',
            '--endpoint', $endpoint,
            '--invite-out', $invitationArgument,
            '--report', $hostReportArgument,
            '--duration-seconds', $HostDurationSeconds.ToString([Globalization.CultureInfo]::InvariantCulture),
            '--timeout-minutes', '3') `
        -WorkingDirectory $privateMatchRoot `
        -RedirectStandardOutput $hostOutput `
        -RedirectStandardError $hostError `
        -WindowStyle Hidden `
        -PassThru

    Wait-ForInvitation -Process $hostProcess -Path $invitationPath

    $clientStartedAtMilliseconds = $runClock.Elapsed.TotalMilliseconds
    $clientProcess = Start-Process `
        -FilePath $privateMatchExecutable `
        -ArgumentList @(
            'connection-client',
            '--invite', $invitationArgument,
            '--report', $clientReportArgument,
            '--duration-seconds', $ClientDurationSeconds.ToString([Globalization.CultureInfo]::InvariantCulture),
            '--allow-insecure-loopback', 'true',
            '--timeout-minutes', '3') `
        -WorkingDirectory $privateMatchRoot `
        -RedirectStandardOutput $clientOutput `
        -RedirectStandardError $clientError `
        -WindowStyle Hidden `
        -PassThru

    $hostElapsedSeconds = $null
    $clientElapsedSeconds = $null
    $processDeadline = [TimeSpan]::FromSeconds($HostDurationSeconds + 30)
    while ($null -eq $hostElapsedSeconds -or $null -eq $clientElapsedSeconds) {
        if ($null -eq $hostElapsedSeconds -and $hostProcess.HasExited) {
            $hostElapsedSeconds = ($runClock.Elapsed.TotalMilliseconds - $hostStartedAtMilliseconds) / 1000
            $hostProcess.WaitForExit()
        }
        if ($null -eq $clientElapsedSeconds -and $clientProcess.HasExited) {
            $clientElapsedSeconds = ($runClock.Elapsed.TotalMilliseconds - $clientStartedAtMilliseconds) / 1000
            $clientProcess.WaitForExit()
        }
        if ($runClock.Elapsed -gt $processDeadline) {
            throw "The probe processes did not finish within $($processDeadline.TotalSeconds) seconds."
        }
        if ($null -eq $hostElapsedSeconds -or $null -eq $clientElapsedSeconds) {
            Start-Sleep -Milliseconds 100
        }
    }

    $hostExitCode = $hostProcess.ExitCode
    $clientExitCode = $clientProcess.ExitCode
    $hostReport = Read-SoakReport -Path $hostReportPath
    $clientReport = Read-SoakReport -Path $clientReportPath
    $hostFailure = Get-OptionalJsonValue -InputObject $hostReport -Name 'failureCode'
    $clientFailure = Get-OptionalJsonValue -InputObject $clientReport -Name 'failureCode'
    $clientConsole = [IO.File]::ReadAllText($clientOutput)

    Assert-SoakCondition ($clientExitCode -eq 0) "client exited with code $clientExitCode"
    Assert-SoakCondition ($hostExitCode -eq 1) "host must report the orderly peer stop as incomplete, exit code was $hostExitCode"
    Assert-SoakCondition ([string] $clientReport.outcome -ceq 'cancelled') "client outcome was $($clientReport.outcome)"
    Assert-SoakCondition ([string] $clientFailure -ceq 'cancelled') "client failure code was $clientFailure"
    Assert-SoakCondition ([string] $hostReport.outcome -ceq 'incomplete') "host outcome was $($hostReport.outcome)"
    Assert-SoakCondition ($null -eq $hostFailure) "host failure code was $hostFailure"
    Assert-SoakCondition ($clientElapsedSeconds -ge 59) "client stopped after only $([Math]::Round($clientElapsedSeconds, 3)) seconds"
    Assert-SoakCondition ($hostElapsedSeconds -ge 59) "host stopped after only $([Math]::Round($hostElapsedSeconds, 3)) seconds"
    Assert-SoakCondition ([bool] $clientReport.peerAuthenticated) 'client did not authenticate the host'
    Assert-SoakCondition ([bool] $clientReport.encryptionVerified) 'client did not verify encryption'
    Assert-SoakCondition ([bool] $hostReport.peerAuthenticated) 'host did not authenticate the client'
    Assert-SoakCondition ([bool] $hostReport.encryptionVerified) 'host did not verify encryption'
    Assert-SoakCondition ([int] $clientReport.clockSamples -ge 4) "client accepted only $($clientReport.clockSamples) clock samples"
    Assert-SoakCondition ([int] $hostReport.clockSamples -ge 4) "host accepted only $($hostReport.clockSamples) clock samples"
    Assert-SoakCondition ([int] $clientReport.authoritativeStates -ge 1) 'client received no authoritative state'
    Assert-SoakCondition ([int] $hostReport.authoritativeStates -ge 1) 'host produced no authoritative state'
    Assert-SoakCondition ([string] $clientReport.finalPhase -ceq 'Lobby') "client final phase was $($clientReport.finalPhase)"
    Assert-SoakCondition ([string] $hostReport.finalPhase -ceq 'Lobby') "host final phase was $($hostReport.finalPhase)"
    Assert-SoakCondition ($clientConsole -match '(?m)^CONNECTION_PROBE=passed\r?$') 'client probe did not print its pass marker'

    $summary = [ordered]@{
        schemaVersion = 1
        label = 'SIMULATION / DEMO — LOCAL TWO-PROCESS LOBBY SOAK — NO GAME DATA'
        result = 'passed'
        observedRealGame = $false
        observedInternetMultiplayer = $false
        clientDurationSeconds = [Math]::Round($clientElapsedSeconds, 3)
        hostDurationSeconds = [Math]::Round($hostElapsedSeconds, 3)
        clientExitCode = $clientExitCode
        hostExitCode = $hostExitCode
        clientClockSamples = [int] $clientReport.clockSamples
        hostClockSamples = [int] $hostReport.clockSamples
        clientAuthoritativeStates = [int] $clientReport.authoritativeStates
        hostAuthoritativeStates = [int] $hostReport.authoritativeStates
        finalPhase = 'Lobby'
        reports = @('client.json', 'host.json')
    }
    [IO.File]::WriteAllText(
        $summaryPath,
        ($summary | ConvertTo-Json -Depth 4) + [Environment]::NewLine,
        [Text.UTF8Encoding]::new($false))
    $passed = $true
}
finally {
    Stop-OwnedProcess -Process $clientProcess
    Stop-OwnedProcess -Process $hostProcess
    Stop-OwnedProcess -Process $serviceProcess

    # Invitation material is a short-lived credential, not a diagnostic
    # artifact. Preserve every non-secret report/log while deleting this one
    # generated file from the already-bounded run directory.
    if (Test-Path -LiteralPath $invitationPath -PathType Leaf) {
        Remove-Item -LiteralPath $invitationPath -Force -ErrorAction SilentlyContinue
    }
}

if ($passed) {
    Write-Host "PASS local private-match lobby soak: $runRoot"
    Write-Host 'LIMITATION this SIMULATION / DEMO proves only a local two-process encrypted lobby; it is not real-game or Internet multiplayer validation.'
}
