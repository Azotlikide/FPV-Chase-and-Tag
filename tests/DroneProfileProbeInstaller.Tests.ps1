[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$probeScript = Join-Path $projectRoot 'tools\drone-profile-probe.ps1'
$probeModuleSource = Join-Path $projectRoot `
    'tools\drone-profile-probe\FPVChaseAndTagDroneProfileProbe\Scripts\main.lua'
$fixtureRoot = Join-Path $projectRoot ('artifacts\tests\drone-profile-probe-' + [guid]::NewGuid().ToString('N'))
$binaryRoot = Join-Path $fixtureRoot 'Uncrashed\Binaries\Win64'
$stateRoot = Join-Path $fixtureRoot 'state'
$artifactRoot = Join-Path $fixtureRoot 'capture'
$manifestPath = Join-Path $stateRoot 'install-manifest.json'
$integrationManifestPath = Join-Path $fixtureRoot 'production-install-manifest.json'
$modsRoot = Join-Path $binaryRoot 'Mods'
$modsFile = Join-Path $modsRoot 'mods.txt'
$probeRoot = Join-Path $modsRoot 'FPVChaseAndTagDroneProfileProbe'
$probeScripts = Join-Path $probeRoot 'Scripts'
$probeModule = Join-Path $probeScripts 'main.lua'
$reportFile = Join-Path $probeScripts 'drone-profile-v1.json'
$utf8 = [System.Text.UTF8Encoding]::new($false)

function Assert-True {
    param([bool] $Condition, [string] $Message)
    if (-not $Condition) {
        throw $Message
    }
}

function Assert-Rejected {
    param(
        [Parameter(Mandatory)] [scriptblock] $Operation,
        [Parameter(Mandatory)] [string] $Message
    )

    $rejected = $false
    try {
        & $Operation
    }
    catch {
        $rejected = $true
    }
    Assert-True $rejected $Message
}

function Write-Utf8 {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [string] $Content
    )

    [System.IO.File]::WriteAllText($Path, $Content, $utf8)
}

function Write-Json {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] $Value
    )

    Write-Utf8 -Path $Path -Content (($Value | ConvertTo-Json -Depth 8) + [Environment]::NewLine)
}

function Invoke-Probe {
    param(
        [Parameter(Mandatory)] [string] $Action,
        [switch] $Consent,
        [switch] $AssumeRunning
    )

    $parameters = @{
        Action = $Action
        GameBinaryDirectory = $binaryRoot
        StateRoot = $stateRoot
        ArtifactsRoot = $artifactRoot
        TestFixtureRoot = $fixtureRoot
        TestProductionInstallManifest = $integrationManifestPath
    }
    if ($Consent) {
        $parameters.ConsentToModifyGame = $true
    }
    if ($AssumeRunning) {
        $parameters.TestAssumeGameRunning = $true
    }
    & $probeScript @parameters
}

function Write-IntegrationManifest {
    param([Parameter(Mandatory)] [AllowEmptyCollection()] [object[]] $ModuleRecords)

    $integrationManifest = [ordered]@{
        schemaVersion = 1
        application = 'FPV Chase & Tag'
        game = [ordered]@{
            buildId = 'fixture'
            binaryDirectory = $binaryRoot
            executableSha256 = (Get-FileHash `
                -LiteralPath (Join-Path $binaryRoot 'Uncrashed-Win64-Shipping.exe') `
                -Algorithm SHA256).Hash
        }
        createdFiles = $ModuleRecords
    }
    Write-Json -Path $integrationManifestPath -Value $integrationManifest
}

function New-ValidReport {
    return [ordered]@{
        schemaVersion = 1
        status = 'captured'
        model = [ordered]@{
            displayName = 'Air 75 II Racing'
            widgetClass = 'WBP_CurrentSettings_C'
        }
        thumbnail = [ordered]@{
            status = 'found'
            resourceClass = 'Texture2D'
            assetPath = '/Game/UI/Drone/T_Air75II'
            width = 256
            height = 256
            exportStatus = 'export-unsupported'
            exportFile = $null
            exportSha256 = $null
        }
    }
}

Assert-True (Test-Path -LiteralPath $probeScript -PathType Leaf) 'Drone profile probe controller is missing.'
Assert-True (Test-Path -LiteralPath $probeModuleSource -PathType Leaf) 'Drone profile probe module is missing.'

$controllerSource = Get-Content -LiteralPath $probeScript -Raw
foreach ($required in @(
        '26145167',
        '7ADECB40BA7D89829B5B280343C8BE0BBD27C29F6C6249EEE39975D14060A38C',
        '4B47D4BCEDDD2F561A4E395BFA00924CCFC945AF576A2D0C613E6537846C57EC',
        'Assert-GameClosed',
        'FileAttributes]::ReparsePoint',
        'Every fixture target must stay inside the declared fixture root',
        'Unknown Uncrashed build')) {
    Assert-True ($controllerSource.Contains($required)) "Controller is missing the required safety gate: $required"
}

$appProject = Get-Content -LiteralPath (Join-Path $projectRoot 'src\FPVChaseAndTag.App\FPVChaseAndTag.App.csproj') -Raw
$packageScript = Get-Content -LiteralPath (Join-Path $projectRoot 'tools\package-app.ps1') -Raw
Assert-True ($appProject -notmatch 'FPVChaseAndTagDroneProfileProbe|drone-profile-probe') `
    'The developer probe leaked into the public application project.'
Assert-True ($packageScript -notmatch 'FPVChaseAndTagDroneProfileProbe|drone-profile-probe') `
    'The developer probe leaked into the public package script.'

$previousTestMode = $env:FPVCT_DRONE_PROBE_TEST_MODE
$env:FPVCT_DRONE_PROBE_TEST_MODE = '1'
try {
    New-Item -ItemType Directory -Path (Join-Path $modsRoot 'FPVChaseAndTagTelemetry\Scripts') -Force | Out-Null
    Write-Utf8 -Path (Join-Path $binaryRoot 'Uncrashed-Win64-Shipping.exe') -Content 'bounded-fixture-executable'
    Write-Utf8 -Path (Join-Path $binaryRoot 'dwmapi.dll') -Content 'bounded-fixture-proxy'
    Write-Utf8 -Path (Join-Path $binaryRoot 'UE4SS.dll') -Content 'bounded-fixture-core'
    Write-Utf8 -Path (Join-Path $binaryRoot 'UE4SS-settings.ini') -Content '[Debug]'
    [System.IO.File]::Copy(
        (Join-Path $projectRoot 'mods\FPVChaseAndTagTelemetry\scripts\main.lua'),
        (Join-Path $binaryRoot 'Mods\FPVChaseAndTagTelemetry\Scripts\main.lua'))
    $installedProductionModule = Join-Path $binaryRoot 'Mods\FPVChaseAndTagTelemetry\Scripts\main.lua'
    [System.IO.File]::AppendAllText(
        $installedProductionModule,
        "$([Environment]::NewLine)-- fixture intentionally differs from the current worktree source$([Environment]::NewLine)",
        $utf8)
    $validModuleRecord = [ordered]@{
        path = $installedProductionModule
        role = 'FPV Chase & Tag telemetry module'
        sha256 = (Get-FileHash -LiteralPath $installedProductionModule -Algorithm SHA256).Hash
    }
    Write-IntegrationManifest -ModuleRecords @($validModuleRecord)
    $originalModsText = "ExampleOtherMod : 1$([Environment]::NewLine)FPVChaseAndTagTelemetry : 1$([Environment]::NewLine)"
    Write-Utf8 -Path $modsFile -Content $originalModsText
    $originalModsBytes = [System.IO.File]::ReadAllBytes($modsFile)

    Invoke-Probe -Action Status
    Assert-True (-not (Test-Path -LiteralPath $manifestPath)) 'Initial Status changed the not-installed fixture.'

    Assert-Rejected -Operation { Invoke-Probe -Action Install -Consent -AssumeRunning } `
        -Message 'Install did not refuse a running game.'
    Assert-True (-not (Test-Path -LiteralPath $manifestPath)) 'Running-game rejection changed the fixture.'

    Assert-Rejected -Operation { Invoke-Probe -Action Install } `
        -Message 'Install did not require explicit consent.'

    Write-IntegrationManifest -ModuleRecords @()
    Assert-Rejected -Operation { Invoke-Probe -Action Install -Consent } `
        -Message 'Install accepted a production manifest without a telemetry module record.'

    $malformedModuleRecord = [ordered]@{
        path = $installedProductionModule
        role = 'FPV Chase & Tag telemetry module'
        sha256 = 'not-a-sha256'
    }
    Write-IntegrationManifest -ModuleRecords @($malformedModuleRecord)
    Assert-Rejected -Operation { Invoke-Probe -Action Install -Consent } `
        -Message 'Install accepted a malformed telemetry module record.'

    Write-IntegrationManifest -ModuleRecords @($validModuleRecord, $validModuleRecord)
    Assert-Rejected -Operation { Invoke-Probe -Action Install -Consent } `
        -Message 'Install accepted duplicate telemetry module records.'
    Write-IntegrationManifest -ModuleRecords @($validModuleRecord)

    $outsideFixture = Join-Path $projectRoot 'artifacts\tests\drone-profile-probe-outside'
    Assert-Rejected -Operation {
        & $probeScript -Action Status -GameBinaryDirectory $binaryRoot -StateRoot $stateRoot `
            -ArtifactsRoot $outsideFixture -TestFixtureRoot $fixtureRoot `
            -TestProductionInstallManifest $integrationManifestPath
    } -Message 'Fixture mode permitted an output outside its declared root.'

    $junctionTarget = Join-Path $fixtureRoot 'junction-target'
    New-Item -ItemType Directory -Path $junctionTarget -Force | Out-Null
    $junction = $null
    try {
        try {
            $junction = New-Item -ItemType Junction -Path $probeRoot -Target $junctionTarget -ErrorAction Stop
        }
        catch {
            $exception = $_.Exception
            $accessDenied = $exception -is [System.UnauthorizedAccessException] -or
                $exception.InnerException -is [System.UnauthorizedAccessException] -or
                ($exception -is [System.ComponentModel.Win32Exception] -and $exception.NativeErrorCode -eq 5)
            if (-not $accessDenied) {
                throw
            }
            Write-Host 'SKIP reparse-point runtime fixture: the current Windows sandbox denied junction creation; static reparse guards remain policy-checked.'
        }
        if ($null -ne $junction) {
            Assert-Rejected -Operation { Invoke-Probe -Action Install -Consent } `
                -Message 'Install did not reject a reparse-point probe target.'
        }
    }
    finally {
        if ($null -ne $junction -and (Test-Path -LiteralPath $junction.FullName)) {
            Remove-Item -LiteralPath $junction.FullName -Force
        }
    }

    Invoke-Probe -Action Install -Consent
    Assert-True (Test-Path -LiteralPath $manifestPath -PathType Leaf) 'Install manifest was not created.'
    Assert-True (Test-Path -LiteralPath $probeModule -PathType Leaf) 'Probe module was not installed.'
    Assert-True ((Get-Content -LiteralPath $modsFile -Raw) -match
        '(?m)^FPVChaseAndTagDroneProfileProbe\s*:\s*1\s*$') 'Probe mod was not enabled.'
    Assert-True ((Get-Content -LiteralPath $modsFile -Raw) -match
        '(?m)^ExampleOtherMod\s*:\s*1\s*$') 'Install removed an unrelated mod entry.'

    Invoke-Probe -Action Install -Consent
    $entryCount = ([regex]::Matches(
        (Get-Content -LiteralPath $modsFile -Raw),
        '(?m)^FPVChaseAndTagDroneProfileProbe\s*:\s*1\s*$')).Count
    Assert-True ($entryCount -eq 1) 'Idempotent install duplicated the probe registry entry.'

    Write-Utf8 -Path $reportFile -Content '{'
    Assert-Rejected -Operation { Invoke-Probe -Action Capture -AssumeRunning } `
        -Message 'Capture accepted malformed JSON.'

    [System.IO.File]::WriteAllBytes($reportFile, [byte[]]::new(65537))
    Assert-Rejected -Operation { Invoke-Probe -Action Capture -AssumeRunning } `
        -Message 'Capture accepted an oversized report.'

    Write-Json -Path $reportFile -Value (New-ValidReport)
    (Get-Item -LiteralPath $reportFile).LastWriteTimeUtc = [DateTime]::UtcNow.AddMinutes(-20)
    Assert-Rejected -Operation { Invoke-Probe -Action Capture -AssumeRunning } `
        -Message 'Capture accepted a stale report.'

    $noImageReport = New-ValidReport
    $noImageReport.status = 'image-not-found'
    $noImageReport.thumbnail.status = 'not-found'
    $noImageReport.thumbnail.resourceClass = $null
    $noImageReport.thumbnail.assetPath = $null
    $noImageReport.thumbnail.width = $null
    $noImageReport.thumbnail.height = $null
    $noImageReport.thumbnail.exportStatus = 'not-attempted'
    Write-Json -Path $reportFile -Value $noImageReport
    Invoke-Probe -Action Capture -AssumeRunning
    $noImageCapture = Get-Content -LiteralPath (Join-Path $artifactRoot 'drone-profile-v1.json') -Raw | ConvertFrom-Json
    Assert-True ($null -eq $noImageCapture.thumbnail.width -and $null -eq $noImageCapture.thumbnail.height) `
        'Capture converted unknown thumbnail dimensions into misleading zeroes.'

    Write-Json -Path $reportFile -Value (New-ValidReport)
    Invoke-Probe -Action Capture -AssumeRunning
    $capturedReportPath = Join-Path $artifactRoot 'drone-profile-v1.json'
    Assert-True (Test-Path -LiteralPath $capturedReportPath -PathType Leaf) 'Validated report was not copied.'
    $captured = Get-Content -LiteralPath $capturedReportPath -Raw | ConvertFrom-Json
    Assert-True ($captured.model.displayName -eq 'Air 75 II Racing') 'Sanitized report lost the model name.'
    Assert-True ($captured.thumbnail.assetPath -eq '/Game/UI/Drone/T_Air75II') `
        'Sanitized report lost the virtual asset path.'
    $capturedRaw = Get-Content -LiteralPath $capturedReportPath -Raw
    Assert-True ($capturedRaw -notmatch [regex]::Escape($fixtureRoot)) 'Sanitized report leaked a local path.'

    $exportedReport = New-ValidReport
    $exportedReport.thumbnail.width = 1
    $exportedReport.thumbnail.height = 1
    $exportedReport.thumbnail.exportStatus = 'exported'
    $exportedReport.thumbnail.exportFile = 'drone-profile-preview.png'
    $exportedReport.thumbnail.exportSha256 = $null
    $previewPath = Join-Path $probeScripts 'drone-profile-preview.png'
    [System.IO.File]::WriteAllBytes(
        $previewPath,
        [Convert]::FromBase64String(
            'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII='))
    Write-Json -Path $reportFile -Value $exportedReport
    Invoke-Probe -Action Capture -AssumeRunning
    $exportedCapture = Get-Content -LiteralPath $capturedReportPath -Raw | ConvertFrom-Json
    $expectedPreviewHash = (Get-FileHash -LiteralPath $previewPath -Algorithm SHA256).Hash
    Assert-True ($exportedCapture.thumbnail.exportSha256 -eq $expectedPreviewHash) `
        'Capture did not compute and inject the local preview SHA-256.'
    Assert-True (Test-Path -LiteralPath (Join-Path $artifactRoot 'drone-profile-preview.png') -PathType Leaf) `
        'Validated PNG preview was not copied to the ignored artifact directory.'

    $invalidHdrReport = New-ValidReport
    $invalidHdrReport.thumbnail.width = 128
    $invalidHdrReport.thumbnail.height = 128
    $invalidHdrReport.thumbnail.exportStatus = 'exported'
    $invalidHdrReport.thumbnail.exportFile = 'drone-profile-preview.hdr'
    $invalidHdrReport.thumbnail.exportSha256 = $null
    $invalidHdrPath = Join-Path $probeScripts 'drone-profile-preview.hdr'
    Write-Utf8 -Path $invalidHdrPath -Content "#?RADIANCE`nFORMAT=32-bit_rle_rgbe`n`n-Y 0 +X 0`n"
    Write-Json -Path $reportFile -Value $invalidHdrReport
    Assert-Rejected -Operation { Invoke-Probe -Action Capture -AssumeRunning } `
        -Message 'Capture accepted a zero-dimension Radiance HDR as a successful export.'

    $originalManifestJson = Get-Content -LiteralPath $manifestPath -Raw
    $sentinelDirectory = Join-Path $fixtureRoot 'sentinel'
    New-Item -ItemType Directory -Path $sentinelDirectory -Force | Out-Null
    $sentinel = Join-Path $sentinelDirectory 'preserve.txt'
    Write-Utf8 -Path $sentinel -Content 'preserve'
    $hostile = $originalManifestJson | ConvertFrom-Json
    $hostile.paths.moduleFile = Join-Path $binaryRoot '..\..\..\sentinel\preserve.txt'
    Write-Json -Path $manifestPath -Value $hostile
    Assert-Rejected -Operation { Invoke-Probe -Action Remove -Consent } `
        -Message 'Remove accepted traversal in the active manifest.'
    Assert-True (Test-Path -LiteralPath $sentinel -PathType Leaf) 'Traversal rejection removed the sentinel.'
    Assert-True (Test-Path -LiteralPath $probeModule -PathType Leaf) 'Traversal rejection changed the probe.'
    Write-Utf8 -Path $manifestPath -Content $originalManifestJson

    $installedModsBytes = [System.IO.File]::ReadAllBytes($modsFile)
    [System.IO.File]::AppendAllText(
        $modsFile,
        "LaterMod : 1$([Environment]::NewLine)",
        $utf8)
    Assert-Rejected -Operation { Invoke-Probe -Action Remove -Consent } `
        -Message 'Remove accepted registry drift.'
    Assert-True (Test-Path -LiteralPath $probeModule -PathType Leaf) 'Drift rejection deleted the probe module.'
    [System.IO.File]::WriteAllBytes($modsFile, $installedModsBytes)

    # The live module opens its report before publishing. An interrupted run
    # may therefore leave an owned zero-byte report; cleanup must remain safe
    # and restore the registry exactly instead of trapping the installation.
    [System.IO.File]::WriteAllBytes($reportFile, [byte[]]::new(0))
    Assert-True ((Get-Item -LiteralPath $reportFile).Length -eq 0) `
        'Zero-byte interrupted report fixture was not created.'

    $legacyPreviewPath = Join-Path $probeScripts 'drone-profile-preview'
    Write-Utf8 -Path $legacyPreviewPath -Content "#?RADIANCE`nFORMAT=32-bit_rle_rgbe`n`n-Y 0 +X 0`n"
    Assert-True (Test-Path -LiteralPath $legacyPreviewPath -PathType Leaf) `
        'Legacy extensionless export fixture was not created.'

    Invoke-Probe -Action Remove -Consent
    Assert-True (-not (Test-Path -LiteralPath $probeRoot)) 'Probe directory remains after removal.'
    Assert-True (-not (Test-Path -LiteralPath $manifestPath)) 'Active manifest remains after removal.'
    Assert-True (@(Get-ChildItem -LiteralPath $stateRoot -Filter 'install-manifest.removed.*.json').Count -eq 1) `
        'Removed manifest archive is missing.'
    $restoredModsBytes = [System.IO.File]::ReadAllBytes($modsFile)
    Assert-True ($restoredModsBytes.Length -eq $originalModsBytes.Length) 'Restored mods registry length changed.'
    Assert-True ([System.Linq.Enumerable]::SequenceEqual[byte]($restoredModsBytes, $originalModsBytes)) `
        'Remove did not restore the exact original mods registry bytes.'

    Invoke-Probe -Action Remove -Consent
    Write-Host 'PASS drone profile probe installer: containment, consent, idempotence, hostile input, capture bounds, exact restoration, and package exclusion.'
}
finally {
    if ($null -eq $previousTestMode) {
        Remove-Item Env:FPVCT_DRONE_PROBE_TEST_MODE -ErrorAction SilentlyContinue
    }
    else {
        $env:FPVCT_DRONE_PROBE_TEST_MODE = $previousTestMode
    }
    $resolvedFixture = [System.IO.Path]::GetFullPath($fixtureRoot)
    $allowedPrefix = $projectRoot.TrimEnd([System.IO.Path]::DirectorySeparatorChar) +
        [System.IO.Path]::DirectorySeparatorChar + 'artifacts' + [System.IO.Path]::DirectorySeparatorChar +
        'tests' + [System.IO.Path]::DirectorySeparatorChar
    if ($resolvedFixture.StartsWith($allowedPrefix, [System.StringComparison]::OrdinalIgnoreCase) -and
        (Test-Path -LiteralPath $resolvedFixture)) {
        Remove-Item -LiteralPath $resolvedFixture -Recurse -Force
    }
}
