[CmdletBinding()]
param([string] $RunId, [switch] $FilesOnly)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
. (Join-Path $projectRoot 'tools/HarnessPackage.ps1')
$layout = Get-HarnessLayout $projectRoot 'network-test' $RunId
$zip = Join-Path $layout.Dist 'FPVChaseAndTag-NetworkTest-win-x64.zip'
$extractRoot = Join-Path $layout.Artifact ('check-' + [guid]::NewGuid().ToString('N'))
$manifest = Expand-VerifiedHarness $projectRoot $layout.Publish $zip $extractRoot
Assert-HarnessNativeRuntime $extractRoot

[xml] $project = Get-Content -LiteralPath (Join-Path $projectRoot 'src/FPVChaseAndTag.NetworkTest/FPVChaseAndTag.NetworkTest.csproj') -Raw
if ($manifest.schemaVersion -ne 1 -or $manifest.version -cne $project.Project.PropertyGroup.Version -or
    $manifest.ue4ssArchiveIncluded -isnot [bool] -or $manifest.ue4ssArchiveIncluded -or
    $manifest.projectLicense -cne 'GPL-3.0-only' -or $manifest.target -cne 'Windows x64 self-contained') {
    throw 'Invalid harness version, license or redistribution policy.'
}
$readme = Get-Content -LiteralPath (Join-Path $extractRoot 'README-EN.txt') -Raw
if (-not $readme.Contains('SIMULATION / DEMO') -or $readme -match '\d+\.\d+\.\d+-preview') {
    throw 'Review the harness scope and remove stale version references.'
}
if ($manifest.application -ne 'FPV Chase & Tag — Network Test' -or
    $manifest.validationBoundary -cne 'SIMULATION / DEMO' -or
    $manifest.signed -or -not $manifest.gameNetworkingSocketsIce -or
    $manifest.gameNetworkingSocketsSha256 -notmatch '^[A-Fa-f0-9]{64}$' -or
    $manifest.turnRelayIncluded) {
    throw 'The package manifest does not match the direct-only portable test policy.'
}

$expected = @(
    'FPVChaseAndTag-NetworkTest.exe',
    'GameNetworkingSockets.dll',
    'README-EN.txt',
    'Documentation/THIRD_PARTY_NOTICES.md'
)
foreach ($name in $expected) {
    if (-not (Test-Path -LiteralPath (Join-Path $extractRoot $name) -PathType Leaf)) {
        throw "Expected package file is missing: $name"
    }
}

$packageReadmes = @($manifest.files.name | Where-Object { $_ -like 'README-*.txt' })
if ($packageReadmes.Count -ne 1 -or $packageReadmes[0] -ne 'README-EN.txt') {
    throw "The English-only network-test package must contain only README-EN.txt; found: $($packageReadmes -join ', ')"
}

$nativeHash = (Get-FileHash -LiteralPath (Join-Path $extractRoot 'GameNetworkingSockets.dll') -Algorithm SHA256).Hash
if ($nativeHash -ne [string]$manifest.gameNetworkingSocketsSha256) {
    throw "The package native library does not match its compiled fingerprint: $nativeHash"
}

if ($FilesOnly) {
    Write-Host 'PASS SIMULATION / DEMO package files and ICE metadata. WPF and socket checks were explicitly excluded.'
    $global:LASTEXITCODE = 0
    return
}

$uiProcess = $null
try {
    $uiProcess = Start-Process -FilePath (Join-Path $extractRoot 'FPVChaseAndTag-NetworkTest.exe') `
        -WindowStyle Hidden -PassThru
    if (-not $uiProcess.WaitForInputIdle(10000)) {
        throw 'The packaged WPF user interface did not become input-ready.'
    }
    $uiProcess.Refresh()
    if ($uiProcess.HasExited -or $uiProcess.MainWindowHandle -eq 0 -or
        $uiProcess.MainWindowTitle -ne 'FPV Chase & Tag — Network Test') {
        throw 'The packaged WPF main window was not created with the expected identity.'
    }
}
finally {
    if ($null -ne $uiProcess -and -not $uiProcess.HasExited) {
        $null = $uiProcess.CloseMainWindow()
        if (-not $uiProcess.WaitForExit(5000)) {
            Stop-Process -Id $uiProcess.Id -Force -ErrorAction SilentlyContinue
        }
    }
}

& (Join-Path $PSScriptRoot 'NetworkTestApp.Tests.ps1') -AppRoot $extractRoot -NativeAlreadyIce

$zipHash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
Write-Host "PASS extracted self-contained package manifest, WPF window, and executable scenario. ZIP SHA256=$zipHash"
Write-Host 'LIMITATION package execution on one Windows PC does not validate two-network Internet NAT traversal.'
