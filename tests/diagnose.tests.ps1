[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$diagnoseScript = Join-Path $projectRoot 'tools\diagnose.ps1'
$fixtureRoot = Join-Path $projectRoot ('artifacts\tests\diagnose-' + [guid]::NewGuid().ToString('N'))
$fakeSteam = Join-Path $fixtureRoot 'Steam'
$steamApps = Join-Path $fakeSteam 'steamapps'
$gameRoot = Join-Path $steamApps 'common\Uncrashed FPV Drone Sim'
$binaryRoot = Join-Path $gameRoot 'Uncrashed\Binaries\Win64'
$reportPath = Join-Path $fixtureRoot 'report.json'
$manifestPath = Join-Path $steamApps 'appmanifest_1682970.acf'
$libraryFile = Join-Path $steamApps 'libraryfolders.vdf'
$executableName = 'Uncrashed-Win64-Shipping.exe'

function Assert-Equal {
    param($Expected, $Actual, [string] $Message)
    if ($Expected -ne $Actual) {
        throw $Message
    }
}

function Assert-True {
    param([bool] $Condition, [string] $Message)
    if (-not $Condition) {
        throw $Message
    }
}

function Get-FixtureReport {
    param([string] $Root = $fakeSteam, [switch] $Hash)
    $console = (& $diagnoseScript -SteamRoot $Root -OutputPath $reportPath -SkipFileHash:(-not $Hash) *>&1 | Out-String)
    $raw = Get-Content -LiteralPath $reportPath -Raw -Encoding UTF8
    foreach ($output in @($raw, $console)) {
        Assert-True (-not [regex]::IsMatch($output, '[A-Za-z]:[\\/]')) 'The diagnostic exposed a drive path.'
        Assert-True (-not $output.Contains('76561199999999999')) 'The diagnostic exposed a Steam account identifier.'
        Assert-True (-not $output.Contains('PRIVATE-METADATA')) 'The diagnostic exposed private Steam metadata.'
    }
    return ($raw | ConvertFrom-Json)
}

try {
    New-Item -ItemType Directory -Path $binaryRoot -Force | Out-Null
    @'
"libraryfolders"
{
    "0"
    {
        "path" "FAKE_PATH_REPLACED_BY_TEST"
        "apps" { "1682970" "1234" }
    }
}
'@.Replace('FAKE_PATH_REPLACED_BY_TEST', ($fakeSteam -replace '\\', '\\')) | Set-Content -LiteralPath (Join-Path $steamApps 'libraryfolders.vdf') -Encoding UTF8

    @'
"AppState"
{
    "appid" "1682970"
    "name" "Uncrashed : FPV Drone Simulator"
    "StateFlags" "4"
    "installdir" "Uncrashed FPV Drone Sim"
    "LastUpdated" "1700000000"
    "SizeOnDisk" "42"
    "buildid" "25207393"
    "LastOwner" "76561199999999999"
}
'@ | Set-Content -LiteralPath (Join-Path $steamApps 'appmanifest_1682970.acf') -Encoding UTF8

    [System.IO.File]::WriteAllBytes((Join-Path $binaryRoot 'Uncrashed-Win64-Shipping.exe'), [byte[]] (1, 2, 3, 4))

    $console = (& $diagnoseScript -SteamRoot $fakeSteam -OutputPath $reportPath -SkipFileHash *>&1 | Out-String)
    $report = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json
    $raw = Get-Content -LiteralPath $reportPath -Raw

    Assert-Equal '25207393' $report.steam.uncrashed.buildId 'The Steam build ID was not parsed.'
    Assert-True $report.steam.uncrashed.detected 'The fake Uncrashed installation was not detected.'
    Assert-Equal '[REDACTED]' $report.steam.uncrashed.installPath 'Paths must be redacted by default.'
    Assert-True (-not $raw.Contains($fixtureRoot)) 'The default report leaked an absolute fixture path.'
    Assert-True (-not $console.Contains($fixtureRoot)) 'The default console output leaked an absolute fixture path.'
    Assert-True (-not $console.Contains($projectRoot)) 'The default console output leaked the repository path.'
    Assert-True (-not [regex]::IsMatch($raw, '[A-Za-z]:\\')) 'The default report leaked a drive-qualified path.'
    Assert-True (-not $raw.Contains('76561199999999999')) 'The report leaked a Steam account identifier.'
    Assert-True (-not $console.Contains('76561199999999999')) 'The console leaked a Steam account identifier.'
    Assert-True (-not $report.steam.uncrashed.ue4ss.detected) 'UE4SS was incorrectly detected.'
    Assert-Equal 1 $report.steam.declaredLibraryCount 'The default library was counted twice.'
    Assert-True ($null -eq $report.steam.uncrashed.shippingExecutable.sha256) 'A skipped hash must not imply approval.'
    Write-Output 'PASS diagnose default redaction and legacy build reporting.'

    $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8
    $otherLibrary = Join-Path $fixtureRoot ('Flight Library ' + [char] 0x00C9)
    $otherSteamApps = Join-Path $otherLibrary 'steamapps'
    $otherBinary = Join-Path $otherSteamApps 'common\Uncrashed FPV Drone Sim\Uncrashed\Binaries\Win64'
    $otherManifest = Join-Path $otherSteamApps 'appmanifest_1682970.acf'
    [IO.Directory]::CreateDirectory($otherBinary) | Out-Null
    [IO.File]::WriteAllBytes((Join-Path $otherBinary $executableName), [byte[]](4, 3, 2, 1))
    [IO.File]::WriteAllBytes((Join-Path $otherBinary 'UE4SS.dll'), [byte[]](0))
    $manifest.Replace('25207393', '26145167') | Set-Content -LiteralPath $otherManifest -Encoding UTF8
    $manifest.Replace('Uncrashed FPV Drone Sim', 'Stale folder') | Set-Content -LiteralPath $manifestPath -Encoding UTF8
    $escaped = $otherLibrary.Replace('\', '\\')
    @"
"libraryfolders"
{
    "0" { "path" "relative" }
    "1" { "path" "$escaped" }
    "2" { "Path" "$($escaped.ToUpperInvariant())\\" }
    "3" { "path" "D:relative" }
}
"@ | Set-Content -LiteralPath $libraryFile -Encoding UTF8
    $report = Get-FixtureReport -Hash
    Assert-Equal 2 $report.steam.declaredLibraryCount 'Only unique absolute local libraries should be counted.'
    Assert-True $report.steam.uncrashed.detected 'A stale manifest hid the secondary installation.'
    Assert-Equal '26145167' $report.steam.uncrashed.buildId 'The valid secondary library was not selected.'
    Assert-True $report.steam.uncrashed.ue4ss.detected 'The secondary UE4SS marker was missed.'
    $actualHash = (Get-FileHash -LiteralPath (Join-Path $otherBinary $executableName) -Algorithm SHA256).Hash
    Assert-Equal $actualHash $report.steam.uncrashed.shippingExecutable.sha256 'A build ID cannot replace the actual executable hash.'
    Write-Output 'PASS diagnose stale primary, duplicate declarations, secondary marker and executable hash.'

    $manifest | Set-Content -LiteralPath $manifestPath -Encoding UTF8
    Assert-True (-not (Get-FixtureReport).steam.uncrashed.detected) 'Two live installations must not select an arbitrary winner.'
    [IO.File]::WriteAllBytes((Join-Path $binaryRoot $executableName), [byte[]]@())
    Assert-Equal '26145167' (Get-FixtureReport).steam.uncrashed.buildId 'An empty executable hid the working copy.'
    [IO.File]::WriteAllBytes((Join-Path $binaryRoot $executableName), [byte[]](1, 2))
    $manifest.Replace('"1682970"', '"1234"') | Set-Content -LiteralPath $manifestPath -Encoding UTF8
    ('"LibraryFolders" { "1" "' + $escaped + '" }') | Set-Content -LiteralPath $libraryFile -Encoding UTF8
    Assert-Equal '26145167' (Get-FixtureReport).steam.uncrashed.buildId 'A foreign app ID hid a legacy-format Steam library.'
    Write-Output 'PASS diagnose ambiguous installations, foreign app ID and legacy library format.'

    $private = $manifest.Replace('Uncrashed : FPV Drone Simulator', 'PRIVATE-METADATA').Replace('25207393', '76561199999999999')
    $private = $private.Replace('"4"', '"PRIVATE-METADATA"').Replace('1700000000', '999999999999999999999').Replace('"42"', '"76561199999999999"')
    $private | Set-Content -LiteralPath $otherManifest -Encoding UTF8
    $report = Get-FixtureReport
    Assert-True $report.steam.uncrashed.detected 'Unsafe optional metadata should not mask a valid executable.'
    foreach ($property in @('buildId', 'stateFlags', 'lastUpdatedUtc', 'sizeOnDiskBytes')) {
        Assert-True ($null -eq $report.steam.uncrashed.$property) 'Unsafe optional metadata must be omitted.'
    }
    Write-Output 'PASS diagnose hostile optional metadata and timestamp overflow.'

    $nested = $manifest.Replace('"appid"', '// "appid" "123"' + [Environment]::NewLine + '"config" { "appid" "123" "installdir" "ignored" } "appid"')
    $nested | Set-Content -LiteralPath $otherManifest -Encoding UTF8
    Assert-True (Get-FixtureReport).steam.uncrashed.detected 'Nested or commented fields corrupted the root app state.'
    foreach ($bad in @(
        $manifest.Replace('Uncrashed FPV Drone Sim', '..\common\Uncrashed FPV Drone Sim'),
        $manifest.Replace('"appid"', '"appid" "999" "appid"'),
        $manifest.Replace('"installdir"', '"installdir" "Uncrashed FPV Drone Sim" "installdir"'),
        ($manifest + (' ' * 1048576))
    )) {
        $bad | Set-Content -LiteralPath $otherManifest -Encoding UTF8
        Assert-True (-not (Get-FixtureReport).steam.uncrashed.detected) 'An unsafe Steam manifest was trusted.'
    }
    $manifest | Set-Content -LiteralPath $otherManifest -Encoding UTF8
    ('"LibraryFolders" { "1" "' + $escaped + '" }' + (' ' * 4194304)) | Set-Content -LiteralPath $libraryFile -Encoding UTF8
    Assert-True (-not (Get-FixtureReport).steam.uncrashed.detected) 'An oversized library list was trusted.'
    Write-Output 'PASS diagnose traversal, duplicate fields and bounded Steam metadata.'

    $missing = Get-FixtureReport -Root (Join-Path $fixtureRoot 'Missing')
    Assert-True (-not $missing.steam.detected) 'Missing Steam must not be reported as installed.'
    Assert-Equal 0 $missing.steam.declaredLibraryCount 'Missing Steam must have no libraries.'
    Assert-True (-not $missing.steam.uncrashed.detected) 'A missing library should give an empty result.'
    Assert-Equal 1 @(Get-ChildItem -LiteralPath $fixtureRoot -File -Force).Count 'Atomic replacements left extra files.'
    Write-Output 'PASS diagnose missing Steam and repeated atomic replacement.'

    $escapedRepositoryOutputRejected = $false
    try {
        & $diagnoseScript -SteamRoot $fakeSteam -OutputPath (Join-Path ([System.IO.Path]::GetTempPath()) 'fpvchaseandtag-outside.json') -SkipFileHash | Out-Null
    }
    catch {
        Assert-True (-not $_.Exception.Message.Contains($projectRoot)) 'A rejected output exposed the repository path.'
        $escapedRepositoryOutputRejected = $true
    }
    Assert-True $escapedRepositoryOutputRejected 'An output path outside the repository was not rejected.'

    Write-Output 'PASS diagnose redacted output containment failure.'

    $redirect = Join-Path $fixtureRoot 'redirect'
    $sentinel = Join-Path $otherLibrary 'sentinel.json'
    [IO.File]::WriteAllText($sentinel, 'unchanged')
    try {
        New-Item -ItemType Junction -Path $redirect -Target $otherLibrary -ErrorAction Stop | Out-Null
    }
    catch [System.ComponentModel.Win32Exception] {
        if ($_.Exception.NativeErrorCode -ne 5) { throw }
        Write-Output 'SKIP junction fixture. This process lacks permission to create an NTFS junction.'
        return
    }
    try {
        Assert-True (-not (Get-FixtureReport -Root $redirect).steam.detected) 'A redirected Steam root was accepted.'
        $rejected = $false
        try {
            & $diagnoseScript -SteamRoot $fakeSteam -OutputPath (Join-Path $redirect 'sentinel.json') -SkipFileHash | Out-Null
        }
        catch {
            Assert-True (-not $_.Exception.Message.Contains($fixtureRoot)) 'A linked output failure leaked a path.'
            $rejected = $true
        }
        Assert-True $rejected 'A redirected output was accepted.'
        Assert-Equal 'unchanged' ([IO.File]::ReadAllText($sentinel)) 'A linked report overwrote a different file.'
        Write-Output 'PASS diagnose linked Steam root and report rejection with unchanged sentinel.'
    }
    finally {
        [IO.Directory]::Delete($redirect, $false)
    }
}
finally {
    if (Test-Path -LiteralPath $fixtureRoot) {
        $resolved = (Resolve-Path -LiteralPath $fixtureRoot).ProviderPath
        if ($resolved -ne $fixtureRoot -or (Split-Path -Parent $resolved) -ne (Join-Path $projectRoot 'artifacts\tests')) {
            throw 'Unexpected diagnostic fixture location.'
        }
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
