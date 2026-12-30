[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$artifactRoot = [System.IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\tests\gns-security'))
. (Join-Path $PSScriptRoot 'NetworkingDemoRuntime.ps1')
. (Join-Path $PSScriptRoot 'NativeProcessDiagnostics.ps1')

$runName = '{0}-{1}' -f [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ'), [Guid]::NewGuid().ToString('N')
$runRoot = [System.IO.Path]::GetFullPath((Join-Path $artifactRoot $runName))
if (-not $runRoot.StartsWith($artifactRoot + [System.IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Refusing to create a security test outside the artifact root.'
}

New-Item -ItemType Directory -Path $runRoot -Force | Out-Null
$demo = New-NetworkingDemoRuntime -ProjectRoot $projectRoot -RunRoot $runRoot
$invitation = Join-Path $runRoot 'invitation.private'
$tamperedInvitation = Join-Path $runRoot 'invitation-wrong-identity.private'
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
    $hostProcess = Start-Process -FilePath $demo -ArgumentList @('host', ('"' + $invitation + '"')) `
        -WorkingDirectory (Split-Path -Parent $demo) `
        -RedirectStandardOutput $hostOut -RedirectStandardError $hostErr -WindowStyle Hidden -PassThru

    $readyTimer = [Diagnostics.Stopwatch]::StartNew()
    while (-not (Test-Path -LiteralPath $invitation -PathType Leaf)) {
        if ($hostProcess.HasExited) {
            $hostProcess.WaitForExit()
            $hostProcess.Refresh()
            $hostSummary = Get-SafeFailureSummary (Read-TestLog $hostErr)
            throw "The security-test host exited before creating its invitation (exit $($hostProcess.ExitCode), host=$hostSummary)."
        }
        if ($readyTimer.Elapsed -ge [TimeSpan]::FromSeconds(10)) {
            throw 'The security-test host did not become ready within 10 seconds.'
        }
        Start-Sleep -Milliseconds 25
    }
    $readyTimer.Stop()

    $encoded = Get-Content -LiteralPath $invitation -Raw
    $replacement = [Uri]::EscapeDataString('str:unexpected-host')
    $tampered = [Text.RegularExpressions.Regex]::Replace(
        $encoded,
        '(?<=&hostidentity=)[^&]+',
        $replacement,
        [Text.RegularExpressions.RegexOptions]::CultureInvariant)
    if ($tampered -eq $encoded) {
        throw 'Unable to create the wrong-identity security fixture.'
    }
    [IO.File]::WriteAllText($tamperedInvitation, $tampered, [Text.UTF8Encoding]::new($false))

    $clientProcess = Start-Process -FilePath $demo `
        -ArgumentList @('client', ('"' + $tamperedInvitation + '"')) `
        -WorkingDirectory (Split-Path -Parent $demo) `
        -RedirectStandardOutput $clientOut -RedirectStandardError $clientErr -WindowStyle Hidden -PassThru
    if (-not $clientProcess.WaitForExit(10000)) {
        throw 'The wrong-identity client did not fail within 10 seconds.'
    }
    $clientProcess.WaitForExit()

    $clientLog = (Get-Content -LiteralPath $clientOut -Raw) + [Environment]::NewLine +
        (Get-Content -LiteralPath $clientErr -Raw)
    if ($clientLog.IndexOf('DETAIL=host-identity-mismatch', [StringComparison]::Ordinal) -lt 0) {
        throw 'The client did not reject the authenticated peer whose identity differed from the invitation.'
    }
    if ($clientLog.IndexOf('PASS authenticated client replica', [StringComparison]::Ordinal) -ge 0) {
        throw 'The wrong-identity client unexpectedly entered the application session.'
    }
    foreach ($forbidden in @('fpvchaseandtag://', 'secret=', 'clientcert=')) {
        if ($clientLog.IndexOf($forbidden, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            throw "Security-test logs contain forbidden invitation material: $forbidden"
        }
    }

    Write-Host 'PASS GNS security rejection: a certificate-valid server with the wrong expected identity was rejected before application authentication.'
}
finally {
    Stop-TestProcess $clientProcess
    Stop-TestProcess $hostProcess
    foreach ($path in @($invitation, $tamperedInvitation)) {
        if (Test-Path -LiteralPath $path -PathType Leaf) {
            $resolved = [System.IO.Path]::GetFullPath($path)
            if (-not $resolved.StartsWith($runRoot + [System.IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
                throw 'Refusing to remove a security fixture outside the current test run.'
            }
            Remove-Item -LiteralPath $resolved -Force
        }
    }
}
