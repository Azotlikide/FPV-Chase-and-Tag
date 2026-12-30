[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$artifactRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\tests\gns-ice-signaling'))
$service = Join-Path $projectRoot 'src\FPVChaseAndTag.Signaling\bin\Release\net10.0\FPVChaseAndTag.Signaling.exe'
. (Join-Path $PSScriptRoot 'NetworkingDemoRuntime.ps1')
. (Join-Path $PSScriptRoot 'NativeProcessDiagnostics.ps1')

foreach ($binary in @($service)) {
    if (-not (Test-Path -LiteralPath $binary -PathType Leaf)) {
        throw "Required ICE test binary is missing: $binary. Run tools/build-gns-ice.ps1 first."
    }
}

$runName = '{0}-{1}' -f [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ'), [Guid]::NewGuid().ToString('N')
$runRoot = [IO.Path]::GetFullPath((Join-Path $artifactRoot $runName))
if (-not $runRoot.StartsWith($artifactRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Refusing to create ICE test artifacts outside their bounded root.'
}

New-Item -ItemType Directory -Path $runRoot -Force | Out-Null
$demo = New-NetworkingDemoRuntime -ProjectRoot $projectRoot -RunRoot $runRoot
$serviceOut = Join-Path $runRoot 'service.out.txt'
$serviceErr = Join-Path $runRoot 'service.err.txt'
$hostOut = Join-Path $runRoot 'host.out.txt'
$hostErr = Join-Path $runRoot 'host.err.txt'
$clientOut = Join-Path $runRoot 'client.out.txt'
$clientErr = Join-Path $runRoot 'client.err.txt'
$invitation = Join-Path $runRoot 'assisted-invitation.private'
$serviceProcess = $null
$hostProcess = $null
$clientProcess = $null
$previousCreationKey = $env:FPVCT_SIGNALING_CREATION_KEY

function Stop-TestProcess {
    param([Diagnostics.Process] $Process)
    if ($null -ne $Process -and -not $Process.HasExited) {
        Stop-Process -Id $Process.Id -Force -ErrorAction SilentlyContinue
        $null = $Process.WaitForExit(5000)
    }
}

try {
    [byte[]] $creationKeyBytes = New-Object byte[] 32
    $creationKeyGenerator = [Security.Cryptography.RandomNumberGenerator]::Create()
    try {
        $creationKeyGenerator.GetBytes($creationKeyBytes)
    }
    finally {
        $creationKeyGenerator.Dispose()
    }
    $env:FPVCT_SIGNALING_CREATION_KEY = [Convert]::ToBase64String($creationKeyBytes)
    $serviceProcess = Start-Process -FilePath $service `
        -ArgumentList @('--urls', 'http://127.0.0.1:0', '--allow-insecure-loopback') `
        -RedirectStandardOutput $serviceOut -RedirectStandardError $serviceErr `
        -WindowStyle Hidden -PassThru

    $readyAddress = $null
    $readyDeadline = [DateTime]::UtcNow.AddSeconds(15)
    while ($null -eq $readyAddress) {
        if ($serviceProcess.HasExited) { throw 'The signaling service exited before readiness.' }
        if ([DateTime]::UtcNow -ge $readyDeadline) { throw 'The signaling service readiness timed out.' }
        if (Test-Path -LiteralPath $serviceOut -PathType Leaf) {
            $readyLine = Get-Content -LiteralPath $serviceOut |
                Where-Object { $_.StartsWith('SIGNALING_READY_PORT=', [StringComparison]::Ordinal) } |
                Select-Object -First 1
            if ($null -ne $readyLine) {
                $readyPort = $readyLine.Substring('SIGNALING_READY_PORT='.Length)
                $readyAddress = "http://127.0.0.1:$readyPort/"
            }
        }
        if ($null -eq $readyAddress) { Start-Sleep -Milliseconds 25 }
    }

    $quotedInvitation = '"' + $invitation + '"'
    $hostProcess = Start-Process -FilePath $demo `
        -ArgumentList @('ice-host', $quotedInvitation, $readyAddress) `
        -WorkingDirectory (Split-Path -Parent $demo) `
        -RedirectStandardOutput $hostOut -RedirectStandardError $hostErr `
        -WindowStyle Hidden -PassThru

    $invitationDeadline = [DateTime]::UtcNow.AddSeconds(15)
    while (-not (Test-Path -LiteralPath $invitation -PathType Leaf)) {
        if ($hostProcess.HasExited) {
            $hostProcess.WaitForExit()
            $hostProcess.Refresh()
            $hostSummary = Get-SafeFailureSummary (Read-TestLog $hostErr)
            throw "The ICE host exited before producing its private invitation (exit $($hostProcess.ExitCode), host=$hostSummary)."
        }
        if ([DateTime]::UtcNow -ge $invitationDeadline) { throw 'The ICE host invitation timed out.' }
        Start-Sleep -Milliseconds 25
    }

    # The invited peer needs only its per-room capability. Do not let the
    # client inherit the service administrator's room-creation key.
    $env:FPVCT_SIGNALING_CREATION_KEY = $null
    $clientProcess = Start-Process -FilePath $demo `
        -ArgumentList @('ice-client', $quotedInvitation) `
        -WorkingDirectory (Split-Path -Parent $demo) `
        -RedirectStandardOutput $clientOut -RedirectStandardError $clientErr `
        -WindowStyle Hidden -PassThru

    if (-not $clientProcess.WaitForExit(40000)) { throw 'The ICE client did not finish within 40 seconds.' }
    $clientProcess.WaitForExit()
    if (-not $hostProcess.WaitForExit(40000)) { throw 'The ICE host did not finish within 40 seconds.' }
    $hostProcess.WaitForExit()
    # Windows PowerShell 5.1 can leave ExitCode unavailable for a process
    # started with redirected output even after WaitForExit. The mandatory
    # authenticated/encrypted completion markers below remain authoritative.
    $clientExitCode = try { $clientProcess.Refresh(); $clientProcess.ExitCode } catch { $null }
    $hostExitCode = try { $hostProcess.Refresh(); $hostProcess.ExitCode } catch { $null }
    if (($null -ne $clientExitCode -and $clientExitCode -ne 0) -or
        ($null -ne $hostExitCode -and $hostExitCode -ne 0)) {
        throw "The native ICE peers failed: host=$hostExitCode, client=$clientExitCode."
    }

    $combinedLog = (Get-Content -LiteralPath $hostOut -Raw) + [Environment]::NewLine +
        (Get-Content -LiteralPath $clientOut -Raw) + [Environment]::NewLine +
        (Get-Content -LiteralPath $hostErr -Raw) + [Environment]::NewLine +
        (Get-Content -LiteralPath $clientErr -Raw) + [Environment]::NewLine +
        (Get-Content -LiteralPath $serviceOut -Raw) + [Environment]::NewLine +
        (Get-Content -LiteralPath $serviceErr -Raw)
    foreach ($required in @(
        'TRANSPORT=GameNetworkingSockets ICE Custom Signaling Authenticated',
        'CLIENT_CREATION_KEY_ABSENT',
        'NATIVE_PEER_AUTHENTICATED',
        'NATIVE_ENCRYPTION_VERIFIED',
        'PASS native ICE host exchanged encrypted game data outside signaling',
        'PASS native ICE client exchanged encrypted game data outside signaling')) {
        if ($combinedLog.IndexOf($required, [StringComparison]::Ordinal) -lt 0) {
            throw "The native ICE log is missing: $required"
        }
    }
    foreach ($forbidden in @('accessToken', 'Authorization: Bearer', 'X-FPVCT-Creation-Key', 'FAIL code=')) {
        if ($combinedLog.IndexOf($forbidden, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            throw "The native ICE logs contain forbidden material: $forbidden"
        }
    }

    Write-Host 'PASS native GNS ICE custom signaling: two processes authenticated, negotiated through WebSocket, and exchanged encrypted game data outside signaling.'
    Write-Host 'LIMITATION loopback signaling and two local processes do not validate distinct Internet networks or restrictive NAT.'
}
finally {
    Stop-TestProcess $clientProcess
    Stop-TestProcess $hostProcess
    Stop-TestProcess $serviceProcess
    if (Test-Path -LiteralPath $invitation -PathType Leaf) {
        Remove-Item -LiteralPath $invitation -Force
    }
    $env:FPVCT_SIGNALING_CREATION_KEY = $previousCreationKey
}
