[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
. (Join-Path $PSScriptRoot 'UiPreviewAssertions.ps1')

$artifactsRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\tests'))
$testRoot = [IO.Path]::GetFullPath((Join-Path $artifactsRoot 'ui-preview-assertions'))
if (-not $testRoot.StartsWith($artifactsRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'UI preview assertion fixtures must remain below artifacts/tests.'
}
if (Test-Path -LiteralPath $testRoot -PathType Container) {
    Remove-Item -LiteralPath $testRoot -Recurse -Force
}
New-Item -ItemType Directory -Path $testRoot -Force | Out-Null

$diagnostic = Join-Path $testRoot 'preview-error.txt'
foreach ($fixture in @(
    @{ Input = 'UI_HUD_COLLISION 1040x784'; Output = 'UI_HUD_COLLISION 1040x784' }
    @{ Input = 'UI_RENDER_IO'; Output = 'UI_RENDER_IO' }
    @{ Input = "UI_HUD_EMPTY 1600x900`ninjected"; Output = 'UI_RENDER_FAILED' }
    @{ Input = 'UI_RENDER_IO C:\private'; Output = 'UI_RENDER_FAILED' }
    @{ Input = ('A' * 65); Output = 'UI_RENDER_FAILED' }
)) {
    [IO.File]::WriteAllText($diagnostic, $fixture.Input)
    if ((Get-PreviewFailureCode -RenderDirectory $testRoot) -cne "$($fixture.Output) images=0") {
        throw 'Renderer diagnostic leaked unexpected data or lost a known code.'
    }
}
Write-Host 'PASS bounded renderer diagnostics and redaction'

# Keep the December hosted failure as negative evidence. Both the exact core
# area and its inclusive bounds matter, even if the button and menu are valid.
$badgePath = Join-Path $testRoot 'settings-badge.png'
$menuPath = Join-Path $testRoot 'settings-menu.png'
$accent = [Drawing.Color]::FromArgb(8, 127, 245)
$menu = [Drawing.Bitmap]::new(450, 548)
$canvas = [Drawing.Graphics]::FromImage($menu)
$brush = [Drawing.SolidBrush]::new($accent)
try {
    $canvas.FillRectangle($brush, 20, 462, 410, 66)
    $menu.Save($menuPath, [Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $brush.Dispose()
    $canvas.Dispose()
    $menu.Dispose()
}

foreach ($fixture in @(
    @{ X = 70; Y = 11; Size = 19; Count = 272; Error = $null }
    @{ X = 71; Y = 12; Size = 18; Count = 243; Error = 'UI_UPDATE_NOTIFICATION_POSITION_INVALID pixels=243 bounds=71..88,12..29' }
    @{ X = 70; Y = 11; Size = 19; Count = 259; Error = 'UI_UPDATE_NOTIFICATION_POSITION_INVALID' }
    @{ X = 71; Y = 12; Size = 18; Count = 272; Error = 'UI_UPDATE_NOTIFICATION_POSITION_INVALID' }
    @{ X = 71; Y = 11; Size = 19; Count = 272; Error = 'UI_UPDATE_NOTIFICATION_ARC_ALIGNMENT_INVALID' }
)) {
    $bitmap = [Drawing.Bitmap]::new(99, 99)
    $surface = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(29, 31, 36))
    $canvas = [Drawing.Graphics]::FromImage($bitmap)
    try {
        $canvas.FillRectangle($surface, 15, 15, 69, 69)
        $canvas.FillRectangle([Drawing.Brushes]::White, 42, 43, 15, 15)
        $center = ($fixture.Size - 1) / 2d
        $samples = foreach ($x in 0..($fixture.Size - 1)) {
            foreach ($y in 0..($fixture.Size - 1)) {
                [pscustomobject]@{ X = $x; Y = $y; Radius = ($x - $center) * ($x - $center) + ($y - $center) * ($y - $center) }
            }
        }
        foreach ($point in ($samples | Sort-Object Radius | Select-Object -First $fixture.Count)) {
            $bitmap.SetPixel($point.X + $fixture.X, $point.Y + $fixture.Y, $accent)
        }
        $bitmap.Save($badgePath, [Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $canvas.Dispose()
        $surface.Dispose()
        $bitmap.Dispose()
    }

    try {
        $evidence = Assert-UpdateAvailableVisuals -NotificationPath $badgePath -MenuPath $menuPath
        if ($fixture.Error -or $evidence.NotificationAccentPixels -ne 272 -or $evidence.NotificationOverlapTopRight -ne '4,5') {
            throw 'Unexpected Settings badge acceptance or overlap.'
        }
    }
    catch {
        if (!$fixture.Error -or !$_.Exception.Message.StartsWith($fixture.Error, [StringComparison]::Ordinal)) {
            throw
        }
    }
}
Write-Host 'PASS Settings badge area, extent, arc and overlap, including rejection of the 243-pixel hosted regression.'

function New-ReadyFixture {
    param(
        [Parameter(Mandatory)]
        [string] $Path,

        [Parameter(Mandatory)]
        [System.Drawing.Color] $StatusColor
    )

    # 671x688 is the constrained hosted-runner viewport that exposed the
    # former coordinate-scaling bug. It is a crop of the 760x780 design
    # surface, not a resized copy of that surface.
    $bitmap = [System.Drawing.Bitmap]::new(671, 688)
    try {
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        try {
            $graphics.Clear([System.Drawing.Color]::FromArgb(17, 18, 20))
        }
        finally {
            $graphics.Dispose()
        }

        for ($index = 0; $index -lt 12; $index++) {
            $x = 583 + ($index % 6)
            $y = 352 + [Math]::Floor($index / 6)
            $bitmap.SetPixel($x, $y, $StatusColor)
        }
        $bitmap.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $bitmap.Dispose()
    }
}

$greenFixture = Join-Path $testRoot 'ready-green-cropped-671x688.png'
$whiteFixture = Join-Path $testRoot 'ready-white-cropped-671x688.png'
$grayFixture = Join-Path $testRoot 'ready-gray-cropped-671x688.png'
$yellowFixture = Join-Path $testRoot 'ready-yellow-cropped-671x688.png'
$redFixture = Join-Path $testRoot 'ready-red-cropped-671x688.png'

# This is an antialias-like blend of #00CF65 over the dark application row,
# not the exact theme color. The semantic assertion must still recognize it.
New-ReadyFixture -Path $greenFixture -StatusColor ([System.Drawing.Color]::FromArgb(13, 97, 50))
$greenEvidence = Assert-ReadyPreviewSuccessColor -Path $greenFixture
if ($greenEvidence.SemanticGreenPixels -ne 12 -or
    $greenEvidence.MinimumX -ne 560 -or
    $greenEvidence.MaximumX -ne 650 -or
    $greenEvidence.MinimumY -ne 340 -or
    $greenEvidence.MaximumY -ne 378) {
    throw 'The cropped viewport did not retain the absolute Ready status region.'
}

New-ReadyFixture -Path $whiteFixture -StatusColor ([System.Drawing.Color]::White)
New-ReadyFixture -Path $grayFixture -StatusColor ([System.Drawing.Color]::FromArgb(118, 122, 132))
New-ReadyFixture -Path $yellowFixture -StatusColor ([System.Drawing.Color]::FromArgb(255, 204, 0))
New-ReadyFixture -Path $redFixture -StatusColor ([System.Drawing.Color]::FromArgb(255, 78, 90))
foreach ($nonGreenFixture in @($whiteFixture, $grayFixture, $yellowFixture, $redFixture)) {
    $nonGreenRejected = $false
    try {
        $null = Assert-ReadyPreviewSuccessColor -Path $nonGreenFixture
    }
    catch {
        $nonGreenRejected = $_.Exception.Message -match '^UI_READY_SUCCESS_COLOR_MISSING '
    }
    if (-not $nonGreenRejected) {
        throw 'White, muted-gray, yellow and red Ready status pixels must not satisfy the semantic success-color assertion.'
    }
}

# Every semantic point in a 100-percent preview follows the same cropped
# viewport contract. Poison the formerly rescaled locations so this regression
# proves that the shared sampler uses the unchanged design coordinates.
$croppedBitmap = [System.Drawing.Bitmap]::new(671, 688)
try {
    $graphics = [System.Drawing.Graphics]::FromImage($croppedBitmap)
    try {
        $graphics.Clear([System.Drawing.Color]::FromArgb(1, 2, 3))
    }
    finally {
        $graphics.Dispose()
    }

    $croppedBitmap.SetPixel(43, 43, [System.Drawing.Color]::FromArgb(17, 18, 20))
    $croppedBitmap.SetPixel(62, 62, [System.Drawing.Color]::White)
    $croppedBitmap.SetPixel(400, 205, [System.Drawing.Color]::FromArgb(42, 25, 29))
    $croppedBitmap.SetPixel(55, 55, [System.Drawing.Color]::FromArgb(134, 134, 135))

    $logoBackground = Get-AbsoluteDesignPixel -Bitmap $croppedBitmap -X 43 -Y 43
    $logoCenter = Get-AbsoluteDesignPixel -Bitmap $croppedBitmap -X 62 -Y 62
    $invalidJoin = Get-AbsoluteDesignPixel -Bitmap $croppedBitmap -X 400 -Y 205
    if ($logoBackground.R -ne 17 -or $logoBackground.G -ne 18 -or $logoBackground.B -ne 20 -or
        $logoCenter.R -ne 255 -or $logoCenter.G -ne 255 -or $logoCenter.B -ne 255 -or
        $invalidJoin.R -ne 42 -or $invalidJoin.G -ne 25 -or $invalidJoin.B -ne 29) {
        throw 'The cropped viewport rescaled an absolute semantic design point.'
    }

    $missingPointRejected = $false
    try {
        $null = Get-AbsoluteDesignPixel -Bitmap $croppedBitmap -X 700 -Y 205
    }
    catch {
        $missingPointRejected = $_.Exception.Message -match '^UI_ABSOLUTE_DESIGN_POINT_MISSING '
    }
    if (-not $missingPointRejected) {
        throw 'An absolute semantic point outside the cropped preview must fail closed.'
    }
}
finally {
    $croppedBitmap.Dispose()
}

$fullDesignBitmap = [System.Drawing.Bitmap]::new(760, 780)
try {
    for ($y = 175; $y -le 235; $y++) {
        $fullDesignBitmap.SetPixel(167, $y, [System.Drawing.Color]::FromArgb(39, 41, 47))
    }
    $coverage = Get-ExactDesignScanlineCoverage $fullDesignBitmap 1 167 175 235 39 41 47
    if ($coverage -ne 1d) {
        throw 'A complete design scanline did not preserve its exact semantic coverage.'
    }
}
finally {
    $fullDesignBitmap.Dispose()
}

$croppedScanlineBitmap = [System.Drawing.Bitmap]::new(671, 688)
try {
    $missingScanlineRejected = $false
    try {
        $null = Get-ExactDesignScanlineCount $croppedScanlineBitmap 1 672 175 235 26 27 31
    }
    catch {
        $missingScanlineRejected = $_.Exception.Message -match '^UI_DESIGN_SCANLINE_MISSING '
    }
    if (-not $missingScanlineRejected) {
        throw 'A semantic scanline outside a cropped viewport must fail closed instead of clamping to its edge.'
    }
}
finally {
    $croppedScanlineBitmap.Dispose()
}

$hudMatrixRoot = Join-Path $testRoot 'hud-matrix'
New-Item -ItemType Directory -Path $hudMatrixRoot -Force | Out-Null

function New-HudMatrixFixture {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [int] $Width,
        [Parameter(Mandatory)] [int] $Height,
        [Parameter(Mandatory)] [System.Drawing.Color] $Background
    )

    $bitmap = [System.Drawing.Bitmap]::new($Width, $Height)
    try {
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        try {
            $graphics.Clear($Background)
        }
        finally {
            $graphics.Dispose()
        }
        $bitmap.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $bitmap.Dispose()
    }
}

function Add-HudEditorFrameFixture {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [double] $DpiScale
    )

    $temporaryPath = $Path + '.frame.png'
    $bitmap = [System.Drawing.Bitmap]::new($Path)
    try {
        $cornerInset = [Math]::Ceiling(12d * $DpiScale)
        $frameColor = [System.Drawing.Color]::FromArgb(255, 53, 56, 64)
        for ($y = $cornerInset; $y -lt ($bitmap.Height - $cornerInset); $y++) {
            $bitmap.SetPixel(0, $y, $frameColor)
            $bitmap.SetPixel($bitmap.Width - 1, $y, $frameColor)
        }
        for ($x = $cornerInset; $x -lt ($bitmap.Width - $cornerInset); $x++) {
            $bitmap.SetPixel($x, 0, $frameColor)
            $bitmap.SetPixel($x, $bitmap.Height - 1, $frameColor)
        }
        $bitmap.Save($temporaryPath, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $bitmap.Dispose()
    }
    Move-Item -LiteralPath $temporaryPath -Destination $Path -Force
}

function Add-HudEditorFooterFixture {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [double] $DpiScale
    )

    $temporaryPath = $Path + '.footer.png'
    $bitmap = [System.Drawing.Bitmap]::new($Path)
    try {
        $actionY = $bitmap.Height - [Math]::Ceiling(36d * $DpiScale)
        if ([Math]::Abs($DpiScale - 1.5d) -lt 0.01d) {
            $starts = @(146, 276, 406)
            $widths = @(118, 118, 118)
        }
        else {
            $starts = @(97, 184, 271)
            $widths = @(79, 78, 78)
        }
        for ($index = 0; $index -lt 3; $index++) {
            $color = if ($index -eq 2) {
                [System.Drawing.Color]::FromArgb(255, 8, 127, 245)
            }
            else {
                [System.Drawing.Color]::FromArgb(255, 39, 41, 47)
            }
            for ($x = $starts[$index]; $x -lt ($starts[$index] + $widths[$index]); $x++) {
                $bitmap.SetPixel($x, $actionY, $color)
            }
        }
        $bitmap.Save($temporaryPath, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $bitmap.Dispose()
    }
    Move-Item -LiteralPath $temporaryPath -Destination $Path -Force
}

$editorFixtureNames = @(
    'hud-editor-game.png'
    'hud-editor-game-content.png'
    'hud-editor-result.png'
    'hud-editor-transitions.png'
    'hud-editor-overlap.png'
    'hud-editor-save-error.png'
    'hud-editor-reset.png'
)
foreach ($fileName in $editorFixtureNames) {
    $editorFixturePath = Join-Path $hudMatrixRoot $fileName
    New-HudMatrixFixture -Path $editorFixturePath -Width 360 -Height 720 `
        -Background ([System.Drawing.Color]::FromArgb(255, 17, 18, 20))
    Add-HudEditorFrameFixture -Path $editorFixturePath -DpiScale 1d
    Add-HudEditorFooterFixture -Path $editorFixturePath -DpiScale 1d
}
$scaledEditorFixturePath = Join-Path $hudMatrixRoot 'hud-editor-game-dpi-150.png'
New-HudMatrixFixture -Path $scaledEditorFixturePath -Width 540 -Height 1080 `
    -Background ([System.Drawing.Color]::FromArgb(255, 17, 18, 20))
Add-HudEditorFrameFixture -Path $scaledEditorFixturePath -DpiScale 1.5d
Add-HudEditorFooterFixture -Path $scaledEditorFixturePath -DpiScale 1.5d
New-HudMatrixFixture -Path (Join-Path $hudMatrixRoot 'main-window.png') -Width 760 -Height 780 `
    -Background ([System.Drawing.Color]::FromArgb(255, 17, 18, 20))

$overlayFixtureNames = @(
    'overlay-hud-edit-top-left.png'
    'overlay-hud-edit-bottom-right.png'
    'overlay-hud-edit-hidden-selected.png'
    'overlay-hud-edit-transitions.png'
    'overlay-hud-edit-overlap.png'
    'overlay-hud-edit-guides.png'
)
foreach ($fileName in $overlayFixtureNames) {
    New-HudMatrixFixture -Path (Join-Path $hudMatrixRoot $fileName) -Width 1600 -Height 900 `
        -Background ([System.Drawing.Color]::FromArgb(89, 0, 0, 0))
}

$gameFixturePath = Join-Path $hudMatrixRoot 'hud-editor-game.png'
$gameFixtureTemp = $gameFixturePath + '.tmp.png'
$gameFixture = [System.Drawing.Bitmap]::new($gameFixturePath)
try {
    for ($y = 100; $y -lt 140; $y++) {
        for ($x = 10; $x -lt 50; $x++) {
            $gameFixture.SetPixel($x, $y, [System.Drawing.Color]::FromArgb(255, 8, 127, 245))
        }
    }
    $gameFixture.SetPixel(334, 11, [System.Drawing.Color]::White)
    $gameFixture.Save($gameFixtureTemp, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $gameFixture.Dispose()
}
Move-Item -LiteralPath $gameFixtureTemp -Destination $gameFixturePath -Force

$mainFixturePath = Join-Path $hudMatrixRoot 'main-window.png'
$mainFixtureTemp = $mainFixturePath + '.tmp.png'
$mainFixture = [System.Drawing.Bitmap]::new($mainFixturePath)
try {
    $mainFixture.SetPixel(734, 11, [System.Drawing.Color]::White)
    $mainFixture.Save($mainFixtureTemp, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $mainFixture.Dispose()
}
Move-Item -LiteralPath $mainFixtureTemp -Destination $mainFixturePath -Force

$overlapFixturePath = Join-Path $hudMatrixRoot 'hud-editor-overlap.png'
$overlapFixtureTemp = $overlapFixturePath + '.tmp.png'
$overlapFixture = [System.Drawing.Bitmap]::new($overlapFixturePath)
try {
    for ($y = 100; $y -lt 150; $y++) {
        for ($x = 20; $x -lt 70; $x++) {
            $overlapFixture.SetPixel($x, $y, [System.Drawing.Color]::FromArgb(255, 246, 201, 76))
        }
    }
    $overlapFixture.Save($overlapFixtureTemp, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $overlapFixture.Dispose()
}
Move-Item -LiteralPath $overlapFixtureTemp -Destination $overlapFixturePath -Force

$topLeftFixturePath = Join-Path $hudMatrixRoot 'overlay-hud-edit-top-left.png'
$topLeftFixtureTemp = $topLeftFixturePath + '.tmp.png'
$topLeftFixture = [System.Drawing.Bitmap]::new($topLeftFixturePath)
try {
    for ($y = 20; $y -lt 340; $y++) {
        $topLeftFixture.SetPixel(12, $y, [System.Drawing.Color]::FromArgb(255, 8, 127, 245))
    }
    for ($x = 20; $x -lt 340; $x++) {
        $topLeftFixture.SetPixel($x, 12, [System.Drawing.Color]::FromArgb(255, 8, 127, 245))
    }
    for ($y = 50; $y -lt 90; $y++) {
        for ($x = 50; $x -lt 150; $x++) {
            $topLeftFixture.SetPixel($x, $y, [System.Drawing.Color]::FromArgb(255, 235, 235, 235))
        }
    }
    for ($y = 50; $y -lt 70; $y++) {
        for ($x = 400; $x -lt 430; $x++) {
            $topLeftFixture.SetPixel($x, $y, [System.Drawing.Color]::FromArgb(255, 255, 82, 99))
        }
    }
    $topLeftFixture.SetPixel(1380, 65, [System.Drawing.Color]::FromArgb(244, 80, 81, 83))
    $topLeftFixture.Save($topLeftFixtureTemp, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $topLeftFixture.Dispose()
}
Move-Item -LiteralPath $topLeftFixtureTemp -Destination $topLeftFixturePath -Force

$resultFixturePath = Join-Path $hudMatrixRoot 'overlay-hud-edit-bottom-right.png'
$resultFixtureTemp = $resultFixturePath + '.tmp.png'
$resultFixture = [System.Drawing.Bitmap]::new($resultFixturePath)
try {
    for ($y = 100; $y -lt 150; $y++) {
        for ($x = 900; $x -lt 1000; $x++) {
            $resultFixture.SetPixel($x, $y, [System.Drawing.Color]::FromArgb(255, 235, 235, 235))
        }
    }
    for ($y = 150; $y -lt 230; $y++) {
        for ($x = 1100; $x -lt 1200; $x++) {
            $resultFixture.SetPixel($x, $y, [System.Drawing.Color]::FromArgb(255, 246, 201, 76))
        }
    }
    for ($y = 100; $y -lt 120; $y++) {
        for ($x = 1300; $x -lt 1350; $x++) {
            $resultFixture.SetPixel($x, $y, [System.Drawing.Color]::FromArgb(255, 0, 207, 101))
        }
    }
    $resultFixture.Save($resultFixtureTemp, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $resultFixture.Dispose()
}
Move-Item -LiteralPath $resultFixtureTemp -Destination $resultFixturePath -Force

$transitionFixturePath = Join-Path $hudMatrixRoot 'overlay-hud-edit-transitions.png'
$transitionFixtureTemp = $transitionFixturePath + '.tmp.png'
$transitionFixture = [System.Drawing.Bitmap]::new($transitionFixturePath)
try {
    for ($y = 300; $y -lt 345; $y++) {
        for ($x = 700; $x -lt 750; $x++) {
            $transitionFixture.SetPixel($x, $y, [System.Drawing.Color]::FromArgb(255, 246, 201, 76))
        }
    }
    $transitionFixture.Save($transitionFixtureTemp, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $transitionFixture.Dispose()
}
Move-Item -LiteralPath $transitionFixtureTemp -Destination $transitionFixturePath -Force

$hiddenFixturePath = Join-Path $hudMatrixRoot 'overlay-hud-edit-hidden-selected.png'
$hiddenFixtureTemp = $hiddenFixturePath + '.tmp.png'
$hiddenFixture = [System.Drawing.Bitmap]::new($hiddenFixturePath)
try {
    $hiddenFixture.SetPixel(1380, 65, [System.Drawing.Color]::FromArgb(135, 43, 43, 45))
    $hiddenFixture.Save($hiddenFixtureTemp, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $hiddenFixture.Dispose()
}
Move-Item -LiteralPath $hiddenFixtureTemp -Destination $hiddenFixturePath -Force

$guidesFixturePath = Join-Path $hudMatrixRoot 'overlay-hud-edit-guides.png'
$guidesFixtureTemp = $guidesFixturePath + '.tmp.png'
$guidesFixture = [System.Drawing.Bitmap]::new($guidesFixturePath)
try {
    for ($y = 20; $y -lt 520; $y++) {
        $guidesFixture.SetPixel(800, $y, [System.Drawing.Color]::FromArgb(255, 8, 127, 245))
    }
    for ($x = 20; $x -lt 920; $x++) {
        $guidesFixture.SetPixel($x, 450, [System.Drawing.Color]::FromArgb(255, 8, 127, 245))
    }
    $guidesFixture.Save($guidesFixtureTemp, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $guidesFixture.Dispose()
}
Move-Item -LiteralPath $guidesFixtureTemp -Destination $guidesFixturePath -Force

$hudEvidence = Assert-HudEditorVisualMatrix -RenderRoot $hudMatrixRoot
if ($hudEvidence.EditorStates -ne 8 -or
    $hudEvidence.CanvasStates -ne 6 -or
    $hudEvidence.RepresentativeGameTextPixels -lt 3000 -or
    $hudEvidence.RepresentativeHunterPixels -lt 500 -or
    $hudEvidence.RepresentativeResultTextPixels -lt 4000 -or
    $hudEvidence.RepresentativeVictoryPixels -lt 5000 -or
    $hudEvidence.RepresentativeReadyPixels -lt 500 -or
    $hudEvidence.RepresentativeCountdownPixels -lt 1500 -or
    $hudEvidence.OuterFrameCoverage100Percent -lt 99.9d -or
    $hudEvidence.OuterFrameCoverage150Percent -lt 99.9d -or
    $hudEvidence.FooterMinimumActionWidth100Dip -lt 75d -or
    $hudEvidence.FooterMinimumActionWidth150Dip -lt 75d -or
    $hudEvidence.FooterMaximumActionWidthSpread100Pixels -gt 1d -or
    $hudEvidence.FooterActionWidthSpread150Pixels -gt 1d -or
    $hudEvidence.FooterMaximumSeparatorCoverage100Percent -ge 98d -or
    $hudEvidence.FooterSeparatorCoverage150Percent -ge 98d -or
    [Math]::Abs($hudEvidence.VeilOpacityPercent - 34.9019607843d) -gt 0.001d -or
    [Math]::Abs($hudEvidence.HiddenSelectionOpacityPercent - 29.6774193548d) -gt 0.001d) {
    throw 'The HUD editor matrix did not preserve its deterministic dimensions and opacity evidence.'
}

$frameFixturePath = Join-Path $hudMatrixRoot 'hud-editor-result.png'
$frameFixtureTemp = $frameFixturePath + '.frame-poisoned.png'
$frameFixture = [System.Drawing.Bitmap]::new($frameFixturePath)
try {
    $background = [System.Drawing.Color]::FromArgb(255, 17, 18, 20)
    for ($y = 220; $y -lt 360; $y++) {
        for ($offset = 0; $offset -lt 4; $offset++) {
            $frameFixture.SetPixel($offset, $y, $background)
            $frameFixture.SetPixel($frameFixture.Width - 1 - $offset, $y, $background)
        }
    }
    $frameFixture.Save($frameFixtureTemp, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $frameFixture.Dispose()
}
Move-Item -LiteralPath $frameFixtureTemp -Destination $frameFixturePath -Force
$discontinuousFrameRejected = $false
try {
    $null = Assert-HudEditorVisualMatrix -RenderRoot $hudMatrixRoot
}
catch {
    $discontinuousFrameRejected = $_.Exception.Message -match '^UI_HUD_EDITOR_FRAME_DISCONTINUOUS '
}
if (-not $discontinuousFrameRejected) {
    throw 'The HUD editor matrix accepted a broken outer frame through the central body.'
}
Add-HudEditorFrameFixture -Path $frameFixturePath -DpiScale 1d

$backgroundFixturePath = Join-Path $hudMatrixRoot 'hud-editor-result.png'
$backgroundFixtureTemp = $backgroundFixturePath + '.background-poisoned.png'
$backgroundFixture = [System.Drawing.Bitmap]::new($backgroundFixturePath)
try {
    $backgroundFixture.SetPixel(180, 20, [System.Drawing.Color]::FromArgb(255, 23, 24, 27))
    $backgroundFixture.Save($backgroundFixtureTemp, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $backgroundFixture.Dispose()
}
Move-Item -LiteralPath $backgroundFixtureTemp -Destination $backgroundFixturePath -Force
$backgroundDiscontinuityRejected = $false
try {
    $null = Assert-HudEditorVisualMatrix -RenderRoot $hudMatrixRoot
}
catch {
    $backgroundDiscontinuityRejected = $_.Exception.Message -match '^UI_HUD_EDITOR_BACKGROUND_DISCONTINUITY '
}
if (-not $backgroundDiscontinuityRejected) {
    throw 'The HUD editor matrix accepted different title, body and footer backgrounds.'
}
$backgroundFixtureTemp = $backgroundFixturePath + '.background-restored.png'
$backgroundFixture = [System.Drawing.Bitmap]::new($backgroundFixturePath)
try {
    $backgroundFixture.SetPixel(180, 20, [System.Drawing.Color]::FromArgb(255, 17, 18, 20))
    $backgroundFixture.Save($backgroundFixtureTemp, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $backgroundFixture.Dispose()
}
Move-Item -LiteralPath $backgroundFixtureTemp -Destination $backgroundFixturePath -Force

$separatorFixturePath = Join-Path $hudMatrixRoot 'hud-editor-save-error.png'
$separatorFixtureTemp = $separatorFixturePath + '.separator-poisoned.png'
$separatorFixture = [System.Drawing.Bitmap]::new($separatorFixturePath)
try {
    for ($x = 8; $x -lt 352; $x++) {
        $separatorFixture.SetPixel($x, 650, [System.Drawing.Color]::FromArgb(255, 53, 56, 64))
    }
    $separatorFixture.Save($separatorFixtureTemp, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $separatorFixture.Dispose()
}
Move-Item -LiteralPath $separatorFixtureTemp -Destination $separatorFixturePath -Force
$footerSeparatorRejected = $false
try {
    $null = Assert-HudEditorVisualMatrix -RenderRoot $hudMatrixRoot
}
catch {
    $footerSeparatorRejected = $_.Exception.Message -match '^UI_HUD_EDITOR_FOOTER_SEPARATOR_PRESENT '
}
if (-not $footerSeparatorRejected) {
    throw 'The HUD editor matrix accepted a full-width footer separator.'
}
$separatorFixtureTemp = $separatorFixturePath + '.separator-restored.png'
$separatorFixture = [System.Drawing.Bitmap]::new($separatorFixturePath)
try {
    for ($x = 8; $x -lt 352; $x++) {
        $separatorFixture.SetPixel($x, 650, [System.Drawing.Color]::FromArgb(255, 17, 18, 20))
    }
    $separatorFixture.Save($separatorFixtureTemp, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $separatorFixture.Dispose()
}
Move-Item -LiteralPath $separatorFixtureTemp -Destination $separatorFixturePath -Force

$actionFixturePath = Join-Path $hudMatrixRoot 'hud-editor-game.png'
$actionFixtureTemp = $actionFixturePath + '.actions-poisoned.png'
$actionFixture = [System.Drawing.Bitmap]::new($actionFixturePath)
try {
    $background = [System.Drawing.Color]::FromArgb(255, 17, 18, 20)
    for ($x = 2; $x -lt 358; $x++) {
        $actionFixture.SetPixel($x, 684, $background)
    }
    foreach ($range in @(@(165, 220, 39, 41, 47), @(229, 284, 39, 41, 47), @(293, 348, 8, 127, 245))) {
        $color = [System.Drawing.Color]::FromArgb(255, $range[2], $range[3], $range[4])
        for ($x = $range[0]; $x -le $range[1]; $x++) {
            $actionFixture.SetPixel($x, 684, $color)
        }
    }
    $actionFixture.Save($actionFixtureTemp, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $actionFixture.Dispose()
}
Move-Item -LiteralPath $actionFixtureTemp -Destination $actionFixturePath -Force
$narrowActionsRejected = $false
try {
    $null = Assert-HudEditorVisualMatrix -RenderRoot $hudMatrixRoot
}
catch {
    $narrowActionsRejected = $_.Exception.Message -match '^UI_HUD_EDITOR_FOOTER_ACTIONS_NOT_EXPANDED '
}
if (-not $narrowActionsRejected) {
    throw 'The HUD editor matrix accepted the former narrow footer actions.'
}
$actionFixtureTemp = $actionFixturePath + '.actions-cleared.png'
$actionFixture = [System.Drawing.Bitmap]::new($actionFixturePath)
try {
    for ($x = 2; $x -lt 358; $x++) {
        $actionFixture.SetPixel($x, 684, [System.Drawing.Color]::FromArgb(255, 17, 18, 20))
    }
    $actionFixture.Save($actionFixtureTemp, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $actionFixture.Dispose()
}
Move-Item -LiteralPath $actionFixtureTemp -Destination $actionFixturePath -Force
Add-HudEditorFooterFixture -Path $actionFixturePath -DpiScale 1d

$actionFixtureTemp = $actionFixturePath + '.width-poisoned.png'
$actionFixture = [System.Drawing.Bitmap]::new($actionFixturePath)
try {
    for ($x = 172; $x -le 175; $x++) {
        $actionFixture.SetPixel($x, 684, [System.Drawing.Color]::FromArgb(255, 17, 18, 20))
    }
    $actionFixture.Save($actionFixtureTemp, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $actionFixture.Dispose()
}
Move-Item -LiteralPath $actionFixtureTemp -Destination $actionFixturePath -Force
$unequalActionsRejected = $false
try {
    $null = Assert-HudEditorVisualMatrix -RenderRoot $hudMatrixRoot
}
catch {
    $unequalActionsRejected = $_.Exception.Message -match '^UI_HUD_EDITOR_FOOTER_ACTION_WIDTH_MISMATCH '
}
if (-not $unequalActionsRejected) {
    throw 'The HUD editor matrix accepted unequal footer action widths.'
}
$actionFixtureTemp = $actionFixturePath + '.width-cleared.png'
$actionFixture = [System.Drawing.Bitmap]::new($actionFixturePath)
try {
    for ($x = 2; $x -lt 358; $x++) {
        $actionFixture.SetPixel($x, 684, [System.Drawing.Color]::FromArgb(255, 17, 18, 20))
    }
    $actionFixture.Save($actionFixtureTemp, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $actionFixture.Dispose()
}
Move-Item -LiteralPath $actionFixtureTemp -Destination $actionFixturePath -Force
Add-HudEditorFooterFixture -Path $actionFixturePath -DpiScale 1d

$representativeFixtureTemp = $topLeftFixturePath + '.representative-poisoned.png'
$representativeFixture = [System.Drawing.Bitmap]::new($topLeftFixturePath)
try {
    for ($y = 50; $y -lt 70; $y++) {
        for ($x = 400; $x -lt 430; $x++) {
            $representativeFixture.SetPixel($x, $y, [System.Drawing.Color]::FromArgb(89, 0, 0, 0))
        }
    }
    $representativeFixture.Save($representativeFixtureTemp, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $representativeFixture.Dispose()
}
Move-Item -LiteralPath $representativeFixtureTemp -Destination $topLeftFixturePath -Force
$representativeContentRejected = $false
try {
    $null = Assert-HudEditorVisualMatrix -RenderRoot $hudMatrixRoot
}
catch {
    $representativeContentRejected = $_.Exception.Message -match '^UI_HUD_REPRESENTATIVE_GAME_CONTENT_MISSING '
}
if (-not $representativeContentRejected) {
    throw 'The HUD editor matrix accepted a geometry-only Game preview without a representative Hunter role.'
}

$representativeFixtureRestoreTemp = $topLeftFixturePath + '.representative-restored.png'
$representativeFixtureRestore = [System.Drawing.Bitmap]::new($topLeftFixturePath)
try {
    for ($y = 50; $y -lt 70; $y++) {
        for ($x = 400; $x -lt 430; $x++) {
            $representativeFixtureRestore.SetPixel($x, $y, [System.Drawing.Color]::FromArgb(255, 255, 82, 99))
        }
    }
    $representativeFixtureRestore.Save($representativeFixtureRestoreTemp, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $representativeFixtureRestore.Dispose()
}
Move-Item -LiteralPath $representativeFixtureRestoreTemp -Destination $topLeftFixturePath -Force

$poisonedGameFixtureTemp = $gameFixturePath + '.poisoned.png'
$poisonedGameFixture = [System.Drawing.Bitmap]::new($gameFixturePath)
try {
    for ($y = 200; $y -lt 220; $y++) {
        for ($x = 100; $x -lt 130; $x++) {
            $poisonedGameFixture.SetPixel($x, $y, [System.Drawing.Color]::FromArgb(255, 188, 221, 238))
        }
    }
    $poisonedGameFixture.Save($poisonedGameFixtureTemp, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $poisonedGameFixture.Dispose()
}
Move-Item -LiteralPath $poisonedGameFixtureTemp -Destination $gameFixturePath -Force
$lightSurfaceRejected = $false
try {
    $null = Assert-HudEditorVisualMatrix -RenderRoot $hudMatrixRoot
}
catch {
    $lightSurfaceRejected = $_.Exception.Message -match '^UI_HUD_EDITOR_LIGHT_SURFACE_PRESENT '
}
if (-not $lightSurfaceRejected) {
    throw 'The HUD editor matrix accepted a large unreadable light control surface.'
}

Write-Host 'PASS UI preview semantic assertions: cropped viewports keep absolute points, reject missing design scanlines, accept only semantic Ready green, and enforce the HUD editor matrix.'
$global:LASTEXITCODE = 0
