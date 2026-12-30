[CmdletBinding()]
param(
    [string] $AppRoot,
    [switch] $NativeAlreadyIce
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Write-Host 'SIMULATION / DEMO - Network Test process checks with synthetic traffic.'

$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$artifactRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\tests\network-test-app'))
$nativeSource = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\research\GameNetworkingSockets.Net\artifacts\native\win-x64'))
$resolvedAppRoot = if ([string]::IsNullOrWhiteSpace($AppRoot)) {
    [IO.Path]::GetFullPath((Join-Path $projectRoot 'src\FPVChaseAndTag.NetworkTest\bin\Release\net10.0-windows\win-x64'))
} else {
    [IO.Path]::GetFullPath($AppRoot)
}
$nativeTarget = $resolvedAppRoot
$app = Join-Path $resolvedAppRoot 'FPVChaseAndTag-NetworkTest.exe'
$service = Join-Path $projectRoot 'src\FPVChaseAndTag.Signaling\bin\Release\net10.0\FPVChaseAndTag.Signaling.exe'

foreach ($binary in @($app, $service, (Join-Path $nativeSource 'GameNetworkingSockets.dll'))) {
    if (-not (Test-Path -LiteralPath $binary -PathType Leaf)) {
        throw "Required network test binary is missing: $binary"
    }
}
if (-not $nativeTarget.Equals($resolvedAppRoot, [StringComparison]::OrdinalIgnoreCase) -and
    -not $nativeTarget.StartsWith($resolvedAppRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Refusing to replace native test binaries outside the app build output.'
}

$runName = '{0}-{1}' -f [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ'), [Guid]::NewGuid().ToString('N')
$runRoot = [IO.Path]::GetFullPath((Join-Path $artifactRoot $runName))
if (-not $runRoot.StartsWith($artifactRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Refusing to create test artifacts outside their bounded root.'
}
New-Item -ItemType Directory -Path $runRoot -Force | Out-Null
$backupRoot = Join-Path $runRoot 'native-backup'
New-Item -ItemType Directory -Path $backupRoot -Force | Out-Null

$nativeFiles = @('GameNetworkingSockets.dll', 'abseil_dll.dll', 'libcrypto-3-x64.dll', 'libprotobuf.dll')
$serviceOut = Join-Path $runRoot 'service.out.txt'
$serviceErr = Join-Path $runRoot 'service.err.txt'
$hostOut = Join-Path $runRoot 'host.out.txt'
$hostErr = Join-Path $runRoot 'host.err.txt'
$clientOut = Join-Path $runRoot 'client.out.txt'
$clientErr = Join-Path $runRoot 'client.err.txt'
$invitation = Join-Path $runRoot 'invitation.private'
$hostReport = Join-Path $runRoot 'host-report.json'
$clientReport = Join-Path $runRoot 'client-report.json'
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
    foreach ($name in $nativeFiles) {
        $target = Join-Path $nativeTarget $name
        if (-not (Test-Path -LiteralPath $target -PathType Leaf)) {
            throw "Native dependency is missing: $name"
        }
        if (-not $NativeAlreadyIce) {
            $source = Join-Path $nativeSource $name
            if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
                throw "Native ICE dependency is missing: $name"
            }
            Copy-Item -LiteralPath $target -Destination (Join-Path $backupRoot $name)
            Copy-Item -LiteralPath $source -Destination $target -Force
        }
    }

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

    $hostProcess = Start-Process -FilePath $app `
        -ArgumentList @(
            '--headless-host', '--endpoint', $readyAddress,
            '--invitation-file', ('"' + $invitation + '"'),
            '--report-file', ('"' + $hostReport + '"')) `
        -RedirectStandardOutput $hostOut -RedirectStandardError $hostErr `
        -WindowStyle Hidden -PassThru

    $invitationDeadline = [DateTime]::UtcNow.AddSeconds(20)
    while (-not (Test-Path -LiteralPath $invitation -PathType Leaf)) {
        if ($hostProcess.HasExited) { throw "The host exited before creating an invitation: $($hostProcess.ExitCode)" }
        if ([DateTime]::UtcNow -ge $invitationDeadline) { throw 'The app invitation timed out.' }
        Start-Sleep -Milliseconds 25
    }

    $env:FPVCT_SIGNALING_CREATION_KEY = $null
    $clientProcess = Start-Process -FilePath $app `
        -ArgumentList @(
            '--headless-client',
            '--invitation-file', ('"' + $invitation + '"'),
            '--report-file', ('"' + $clientReport + '"')) `
        -RedirectStandardOutput $clientOut -RedirectStandardError $clientErr `
        -WindowStyle Hidden -PassThru

    if (-not $clientProcess.WaitForExit(120000)) { throw 'The network test client timed out.' }
    $clientProcess.WaitForExit()
    if (-not $hostProcess.WaitForExit(120000)) { throw 'The network test host timed out.' }
    $hostProcess.WaitForExit()
    # Windows PowerShell 5.1 can leave ExitCode unavailable for a process
    # started with redirected output even after WaitForExit. The signed report
    # assertions below still require both complete success artifacts.
    $clientExitCode = try { $clientProcess.Refresh(); $clientProcess.ExitCode } catch { $null }
    $hostExitCode = try { $hostProcess.Refresh(); $hostProcess.ExitCode } catch { $null }
    if (($null -ne $clientExitCode -and $clientExitCode -ne 0) -or
        ($null -ne $hostExitCode -and $hostExitCode -ne 0)) {
        throw "The network test processes failed: host=$hostExitCode, client=$clientExitCode."
    }

    $hostResult = Get-Content -LiteralPath $hostReport -Raw | ConvertFrom-Json
    $clientResult = Get-Content -LiteralPath $clientReport -Raw | ConvertFrom-Json
    foreach ($result in @($hostResult, $clientResult)) {
        if (-not (@($result.notes) -cmatch '^SIMULATION / DEMO:')) {
            throw 'Both network test reports must identify their synthetic traffic.'
        }
        if ($result.outcome -ne 'passed' -or -not $result.peerAuthenticated -or -not $result.encryptionVerified -or
            -not $result.captureEventSimulated -or -not $result.captureRoleChangeVerified -or
            -not $result.reconnectionVerified -or $result.turnRelayConfigured) {
            throw 'A redacted app report does not prove the complete local scenario.'
        }
        if ($result.initialConnectionPath -notin @('DirectLocal', 'DirectLan')) {
            throw "The local process test reported an unexpected path: $($result.initialConnectionPath)"
        }
    }
    if ($hostResult.reliableAcknowledged -ne 8 -or $hostResult.unreliableAcknowledged -le 0) {
        throw 'The host report is missing reliable or unreliable exchange evidence.'
    }

    $combined = (Get-Content -LiteralPath $hostReport -Raw) + (Get-Content -LiteralPath $clientReport -Raw) +
        (Get-Content -LiteralPath $serviceOut -Raw) + (Get-Content -LiteralPath $serviceErr -Raw)
    foreach ($forbidden in @('accessToken', 'Authorization: Bearer', 'X-FPVCT-Creation-Key', 'str:host-', 'str:client-', $runRoot)) {
        if ($combined.IndexOf($forbidden, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            throw "Network test diagnostics contain forbidden material: $forbidden"
        }
    }

    Write-Host 'PASS portable Network Test app: reliable/unreliable exchange, clock sync, deterministic capture, secure disconnect/reconnect, and redacted reports.'
    Write-Host 'LIMITATION two local processes and loopback signaling do not validate Internet NAT traversal.'
}
finally {
    Stop-TestProcess $clientProcess
    Stop-TestProcess $hostProcess
    Stop-TestProcess $serviceProcess
    foreach ($name in $nativeFiles) {
        $backup = Join-Path $backupRoot $name
        $target = Join-Path $nativeTarget $name
        if (Test-Path -LiteralPath $backup -PathType Leaf) {
            Copy-Item -LiteralPath $backup -Destination $target -Force
        }
    }
    if (Test-Path -LiteralPath $invitation -PathType Leaf) {
        Remove-Item -LiteralPath $invitation -Force
    }
    $env:FPVCT_SIGNALING_CREATION_KEY = $previousCreationKey
}
