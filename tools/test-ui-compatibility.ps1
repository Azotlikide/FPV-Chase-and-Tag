[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
. (Join-Path $projectRoot 'tests\UiPreviewAssertions.ps1')
$artifactsRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\tests'))
$outputRoot = [IO.Path]::GetFullPath($OutputDirectory)
if (-not $outputRoot.StartsWith($artifactsRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'UI compatibility output must remain below artifacts/tests.'
}

$renderRoot = Join-Path $outputRoot 'renders'
$reportPath = Join-Path $outputRoot 'ui-compatibility.json'
$stopwatch = [Diagnostics.Stopwatch]::StartNew()
$status = 'failed'
$failureCode = $null
$failureDetail = $null
$imageCount = 0
$readyGreenPixels = 0
$updateAccentPixels = 0
$updateCompletionSuccessPixels = 0
$borderlessDesignCases = 0
$infectionVisualCases = 0
$hudEditorVisualCases = 0
$hudRepresentativeGameTextPixels = 0
$hudRepresentativeHunterPixels = 0
$hudRepresentativeResultTextPixels = 0
$hudRepresentativeVictoryPixels = 0
$hudRepresentativeReadyPixels = 0
$hudRepresentativeCountdownPixels = 0
$hudEditorOuterFrameCoverage100Percent = 0d
$hudEditorOuterFrameCoverage150Percent = 0d
$hudEditorFooterMinimumActionWidth100Dip = 0d
$hudEditorFooterMinimumActionWidth150Dip = 0d
$hudEditorFooterMaximumActionWidthSpread100Pixels = 0d
$hudEditorFooterActionWidthSpread150Pixels = 0d
$hudEditorFooterMaximumSeparatorCoverage100Percent = 0d
$hudEditorFooterSeparatorCoverage150Percent = 0d

New-Item -ItemType Directory -Path $outputRoot -Force | Out-Null

try {
    $project = Join-Path $projectRoot 'tests\FPVChaseAndTag.UiPreview\FPVChaseAndTag.UiPreview.csproj'
    & dotnet restore $project --runtime win-x64 --locked-mode -m:1
    if ($LASTEXITCODE -ne 0) {
        throw [InvalidOperationException]::new('UI_RESTORE_FAILED')
    }

    & dotnet build $project --configuration Release --runtime win-x64 --no-restore -m:1
    if ($LASTEXITCODE -ne 0) {
        throw [InvalidOperationException]::new('UI_BUILD_FAILED')
    }

    & (Join-Path $projectRoot 'tests\AppUi.Tests.ps1')
    if ($LASTEXITCODE -ne 0) {
        throw [InvalidOperationException]::new('UI_STRUCTURE_FAILED')
    }

    & (Join-Path $projectRoot 'tools\render-ui-previews.ps1') -OutputDirectory $renderRoot | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw [InvalidOperationException]::new('UI_RENDER_FAILED')
    }

    $imageCount = @(Get-ChildItem -LiteralPath $renderRoot -Filter '*.png' -File).Count
    if ($imageCount -ne 109) {
        throw [InvalidOperationException]::new('UI_RENDER_COUNT_FAILED')
    }

    $readyEvidence = Assert-ReadyPreviewSuccessColor -Path (Join-Path $renderRoot 'ready-window.png')
    $readyGreenPixels = $readyEvidence.SemanticGreenPixels
    $updateEvidence = Assert-UpdateAvailableVisuals `
        -NotificationPath (Join-Path $renderRoot 'settings-update-notification-dpi-150.png') `
        -MenuPath (Join-Path $renderRoot 'settings-update-available-menu-dpi-150.png')
    $updateAccentPixels = $updateEvidence.MenuAccentPixels
    $updateCompletionEvidence = Assert-CompactUpdateCompletionVisual `
        -Path (Join-Path $renderRoot 'application-update-completed.png') `
        -MainWindowPath (Join-Path $renderRoot 'main-window.png')
    $updateCompletionSuccessPixels = $updateCompletionEvidence.SuccessPixels
    $null = Assert-UpdateResultStateVisual `
        -Path (Join-Path $renderRoot 'application-update-relaunch-failed.png') `
        -MainWindowPath (Join-Path $renderRoot 'main-window.png') `
        -ExpectedWidth 560 -ExpectedHeight 176 -IconKind Information `
        -SemanticRed 8 -SemanticGreen 127 -SemanticBlue 245
    $null = Assert-UpdateResultStateVisual `
        -Path (Join-Path $renderRoot 'application-update-failed.png') `
        -MainWindowPath (Join-Path $renderRoot 'main-window.png') `
        -ExpectedWidth 452 -ExpectedHeight 176 -IconKind Failure `
        -SemanticRed 255 -SemanticGreen 100 -SemanticBlue 112
    $borderlessEvidence = Assert-BorderlessDesignMatrix -RenderRoot $renderRoot
    $borderlessDesignCases = $borderlessEvidence.Cases
    $infectionEvidence = Assert-InfectionSeriesVisualMatrix -RenderRoot $renderRoot
    $infectionVisualCases = $infectionEvidence.RequiredFiles
    $hudEditorEvidence = Assert-HudEditorVisualMatrix -RenderRoot $renderRoot
    $hudEditorVisualCases = $hudEditorEvidence.EditorStates + $hudEditorEvidence.CanvasStates
    $hudRepresentativeGameTextPixels = $hudEditorEvidence.RepresentativeGameTextPixels
    $hudRepresentativeHunterPixels = $hudEditorEvidence.RepresentativeHunterPixels
    $hudRepresentativeResultTextPixels = $hudEditorEvidence.RepresentativeResultTextPixels
    $hudRepresentativeVictoryPixels = $hudEditorEvidence.RepresentativeVictoryPixels
    $hudRepresentativeReadyPixels = $hudEditorEvidence.RepresentativeReadyPixels
    $hudRepresentativeCountdownPixels = $hudEditorEvidence.RepresentativeCountdownPixels
    $hudEditorOuterFrameCoverage100Percent = $hudEditorEvidence.OuterFrameCoverage100Percent
    $hudEditorOuterFrameCoverage150Percent = $hudEditorEvidence.OuterFrameCoverage150Percent
    $hudEditorFooterMinimumActionWidth100Dip = $hudEditorEvidence.FooterMinimumActionWidth100Dip
    $hudEditorFooterMinimumActionWidth150Dip = $hudEditorEvidence.FooterMinimumActionWidth150Dip
    $hudEditorFooterMaximumActionWidthSpread100Pixels = $hudEditorEvidence.FooterMaximumActionWidthSpread100Pixels
    $hudEditorFooterActionWidthSpread150Pixels = $hudEditorEvidence.FooterActionWidthSpread150Pixels
    $hudEditorFooterMaximumSeparatorCoverage100Percent = $hudEditorEvidence.FooterMaximumSeparatorCoverage100Percent
    $hudEditorFooterSeparatorCoverage150Percent = $hudEditorEvidence.FooterSeparatorCoverage150Percent

    $status = 'passed'
}
catch {
    if (Test-Path -LiteralPath $renderRoot -PathType Container) {
        $imageCount = @(Get-ChildItem -LiteralPath $renderRoot -Filter '*.png' -File).Count
    }
    $failureDetail = $_.Exception.Message
    $failureCode = if ($failureDetail -match '^(UI_[A-Z_]+)(?:\s|$)') {
        $Matches[1]
    }
    else {
        'UI_COMPATIBILITY_FAILED'
    }
}
finally {
    $stopwatch.Stop()
    $report = [ordered]@{
        schemaVersion = 1
        evidenceClassification = 'SIMULATION / DEMO'
        status = $status
        failureCode = $failureCode
        durationMilliseconds = $stopwatch.ElapsedMilliseconds
        operatingSystem = [ordered]@{
            platform = 'Windows'
            version = [Environment]::OSVersion.Version.ToString()
            architecture = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
        }
        rendering = [ordered]@{
            kind = 'isolated deterministic WPF rendering'
            imageCount = $imageCount
            readySemanticGreenPixels = $readyGreenPixels
            updateAccentPixels = $updateAccentPixels
            updateCompletionSuccessPixels = $updateCompletionSuccessPixels
            borderlessDesignCases = $borderlessDesignCases
            infectionVisualCases = $infectionVisualCases
            hudEditorVisualCases = $hudEditorVisualCases
            hudRepresentativeGameTextPixels = $hudRepresentativeGameTextPixels
            hudRepresentativeHunterPixels = $hudRepresentativeHunterPixels
            hudRepresentativeResultTextPixels = $hudRepresentativeResultTextPixels
            hudRepresentativeVictoryPixels = $hudRepresentativeVictoryPixels
            hudRepresentativeReadyPixels = $hudRepresentativeReadyPixels
            hudRepresentativeCountdownPixels = $hudRepresentativeCountdownPixels
            hudEditorOuterFrameCoverage100Percent = $hudEditorOuterFrameCoverage100Percent
            hudEditorOuterFrameCoverage150Percent = $hudEditorOuterFrameCoverage150Percent
            hudEditorFooterMinimumActionWidth100Dip = $hudEditorFooterMinimumActionWidth100Dip
            hudEditorFooterMinimumActionWidth150Dip = $hudEditorFooterMinimumActionWidth150Dip
            hudEditorFooterMaximumActionWidthSpread100Pixels = $hudEditorFooterMaximumActionWidthSpread100Pixels
            hudEditorFooterActionWidthSpread150Pixels = $hudEditorFooterActionWidthSpread150Pixels
            hudEditorFooterMaximumSeparatorCoverage100Percent = $hudEditorFooterMaximumSeparatorCoverage100Percent
            hudEditorFooterSeparatorCoverage150Percent = $hudEditorFooterSeparatorCoverage150Percent
            requestedDpiPercent = @(100, 125, 150, 175, 200, 250, 300, 400)
            physicalMonitorValidated = $false
            displayHotPlugValidated = $false
        }
    }
    [IO.File]::WriteAllText(
        $reportPath,
        (($report | ConvertTo-Json -Depth 5) + [Environment]::NewLine),
        [Text.UTF8Encoding]::new($false))
}

if ($status -ne 'passed') {
    throw "UI compatibility validation failed with code $failureCode."
}

Write-Host "PASS UI compatibility matrix: $imageCount isolated renders; report=$reportPath"
Write-Host 'LIMITATION hosted and deterministic rendering does not validate physical multi-monitor, hot-plug, HDR, full-screen game interaction, or a real Windows 10/11 desktop.'
