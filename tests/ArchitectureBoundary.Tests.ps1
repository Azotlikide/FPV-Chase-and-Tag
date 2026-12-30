#requires -Version 7.4
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$sourceRoot = Join-Path $projectRoot 'src'

$expectedReferences = [ordered]@{
    'FPVChaseAndTag.Core' = @()
    'FPVChaseAndTag.Installation' = @()
    'FPVChaseAndTag.Persistence' = @()
    'FPVChaseAndTag.Signaling' = @()
    'FPVChaseAndTag.Updates' = @()
    'FPVChaseAndTag.Updater' = @('FPVChaseAndTag.Updates')
    'FPVChaseAndTag.Telemetry' = @('FPVChaseAndTag.Core')
    'FPVChaseAndTag.Networking' = @('FPVChaseAndTag.Core')
    'FPVChaseAndTag.Integration' = @(
        'FPVChaseAndTag.Core',
        'FPVChaseAndTag.Networking',
        'FPVChaseAndTag.Telemetry'
    )
    'FPVChaseAndTag.App' = @(
        'FPVChaseAndTag.Core',
        'FPVChaseAndTag.Installation',
        'FPVChaseAndTag.Integration',
        'FPVChaseAndTag.Networking',
        'FPVChaseAndTag.Persistence',
        'FPVChaseAndTag.Telemetry',
        'FPVChaseAndTag.Updates'
    )
}

[xml]$solution = Get-Content -LiteralPath (Join-Path $projectRoot 'FPVChaseAndTag.slnx') -Raw
$productionProjects = @(
    $solution.SelectNodes("/Solution/Folder[@Name='/product/' or @Name='/services/']/Project") |
        ForEach-Object { $_.GetAttribute('Path') } | Sort-Object
)
$expectedPaths = @($expectedReferences.Keys | ForEach-Object { "src/$_/$_.csproj" } | Sort-Object)
if (Compare-Object $expectedPaths $productionProjects -CaseSensitive) {
    throw 'Every product and service project in the solution must have a dependency policy.'
}

$solutionProjects = @($solution.SelectNodes('//Project') | ForEach-Object { $_.GetAttribute('Path') })
$repositoryProjects = @(& git -C $projectRoot ls-files --cached --others --exclude-standard -- '*.csproj')
if ($LASTEXITCODE -ne 0 -or $repositoryProjects.Count -eq 0 -or
    (Compare-Object $repositoryProjects $solutionProjects -CaseSensitive)) {
    throw 'The solution must include every repository project exactly once at its actual path.'
}

foreach ($entry in $expectedReferences.GetEnumerator()) {
    $projectName = [string]$entry.Key
    $projectPath = Join-Path (Join-Path $sourceRoot $projectName) "$projectName.csproj"
    if (-not (Test-Path -LiteralPath $projectPath -PathType Leaf)) {
        throw "Architecture project is missing: $projectName"
    }

    [xml]$project = Get-Content -LiteralPath $projectPath -Raw
    $actual = @(
        $project.SelectNodes('/Project/ItemGroup/ProjectReference') |
            ForEach-Object { [IO.Path]::GetFileNameWithoutExtension([string]$_.GetAttribute('Include')) } |
            Sort-Object -Unique
    )
    $expected = @($entry.Value | Sort-Object -Unique)
    if ([string]::Join('|', $actual) -ne [string]::Join('|', $expected)) {
        throw "Unexpected dependency boundary for $projectName. Expected [$([string]::Join(', ', $expected))], found [$([string]::Join(', ', $actual))]. Record an ADR and update this test for an intentional boundary change."
    }

    $forbidden = @($actual | Where-Object { $_ -match '(?:\.Tests?|\.Testing|\.UiPreview)$' })
    if ($forbidden.Count -gt 0) {
        throw "Production project $projectName references test infrastructure: $([string]::Join(', ', $forbidden))"
    }
}

