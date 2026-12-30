[CmdletBinding()]
param(
    [string] $Endpoint = $env:FPVCT_SIGNALING_ENDPOINT,
    [string] $AppRoot
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$isWindowsPlatform = [Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT
if (-not $isWindowsPlatform) {
    throw 'The deployed signaling process test requires Windows.'
}
Add-Type -AssemblyName System.Security

$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$artifactRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\tests\cloudflare-deployed-signaling'))
$protectedKeyPath = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\private\cloudflare-signaling\organizer-key.dpapi'))
$resolvedAppRoot = if ([string]::IsNullOrWhiteSpace($AppRoot)) {
    [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\package\network-test\publish'))
} else {
    [IO.Path]::GetFullPath($AppRoot)
}
$app = Join-Path $resolvedAppRoot 'FPVChaseAndTag-NetworkTest.exe'
if ([string]::IsNullOrWhiteSpace($Endpoint)) {
    throw 'Pass -Endpoint or set FPVCT_SIGNALING_ENDPOINT. No personal Cloudflare endpoint is built into this test.'
}
$endpointUri = [Uri]$Endpoint

if ($endpointUri.Scheme -ne 'https' -or -not $endpointUri.Host.EndsWith('.workers.dev', [StringComparison]::OrdinalIgnoreCase) -or
    -not [string]::IsNullOrEmpty($endpointUri.Query) -or -not [string]::IsNullOrEmpty($endpointUri.Fragment)) {
    throw 'The deployed signaling test requires a clean HTTPS workers.dev origin.'
}
foreach ($path in @($app, $protectedKeyPath)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required deployed-signaling test input is missing: $path"
    }
}
if (-not $artifactRoot.StartsWith($projectRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Refusing to write deployed-signaling evidence outside the repository.'
}

$runName = '{0}-{1}' -f [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ'), [Guid]::NewGuid().ToString('N')
$runRoot = [IO.Path]::GetFullPath((Join-Path $artifactRoot $runName))
if (-not $runRoot.StartsWith($artifactRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Refusing to create an unbounded deployed-signaling test directory.'
}
New-Item -ItemType Directory -Path $runRoot -Force | Out-Null

$hostOut = Join-Path $runRoot 'host.out.txt'
$hostErr = Join-Path $runRoot 'host.err.txt'
$clientOut = Join-Path $runRoot 'client.out.txt'
$clientErr = Join-Path $runRoot 'client.err.txt'
$invitation = Join-Path $runRoot 'invitation.private'
$hostReport = Join-Path $runRoot 'host-report.json'
$clientReport = Join-Path $runRoot 'client-report.json'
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
    [byte[]]$protectedBytes = [Convert]::FromBase64String((Get-Content -LiteralPath $protectedKeyPath -Raw).Trim())
    [byte[]]$keyBytes = $null
    $keyPlain = $null
    try {
        $keyBytes = [Security.Cryptography.ProtectedData]::Unprotect(
            $protectedBytes,
            $null,
            [Security.Cryptography.DataProtectionScope]::CurrentUser)
        if ($keyBytes.Length -ne 32) {
            throw 'The protected organizer key has an unexpected length.'
        }
        $keyPlain = [Convert]::ToBase64String($keyBytes)
        $env:FPVCT_SIGNALING_CREATION_KEY = $keyPlain
        $hostProcess = Start-Process -FilePath $app `
            -ArgumentList @(
                '--headless-host', '--endpoint', $endpointUri.AbsoluteUri.TrimEnd('/'),
                '--invitation-file', ('"' + $invitation + '"'),
                '--report-file', ('"' + $hostReport + '"')) `
            -RedirectStandardOutput $hostOut -RedirectStandardError $hostErr `
            -WindowStyle Hidden -PassThru
        # Windows PowerShell 5.1 can lose ExitCode when standard streams are redirected
        # unless the native process handle is materialized before the process exits.
        $null = $hostProcess.Handle
    }
    finally {
        $env:FPVCT_SIGNALING_CREATION_KEY = $null
        $keyPlain = $null
        if ($null -ne $keyBytes) { [Array]::Clear($keyBytes, 0, $keyBytes.Length) }
        [Array]::Clear($protectedBytes, 0, $protectedBytes.Length)
    }

    $invitationDeadline = [DateTime]::UtcNow.AddSeconds(45)
    while (-not (Test-Path -LiteralPath $invitation -PathType Leaf)) {
        if ($hostProcess.HasExited) {
            throw "The host exited before creating a deployed-signaling invitation: $($hostProcess.ExitCode)."
        }
        if ([DateTime]::UtcNow -ge $invitationDeadline) {
            throw 'The deployed-signaling invitation timed out.'
        }
        Start-Sleep -Milliseconds 50
    }

    $clientProcess = Start-Process -FilePath $app `
        -ArgumentList @(
            '--headless-client',
            '--invitation-file', ('"' + $invitation + '"'),
            '--report-file', ('"' + $clientReport + '"')) `
        -RedirectStandardOutput $clientOut -RedirectStandardError $clientErr `
        -WindowStyle Hidden -PassThru
    $null = $clientProcess.Handle

    if (-not $clientProcess.WaitForExit(180000)) { throw 'The deployed-signaling client timed out.' }
    $clientProcess.WaitForExit()
    if (-not $hostProcess.WaitForExit(180000)) { throw 'The deployed-signaling host timed out.' }
    $hostProcess.WaitForExit()
    if ($clientProcess.ExitCode -ne 0 -or $hostProcess.ExitCode -ne 0) {
        throw "The deployed-signaling app processes failed: host=$($hostProcess.ExitCode), client=$($clientProcess.ExitCode)."
    }

    $hostResult = Get-Content -LiteralPath $hostReport -Raw | ConvertFrom-Json
    $clientResult = Get-Content -LiteralPath $clientReport -Raw | ConvertFrom-Json
    foreach ($result in @($hostResult, $clientResult)) {
        if ($result.outcome -ne 'passed' -or -not $result.peerAuthenticated -or -not $result.encryptionVerified -or
            -not $result.captureEventSimulated -or -not $result.captureRoleChangeVerified -or
            -not $result.reconnectionVerified -or $result.turnRelayConfigured) {
            throw 'A deployed-signaling report does not prove the complete authenticated local-peer scenario.'
        }
        if ($result.initialConnectionPath -notin @('DirectLocal', 'DirectLan')) {
            throw "The same-PC deployed-signaling test reported an unexpected path: $($result.initialConnectionPath)"
        }
    }

    $combined = (Get-Content -LiteralPath $hostReport -Raw) +
        (Get-Content -LiteralPath $clientReport -Raw) +
        (Get-Content -LiteralPath $hostOut -Raw) +
        (Get-Content -LiteralPath $hostErr -Raw) +
        (Get-Content -LiteralPath $clientOut -Raw) +
        (Get-Content -LiteralPath $clientErr -Raw)
    foreach ($forbidden in @('accessToken', 'Authorization: Bearer', 'X-FPVCT-Creation-Key', 'str:host-', 'str:client-', $runRoot)) {
        if ($combined.IndexOf($forbidden, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            throw "Deployed-signaling diagnostics contain forbidden material: $forbidden"
        }
    }

    Write-Host 'PASS deployed workers.dev signaling: two portable GNS processes completed authenticated encrypted exchange and reconnect through the public WSS endpoint.'
    Write-Host 'LIMITATION both peers ran on one PC; this validates public signaling, not two-network Internet NAT traversal.'
}
finally {
    Stop-TestProcess $clientProcess
    Stop-TestProcess $hostProcess
    if (Test-Path -LiteralPath $invitation -PathType Leaf) {
        Remove-Item -LiteralPath $invitation -Force
    }
    $env:FPVCT_SIGNALING_CREATION_KEY = $previousCreationKey
}
