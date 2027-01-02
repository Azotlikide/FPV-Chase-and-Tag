[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$ci = Get-Content -LiteralPath (Join-Path $root '.github\workflows\ci.yml') -Raw
$packageBuilder = Get-Content -LiteralPath (Join-Path $root 'tools\package-app.ps1') -Raw
$packageTest = Get-Content -LiteralPath (Join-Path $root 'tests\AppPackage.Tests.ps1') -Raw
$updaterProcessTest = Get-Content -LiteralPath (Join-Path $root 'tests\PortableUpdaterProcess.Tests.ps1') -Raw
$previewAssertions = Get-Content -LiteralPath (Join-Path $root 'tests\UiPreviewAssertions.ps1') -Raw
$previewRenderer = Get-Content -LiteralPath (Join-Path $root 'src\FPVChaseAndTag.App\Services\UiPreviewRenderer.cs') -Raw
$releaseWorkflow = Get-Content -LiteralPath (Join-Path $root '.github\workflows\release-draft.yml') -Raw
$uiWorkflow = Get-Content -LiteralPath (Join-Path $root '.github\workflows\ui-compatibility.yml') -Raw

foreach ($required in @(
    'name: Windows application tests',
    'timeout-minutes: 120',
    'fetch-depth: 0',
    'persist-credentials: false',
    './tools/fetch-package-dependencies.ps1',
    'actions/cache@55cc8345863c7cc4c66a329aec7e433d2d1c52a9',
    './tools/build-gns-ice.ps1 -BootstrapSource -VcpkgCommit $env:FPVCT_VCPKG_COMMIT',
    'Build and verify the exact unpublished release package',
    'Package preflight tag collision:',
    'git tag --no-sign $preflightTag $headCommit',
    '$env:RELEASE_TAG = $preflightTag',
    './tools/package-app.ps1',
    './tools/assert-release-licenses.ps1',
    './tests/AppPackage.Tests.ps1',
    'Remove-Item -LiteralPath Env:RELEASE_TAG',
    'git tag --delete $preflightTag',
    'SIMULATION-DEMO-package-preflight-',
    'Verify package preflight did not rewrite tracked source'
)) {
    if (-not $ci.Contains($required, [StringComparison]::Ordinal)) {
        throw "Required pre-tag package preflight marker is missing: $required"
    }
}

$orderedMarkers = @(
    './tools/assert-release-licenses.ps1 -VerifySdk',
    './tools/test.ps1 -SkipNativeProcessTests',
    './tools/fetch-package-dependencies.ps1',
    './tools/build-gns-ice.ps1 -BootstrapSource -VcpkgCommit $env:FPVCT_VCPKG_COMMIT',
    './tools/package-app.ps1',
    './tools/assert-release-licenses.ps1 -VerifyPackage',
    './tests/AppPackage.Tests.ps1'
)
$previousIndex = -1
foreach ($marker in $orderedMarkers) {
    $index = $ci.IndexOf($marker, [StringComparison]::Ordinal)
    if ($index -le $previousIndex) {
        throw "The pre-tag package preflight order is unsafe near: $marker"
    }
    $previousIndex = $index
}

if ($ci.Contains('git push', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Ordinary CI must never push its disposable package-preflight tag.'
}
if (-not $ci.Contains("permissions:`n  contents: read", [StringComparison]::Ordinal)) {
    throw 'Ordinary CI package preflight must retain read-only repository permissions.'
}
if ($packageBuilder.Contains('[switch] $Preflight', [StringComparison]::Ordinal) -or
    $packageBuilder.Contains('AllowUntaggedStable', [StringComparison]::Ordinal)) {
    throw 'Package preflight must exercise the exact stable tag guard instead of adding a bypass to the packager.'
}
foreach ($updaterPackageMarker in @(
    'src\FPVChaseAndTag.Updater\FPVChaseAndTag.Updater.csproj',
    "'-p:PublishSingleFile=true'",
    "'-p:IncludeNativeLibrariesForSelfExtract=true'",
    "'FPVChaseAndTag.Updater.exe'",
    "applicationUpdatePortableHelper = 'FPVChaseAndTag.Updater.exe'",
    'applicationUpdatePortableHelperProtocol = 1',
    'tests\PortableUpdaterProcess.Tests.ps1',
    '-UpdaterPath $publishedUpdaterSource'
)) {
    if (-not $packageBuilder.Contains($updaterPackageMarker, [StringComparison]::Ordinal)) {
        throw "The exact package preflight no longer builds its isolated updater boundary: $updaterPackageMarker"
    }
}
$updaterIsolationIndex = $packageBuilder.IndexOf('$unexpectedUpdaterFiles.Count -ne 0', [StringComparison]::Ordinal)
$updaterProcessIndex = $packageBuilder.IndexOf('tests\PortableUpdaterProcess.Tests.ps1', [StringComparison]::Ordinal)
$updaterCopyIndex = $packageBuilder.IndexOf('Copy-Item -LiteralPath $publishedUpdaterSource', [StringComparison]::Ordinal)
if ($updaterIsolationIndex -lt 0 -or
    $updaterProcessIndex -le $updaterIsolationIndex -or
    $updaterCopyIndex -le $updaterProcessIndex) {
    throw 'Packaging must process-test the exact isolated updater publication before adding it to the product package.'
}
foreach ($updaterHarnessMarker in @(
    'SIMULATION / DEMO ONLY',
    '$localDotnet = Join-Path $root',
    "`$readyLine = 'FPVCT_UPDATER_READY_V1'",
    'The updater did not wait for the running application to close.',
    'The updater accepted the hostile archive.',
    'The updater result journal disclosed a local path.'
)) {
    if (-not $updaterProcessTest.Contains($updaterHarnessMarker, [StringComparison]::Ordinal)) {
        throw "The exact-package updater lifecycle harness lost a required fail-closed assertion: $updaterHarnessMarker"
    }
}
foreach ($updaterPackageAssertion in @(
    "'FPVChaseAndTag.Updater.exe'",
    "applicationUpdatePortableHelper -ne 'FPVChaseAndTag.Updater.exe'",
    'applicationUpdatePortableHelperProtocol -ne 1',
    'The extracted dedicated updater is not byte-identical to the isolated packaged updater.'
)) {
    if (-not $packageTest.Contains($updaterPackageAssertion, [StringComparison]::Ordinal)) {
        throw "Package verification no longer fails closed on its dedicated updater: $updaterPackageAssertion"
    }
}
foreach ($absoluteSemanticProbe in @(
    'Get-AbsoluteDesignPixel -Bitmap $invalidBitmap -X 400 -Y 205',
    'Get-AbsoluteDesignPixel -Bitmap $mainBitmap -X 40 -Y 50',
    'Get-AbsoluteDesignPixel -Bitmap $mainBitmap -X 62 -Y 51'
)) {
    if (-not $packageTest.Contains($absoluteSemanticProbe, [StringComparison]::Ordinal)) {
        throw "Packaged 100-percent semantic preview has lost its absolute design probe: $absoluteSemanticProbe"
    }
}
foreach ($forbiddenScaledProbe in @(
    '$invalidBitmap.Width / 760.0',
    '$invalidBitmap.Height / 780.0',
    '$mainBitmap.Width / 760.0',
    '$mainBitmap.Height / 780.0'
)) {
    if ($packageTest.Contains($forbiddenScaledProbe, [StringComparison]::Ordinal)) {
        throw "A cropped 100-percent semantic preview must not rescale its design point: $forbiddenScaledProbe"
    }
}
foreach ($fullDesignMarker in @(
    'waitingViewport.Content is not FrameworkElement waitingDesign',
    'RenderElement((FrameworkElement)waitingWindow.Content, waitingPath);',
    'waitingDesign.LayoutTransform = Transform.Identity;',
    'RenderElement(waitingDesign, waitingDesignPath);',
    'RenderElement(waitingDesign, Path.Combine(directory, fileName), dpi);'
)) {
    if (-not $previewRenderer.Contains($fullDesignMarker, [StringComparison]::Ordinal)) {
        throw "The borderless-control DPI matrix must render the complete design surface: $fullDesignMarker"
    }
}
foreach ($packageDesignMarker in @(
    'Assert-BorderlessDesignMatrix -RenderRoot $previewRoot',
    'Assert-InfectionSeriesVisualMatrix -RenderRoot $previewRoot',
    'Assert-HudEditorVisualMatrix -RenderRoot $previewRoot',
    'Count -ne 104'
)) {
    if (-not $packageTest.Contains($packageDesignMarker, [StringComparison]::Ordinal)) {
        throw "Package verification no longer fails closed on a complete DPI design surface: $packageDesignMarker"
    }
}
foreach ($sharedDesignMarker in @(
    'function Assert-BorderlessDesignMatrix',
    'function Assert-InfectionSeriesVisualMatrix',
    'function Assert-HudEditorVisualMatrix',
    'UI_DESIGN_MATRIX_SIZE_INVALID',
    'UI_DESIGN_SCANLINE_MISSING',
    'UI_BORDERLESS_SURFACE_MISSING',
    'UI_BORDERLESS_OUTLINE_PRESENT',
    'UI_SEGMENT_ACCENT_GAP',
    'UI_INFECTION_CONTINUE_PROGRESS_INVALID'
)) {
    if (-not $previewAssertions.Contains($sharedDesignMarker, [StringComparison]::Ordinal)) {
        throw "Shared UI assertions no longer fail closed on the complete design matrix: $sharedDesignMarker"
    }
}
foreach ($forbiddenViewportScale in @(
    '$bitmap.Width / 760.0',
    '$bitmap.Height / 780.0',
    '$layoutScale',
    'Limit-Int ([int][Math]::Round($XDip * $Scale))'
)) {
    if ($packageTest.Contains($forbiddenViewportScale, [StringComparison]::Ordinal) -or
        $previewAssertions.Contains($forbiddenViewportScale, [StringComparison]::Ordinal)) {
        throw "A semantic DPI scanline must not infer scale from or clamp into a cropped viewport: $forbiddenViewportScale"
    }
}
foreach ($releaseEvidenceMarker in @(
    'actions: read',
    'Require successful pre-tag validation for the exact source commit',
    'EXPECTED_RELEASE_SHA: ${{ steps.resolve-release-sha.outputs.release-sha }}',
    '-f head_sha="$EXPECTED_RELEASE_SHA"',
    "require_successful_push_run 'ci.yml' 'CI package preflight'",
    "require_successful_push_run 'quality.yml' 'source-quality validation'",
    "require_successful_push_run 'ui-compatibility.yml' 'hosted Windows UI compatibility'",
    'Upload bounded SIMULATION-DEMO package preview evidence',
    'SIMULATION-DEMO-release-package-previews',
    'artifacts/tests/app-package/rendered/*.png',
    'if-no-files-found: warn'
)) {
    if (-not $releaseWorkflow.Contains($releaseEvidenceMarker, [StringComparison]::Ordinal)) {
        throw "The release workflow is missing bounded visual failure evidence: $releaseEvidenceMarker"
    }
}
foreach ($hostedUiMarker in @(
    "push:`n    branches:`n      - main",
    'windows-2022',
    'windows-2025',
    'tests/UiPreviewAssertions.ps1',
    'SIMULATION-DEMO-ui-compatibility-'
)) {
    if (-not $uiWorkflow.Contains($hostedUiMarker, [StringComparison]::Ordinal)) {
        throw "The pre-tag hosted UI regression is missing: $hostedUiMarker"
    }
}

Write-Host 'PASS package preflight policy: required CI builds and verifies the exact package under a disposable local tag, never pushes it, and cleans up fail-closed.'
$global:LASTEXITCODE = 0
