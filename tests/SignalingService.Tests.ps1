[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$artifactRoot = [System.IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\tests\signaling'))
$service = Join-Path $projectRoot 'src\FPVChaseAndTag.Signaling\bin\Release\net10.0\FPVChaseAndTag.Signaling.exe'
$tests = Join-Path $projectRoot 'tests\FPVChaseAndTag.Signaling.Tests\bin\Release\net10.0\FPVChaseAndTag.Signaling.Tests.exe'
foreach ($binary in @($service, $tests)) {
    if (-not (Test-Path -LiteralPath $binary -PathType Leaf)) {
        throw "Required Release binary is missing: $binary"
    }
}

$runName = '{0}-{1}' -f [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ'), [Guid]::NewGuid().ToString('N')
$runRoot = [System.IO.Path]::GetFullPath((Join-Path $artifactRoot $runName))
if (-not $runRoot.StartsWith($artifactRoot + [System.IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Refusing to create signaling artifacts outside their bounded root.'
}

New-Item -ItemType Directory -Path $runRoot -Force | Out-Null
$serviceOut = Join-Path $runRoot 'service.out.txt'
$serviceErr = Join-Path $runRoot 'service.err.txt'
$clientOut = Join-Path $runRoot 'client.out.txt'
$clientErr = Join-Path $runRoot 'client.err.txt'
$serviceProcess = $null

try {
    $serviceProcess = Start-Process -FilePath $service `
        -ArgumentList @('--urls', 'http://127.0.0.1:0', '--allow-insecure-loopback') `
        -RedirectStandardOutput $serviceOut -RedirectStandardError $serviceErr `
        -WindowStyle Hidden -PassThru

    $readyAddress = $null
    $readyDeadline = [DateTime]::UtcNow.AddSeconds(15)
    while ($null -eq $readyAddress) {
        if ($serviceProcess.HasExited) {
            throw 'The signaling service exited before announcing readiness.'
        }
        if ([DateTime]::UtcNow -ge $readyDeadline) {
            throw 'The signaling service did not become ready within 15 seconds.'
        }

        if (Test-Path -LiteralPath $serviceOut -PathType Leaf) {
            $readyLine = Get-Content -LiteralPath $serviceOut |
                Where-Object { $_.StartsWith('SIGNALING_READY_PORT=', [StringComparison]::Ordinal) } |
                Select-Object -First 1
            if ($null -ne $readyLine) {
                $readyPort = $readyLine.Substring('SIGNALING_READY_PORT='.Length)
                $readyAddress = "http://127.0.0.1:$readyPort/"
                break
            }
        }
        Start-Sleep -Milliseconds 25
    }

    $clientProcess = Start-Process -FilePath $tests `
        -ArgumentList @('--integration', $readyAddress) `
        -RedirectStandardOutput $clientOut -RedirectStandardError $clientErr `
        -WindowStyle Hidden -PassThru
    if (-not $clientProcess.WaitForExit(120000)) {
        Stop-Process -Id $clientProcess.Id -Force -ErrorAction SilentlyContinue
        $null = $clientProcess.WaitForExit(5000)
        throw 'The signaling integration client exceeded its 120-second process timeout.'
    }
    $clientProcess.WaitForExit()
    if ($clientProcess.ExitCode -ne 0) {
        throw "The signaling integration client failed with exit code $($clientProcess.ExitCode)."
    }

    $clientLog = (Get-Content -LiteralPath $clientOut -Raw) + [Environment]::NewLine +
        (Get-Content -LiteralPath $clientErr -Raw)
    if ($clientLog.IndexOf('PASS signaling integration:', [StringComparison]::Ordinal) -lt 0) {
        throw 'The signaling integration success marker is absent.'
    }

    $combinedLog = $clientLog + [Environment]::NewLine +
        (Get-Content -LiteralPath $serviceOut -Raw) + [Environment]::NewLine +
        (Get-Content -LiteralPath $serviceErr -Raw)
    foreach ($forbidden in @('accessToken', 'Authorization: Bearer', 'X-FPVCT-Creation-Key')) {
        if ($combinedLog.IndexOf($forbidden, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            throw "Signaling logs contain forbidden credential material: $forbidden"
        }
    }

    Write-Host 'PASS signaling service process integration: authenticated bidirectional WebSocket rendezvous, replay rejection, and reconnect.'
}
finally {
    if ($null -ne $serviceProcess -and -not $serviceProcess.HasExited) {
        Stop-Process -Id $serviceProcess.Id -Force -ErrorAction SilentlyContinue
        $null = $serviceProcess.WaitForExit(5000)
    }
}
