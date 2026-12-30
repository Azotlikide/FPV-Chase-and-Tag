[CmdletBinding()]
param(
    [string] $AppRoot
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$workerRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'deploy\cloudflare-signaling'))
$artifactRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\tests\cloudflare-signaling'))
$resolvedAppRoot = if ([string]::IsNullOrWhiteSpace($AppRoot)) {
    [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\package\network-test\publish'))
} else {
    [IO.Path]::GetFullPath($AppRoot)
}
$app = Join-Path $resolvedAppRoot 'FPVChaseAndTag-NetworkTest.exe'
$npx = (Get-Command 'npx.cmd' -ErrorAction Stop).Source

foreach ($path in @($app, (Join-Path $workerRoot 'node_modules\wrangler\bin\wrangler.js'))) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required Cloudflare compatibility test dependency is missing: $path"
    }
}
if (-not $artifactRoot.StartsWith($projectRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Refusing to write Cloudflare test artifacts outside the repository.'
}

$runName = '{0}-{1}' -f [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ'), [Guid]::NewGuid().ToString('N')
$runRoot = [IO.Path]::GetFullPath((Join-Path $artifactRoot $runName))
if (-not $runRoot.StartsWith($artifactRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Refusing to create an unbounded test directory.'
}
New-Item -ItemType Directory -Path $runRoot -Force | Out-Null

$listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
$listener.Start()
$port = ([Net.IPEndPoint]$listener.LocalEndpoint).Port
$listener.Stop()

$workerOut = Join-Path $runRoot 'worker.out.txt'
$workerErr = Join-Path $runRoot 'worker.err.txt'
$hostOut = Join-Path $runRoot 'host.out.txt'
$hostErr = Join-Path $runRoot 'host.err.txt'
$clientOut = Join-Path $runRoot 'client.out.txt'
$clientErr = Join-Path $runRoot 'client.err.txt'
$invitation = Join-Path $runRoot 'invitation.private'
$hostReport = Join-Path $runRoot 'host-report.json'
$clientReport = Join-Path $runRoot 'client-report.json'
$endpoint = "http://127.0.0.1:$port"
$workerProcess = $null
$hostProcess = $null
$clientProcess = $null
$previousCreationKey = $env:FPVCT_SIGNALING_CREATION_KEY

function Stop-TestProcess {
    param([Diagnostics.Process] $Process)
    if ($null -ne $Process -and -not $Process.HasExited) {
        & taskkill.exe /PID $Process.Id /T /F 2>$null | Out-Null
        $null = $Process.WaitForExit(5000)
    }
}

try {
    [byte[]]$creationKeyBytes = New-Object byte[] 32
    $random = [Security.Cryptography.RandomNumberGenerator]::Create()
    try {
        $random.GetBytes($creationKeyBytes)
        $env:FPVCT_SIGNALING_CREATION_KEY = [Convert]::ToBase64String($creationKeyBytes)
    }
    finally {
        $random.Dispose()
        [Array]::Clear($creationKeyBytes, 0, $creationKeyBytes.Length)
    }
    $workerProcess = Start-Process -FilePath $npx `
        -ArgumentList @('wrangler', 'dev', '--local', '--ip', '127.0.0.1', '--port', "$port", '--log-level', 'error', '--var', 'FPVCT_ALLOW_INSECURE_LOOPBACK:true') `
        -WorkingDirectory $workerRoot `
        -RedirectStandardOutput $workerOut -RedirectStandardError $workerErr `
        -WindowStyle Hidden -PassThru

    $readyDeadline = [DateTime]::UtcNow.AddSeconds(30)
    $ready = $false
    while (-not $ready) {
        if ($workerProcess.HasExited) {
            throw "The local Workers runtime exited before readiness: $($workerProcess.ExitCode)."
        }
        if ([DateTime]::UtcNow -ge $readyDeadline) {
            throw 'The local Workers runtime readiness timed out.'
        }
        try {
            $health = Invoke-RestMethod -Uri "$endpoint/healthz" -TimeoutSec 2
            $ready = $health.status -eq 'ok' -and $health.carriesGameTraffic -eq $false
        }
        catch {
            Start-Sleep -Milliseconds 50
        }
    }

    $hostProcess = Start-Process -FilePath $app `
        -ArgumentList @(
            '--headless-host', '--endpoint', $endpoint,
            '--invitation-file', ('"' + $invitation + '"'),
            '--report-file', ('"' + $hostReport + '"')) `
        -RedirectStandardOutput $hostOut -RedirectStandardError $hostErr `
        -WindowStyle Hidden -PassThru

    $invitationDeadline = [DateTime]::UtcNow.AddSeconds(30)
    while (-not (Test-Path -LiteralPath $invitation -PathType Leaf)) {
        if ($hostProcess.HasExited) {
            throw "The host exited before creating a Cloudflare-compatible invitation: $($hostProcess.ExitCode)."
        }
        if ([DateTime]::UtcNow -ge $invitationDeadline) {
            throw 'The Cloudflare-compatible invitation timed out.'
        }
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

    if (-not $clientProcess.WaitForExit(120000)) {
        throw 'The Cloudflare-compatible network test client timed out.'
    }
    $clientProcess.WaitForExit()
    if (-not $hostProcess.WaitForExit(120000)) {
        throw 'The Cloudflare-compatible network test host timed out.'
    }
    $hostProcess.WaitForExit()
    $clientExitCode = $clientProcess.ExitCode
    $hostExitCode = $hostProcess.ExitCode
    if (($null -ne $clientExitCode -and $clientExitCode -ne 0) -or
        ($null -ne $hostExitCode -and $hostExitCode -ne 0)) {
        throw "The Cloudflare-compatible app processes failed: host=$hostExitCode, client=$clientExitCode."
    }

    $hostResult = Get-Content -LiteralPath $hostReport -Raw | ConvertFrom-Json
    $clientResult = Get-Content -LiteralPath $clientReport -Raw | ConvertFrom-Json
    foreach ($result in @($hostResult, $clientResult)) {
        if ($result.outcome -ne 'passed' -or -not $result.peerAuthenticated -or -not $result.encryptionVerified -or
            -not $result.captureEventSimulated -or -not $result.captureRoleChangeVerified -or
            -not $result.reconnectionVerified -or $result.turnRelayConfigured) {
            throw 'The redacted report does not prove the complete Cloudflare compatibility scenario.'
        }
        if ($result.initialConnectionPath -notin @('DirectLocal', 'DirectLan')) {
            throw "The local Cloudflare compatibility test reported an unexpected path: $($result.initialConnectionPath)"
        }
    }

    $combined = (Get-Content -LiteralPath $hostReport -Raw) +
        (Get-Content -LiteralPath $clientReport -Raw) +
        (Get-Content -LiteralPath $workerOut -Raw) +
        (Get-Content -LiteralPath $workerErr -Raw)
    foreach ($forbidden in @('accessToken', 'Authorization: Bearer', 'X-FPVCT-Creation-Key', 'str:host-', 'str:client-', $runRoot)) {
        if ($combined.IndexOf($forbidden, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            throw "Cloudflare compatibility diagnostics contain forbidden material: $forbidden"
        }
    }

    Write-Host 'PASS Cloudflare Worker compatibility: the portable app completed authenticated GNS ICE signaling, encrypted game-data exchange, capture, and reconnection through local workerd.'
    Write-Host 'LIMITATION local workerd and two local app processes do not validate the deployed workers.dev endpoint or Internet NAT traversal.'
}
finally {
    Stop-TestProcess $clientProcess
    Stop-TestProcess $hostProcess
    Stop-TestProcess $workerProcess
    if (Test-Path -LiteralPath $invitation -PathType Leaf) {
        Remove-Item -LiteralPath $invitation -Force
    }
    $env:FPVCT_SIGNALING_CREATION_KEY = $previousCreationKey
}
