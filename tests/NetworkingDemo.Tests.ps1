[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$artifactRoot = [System.IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\tests\networking-demo'))
. (Join-Path $PSScriptRoot 'NetworkingDemoRuntime.ps1')
. (Join-Path $PSScriptRoot 'NativeProcessDiagnostics.ps1')

$runName = '{0}-{1}' -f [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ'), [Guid]::NewGuid().ToString('N')
$runRoot = [System.IO.Path]::GetFullPath((Join-Path $artifactRoot $runName))
if (-not $runRoot.StartsWith($artifactRoot + [System.IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Refusing to create a networking test outside the artifact root.'
}

New-Item -ItemType Directory -Path $runRoot -Force | Out-Null
$demo = New-NetworkingDemoRuntime -ProjectRoot $projectRoot -RunRoot $runRoot
$invitation = Join-Path $runRoot 'invitation.private'
$hostOut = Join-Path $runRoot 'host.out.txt'
$hostErr = Join-Path $runRoot 'host.err.txt'
$clientOut = Join-Path $runRoot 'client.out.txt'
$clientErr = Join-Path $runRoot 'client.err.txt'
$hostProcess = $null
$clientProcess = $null

function Stop-TestProcess {
    param([Diagnostics.Process] $Process)

    if ($null -ne $Process -and -not $Process.HasExited) {
        Stop-Process -Id $Process.Id -Force -ErrorAction SilentlyContinue
        $null = $Process.WaitForExit(5000)
    }
}

try {
    $quotedInvitation = '"' + $invitation + '"'
    $hostProcess = Start-Process -FilePath $demo -ArgumentList @('host', $quotedInvitation) `
        -WorkingDirectory (Split-Path -Parent $demo) `
        -RedirectStandardOutput $hostOut -RedirectStandardError $hostErr -WindowStyle Hidden -PassThru

    $readyTimer = [Diagnostics.Stopwatch]::StartNew()
    while (-not (Test-Path -LiteralPath $invitation -PathType Leaf)) {
        if ($hostProcess.HasExited) {
            $hostProcess.WaitForExit()
            $hostProcess.Refresh()
            $hostSummary = Get-SafeFailureSummary (Read-TestLog $hostErr)
            throw "The host exited before creating its private invitation (exit $($hostProcess.ExitCode), host=$hostSummary)."
        }

        if ($readyTimer.Elapsed -ge [TimeSpan]::FromSeconds(10)) {
            throw 'The host did not create its private invitation within 10 seconds.'
        }

        Start-Sleep -Milliseconds 25
    }
    $readyTimer.Stop()

    $clientProcess = Start-Process -FilePath $demo -ArgumentList @('client', $quotedInvitation) `
        -WorkingDirectory (Split-Path -Parent $demo) `
        -RedirectStandardOutput $clientOut -RedirectStandardError $clientErr -WindowStyle Hidden -PassThru

    if (-not $clientProcess.WaitForExit(25000)) {
        throw 'The networking client did not finish within 25 seconds.'
    }
    $clientProcess.WaitForExit()

    if (-not $hostProcess.WaitForExit(25000)) {
        throw 'The networking host did not finish within 25 seconds.'
    }
    $hostProcess.WaitForExit()

    $clientProcess.Refresh()
    $hostProcess.Refresh()

    $hostText = Read-TestLog $hostOut
    $clientText = Read-TestLog $clientOut
    $hostErrorText = Read-TestLog $hostErr
    $clientErrorText = Read-TestLog $clientErr
    $combinedLog = $hostText + [Environment]::NewLine + $clientText + [Environment]::NewLine +
        $hostErrorText + [Environment]::NewLine + $clientErrorText

    foreach ($forbidden in @('fpvchaseandtag://', 'secret=', 'clientcert=')) {
        if ($combinedLog.IndexOf($forbidden, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            throw "Networking demo logs contain forbidden invitation material: $forbidden"
        }
    }

    if (($null -ne $hostProcess.ExitCode -and $hostProcess.ExitCode -ne 0) -or
        ($null -ne $clientProcess.ExitCode -and $clientProcess.ExitCode -ne 0)) {
        $hostSummary = Get-SafeFailureSummary $hostErrorText
        $clientSummary = Get-SafeFailureSummary $clientErrorText
        throw "Networking demo failed (hostExit=$($hostProcess.ExitCode), clientExit=$($clientProcess.ExitCode), host=$hostSummary, client=$clientSummary)."
    }

    foreach ($required in @(
        'SIMULATION / DEMO',
        'TRANSPORT=GameNetworkingSockets Direct Authenticated',
        'NATIVE_PEER_AUTHENTICATED',
        'NATIVE_ENCRYPTION_VERIFIED',
        'NATIVE_AUTHENTICATION_READY',
        'NATIVE_ESTABLISHED_MS=',
        'AUTHENTICATED',
        'CLOCK_SYNCHRONIZED',
        'STATE_ACK=',
        'PASS authenticated two-process authoritative state')) {
        if ($hostText.IndexOf($required, [StringComparison]::Ordinal) -lt 0) {
            $hostSummary = Get-SafeFailureSummary $hostErrorText
            throw "Networking host output is missing required marker '$required' (hostExit=$($hostProcess.ExitCode), host=$hostSummary)."
        }
    }

    foreach ($required in @(
        'SIMULATION / DEMO',
        'TRANSPORT=GameNetworkingSockets Direct Authenticated',
        'NATIVE_PEER_AUTHENTICATED',
        'NATIVE_ENCRYPTION_VERIFIED',
        'NATIVE_AUTHENTICATION_READY',
        'NATIVE_ESTABLISHED_MS=',
        'AUTHENTICATED',
        'CLOCK_SYNCHRONIZED',
        'STATE_APPLIED=',
        'PASS authenticated client replica')) {
        if ($clientText.IndexOf($required, [StringComparison]::Ordinal) -lt 0) {
            $clientSummary = Get-SafeFailureSummary $clientErrorText
            throw "Networking client output is missing required marker '$required' (clientExit=$($clientProcess.ExitCode), client=$clientSummary)."
        }
    }

    Write-Host 'PASS networking demo: two processes authenticated, synchronized and applied one coherent authoritative capture.'
    Write-Host 'PASS transport: GameNetworkingSockets authenticated direct IP channel.'
}
finally {
    Stop-TestProcess $clientProcess
    Stop-TestProcess $hostProcess
    if (Test-Path -LiteralPath $invitation -PathType Leaf) {
        $resolvedInvitation = [System.IO.Path]::GetFullPath($invitation)
        if (-not $resolvedInvitation.StartsWith($runRoot + [System.IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Refusing to remove an invitation outside the current networking test run.'
        }

        Remove-Item -LiteralPath $resolvedInvitation -Force
    }
}
