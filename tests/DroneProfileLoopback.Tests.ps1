#requires -Version 7.4

[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Write-Host 'SIMULATION / DEMO — DRONE PROFILE LOOPBACK — NO GAME DATA'

$projectRoot = Split-Path -Parent $PSScriptRoot
$testBuild = Join-Path $PSScriptRoot 'FPVChaseAndTag.Integration.Tests\bin\Release\net10.0-windows'
$fixtureNative = Join-Path $projectRoot 'artifacts\research\GameNetworkingSockets.Net\artifacts\native\win-x64'
$nativeFiles = @('GameNetworkingSockets.dll', 'abseil_dll.dll', 'libcrypto-3-x64.dll', 'libprotobuf.dll')
$exeName = 'FPVChaseAndTag.Integration.Tests.exe'
if (-not (Test-Path -LiteralPath (Join-Path $testBuild $exeName) -PathType Leaf)) {
    throw 'Build the Release integration tests against the pinned native dependency hashes first.'
}

$runRoot = Join-Path $projectRoot ('artifacts\tests\drone-profile-loopback-' + [guid]::NewGuid().ToString('N'))
$runtime = Join-Path $runRoot 'runtime'
$sodiumRelative = 'runtimes\win-x64\native'
$sodiumRoot = Join-Path $runtime $sodiumRelative
New-Item -ItemType Directory -Path $sodiumRoot -Force | Out-Null
Get-ChildItem -LiteralPath $testBuild -File | Where-Object {
    $_.Extension -in '.dll', '.json', '.exe' -and $_.Name -notin $nativeFiles
} | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $runtime
}
Copy-Item -LiteralPath (Join-Path (Join-Path $testBuild $sodiumRelative) 'libsodium.dll') -Destination $sodiumRoot
foreach ($file in $nativeFiles) {
    Copy-Item -LiteralPath (Join-Path $fixtureNative $file) -Destination $runtime
}

$exe = Join-Path $runtime $exeName
$invitation = Join-Path $runRoot 'invitation.private'
$quotedInvitation = '"' + $invitation + '"'
$hostProcess = $null
$clientProcess = $null

function Start-ProfilePeer {
    param([string] $Side)

    Start-Process -FilePath $exe `
        -WorkingDirectory $runtime `
        -ArgumentList @('--drone-profile-loopback', $Side, $quotedInvitation) `
        -RedirectStandardOutput (Join-Path $runRoot "$Side.out.txt") `
        -RedirectStandardError (Join-Path $runRoot "$Side.err.txt") `
        -WindowStyle Hidden -PassThru
}

try {
    $hostProcess = Start-ProfilePeer -Side 'host'
    $ready = [Diagnostics.Stopwatch]::StartNew()
    while (-not (Test-Path -LiteralPath $invitation -PathType Leaf)) {
        if ($hostProcess.HasExited -or $ready.Elapsed.TotalSeconds -ge 8) {
            throw 'The loopback host did not produce its invitation.'
        }
        Start-Sleep -Milliseconds 25
    }

    $clientProcess = Start-ProfilePeer -Side 'client'
    foreach ($peer in @($clientProcess, $hostProcess)) {
        if (-not $peer.WaitForExit(22000) -or $peer.ExitCode -ne 0) {
            throw 'A loopback profile peer exited unsuccessfully or exceeded its deadline.'
        }
    }

    foreach ($side in @('host', 'client')) {
        if (-not (Select-String -LiteralPath (Join-Path $runRoot "$side.out.txt") -Pattern '^PROFILE_LOOPBACK=passed$' -Quiet)) {
            throw 'A loopback profile peer omitted its success marker.'
        }
    }

    Write-Host 'PASS drone profiles: authenticated direct loopback exchanged profiles queued before connection, distinct and shared models, separate images, clears, and producer restart updates.'
}
finally {
    foreach ($peer in @($clientProcess, $hostProcess)) {
        if ($null -ne $peer) {
            if (-not $peer.HasExited) {
                $peer.Kill($true)
                [void] $peer.WaitForExit(5000)
            }
            $peer.Dispose()
        }
    }

    foreach ($privatePath in @($invitation, "$invitation.pending")) {
        if (Test-Path -LiteralPath $privatePath -PathType Leaf) {
            Remove-Item -LiteralPath $privatePath -Force
        }
    }
}