$coreProject = Get-Content -LiteralPath (Join-Path $sourceRoot 'FPVChaseAndTag.Core/FPVChaseAndTag.Core.csproj') -Raw
foreach ($forbiddenCoreMarker in @('UseWPF', 'Microsoft.WindowsDesktop.App', 'GameNetworkingSockets', 'PresentationFramework')) {
    if ($coreProject.IndexOf($forbiddenCoreMarker, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
        throw "Core acquired a platform or transport dependency: $forbiddenCoreMarker"
    }
}

$persistenceRoot = Join-Path $sourceRoot 'FPVChaseAndTag.Persistence'
$persistenceProject = Get-Content -LiteralPath (Join-Path $persistenceRoot 'FPVChaseAndTag.Persistence.csproj') -Raw
foreach ($forbiddenPersistenceMarker in @('UseWPF', 'PresentationFramework', 'FPVChaseAndTag.App')) {
    if ($persistenceProject.IndexOf($forbiddenPersistenceMarker, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
        throw "Persistence acquired a UI dependency: $forbiddenPersistenceMarker"
    }
}
foreach ($requiredPrimitive in @('AtomicFile.cs', 'BoundedJsonFile.cs', 'SafeArchiveStore.cs')) {
    if (-not (Test-Path -LiteralPath (Join-Path $persistenceRoot $requiredPrimitive) -PathType Leaf)) {
        throw "Persistence primitive is missing: $requiredPrimitive"
    }
}

$appPersistenceFacades = @(
    'Services/LocalSettings.cs',
    'Services/OverlayLayoutStore.cs',
    'Services/RunReportArchiveService.cs',
    'Services/PrivateMatchReportStore.cs'
)
foreach ($relativeFacade in $appPersistenceFacades) {
    $content = Get-Content -LiteralPath (Join-Path (Join-Path $sourceRoot 'FPVChaseAndTag.App') $relativeFacade) -Raw
    if ($content -match '\b(?:File|Directory|FileInfo|DirectoryInfo|FileStream)\.') {
        throw "App persistence facade still performs direct filesystem I/O: $relativeFacade"
    }
}

$obsoleteProductArtifacts = @(
    'FPVChaseAndTag.App/LayoutInspectorOverlay.cs',
    'FPVChaseAndTag.App/OverlayWindow.xaml',
    'FPVChaseAndTag.App/OverlayWindow.xaml.cs',
    'FPVChaseAndTag.App/ViewModels/OverlayViewModel.cs'
)
foreach ($obsoleteArtifact in $obsoleteProductArtifacts) {
    if (Test-Path -LiteralPath (Join-Path $sourceRoot $obsoleteArtifact)) {
        throw "Obsolete product artifact was reintroduced: $obsoleteArtifact"
    }
}

$boundedInboxSource = Get-Content -LiteralPath (Join-Path $sourceRoot 'FPVChaseAndTag.Networking/Transport/BoundedInbox.cs') -Raw
$testRateLimiter = Join-Path $projectRoot 'tests/FPVChaseAndTag.Networking.Testing/FixedWindowRateLimiter.cs'
$networkingProductionSources = [string]::Join("`n", @(
    Get-ChildItem -LiteralPath (Join-Path $sourceRoot 'FPVChaseAndTag.Networking') -Filter '*.cs' -File -Recurse |
        ForEach-Object { Get-Content -LiteralPath $_.FullName -Raw }
))
if ($boundedInboxSource.IndexOf('FixedWindowRateLimiter', [StringComparison]::Ordinal) -ge 0 -or
    $networkingProductionSources.IndexOf('FixedWindowRateLimiter', [StringComparison]::Ordinal) -ge 0 -or
    -not (Test-Path -LiteralPath $testRateLimiter -PathType Leaf)) {
    throw 'The deterministic fixed-window limiter must remain test-only.'
}

$obsoleteRepositoryArtifacts = @(
    'design-qa-preview16.md',
    'src/FPVChaseAndTag.App/Assets/AppMark.svg',
    'src/FPVChaseAndTag.App/Assets/Fonts/MaterialIcons-Regular.ttf',
    'src/FPVChaseAndTag.App/Assets/HostCrown.png',
    'src/FPVChaseAndTag.App/Assets/HostCrownBlue.png',
    'src/FPVChaseAndTag.App/Assets/Hud/edit-tools.svg',
    'src/FPVChaseAndTag.App/Assets/Hud/skull.svg',
    'src/FPVChaseAndTag.App/Assets/Hud/stopwatch-paused.svg',
    'src/FPVChaseAndTag.App/Assets/Hud/stopwatch-running.svg',
    'src/FPVChaseAndTag.App/Assets/Hud/trophy-laurel.svg',
    'tools/Normalize-HostCrownAsset.ps1',
    'tools/create-preview23-design-qa.ps1',
    'tools/create-preview24-design-qa.ps1'
)
foreach ($obsoleteArtifact in $obsoleteRepositoryArtifacts) {
    if (Test-Path -LiteralPath (Join-Path $projectRoot $obsoleteArtifact)) {
        throw "Retired historical artifact was reintroduced: $obsoleteArtifact"
    }
}

$engineSlices = @(
    'ChaseAndTagEngine.cs',
    'ChaseAndTagEngine.Transitions.cs',
    'ChaseAndTagEngine.Telemetry.cs',
    'ChaseAndTagEngine.Capture.cs',
    'ChaseAndTagEngine.Scoring.cs',
    'ChaseAndTagEngine.Rematch.cs',
    'ChaseAndTagEngine.Projection.cs'
)
$gameplayRoot = Join-Path $sourceRoot 'FPVChaseAndTag.Core/Gameplay'
foreach ($engineSlice in $engineSlices) {
    $engineSlicePath = Join-Path $gameplayRoot $engineSlice
    if (-not (Test-Path -LiteralPath $engineSlicePath -PathType Leaf)) {
        throw "Chase-and-tag engine responsibility slice is missing: $engineSlice"
    }
    if ((Get-Content -LiteralPath $engineSlicePath).Count -gt 350) {
        throw "Chase-and-tag engine responsibility slice grew back into a monolith: $engineSlice"
    }
}

$splitTestProjects = @(
    'FPVChaseAndTag.App.Tests',
    'FPVChaseAndTag.Core.Tests',
    'FPVChaseAndTag.Integration.Tests',
    'FPVChaseAndTag.Networking.Tests',
    'FPVChaseAndTag.Signaling.Tests',
    'FPVChaseAndTag.Telemetry.Tests',
    'FPVChaseAndTag.Updates.Tests'
)
foreach ($testProject in $splitTestProjects) {
    $testDirectory = Join-Path (Join-Path $projectRoot 'tests') $testProject
    $entryPoint = Join-Path $testDirectory 'Program.cs'
    if ((Get-Content -LiteralPath $entryPoint).Count -gt 200) {
        throw "Test entry point grew back into a monolith: $testProject/Program.cs"
    }

    $featureSlices = @(Get-ChildItem -LiteralPath $testDirectory -Filter 'Program.*.cs' -File |
        Where-Object Name -ne 'Program.TestTypes.cs')
    if ($featureSlices.Count -lt 2) {
        throw "Feature test slices are missing for $testProject."
    }
    foreach ($featureSlice in $featureSlices) {
        $content = Get-Content -LiteralPath $featureSlice.FullName
        if ($content.Count -gt 700 -or
            [string]::Join("`n", $content).IndexOf('partial class Program', [StringComparison]::Ordinal) -lt 0) {
            throw "Invalid or oversized feature test slice: $($featureSlice.FullName)"
        }
    }
}

$integrationSlices = @(
    'PrivateMatchHostSession.Handshake.cs',
    'PrivateMatchHostSession.Clock.cs',
    'PrivateMatchHostSession.Runtime.cs',
    'PrivateMatchHostSession.Transmission.cs',
    'PrivateMatchHostSession.RoleTransitions.cs',
    'PrivateMatchHostSession.Lifecycle.cs',
    'PrivateMatchHostSession.Telemetry.cs',
    'PrivateMatchClientSession.Runtime.cs',
    'PrivateMatchClientSession.RoleTransitions.cs',
    'PrivateMatchClientSession.Transmission.cs'
)
$transportSlices = @(
    'GnsAssistedPeer.Signaling.cs',
    'GnsAssistedPeer.Reception.cs',
    'GnsAssistedPeer.Transmission.cs',
    'GnsAssistedPeer.Diagnostics.cs',
    'GnsAssistedPeer.Lifecycle.cs',
    'GnsCustomSignalingBridge.Signaling.cs',
    'GnsCustomSignalingBridge.Reception.cs',
    'GnsCustomSignalingBridge.Transmission.cs',
    'GnsCustomSignalingBridge.Diagnostics.cs',
    'GnsCustomSignalingBridge.Lifecycle.cs',
    'GnsCustomSignalingBridge.Interop.cs',
    'GnsDirectHost.cs',
    'GnsDirectClient.cs',
    'NativeLibraryGate.cs',
    'NativeDiagnosticClassifier.cs'
)
foreach ($slice in $integrationSlices) {
    $path = Join-Path (Join-Path $sourceRoot 'FPVChaseAndTag.Integration') $slice
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Private-match responsibility slice is missing: $slice"
    }
    if ((Get-Content -LiteralPath $path).Count -gt 600) {
        throw "Private-match responsibility slice grew back into a monolith: $slice"
    }
}
foreach ($slice in $transportSlices) {
    $path = Join-Path (Join-Path $sourceRoot 'FPVChaseAndTag.Networking/Transport') $slice
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Transport responsibility slice is missing: $slice"
    }
    if ((Get-Content -LiteralPath $path).Count -gt 600) {
        throw "Transport responsibility slice grew back into a monolith: $slice"
    }
}
foreach ($removedMonolith in @(
    'FPVChaseAndTag.Integration/PrivateMatchSessions.cs',
    'FPVChaseAndTag.Networking/Transport/DirectTransport.cs'
)) {
    if (Test-Path -LiteralPath (Join-Path $sourceRoot $removedMonolith)) {
        throw "Removed architecture monolith was reintroduced: $removedMonolith"
    }
}

$compatibilityVector = Join-Path $projectRoot 'tests/fixtures/signaling-v1-compatibility.json'
$dotnetSignalingProject = Get-Content -LiteralPath (Join-Path $projectRoot 'tests/FPVChaseAndTag.Signaling.Tests/FPVChaseAndTag.Signaling.Tests.csproj') -Raw
$cloudflareVectorLoader = Get-Content -LiteralPath (Join-Path $projectRoot 'deploy/cloudflare-signaling/test/compatibility-vector.ts') -Raw
if (-not (Test-Path -LiteralPath $compatibilityVector -PathType Leaf) -or
    $dotnetSignalingProject.IndexOf('signaling-v1-compatibility.json', [StringComparison]::Ordinal) -lt 0 -or
    $cloudflareVectorLoader.IndexOf('tests/fixtures/signaling-v1-compatibility.json', [StringComparison]::Ordinal) -lt 0) {
    throw 'The .NET and Cloudflare signaling implementations no longer consume their shared compatibility vector.'
}

Write-Host "Architecture boundary tests passed for $($expectedReferences.Count) production projects."
