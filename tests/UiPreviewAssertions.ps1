Add-Type -AssemblyName System.Drawing

function Get-PreviewFailureCode {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string] $RenderDirectory)

    $path = Join-Path $RenderDirectory 'preview-error.txt'
    $code = 'UI_RENDER_FAILED'
    if (Test-Path -LiteralPath $path -PathType Leaf) {
        $file = Get-Item -LiteralPath $path
        if ($file.Length -le 64 -and -not ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            $value = [IO.File]::ReadAllText($path)
            if ($value -cmatch '\AUI_(?:RENDER_(?:IO|ARGUMENT|STATE|FAILED)|HUD_(?:VIEWPORT|EMPTY|COLLISION|BOUNDS) [0-9]{1,5}x[0-9]{1,5})\z') {
                $code = $value
            }
        }
    }
    $count = @(Get-ChildItem -LiteralPath $RenderDirectory -File -Filter '*.png').Count
    return "$code images=$count"
}

function Get-AbsoluteDesignPixel {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [System.Drawing.Bitmap] $Bitmap,

        [Parameter(Mandatory)]
        [ValidateRange(0, 10000)]
        [int] $X,

        [Parameter(Mandatory)]
        [ValidateRange(0, 10000)]
        [int] $Y
    )

    # At 100-percent application scale, reducing the work area crops the WPF
    # design viewport without applying a LayoutTransform. Sampling through a
    # bitmap/design-size ratio therefore moves the probe away from the real
    # control. Fail closed if the requested design point is not visible.
    if ($X -ge $Bitmap.Width -or $Y -ge $Bitmap.Height) {
        throw "UI_ABSOLUTE_DESIGN_POINT_MISSING bitmap=$($Bitmap.Width)x$($Bitmap.Height) point=$X,$Y"
    }

    return $Bitmap.GetPixel($X, $Y)
}

function Get-ExactDesignScanlineCount {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [System.Drawing.Bitmap] $Bitmap,
        [Parameter(Mandatory)] [ValidateRange(1, 4)] [double] $Scale,
        [Parameter(Mandatory)] [ValidateRange(0, 10000)] [double] $XDip,
        [Parameter(Mandatory)] [ValidateRange(0, 10000)] [double] $MinimumYDip,
        [Parameter(Mandatory)] [ValidateRange(0, 10000)] [double] $MaximumYDip,
        [Parameter(Mandatory)] [ValidateRange(0, 255)] [int] $Red,
        [Parameter(Mandatory)] [ValidateRange(0, 255)] [int] $Green,
        [Parameter(Mandatory)] [ValidateRange(0, 255)] [int] $Blue
    )

    $x = [int][Math]::Round($XDip * $Scale)
    $minimumY = [int][Math]::Floor($MinimumYDip * $Scale)
    $maximumY = [int][Math]::Ceiling($MaximumYDip * $Scale)
    if ($x -lt 0 -or $x -ge $Bitmap.Width -or
        $minimumY -lt 0 -or $maximumY -ge $Bitmap.Height -or
        $minimumY -gt $maximumY) {
        throw "UI_DESIGN_SCANLINE_MISSING bitmap=$($Bitmap.Width)x$($Bitmap.Height) scale=$Scale x=$x y=$minimumY..$maximumY"
    }

    $count = 0
    for ($y = $minimumY; $y -le $maximumY; $y++) {
        $pixel = $Bitmap.GetPixel($x, $y)
        if ($pixel.R -eq $Red -and $pixel.G -eq $Green -and $pixel.B -eq $Blue) {
            $count++
        }
    }

    return $count
}

function Get-ExactDesignScanlineCoverage {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [System.Drawing.Bitmap] $Bitmap,
        [Parameter(Mandatory)] [ValidateRange(1, 4)] [double] $Scale,
        [Parameter(Mandatory)] [ValidateRange(0, 10000)] [double] $XDip,
        [Parameter(Mandatory)] [ValidateRange(0, 10000)] [double] $MinimumYDip,
        [Parameter(Mandatory)] [ValidateRange(0, 10000)] [double] $MaximumYDip,
        [Parameter(Mandatory)] [ValidateRange(0, 255)] [int] $Red,
        [Parameter(Mandatory)] [ValidateRange(0, 255)] [int] $Green,
        [Parameter(Mandatory)] [ValidateRange(0, 255)] [int] $Blue
    )

    $minimumY = [int][Math]::Floor($MinimumYDip * $Scale)
    $maximumY = [int][Math]::Ceiling($MaximumYDip * $Scale)
    $sampleCount = $maximumY - $minimumY + 1
    if ($sampleCount -le 0) {
        throw 'UI_DESIGN_SCANLINE_EMPTY'
    }

    return (Get-ExactDesignScanlineCount -Bitmap $Bitmap -Scale $Scale -XDip $XDip `
        -MinimumYDip $MinimumYDip -MaximumYDip $MaximumYDip `
        -Red $Red -Green $Green -Blue $Blue) / [double]$sampleCount
}

function Assert-BorderlessDesignMatrix {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $RenderRoot
    )

    $root = [IO.Path]::GetFullPath($RenderRoot)
    $cases = @(
        @{ FileName = 'waiting-design-surface.png'; Percent = 100; Scale = 1.0 },
        @{ FileName = 'waiting-design-surface-dpi-125.png'; Percent = 125; Scale = 1.25 },
        @{ FileName = 'waiting-design-surface-dpi-150.png'; Percent = 150; Scale = 1.5 },
        @{ FileName = 'waiting-design-surface-dpi-175.png'; Percent = 175; Scale = 1.75 },
        @{ FileName = 'waiting-design-surface-dpi-200.png'; Percent = 200; Scale = 2.0 },
        @{ FileName = 'waiting-design-surface-dpi-250.png'; Percent = 250; Scale = 2.5 },
        @{ FileName = 'waiting-design-surface-dpi-300.png'; Percent = 300; Scale = 3.0 },
        @{ FileName = 'waiting-design-surface-dpi-400.png'; Percent = 400; Scale = 4.0 }
    )

    $minimumRefresh = 1d
    $minimumCopy = 1d
    $minimumReady = 1d
    $minimumStepper = 1d
    foreach ($case in $cases) {
        $path = Join-Path $root $case.FileName
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
            throw "UI_DESIGN_MATRIX_PREVIEW_MISSING file=$($case.FileName)"
        }

        $bitmap = [System.Drawing.Bitmap]::new($path)
        try {
            $expectedWidth = [int][Math]::Ceiling(760d * $case.Scale)
            $expectedHeight = [int][Math]::Ceiling(780d * $case.Scale)
            if ($bitmap.Width -ne $expectedWidth -or $bitmap.Height -ne $expectedHeight) {
                throw "UI_DESIGN_MATRIX_SIZE_INVALID percent=$($case.Percent) expected=$($expectedWidth)x$($expectedHeight) actual=$($bitmap.Width)x$($bitmap.Height)"
            }

            $refreshCoverage = Get-ExactDesignScanlineCoverage $bitmap $case.Scale 167 163 220 39 41 47
            $copyCoverage = Get-ExactDesignScanlineCoverage $bitmap $case.Scale 672 163 220 26 27 31
            $readyCoverage = Get-ExactDesignScanlineCoverage $bitmap $case.Scale 630 692 744 10 94 52
            $stepperCoverage = Get-ExactDesignScanlineCoverage $bitmap $case.Scale 333 597 643 29 31 36
            if ($refreshCoverage -lt 0.60d -or
                $copyCoverage -lt 0.60d -or
                $readyCoverage -lt 0.60d -or
                $stepperCoverage -lt 0.60d) {
                $detail = 'refresh={0:P0}, copy={1:P0}, ready={2:P0}, stepper={3:P0}' -f
                    $refreshCoverage, $copyCoverage, $readyCoverage, $stepperCoverage
                throw "UI_BORDERLESS_SURFACE_MISSING percent=$($case.Percent) $detail"
            }

            $persistentOutlinePixels =
                (Get-ExactDesignScanlineCount $bitmap $case.Scale 167 163 220 53 56 64) +
                (Get-ExactDesignScanlineCount $bitmap $case.Scale 672 163 220 53 56 64) +
                (Get-ExactDesignScanlineCount $bitmap $case.Scale 630 692 744 53 56 64) +
                (Get-ExactDesignScanlineCount $bitmap $case.Scale 630 692 744 74 78 89) +
                (Get-ExactDesignScanlineCount $bitmap $case.Scale 333 597 643 53 56 64)
            if ($persistentOutlinePixels -ne 0) {
                throw "UI_BORDERLESS_OUTLINE_PRESENT percent=$($case.Percent) pixels=$persistentOutlinePixels"
            }

            $accentCoverage = Get-ExactDesignScanlineCoverage $bitmap $case.Scale 100 106 160 8 127 245
            if ($accentCoverage -lt 0.75d) {
                throw "UI_SEGMENT_ACCENT_GAP percent=$($case.Percent) coverage=$($accentCoverage.ToString('P0'))"
            }

            $minimumRefresh = [Math]::Min($minimumRefresh, $refreshCoverage)
            $minimumCopy = [Math]::Min($minimumCopy, $copyCoverage)
            $minimumReady = [Math]::Min($minimumReady, $readyCoverage)
            $minimumStepper = [Math]::Min($minimumStepper, $stepperCoverage)
        }
        finally {
            $bitmap.Dispose()
        }
    }

    return [pscustomobject]@{
        Cases = $cases.Count
        MinimumRefreshCoverage = $minimumRefresh
        MinimumCopyCoverage = $minimumCopy
        MinimumReadyCoverage = $minimumReady
        MinimumStepperCoverage = $minimumStepper
    }
}

function Get-ReadyPreviewSuccessEvidence {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $Path
    )

    $resolvedPath = [IO.Path]::GetFullPath($Path)
    if (-not (Test-Path -LiteralPath $resolvedPath -PathType Leaf)) {
        throw 'UI_READY_PREVIEW_MISSING'
    }

    $bitmap = [System.Drawing.Bitmap]::new($resolvedPath)
    try {
        # At 100-percent application scale, a constrained desktop crops the
        # 760x780 design viewport; it does not rescale the WPF content. Keep
        # these coordinates in absolute design DIPs and only intersect them
        # with the pixels that the renderer could actually capture.
        $minimumX = [Math]::Max(0, 560)
        $maximumX = [Math]::Min($bitmap.Width - 1, 650)
        $minimumY = [Math]::Max(0, 340)
        $maximumY = [Math]::Min($bitmap.Height - 1, 378)
        if ($maximumX -lt $minimumX -or $maximumY -lt $minimumY) {
            throw "UI_READY_REGION_MISSING bitmap=$($bitmap.Width)x$($bitmap.Height)"
        }

        $semanticGreenPixels = 0
        for ($y = $minimumY; $y -le $maximumY; $y++) {
            for ($x = $minimumX; $x -le $maximumX; $x++) {
                $pixel = $bitmap.GetPixel($x, $y)

                # SuccessBrush is #00CF65. Glyph antialiasing blends that
                # color with the dark row surface, so validate its green hue
                # and channel dominance instead of requiring exact source
                # bytes that a hosted font rasterizer need not preserve.
                if ($pixel.G -ge 64 -and
                    ([int]$pixel.G - [int]$pixel.R) -ge 32 -and
                    ([int]$pixel.G - [int]$pixel.B) -ge 16) {
                    $semanticGreenPixels++
                }
            }
        }

        return [pscustomobject]@{
            Width = $bitmap.Width
            Height = $bitmap.Height
            MinimumX = $minimumX
            MaximumX = $maximumX
            MinimumY = $minimumY
            MaximumY = $maximumY
            SemanticGreenPixels = $semanticGreenPixels
        }
    }
    finally {
        $bitmap.Dispose()
    }
}

function Assert-ReadyPreviewSuccessColor {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $Path,

        [ValidateRange(1, 10000)]
        [int] $MinimumGreenPixels = 8
    )

    $evidence = Get-ReadyPreviewSuccessEvidence -Path $Path
    if ($evidence.SemanticGreenPixels -lt $MinimumGreenPixels) {
        $region = "$($evidence.MinimumX)..$($evidence.MaximumX),$($evidence.MinimumY)..$($evidence.MaximumY)"
        throw "UI_READY_SUCCESS_COLOR_MISSING pixels=$($evidence.SemanticGreenPixels) required=$MinimumGreenPixels bitmap=$($evidence.Width)x$($evidence.Height) region=$region"
    }

    return $evidence
}

function Get-ExactAccentEvidence {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $Path
    )

    $resolvedPath = [IO.Path]::GetFullPath($Path)
    if (-not (Test-Path -LiteralPath $resolvedPath -PathType Leaf)) {
        throw "UI_UPDATE_PREVIEW_MISSING path=$resolvedPath"
    }

    $bitmap = [System.Drawing.Bitmap]::new($resolvedPath)
    try {
        $minimumX = $bitmap.Width
        $maximumX = -1
        $minimumY = $bitmap.Height
        $maximumY = -1
        $accentPixels = 0
        for ($y = 0; $y -lt $bitmap.Height; $y++) {
            for ($x = 0; $x -lt $bitmap.Width; $x++) {
                $pixel = $bitmap.GetPixel($x, $y)
                if ($pixel.R -eq 8 -and $pixel.G -eq 127 -and $pixel.B -eq 245) {
                    $accentPixels++
                    $minimumX = [Math]::Min($minimumX, $x)
                    $maximumX = [Math]::Max($maximumX, $x)
                    $minimumY = [Math]::Min($minimumY, $y)
                    $maximumY = [Math]::Max($maximumY, $y)
                }
            }
        }

        return [pscustomobject]@{
            Width = $bitmap.Width
            Height = $bitmap.Height
            AccentPixels = $accentPixels
            MinimumX = $minimumX
            MaximumX = $maximumX
            MinimumY = $minimumY
            MaximumY = $maximumY
        }
    }
    finally {
        $bitmap.Dispose()
    }
}

function Get-ExactColorEvidence {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [ValidateRange(0, 255)] [int] $Red,
        [Parameter(Mandatory)] [ValidateRange(0, 255)] [int] $Green,
        [Parameter(Mandatory)] [ValidateRange(0, 255)] [int] $Blue
    )

    $resolvedPath = [IO.Path]::GetFullPath($Path)
    $bitmap = [System.Drawing.Bitmap]::new($resolvedPath)
    try {
        $minimumX = $bitmap.Width
        $maximumX = -1
        $minimumY = $bitmap.Height
        $maximumY = -1
        $pixels = 0
        for ($y = 0; $y -lt $bitmap.Height; $y++) {
            for ($x = 0; $x -lt $bitmap.Width; $x++) {
                $pixel = $bitmap.GetPixel($x, $y)
                if ($pixel.R -eq $Red -and $pixel.G -eq $Green -and $pixel.B -eq $Blue) {
                    $pixels++
                    $minimumX = [Math]::Min($minimumX, $x)
                    $maximumX = [Math]::Max($maximumX, $x)
                    $minimumY = [Math]::Min($minimumY, $y)
                    $maximumY = [Math]::Max($maximumY, $y)
                }
            }
        }

        return [pscustomobject]@{
            Width = $bitmap.Width
            Height = $bitmap.Height
            Pixels = $pixels
            MinimumX = $minimumX
            MaximumX = $maximumX
            MinimumY = $minimumY
            MaximumY = $maximumY
            CenterX = ($minimumX + $maximumX) / 2d
            CenterY = ($minimumY + $maximumY) / 2d
        }
    }
    finally {
        $bitmap.Dispose()
    }
}

function Get-BrightGlyphEvidence {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $Path
    )

    $resolvedPath = [IO.Path]::GetFullPath($Path)
    $bitmap = [System.Drawing.Bitmap]::new($resolvedPath)
    try {
        $minimumX = $bitmap.Width
        $maximumX = -1
        $minimumY = $bitmap.Height
        $maximumY = -1
        $pixels = 0
        for ($y = 0; $y -lt $bitmap.Height; $y++) {
            for ($x = 0; $x -lt $bitmap.Width; $x++) {
                $pixel = $bitmap.GetPixel($x, $y)
                if ($pixel.R -ge 200 -and $pixel.G -ge 200 -and $pixel.B -ge 200) {
                    $pixels++
                    $minimumX = [Math]::Min($minimumX, $x)
                    $maximumX = [Math]::Max($maximumX, $x)
                    $minimumY = [Math]::Min($minimumY, $y)
                    $maximumY = [Math]::Max($maximumY, $y)
                }
            }
        }

        return [pscustomobject]@{
            Pixels = $pixels
            CenterX = ($minimumX + $maximumX) / 2d
            CenterY = ($minimumY + $maximumY) / 2d
            MinimumX = $minimumX
            MaximumX = $maximumX
            MinimumY = $minimumY
            MaximumY = $maximumY
        }
    }
    finally {
        $bitmap.Dispose()
    }
}

function Assert-InfectionSeriesVisualMatrix {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $RenderRoot
    )

    $root = [IO.Path]::GetFullPath($RenderRoot)
    $requiredFiles = @(
        'main-window-infection.png',
        'overlay-infection-hunter.png',
        'overlay-infection-evader.png',
        'overlay-infection-captured.png',
        'overlay-infection-intermission-0.png',
        'overlay-infection-intermission-progress.png',
        'overlay-infection-intermission-preparing.png',
        'overlay-infection-final-victory.png',
        'overlay-infection-final-defeat.png',
        'overlay-infection-final-draw.png',
        'overlay-infection-players-2.png',
        'overlay-infection-players-3.png',
        'overlay-infection-players-8.png',
        'overlay-infection-intermission-dpi-125.png',
        'overlay-infection-intermission-dpi-150.png',
        'overlay-infection-intermission-dpi-175.png',
        'overlay-infection-intermission-dpi-200.png',
        'overlay-infection-intermission-dpi-250.png',
        'overlay-infection-intermission-dpi-300.png',
        'overlay-infection-intermission-dpi-400.png',
        'application-settings-game-rules-infection.png',
        'application-settings-general-infection.png'
    )
    foreach ($fileName in $requiredFiles) {
        $path = Join-Path $root $fileName
        if (-not (Test-Path -LiteralPath $path -PathType Leaf) -or
            (Get-Item -LiteralPath $path).Length -eq 0) {
            throw "UI_INFECTION_PREVIEW_MISSING file=$fileName"
        }
    }

    $dpiCases = @(
        @{ FileName = 'overlay-infection-intermission-0.png'; Scale = 1d },
        @{ FileName = 'overlay-infection-intermission-dpi-125.png'; Scale = 1.25d },
        @{ FileName = 'overlay-infection-intermission-dpi-150.png'; Scale = 1.5d },
        @{ FileName = 'overlay-infection-intermission-dpi-175.png'; Scale = 1.75d },
        @{ FileName = 'overlay-infection-intermission-dpi-200.png'; Scale = 2d },
        @{ FileName = 'overlay-infection-intermission-dpi-250.png'; Scale = 2.5d },
        @{ FileName = 'overlay-infection-intermission-dpi-300.png'; Scale = 3d },
        @{ FileName = 'overlay-infection-intermission-dpi-400.png'; Scale = 4d }
    )
    foreach ($case in $dpiCases) {
        $bitmap = [System.Drawing.Bitmap]::new((Join-Path $root $case.FileName))
        try {
            $expectedWidth = [int](1600 * $case.Scale)
            $expectedHeight = [int](900 * $case.Scale)
            if ($bitmap.Width -ne $expectedWidth -or $bitmap.Height -ne $expectedHeight) {
                throw "UI_INFECTION_DPI_SIZE_INVALID file=$($case.FileName) expected=$($expectedWidth)x$expectedHeight actual=$($bitmap.Width)x$($bitmap.Height)"
            }
        }
        finally {
            $bitmap.Dispose()
        }
    }

    $normalRoleCaption = $null
    foreach ($fileName in @(
        'overlay-infection-hunter.png',
        'overlay-infection-evader.png',
        'overlay-infection-captured.png'
    )) {
        $bitmap = [System.Drawing.Bitmap]::new((Join-Path $root $fileName))
        try {
            $brightTimerPixels = 0
            # Only the 240 x 64 timer. Keep the contrast gate isolated from the role strip.
            for ($y = 16; $y -lt 80; $y++) {
                for ($x = 590; $x -lt 830; $x++) {
                    $pixel = $bitmap.GetPixel($x, $y)
                    if ($pixel.R -ge 220 -and $pixel.G -ge 220 -and $pixel.B -ge 220) {
                        $brightTimerPixels++
                    }
                }
            }
            if ($brightTimerPixels -lt 400) {
                throw "UI_INFECTION_TIMER_CONTRAST_INVALID file=$fileName brightPixels=$brightTimerPixels"
            }
            $evader = $fileName -eq 'overlay-infection-evader.png'
            $roleColor = if ($evader) { 0x087FF5 } else { 0xFF5263 }
            $glyphPixels = 0
            $labelPixels = 0
            $captionPixels = 0
            $captionMask = [Text.StringBuilder]::new()
            for ($y = 16; $y -lt 80; $y++) {
                for ($x = 842; $x -lt 1010; $x++) {
                    $rgb = $bitmap.GetPixel($x, $y).ToArgb() -band 0xFFFFFF
                    if ($x -ge 860 -and $x -lt 888 -and $rgb -eq $roleColor) { $glyphPixels++ }
                    if ($x -ge 906 -and $y -lt 56 -and $rgb -eq $roleColor) { $labelPixels++ }
                    if ($x -ge 906 -and $y -ge 56 -and $rgb -eq 0xB9C8D7) {
                        $captionPixels++
                        $null = $captionMask.Append($y * 1600 + $x).Append(',')
                    }
                }
            }
            if ($null -eq $normalRoleCaption) { $normalRoleCaption = $captionMask.ToString() }
            $changed = $normalRoleCaption -cne $captionMask.ToString()
            if ($glyphPixels -lt 40 -or $labelPixels -lt 300 -or $captionPixels -lt 20 -or
                (($fileName -eq 'overlay-infection-captured.png') -ne $changed)) {
                throw "UI_INFECTION_ROLE_INVALID file=$fileName icon=$glyphPixels label=$labelPixels caption=$captionPixels"
            }
            foreach ($x in 20,1364) {
                if (($bitmap.GetPixel($x + 10, 26).ToArgb() -band 0xFFFFFF) -ne 0x1C293A) {
                    throw "UI_HUD_HEADER_INVALID file=$fileName x=$x"
                }
                foreach ($y in 68,108,148) {
                    if (($bitmap.GetPixel($x, $y).ToArgb() -band 0xFFFFFF) -ne 0x070B11) {
                        throw "UI_HUD_ROW_INVALID file=$fileName x=$x y=$y"
                    }
                }
            }
            for ($x = 830; $x -lt 842; $x++) {
                if (($bitmap.GetPixel($x, 48).ToArgb() -band 0xFFFFFF) -ne 0x2D323A) {
                    throw "UI_HUD_TIMER_ROLE_GAP_INVALID file=$fileName x=$x"
                }
            }
        }
        finally {
            $bitmap.Dispose()
        }
    }

    $empty = Get-ExactColorEvidence `
        -Path (Join-Path $root 'overlay-infection-intermission-0.png') `
        -Red 85 -Green 90 -Blue 101
    $half = Get-ExactColorEvidence `
        -Path (Join-Path $root 'overlay-infection-intermission-progress.png') `
        -Red 85 -Green 90 -Blue 101
    $full = Get-ExactColorEvidence `
        -Path (Join-Path $root 'overlay-infection-intermission-preparing.png') `
        -Red 85 -Green 90 -Blue 101
    $halfBounds = "$($half.MinimumX)..$($half.MaximumX),$($half.MinimumY)..$($half.MaximumY)"
    $fullBounds = "$($full.MinimumX)..$($full.MaximumX),$($full.MinimumY)..$($full.MaximumY)"
    $halfWidth = $half.MaximumX - $half.MinimumX + 1
    $fullWidth = $full.MaximumX - $full.MinimumX + 1
    if ($empty.Pixels -ne 0 -or
        $halfBounds -ne '504..799,627..678' -or
        $fullBounds -ne '504..1095,627..678' -or
        [Math]::Abs(($halfWidth * 2) - $fullWidth) -gt 1) {
        throw "UI_INFECTION_CONTINUE_PROGRESS_INVALID emptyPixels=$($empty.Pixels) half=$halfBounds full=$fullBounds halfWidth=$halfWidth fullWidth=$fullWidth"
    }

    return [pscustomobject]@{
        RequiredFiles = $requiredFiles.Count
        DpiCases = $dpiCases.Count
        HalfProgressBounds = $halfBounds
        FullProgressBounds = $fullBounds
    }
}

function Assert-UpdateAvailableVisuals {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $NotificationPath,

        [Parameter(Mandatory)]
        [string] $MenuPath
    )

    $notification = Get-ExactAccentEvidence -Path $NotificationPath
    # The logical 66-DIP evidence region is 99 physical pixels at 150%, but
    # conservative Floor/Ceiling cropping can include one extra edge pixel
    # when the WPF root lands on a fractional physical-pixel phase. Validate
    # that bounded envelope and the geometry inside it instead of treating the
    # harmless background border as a product-layout regression.
    if ($notification.Width -notin @(99, 100) -or $notification.Height -notin @(99, 100)) {
        throw "UI_UPDATE_NOTIFICATION_SIZE_INVALID expected=99..100x99..100 actual=$($notification.Width)x$($notification.Height)"
    }
    if ($notification.AccentPixels -lt 260 -or
        $notification.MinimumX -lt 69 -or $notification.MinimumX -gt 71 -or
        $notification.MaximumX -lt 87 -or $notification.MaximumX -gt 89 -or
        $notification.MinimumY -lt 10 -or $notification.MinimumY -gt 12 -or
        $notification.MaximumY -lt 28 -or $notification.MaximumY -gt 30 -or
        ($notification.MaximumX - $notification.MinimumX) -lt 18 -or
        ($notification.MaximumY - $notification.MinimumY) -lt 18) {
        $bounds = "$($notification.MinimumX)..$($notification.MaximumX),$($notification.MinimumY)..$($notification.MaximumY)"
        throw "UI_UPDATE_NOTIFICATION_POSITION_INVALID pixels=$($notification.AccentPixels) bounds=$bounds"
    }

    $button = Get-ExactColorEvidence -Path $NotificationPath -Red 29 -Green 31 -Blue 36
    if ($button.Pixels -lt 3800 -or
        $button.MinimumX -lt 15 -or $button.MinimumX -gt 16 -or
        $button.MaximumX -lt 83 -or $button.MaximumX -gt 84 -or
        $button.MinimumY -lt 15 -or $button.MinimumY -gt 16 -or
        $button.MaximumY -lt 83 -or $button.MaximumY -gt 84) {
        $bounds = "$($button.MinimumX)..$($button.MaximumX),$($button.MinimumY)..$($button.MaximumY)"
        throw "UI_SETTINGS_BUTTON_CROPPED pixels=$($button.Pixels) bounds=$bounds"
    }

    # The 46-DIP button uses a 12-DIP corner radius. At the 150-percent
    # evidence scale, the notification center must sit on the rounded corner's
    # 45-degree arc point instead of floating outside or sinking into the button.
    $arcRadius = 18d
    $arcCenterX = ($button.MaximumX + 1d) - $arcRadius
    $arcCenterY = $button.MinimumY + $arcRadius
    $arcTargetX = $arcCenterX + ($arcRadius / [Math]::Sqrt(2d))
    $arcTargetY = $arcCenterY - ($arcRadius / [Math]::Sqrt(2d))
    $badgeCenterX = ($notification.MinimumX + $notification.MaximumX) / 2d
    $badgeCenterY = ($notification.MinimumY + $notification.MaximumY) / 2d
    $arcDeltaX = [Math]::Abs($badgeCenterX - $arcTargetX)
    $arcDeltaY = [Math]::Abs($badgeCenterY - $arcTargetY)
    if ($arcDeltaX -gt 0.75d -or $arcDeltaY -gt 0.75d) {
        throw "UI_UPDATE_NOTIFICATION_ARC_ALIGNMENT_INVALID center=$badgeCenterX,$badgeCenterY target=$arcTargetX,$arcTargetY delta=$arcDeltaX,$arcDeltaY"
    }
    $topOverlap = $button.MinimumY - $notification.MinimumY
    $rightOverlap = $notification.MaximumX - $button.MaximumX
    if ($topOverlap -lt 3 -or $rightOverlap -lt 3 -or [Math]::Abs($topOverlap - $rightOverlap) -gt 1) {
        throw "UI_UPDATE_NOTIFICATION_OVERLAP_INVALID top=$topOverlap right=$rightOverlap"
    }

    $gear = Get-BrightGlyphEvidence -Path $NotificationPath
    $buttonCenterX = ($button.MinimumX + $button.MaximumX) / 2d
    $buttonCenterY = ($button.MinimumY + $button.MaximumY) / 2d
    # MainWindow applies an intentional 0.75-DIP downward optical offset to
    # the gear glyph. This evidence is rendered at 150 percent, so compare the
    # raster center with that explicit optical target instead of the geometric
    # button center.
    $gearTargetY = $buttonCenterY + (0.75d * 1.5d)
    if ($gear.Pixels -lt 200 -or
        [Math]::Abs($gear.CenterX - $buttonCenterX) -gt 1d -or
        [Math]::Abs($gear.CenterY - $gearTargetY) -gt 0.75d) {
        $bounds = "$($gear.MinimumX)..$($gear.MaximumX),$($gear.MinimumY)..$($gear.MaximumY)"
        throw "UI_SETTINGS_GEAR_NOT_CENTERED pixels=$($gear.Pixels) center=$($gear.CenterX),$($gear.CenterY) target=$buttonCenterX,$gearTargetY bounds=$bounds"
    }

    $menu = Get-ExactAccentEvidence -Path $MenuPath
    if ($menu.Width -ne 450 -or $menu.Height -lt 300) {
        throw "UI_UPDATE_MENU_SIZE_INVALID expectedWidth=450 minimumHeight=300 actual=$($menu.Width)x$($menu.Height)"
    }
    $minimumExpectedButtonY = $menu.Height - 90
    $maximumExpectedButtonY = $menu.Height - 14
    if ($menu.AccentPixels -lt 18000 -or
        $menu.MinimumX -gt 24 -or $menu.MaximumX -lt 425 -or
        $menu.MinimumY -lt $minimumExpectedButtonY -or
        $menu.MaximumY -gt $maximumExpectedButtonY) {
        $bounds = "$($menu.MinimumX)..$($menu.MaximumX),$($menu.MinimumY)..$($menu.MaximumY)"
        throw "UI_UPDATE_MENU_ACCENT_INVALID pixels=$($menu.AccentPixels) bounds=$bounds bitmap=$($menu.Width)x$($menu.Height)"
    }

    return [pscustomobject]@{
        NotificationAccentPixels = $notification.AccentPixels
        NotificationBounds = "$($notification.MinimumX)..$($notification.MaximumX),$($notification.MinimumY)..$($notification.MaximumY)"
        NotificationArcDelta = "$([Math]::Round($arcDeltaX, 3)),$([Math]::Round($arcDeltaY, 3))"
        NotificationOverlapTopRight = "$topOverlap,$rightOverlap"
        ButtonBounds = "$($button.MinimumX)..$($button.MaximumX),$($button.MinimumY)..$($button.MaximumY)"
        GearCenter = "$($gear.CenterX),$($gear.CenterY)"
        MenuAccentPixels = $menu.AccentPixels
        MenuBounds = "$($menu.MinimumX)..$($menu.MaximumX),$($menu.MinimumY)..$($menu.MaximumY)"
    }
}

function Assert-CompactUpdateCompletionVisual {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $Path,

        [Parameter(Mandatory)]
        [string] $MainWindowPath
    )

    $resolvedPath = [IO.Path]::GetFullPath($Path)
    if (-not (Test-Path -LiteralPath $resolvedPath -PathType Leaf)) {
        throw "UI_UPDATE_COMPLETION_PREVIEW_MISSING path=$resolvedPath"
    }

    $bitmap = [System.Drawing.Bitmap]::new($resolvedPath)
    try {
        if ($bitmap.Width -ne 368 -or $bitmap.Height -ne 176) {
            throw "UI_UPDATE_COMPLETION_SIZE_INVALID expected=368x176 actual=$($bitmap.Width)x$($bitmap.Height)"
        }

        $successPixels = 0
        $detailsSurfacePixels = 0
        $successMinimumX = $bitmap.Width
        $successMaximumX = -1
        $successMinimumY = $bitmap.Height
        $successMaximumY = -1
        $actionMinimumX = $bitmap.Width
        $actionMaximumX = -1
        $actionMinimumY = $bitmap.Height
        $actionMaximumY = -1
        $iconPixels = 0
        $iconMinimumX = $bitmap.Width
        $iconMaximumX = -1
        $iconMinimumY = $bitmap.Height
        $iconMaximumY = -1
        $messageMaximumX = -1
        for ($y = 0; $y -lt $bitmap.Height; $y++) {
            for ($x = 0; $x -lt $bitmap.Width; $x++) {
                $pixel = $bitmap.GetPixel($x, $y)
                if ($pixel.R -eq 0 -and $pixel.G -eq 207 -and $pixel.B -eq 101) {
                    $successPixels++
                    $successMinimumX = [Math]::Min($successMinimumX, $x)
                    $successMaximumX = [Math]::Max($successMaximumX, $x)
                    $successMinimumY = [Math]::Min($successMinimumY, $y)
                    $successMaximumY = [Math]::Max($successMaximumY, $y)
                }
                if ($pixel.R -eq 38 -and $pixel.G -eq 52 -and $pixel.B -eq 72) {
                    $detailsSurfacePixels++
                }
                if ($pixel.R -eq 39 -and $pixel.G -eq 41 -and $pixel.B -eq 47) {
                    $actionMinimumX = [Math]::Min($actionMinimumX, $x)
                    $actionMaximumX = [Math]::Max($actionMaximumX, $x)
                    $actionMinimumY = [Math]::Min($actionMinimumY, $y)
                    $actionMaximumY = [Math]::Max($actionMaximumY, $y)
                }
                if ($x -ge 15 -and $x -le 89 -and $y -ge 15 -and $y -le 89 -and
                    $pixel.R -ge 220 -and $pixel.G -ge 220 -and $pixel.B -ge 220) {
                    $iconPixels++
                    $iconMinimumX = [Math]::Min($iconMinimumX, $x)
                    $iconMaximumX = [Math]::Max($iconMaximumX, $x)
                    $iconMinimumY = [Math]::Min($iconMinimumY, $y)
                    $iconMaximumY = [Math]::Max($iconMaximumY, $y)
                }
                if ($x -ge 90 -and $x -lt ($bitmap.Width - 1) -and
                    $y -ge 60 -and $y -le 103 -and
                    $pixel.R -ge 80 -and $pixel.G -ge 80 -and $pixel.B -ge 80) {
                    $messageMaximumX = [Math]::Max($messageMaximumX, $x)
                }
            }
        }

        if ($successPixels -lt 2400 -or
            [Math]::Abs($successMinimumX - $successMinimumY) -gt 1 -or
            $successMinimumX -lt 20 -or $successMinimumX -gt 22 -or
            $successMaximumX -lt 82 -or $successMaximumX -gt 84 -or
            $successMaximumY -lt 82 -or $successMaximumY -gt 84) {
            throw "UI_UPDATE_COMPLETION_SUCCESS_ICON_MISSING pixels=$successPixels"
        }
        if ($iconPixels -lt 400 -or
            ($iconMaximumX - $iconMinimumX + 1) -lt 44 -or
            ($iconMaximumY - $iconMinimumY + 1) -lt 32) {
            $bounds = "$iconMinimumX..$iconMaximumX,$iconMinimumY..$iconMaximumY"
            throw "UI_UPDATE_COMPLETION_VECTOR_CHECK_TOO_SMALL pixels=$iconPixels bounds=$bounds"
        }
        if ($detailsSurfacePixels -ne 0) {
            throw "UI_UPDATE_COMPLETION_DETAILS_PRESENT pixels=$detailsSurfacePixels"
        }
        $actionBounds = "$actionMinimumX..$actionMaximumX,$actionMinimumY..$actionMaximumY"
        if ($actionBounds -ne '228..347,112..155') {
            throw "UI_UPDATE_COMPLETION_ACTION_MARGIN_INVALID bounds=$actionBounds"
        }
        $messageRightMargin = $bitmap.Width - 1 - $messageMaximumX
        if ($messageMaximumX -lt 0 -or $messageRightMargin -lt 18 -or $messageRightMargin -gt 24) {
            throw "UI_UPDATE_COMPLETION_TEXT_MARGIN_INVALID rightMargin=$messageRightMargin maximumX=$messageMaximumX"
        }

        $mainClose = Get-CaptionCloseGlyphEvidence -Path $MainWindowPath
        $completionClose = Get-CaptionCloseGlyphEvidence -Path $resolvedPath
        if ($mainClose.Bounds -ne $completionClose.Bounds) {
            throw "UI_UPDATE_COMPLETION_CLOSE_MISALIGNED main=$($mainClose.Bounds) completion=$($completionClose.Bounds)"
        }

        return [pscustomobject]@{
            Width = $bitmap.Width
            Height = $bitmap.Height
            SuccessPixels = $successPixels
            DetailsSurfacePixels = $detailsSurfacePixels
            SuccessBounds = "$successMinimumX..$successMaximumX,$successMinimumY..$successMaximumY"
            IconBounds = "$iconMinimumX..$iconMaximumX,$iconMinimumY..$iconMaximumY"
            ActionBounds = $actionBounds
            MessageRightMargin = $messageRightMargin
            CloseBounds = $completionClose.Bounds
        }
    }
    finally {
        $bitmap.Dispose()
    }
}

function Assert-UpdateResultStateVisual {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [string] $MainWindowPath,
        [Parameter(Mandatory)] [int] $ExpectedWidth,
        [Parameter(Mandatory)] [int] $ExpectedHeight,
        [Parameter(Mandatory)] [ValidateSet('Information', 'Failure')] [string] $IconKind,
        [Parameter(Mandatory)] [ValidateRange(0, 255)] [int] $SemanticRed,
        [Parameter(Mandatory)] [ValidateRange(0, 255)] [int] $SemanticGreen,
        [Parameter(Mandatory)] [ValidateRange(0, 255)] [int] $SemanticBlue
    )

    $resolvedPath = [IO.Path]::GetFullPath($Path)
    if (-not (Test-Path -LiteralPath $resolvedPath -PathType Leaf)) {
        throw "UI_UPDATE_RESULT_PREVIEW_MISSING path=$resolvedPath"
    }

    $bitmap = [System.Drawing.Bitmap]::new($resolvedPath)
    try {
        if ($bitmap.Width -ne $ExpectedWidth -or $bitmap.Height -ne $ExpectedHeight) {
            throw "UI_UPDATE_RESULT_SIZE_INVALID expected=$($ExpectedWidth)x$ExpectedHeight actual=$($bitmap.Width)x$($bitmap.Height)"
        }

        $semanticPixels = 0
        $detailsSurfacePixels = 0
        $semanticMinimumX = $bitmap.Width
        $semanticMaximumX = -1
        $semanticMinimumY = $bitmap.Height
        $semanticMaximumY = -1
        $actionMinimumX = $bitmap.Width
        $actionMaximumX = -1
        $actionMinimumY = $bitmap.Height
        $actionMaximumY = -1
        $iconPixels = 0
        $iconMinimumX = $bitmap.Width
        $iconMaximumX = -1
        $iconMinimumY = $bitmap.Height
        $iconMaximumY = -1
        $messageMaximumX = -1
        for ($y = 0; $y -lt $bitmap.Height; $y++) {
            for ($x = 0; $x -lt $bitmap.Width; $x++) {
                $pixel = $bitmap.GetPixel($x, $y)
                if ($pixel.R -eq $SemanticRed -and
                    $pixel.G -eq $SemanticGreen -and
                    $pixel.B -eq $SemanticBlue) {
                    $semanticPixels++
                    $semanticMinimumX = [Math]::Min($semanticMinimumX, $x)
                    $semanticMaximumX = [Math]::Max($semanticMaximumX, $x)
                    $semanticMinimumY = [Math]::Min($semanticMinimumY, $y)
                    $semanticMaximumY = [Math]::Max($semanticMaximumY, $y)
                }
                if ($pixel.R -eq 38 -and $pixel.G -eq 52 -and $pixel.B -eq 72) {
                    $detailsSurfacePixels++
                }
                if ($pixel.R -eq 39 -and $pixel.G -eq 41 -and $pixel.B -eq 47) {
                    $actionMinimumX = [Math]::Min($actionMinimumX, $x)
                    $actionMaximumX = [Math]::Max($actionMaximumX, $x)
                    $actionMinimumY = [Math]::Min($actionMinimumY, $y)
                    $actionMaximumY = [Math]::Max($actionMaximumY, $y)
                }
                if ($x -ge 15 -and $x -le 89 -and $y -ge 15 -and $y -le 89 -and
                    $pixel.R -ge 220 -and $pixel.G -ge 220 -and $pixel.B -ge 220) {
                    $iconPixels++
                    $iconMinimumX = [Math]::Min($iconMinimumX, $x)
                    $iconMaximumX = [Math]::Max($iconMaximumX, $x)
                    $iconMinimumY = [Math]::Min($iconMinimumY, $y)
                    $iconMaximumY = [Math]::Max($iconMaximumY, $y)
                }
                if ($x -ge 90 -and $x -lt ($bitmap.Width - 1) -and
                    $y -ge 60 -and $y -le 123 -and
                    $pixel.R -ge 80 -and $pixel.G -ge 80 -and $pixel.B -ge 80) {
                    $messageMaximumX = [Math]::Max($messageMaximumX, $x)
                }
            }
        }

        if ($semanticPixels -lt 2000 -or
            [Math]::Abs($semanticMinimumX - $semanticMinimumY) -gt 1 -or
            $semanticMinimumX -lt 20 -or $semanticMinimumX -gt 22 -or
            $semanticMaximumX -lt 82 -or $semanticMaximumX -gt 84 -or
            $semanticMaximumY -lt 82 -or $semanticMaximumY -gt 84) {
            throw "UI_UPDATE_RESULT_SEMANTIC_ICON_MISSING pixels=$semanticPixels"
        }
        if ($detailsSurfacePixels -ne 0) {
            throw "UI_UPDATE_RESULT_UNEXPECTED_DETAILS pixels=$detailsSurfacePixels"
        }
        $iconWidth = $iconMaximumX - $iconMinimumX + 1
        $iconHeight = $iconMaximumY - $iconMinimumY + 1
        $iconInvalid = if ($IconKind -eq 'Information') {
            # A bare upright i is deliberately narrow. An upper bound catches
            # the accidental reintroduction of the former internal white ring.
            $iconPixels -lt 100 -or $iconPixels -gt 220 -or
            $iconWidth -lt 6 -or $iconWidth -gt 9 -or
            $iconHeight -lt 36 -or $iconHeight -gt 39
        }
        else {
            $iconPixels -lt 700 -or $iconWidth -lt 34 -or $iconHeight -lt 34
        }
        if ($iconInvalid) {
            $bounds = "$iconMinimumX..$iconMaximumX,$iconMinimumY..$iconMaximumY"
            throw "UI_UPDATE_RESULT_VECTOR_ICON_INVALID kind=$IconKind pixels=$iconPixels bounds=$bounds"
        }

        $actionBounds = "$actionMinimumX..$actionMaximumX,$actionMinimumY..$actionMaximumY"
        $actionRightMargin = $bitmap.Width - 1 - $actionMaximumX
        $actionWidth = $actionMaximumX - $actionMinimumX + 1
        $expectedActionMinimumY = $ExpectedHeight - 64
        $expectedActionMaximumY = $ExpectedHeight - 21
        if ($actionRightMargin -lt 20 -or $actionRightMargin -gt 21 -or
            $actionWidth -lt 119 -or $actionWidth -gt 120 -or
            $actionMinimumY -ne $expectedActionMinimumY -or
            $actionMaximumY -ne $expectedActionMaximumY) {
            throw "UI_UPDATE_RESULT_ACTION_MARGIN_INVALID rightMargin=$actionRightMargin width=$actionWidth bounds=$actionBounds"
        }
        $messageRightMargin = $bitmap.Width - 1 - $messageMaximumX
        if ($messageMaximumX -lt 0 -or $messageRightMargin -lt 18 -or $messageRightMargin -gt 24) {
            throw "UI_UPDATE_RESULT_TEXT_MARGIN_INVALID rightMargin=$messageRightMargin maximumX=$messageMaximumX"
        }

        $mainClose = Get-CaptionCloseGlyphEvidence -Path $MainWindowPath
        $resultClose = Get-CaptionCloseGlyphEvidence -Path $resolvedPath
        if ($mainClose.Bounds -ne $resultClose.Bounds) {
            throw "UI_UPDATE_RESULT_CLOSE_MISALIGNED main=$($mainClose.Bounds) result=$($resultClose.Bounds)"
        }

        return [pscustomobject]@{
            Width = $bitmap.Width
            Height = $bitmap.Height
            SemanticPixels = $semanticPixels
            DetailsSurfacePixels = $detailsSurfacePixels
            SemanticBounds = "$semanticMinimumX..$semanticMaximumX,$semanticMinimumY..$semanticMaximumY"
            IconBounds = "$iconMinimumX..$iconMaximumX,$iconMinimumY..$iconMaximumY"
            ActionBounds = $actionBounds
            MessageRightMargin = $messageRightMargin
            CloseBounds = $resultClose.Bounds
        }
    }
    finally {
        $bitmap.Dispose()
    }
}

function Get-HudEditorOuterFrameEvidence {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $Path,

        [Parameter(Mandatory)]
        [double] $DpiScale
    )

    $resolvedPath = [IO.Path]::GetFullPath($Path)
    $bitmap = [System.Drawing.Bitmap]::new($resolvedPath)
    try {
        $edgeDepth = [Math]::Max(2, [Math]::Ceiling(2d * $DpiScale))
        $cornerInset = [Math]::Ceiling(12d * $DpiScale)
        $sideSamples = $bitmap.Height - (2 * $cornerInset)
        $horizontalSamples = $bitmap.Width - (2 * $cornerInset)
        if ($sideSamples -le 0 -or $horizontalSamples -le 0) {
            throw "UI_HUD_EDITOR_FRAME_REGION_INVALID bitmap=$($bitmap.Width)x$($bitmap.Height) scale=$DpiScale"
        }

        $leftCovered = 0
        $rightCovered = 0
        for ($y = $cornerInset; $y -lt ($bitmap.Height - $cornerInset); $y++) {
            $leftFound = $false
            $rightFound = $false
            for ($offset = 0; $offset -lt $edgeDepth; $offset++) {
                $left = $bitmap.GetPixel($offset, $y)
                if ($left.A -ge 240 -and
                    $left.R -ge 37 -and $left.R -le 70 -and
                    $left.G -ge 40 -and $left.G -le 74 -and
                    $left.B -ge 46 -and $left.B -le 84) {
                    $leftFound = $true
                }

                $right = $bitmap.GetPixel($bitmap.Width - 1 - $offset, $y)
                if ($right.A -ge 240 -and
                    $right.R -ge 37 -and $right.R -le 70 -and
                    $right.G -ge 40 -and $right.G -le 74 -and
                    $right.B -ge 46 -and $right.B -le 84) {
                    $rightFound = $true
                }
            }
            if ($leftFound) { $leftCovered++ }
            if ($rightFound) { $rightCovered++ }
        }

        $topCovered = 0
        $bottomCovered = 0
        for ($x = $cornerInset; $x -lt ($bitmap.Width - $cornerInset); $x++) {
            $topFound = $false
            $bottomFound = $false
            for ($offset = 0; $offset -lt $edgeDepth; $offset++) {
                $top = $bitmap.GetPixel($x, $offset)
                if ($top.A -ge 240 -and
                    $top.R -ge 37 -and $top.R -le 70 -and
                    $top.G -ge 40 -and $top.G -le 74 -and
                    $top.B -ge 46 -and $top.B -le 84) {
                    $topFound = $true
                }

                $bottom = $bitmap.GetPixel($x, $bitmap.Height - 1 - $offset)
                if ($bottom.A -ge 240 -and
                    $bottom.R -ge 37 -and $bottom.R -le 70 -and
                    $bottom.G -ge 40 -and $bottom.G -le 74 -and
                    $bottom.B -ge 46 -and $bottom.B -le 84) {
                    $bottomFound = $true
                }
            }
            if ($topFound) { $topCovered++ }
            if ($bottomFound) { $bottomCovered++ }
        }

        $leftCoverage = 100d * $leftCovered / $sideSamples
        $rightCoverage = 100d * $rightCovered / $sideSamples
        $topCoverage = 100d * $topCovered / $horizontalSamples
        $bottomCoverage = 100d * $bottomCovered / $horizontalSamples
        $minimumCoverage = [Math]::Min(
            [Math]::Min($leftCoverage, $rightCoverage),
            [Math]::Min($topCoverage, $bottomCoverage))
        if ($minimumCoverage -lt 99.9d) {
            $fileName = [IO.Path]::GetFileName($resolvedPath)
            throw "UI_HUD_EDITOR_FRAME_DISCONTINUOUS file=$fileName scale=$DpiScale left=$leftCoverage right=$rightCoverage top=$topCoverage bottom=$bottomCoverage"
        }

        return [pscustomobject]@{
            LeftCoveragePercent = $leftCoverage
            RightCoveragePercent = $rightCoverage
            TopCoveragePercent = $topCoverage
            BottomCoveragePercent = $bottomCoverage
            MinimumCoveragePercent = $minimumCoverage
        }
    }
    finally {
        $bitmap.Dispose()
    }
}

function Get-HudEditorFooterEvidence {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $Path,

        [Parameter(Mandatory)]
        [double] $DpiScale
    )

    $resolvedPath = [IO.Path]::GetFullPath($Path)
    $bitmap = [System.Drawing.Bitmap]::new($resolvedPath)
    try {
        $fileName = [IO.Path]::GetFileName($resolvedPath)
        $sampleX = [Math]::Floor($bitmap.Width / 2d)
        $title = $bitmap.GetPixel($sampleX, [Math]::Round(20d * $DpiScale))
        $body = $bitmap.GetPixel($sampleX, [Math]::Round(100d * $DpiScale))
        $footer = $bitmap.GetPixel($sampleX, $bitmap.Height - [Math]::Ceiling(50d * $DpiScale))
        foreach ($sample in @($title, $body, $footer)) {
            if ($sample.A -ne 255 -or $sample.R -ne 17 -or $sample.G -ne 18 -or $sample.B -ne 20) {
                throw "UI_HUD_EDITOR_BACKGROUND_DISCONTINUITY file=$fileName scale=$DpiScale title=$($title.R),$($title.G),$($title.B) body=$($body.R),$($body.G),$($body.B) footer=$($footer.R),$($footer.G),$($footer.B)"
            }
        }

        $separatorInset = [Math]::Ceiling(8d * $DpiScale)
        $separatorSamples = $bitmap.Width - (2 * $separatorInset)
        $separatorMaximum = 0
        $separatorY = -1
        $separatorStart = $bitmap.Height - [Math]::Ceiling(100d * $DpiScale)
        $separatorEnd = $bitmap.Height - [Math]::Ceiling(40d * $DpiScale)
        for ($y = $separatorStart; $y -le $separatorEnd; $y++) {
            $borderPixels = 0
            for ($x = $separatorInset; $x -lt ($bitmap.Width - $separatorInset); $x++) {
                $pixel = $bitmap.GetPixel($x, $y)
                if ($pixel.A -eq 255 -and $pixel.R -eq 53 -and $pixel.G -eq 56 -and $pixel.B -eq 64) {
                    $borderPixels++
                }
            }
            if ($borderPixels -gt $separatorMaximum) {
                $separatorMaximum = $borderPixels
                $separatorY = $y
            }
        }
        $separatorCoverage = 100d * $separatorMaximum / $separatorSamples
        if ($separatorCoverage -ge 98d) {
            throw "UI_HUD_EDITOR_FOOTER_SEPARATOR_PRESENT file=$fileName scale=$DpiScale coverage=$separatorCoverage y=$separatorY"
        }

        $actionY = $bitmap.Height - [Math]::Ceiling(36d * $DpiScale)
        $actionRuns = [Collections.Generic.List[object]]::new()
        $currentKind = ''
        $currentStart = -1
        for ($x = 0; $x -lt $bitmap.Width; $x++) {
            $pixel = $bitmap.GetPixel($x, $actionY)
            $kind = if ($pixel.A -eq 255 -and $pixel.R -eq 39 -and $pixel.G -eq 41 -and $pixel.B -eq 47) {
                'secondary'
            }
            elseif ($pixel.A -eq 255 -and $pixel.R -eq 8 -and $pixel.G -eq 127 -and $pixel.B -eq 245) {
                'primary'
            }
            else {
                ''
            }
            if ($kind -ne $currentKind) {
                if ($currentKind) {
                    $actionRuns.Add([pscustomobject]@{
                        Kind = $currentKind
                        Start = $currentStart
                        End = $x - 1
                        Width = $x - $currentStart
                    })
                }
                $currentKind = $kind
                $currentStart = if ($kind) { $x } else { -1 }
            }
        }
        if ($currentKind) {
            $actionRuns.Add([pscustomobject]@{
                Kind = $currentKind
                Start = $currentStart
                End = $bitmap.Width - 1
                Width = $bitmap.Width - $currentStart
            })
        }

        $minimumRunWidth = [Math]::Floor(40d * $DpiScale)
        $actions = @($actionRuns | Where-Object Width -ge $minimumRunWidth)
        if ($actions.Count -ne 3 -or
            $actions[0].Kind -ne 'secondary' -or
            $actions[1].Kind -ne 'secondary' -or
            $actions[2].Kind -ne 'primary') {
            throw "UI_HUD_EDITOR_FOOTER_ACTIONS_NOT_EXPANDED file=$fileName scale=$DpiScale runs=$($actions.Count)"
        }

        $widths = @($actions | ForEach-Object Width)
        $minimumWidth = ($widths | Measure-Object -Minimum).Minimum
        $maximumWidth = ($widths | Measure-Object -Maximum).Maximum
        $minimumWidthDip = $minimumWidth / $DpiScale
        $actionStartDip = $actions[0].Start / $DpiScale
        $rightMarginDip = ($bitmap.Width - 1 - $actions[2].End) / $DpiScale
        if ($minimumWidthDip -lt 75d -or $actionStartDip -gt 100d -or $rightMarginDip -gt 13d) {
            throw "UI_HUD_EDITOR_FOOTER_ACTIONS_NOT_EXPANDED file=$fileName scale=$DpiScale minimumWidthDip=$minimumWidthDip startDip=$actionStartDip rightMarginDip=$rightMarginDip"
        }

        $firstGap = $actions[1].Start - $actions[0].End - 1
        $secondGap = $actions[2].Start - $actions[1].End - 1
        $widthSpread = $maximumWidth - $minimumWidth
        $gapSpread = [Math]::Abs($firstGap - $secondGap)
        if ($widthSpread -gt 1 -or $gapSpread -gt 1) {
            throw "UI_HUD_EDITOR_FOOTER_ACTION_WIDTH_MISMATCH file=$fileName scale=$DpiScale widthSpread=$widthSpread gapSpread=$gapSpread"
        }

        return [pscustomobject]@{
            MinimumActionWidthDip = $minimumWidthDip
            ActionWidthSpreadPixels = $widthSpread
            ActionGapSpreadPixels = $gapSpread
            ActionStartDip = $actionStartDip
            ActionRightMarginDip = $rightMarginDip
            SeparatorMaximumCoveragePercent = $separatorCoverage
        }
    }
    finally {
        $bitmap.Dispose()
    }
}

function Assert-FlightNameAlignment {
    [CmdletBinding()]
    param([Parameter(Mandatory)] [string] $RenderRoot)

    # The 1600 x 900 reference has a 16 DIP inset, a 32 DIP header and 40 DIP rows.
    $bitmap = [System.Drawing.Bitmap]::new((Join-Path $RenderRoot 'overlay-hud-running.png'))
    try {
        if ($bitmap.Width -ne 1600 -or $bitmap.Height -ne 900) { throw 'Unexpected flight reference dimensions.' }
        # The initials L and R end on the baseline. The p in "pilot" descends
        # below it, so checking only the center of the name misses text drift.
        $columns = @(
            @{ Name = 'rank'; Left = 29; Right = 67 }
            @{ Name = 'initial'; Left = 75; Right = 83 }
            @{ Name = 'time'; Left = 178; Right = 246 }
            @{ Name = 'gap'; Left = 251; Right = 337 }
            @{ Name = 'player initial'; Left = 1419; Right = 1427 }
            @{ Name = 'role'; Left = 1508; Right = 1578 }
        )
        foreach ($row in 0, 1) {
            $baseline = $null
            foreach ($column in $columns) {
                if ($row -eq 0 -and $column.Name -eq 'gap') { continue }
                $top = 48 + 40 * $row
                $first = $top + 40
                $last = -1
                for ($y = $top + 6; $y -lt $top + 34; $y++) {
                    for ($x = $column.Left; $x -lt $column.Right; $x++) {
                        $pixel = $bitmap.GetPixel($x, $y)
                        if ($pixel.A -ge 150 -and ($pixel.R -ge 150 -or $pixel.G -ge 150 -or $pixel.B -ge 150)) {
                            $first = [Math]::Min($first, $y)
                            $last = $y
                            break
                        }
                    }
                }
                if ($last -lt $first -or [Math]::Abs(($first + $last) / 2.0 - ($top + 19.5)) -gt 1) {
                    throw "Missing or off-center $($column.Name) at row $row."
                }
                if ($null -eq $baseline) { $baseline = $last }
                if ([Math]::Abs($last - $baseline) -gt 1) {
                    throw "Baseline mismatch in $($column.Name) at row $row."
                }
            }
        }
    }
    finally { $bitmap.Dispose() }
}

function Assert-HudEditorVisualMatrix {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $RenderRoot
    )

    $root = [IO.Path]::GetFullPath($RenderRoot)
    $editorFiles = @(
        'hud-editor-game.png'
        'hud-editor-game-content.png'
        'hud-editor-result.png'
        'hud-editor-transitions.png'
        'hud-editor-overlap.png'
        'hud-editor-save-error.png'
        'hud-editor-reset.png'
    )
    $overlayFiles = @(
        'overlay-hud-edit-top-left.png'
        'overlay-hud-edit-bottom-right.png'
        'overlay-hud-edit-hidden-selected.png'
        'overlay-hud-edit-transitions.png'
        'overlay-hud-edit-overlap.png'
        'overlay-hud-edit-guides.png'
    )

    foreach ($fileName in ($editorFiles + $overlayFiles + @('hud-editor-game-dpi-150.png', 'main-window.png'))) {
        $path = Join-Path $root $fileName
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
            throw "UI_HUD_EDITOR_PREVIEW_MISSING file=$fileName"
        }
    }

    foreach ($fileName in $editorFiles) {
        $bitmap = [System.Drawing.Bitmap]::new((Join-Path $root $fileName))
        try {
            if ($bitmap.Width -ne 360 -or $bitmap.Height -ne 720) {
                throw "UI_HUD_EDITOR_SIZE_INVALID file=$fileName expected=360x720 actual=$($bitmap.Width)x$($bitmap.Height)"
            }
        }
        finally {
            $bitmap.Dispose()
        }
    }

    $frameCoverage100 = 100d
    $footerMinimumActionWidth100 = [double]::PositiveInfinity
    $footerMaximumActionWidthSpread100 = 0d
    $footerMaximumSeparatorCoverage100 = 0d
    foreach ($fileName in $editorFiles) {
        $frameEvidence = Get-HudEditorOuterFrameEvidence -Path (Join-Path $root $fileName) -DpiScale 1d
        $frameCoverage100 = [Math]::Min($frameCoverage100, $frameEvidence.MinimumCoveragePercent)
        $footerEvidence = Get-HudEditorFooterEvidence -Path (Join-Path $root $fileName) -DpiScale 1d
        $footerMinimumActionWidth100 = [Math]::Min($footerMinimumActionWidth100, $footerEvidence.MinimumActionWidthDip)
        $footerMaximumActionWidthSpread100 = [Math]::Max($footerMaximumActionWidthSpread100, $footerEvidence.ActionWidthSpreadPixels)
        $footerMaximumSeparatorCoverage100 = [Math]::Max($footerMaximumSeparatorCoverage100, $footerEvidence.SeparatorMaximumCoveragePercent)
    }

    $scaled = [System.Drawing.Bitmap]::new((Join-Path $root 'hud-editor-game-dpi-150.png'))
    try {
        if ($scaled.Width -ne 540 -or $scaled.Height -ne 1080) {
            throw "UI_HUD_EDITOR_DPI_SIZE_INVALID expected=540x1080 actual=$($scaled.Width)x$($scaled.Height)"
        }
    }
    finally {
        $scaled.Dispose()
    }
    $scaledFrameEvidence = Get-HudEditorOuterFrameEvidence `
        -Path (Join-Path $root 'hud-editor-game-dpi-150.png') `
        -DpiScale 1.5d
    $frameCoverage150 = $scaledFrameEvidence.MinimumCoveragePercent
    $scaledFooterEvidence = Get-HudEditorFooterEvidence `
        -Path (Join-Path $root 'hud-editor-game-dpi-150.png') `
        -DpiScale 1.5d

    foreach ($fileName in $overlayFiles) {
        $bitmap = [System.Drawing.Bitmap]::new((Join-Path $root $fileName))
        try {
            if ($bitmap.Width -ne 1600 -or $bitmap.Height -ne 900) {
                throw "UI_HUD_CANVAS_SIZE_INVALID file=$fileName expected=1600x900 actual=$($bitmap.Width)x$($bitmap.Height)"
            }
        }
        finally {
            $bitmap.Dispose()
        }
    }

    $game = [System.Drawing.Bitmap]::new((Join-Path $root 'hud-editor-game.png'))
    try {
        $accentPixels = 0
        $unexpectedLightSurfacePixels = 0
        for ($y = 0; $y -lt $game.Height; $y++) {
            for ($x = 0; $x -lt $game.Width; $x++) {
                $pixel = $game.GetPixel($x, $y)
                if ($pixel.R -eq 8 -and $pixel.G -eq 127 -and $pixel.B -eq 245) {
                    $accentPixels++
                }
                if ($pixel.R -ge 160 -and $pixel.R -le 215 -and
                    $pixel.G -ge 190 -and $pixel.G -le 240 -and
                    $pixel.B -ge 210 -and $pixel.B -le 255) {
                    $unexpectedLightSurfacePixels++
                }
            }
        }

        if ($accentPixels -lt 1200) {
            throw "UI_HUD_EDITOR_ACCENT_MISSING pixels=$accentPixels"
        }
        if ($unexpectedLightSurfacePixels -gt 500) {
            throw "UI_HUD_EDITOR_LIGHT_SURFACE_PRESENT pixels=$unexpectedLightSurfacePixels"
        }
    }
    finally {
        $game.Dispose()
    }

    $overlap = [System.Drawing.Bitmap]::new((Join-Path $root 'hud-editor-overlap.png'))
    try {
        $overlapWarningPixels = 0
        for ($y = 80; $y -lt [Math]::Min(430, $overlap.Height); $y++) {
            for ($x = 0; $x -lt $overlap.Width; $x++) {
                $pixel = $overlap.GetPixel($x, $y)
                if ($pixel.R -eq 246 -and $pixel.G -eq 201 -and $pixel.B -eq 76) {
                    $overlapWarningPixels++
                }
            }
        }
        if ($overlapWarningPixels -lt 150) {
            throw "UI_HUD_EDITOR_OVERLAP_WARNING_MISSING pixels=$overlapWarningPixels"
        }
    }
    finally {
        $overlap.Dispose()
    }

    $topLeft = [System.Drawing.Bitmap]::new((Join-Path $root 'overlay-hud-edit-top-left.png'))
    try {
        $leftAccent = 0
        $topAccent = 0
        $veilAlpha = $topLeft.GetPixel(1000, 700).A
        $visiblePlayerAlpha = $topLeft.GetPixel(1380, 65).A
        for ($y = 0; $y -lt 430; $y++) {
            $pixel = $topLeft.GetPixel(12, $y)
            if ($pixel.R -eq 8 -and $pixel.G -eq 127 -and $pixel.B -eq 245) {
                $leftAccent++
            }
        }
        for ($x = 0; $x -lt 410; $x++) {
            $pixel = $topLeft.GetPixel($x, 12)
            if ($pixel.R -eq 8 -and $pixel.G -eq 127 -and $pixel.B -eq 245) {
                $topAccent++
            }
        }
        if ($leftAccent -lt 300 -or $topAccent -lt 300) {
            throw "UI_HUD_CANVAS_SAFE_MARGIN_INVALID left=$leftAccent top=$topAccent"
        }
        $veilPercent = 100d * $veilAlpha / 255d
        if ($veilPercent -lt 34.5d -or $veilPercent -gt 35.5d) {
            throw "UI_HUD_CANVAS_VEIL_OPACITY_INVALID alpha=$veilAlpha percent=$veilPercent"
        }
    }
    finally {
        $topLeft.Dispose()
    }

    $hiddenSelected = [System.Drawing.Bitmap]::new((Join-Path $root 'overlay-hud-edit-hidden-selected.png'))
    try {
        $hiddenPlayerAlpha = $hiddenSelected.GetPixel(1380, 65).A
        $availableAlpha = 255d - $veilAlpha
        $visibleElementAlpha = ($visiblePlayerAlpha - $veilAlpha) / $availableAlpha
        $hiddenElementAlpha = ($hiddenPlayerAlpha - $veilAlpha) / $availableAlpha
        $hiddenOpacityRatio = $hiddenElementAlpha / $visibleElementAlpha
        if ($hiddenOpacityRatio -lt 0.29d -or $hiddenOpacityRatio -gt 0.31d) {
            throw "UI_HUD_HIDDEN_SELECTION_OPACITY_INVALID visibleAlpha=$visiblePlayerAlpha hiddenAlpha=$hiddenPlayerAlpha ratio=$hiddenOpacityRatio"
        }
    }
    finally {
        $hiddenSelected.Dispose()
    }

    $guides = [System.Drawing.Bitmap]::new((Join-Path $root 'overlay-hud-edit-guides.png'))
    try {
        $verticalPixels = 0
        for ($y = 0; $y -lt $guides.Height; $y++) {
            $pixel = $guides.GetPixel(800, $y)
            if ($pixel.R -lt 60 -and $pixel.G -gt 80 -and $pixel.B -gt 180) {
                $verticalPixels++
            }
        }
        $horizontalPixels = 0
        for ($x = 0; $x -lt $guides.Width; $x++) {
            $pixel = $guides.GetPixel($x, 450)
            if ($pixel.R -lt 60 -and $pixel.G -gt 80 -and $pixel.B -gt 180) {
                $horizontalPixels++
            }
        }
        if ($verticalPixels -lt 400 -or $horizontalPixels -lt 800) {
            throw "UI_HUD_CANVAS_GUIDES_MISSING vertical=$verticalPixels horizontal=$horizontalPixels"
        }
    }
    finally {
        $guides.Dispose()
    }

    $representativeGame = [System.Drawing.Bitmap]::new((Join-Path $root 'overlay-hud-edit-top-left.png'))
    try {
        $representativeGameTextPixels = 0
        $representativeHunterPixels = 0
        for ($y = 0; $y -lt [Math]::Min(480, $representativeGame.Height); $y++) {
            for ($x = 0; $x -lt $representativeGame.Width; $x++) {
                $pixel = $representativeGame.GetPixel($x, $y)
                if ($pixel.A -ge 180 -and $pixel.R -ge 210 -and $pixel.G -ge 210 -and $pixel.B -ge 210) {
                    $representativeGameTextPixels++
                }
                if ($pixel.A -ge 180 -and $pixel.R -ge 210 -and
                    $pixel.G -ge 35 -and $pixel.G -le 130 -and
                    $pixel.B -ge 45 -and $pixel.B -le 150) {
                    $representativeHunterPixels++
                }
            }
        }
        if ($representativeGameTextPixels -lt 3000 -or $representativeHunterPixels -lt 500) {
            throw "UI_HUD_REPRESENTATIVE_GAME_CONTENT_MISSING text=$representativeGameTextPixels hunter=$representativeHunterPixels"
        }
    }
    finally {
        $representativeGame.Dispose()
    }

    $representativeResult = [System.Drawing.Bitmap]::new((Join-Path $root 'overlay-hud-edit-bottom-right.png'))
    try {
        $representativeResultTextPixels = 0
        $representativeVictoryPixels = 0
        $representativeReadyPixels = 0
        for ($y = 70; $y -lt $representativeResult.Height; $y++) {
            for ($x = 850; $x -lt $representativeResult.Width; $x++) {
                $pixel = $representativeResult.GetPixel($x, $y)
                if ($pixel.A -ge 180 -and $pixel.R -ge 210 -and $pixel.G -ge 210 -and $pixel.B -ge 210) {
                    $representativeResultTextPixels++
                }
                if ($pixel.A -ge 180 -and $pixel.R -ge 200 -and
                    $pixel.G -ge 140 -and $pixel.G -le 230 -and $pixel.B -le 130) {
                    $representativeVictoryPixels++
                }
                if ($pixel.A -ge 180 -and $pixel.R -le 100 -and
                    $pixel.G -ge 150 -and $pixel.B -le 160) {
                    $representativeReadyPixels++
                }
            }
        }
        if ($representativeResultTextPixels -lt 4000 -or
            $representativeVictoryPixels -lt 5000 -or
            $representativeReadyPixels -lt 500) {
            throw "UI_HUD_REPRESENTATIVE_RESULT_CONTENT_MISSING text=$representativeResultTextPixels victory=$representativeVictoryPixels ready=$representativeReadyPixels"
        }
    }
    finally {
        $representativeResult.Dispose()
    }

    $representativeTransition = [System.Drawing.Bitmap]::new((Join-Path $root 'overlay-hud-edit-transitions.png'))
    try {
        $representativeCountdownPixels = 0
        for ($y = 250; $y -lt [Math]::Min(650, $representativeTransition.Height); $y++) {
            for ($x = 600; $x -lt [Math]::Min(1000, $representativeTransition.Width); $x++) {
                $pixel = $representativeTransition.GetPixel($x, $y)
                if ($pixel.A -ge 180 -and $pixel.R -ge 200 -and
                    $pixel.G -ge 140 -and $pixel.G -le 230 -and $pixel.B -le 130) {
                    $representativeCountdownPixels++
                }
            }
        }
        if ($representativeCountdownPixels -lt 1500) {
            throw "UI_HUD_REPRESENTATIVE_COUNTDOWN_MISSING pixels=$representativeCountdownPixels"
        }
    }
    finally {
        $representativeTransition.Dispose()
    }

    $mainClose = Get-CaptionCloseGlyphEvidence -Path (Join-Path $root 'main-window.png')
    $editorClose = Get-CaptionCloseGlyphEvidence -Path (Join-Path $root 'hud-editor-game.png')
    if ($mainClose.Bounds -ne $editorClose.Bounds) {
        throw "UI_HUD_EDITOR_CLOSE_MISALIGNED main=$($mainClose.Bounds) editor=$($editorClose.Bounds)"
    }

    return [pscustomobject]@{
        EditorStates = $editorFiles.Count + 1
        CanvasStates = $overlayFiles.Count
        Width = 360
        Height = 720
        Dpi150Width = 540
        Dpi150Height = 1080
        AccentPixels = $accentPixels
        OverlapWarningPixels = $overlapWarningPixels
        VeilOpacityPercent = $veilPercent
        HiddenSelectionOpacityPercent = 100d * $hiddenOpacityRatio
        VerticalGuidePixels = $verticalPixels
        HorizontalGuidePixels = $horizontalPixels
        RepresentativeGameTextPixels = $representativeGameTextPixels
        RepresentativeHunterPixels = $representativeHunterPixels
        RepresentativeResultTextPixels = $representativeResultTextPixels
        RepresentativeVictoryPixels = $representativeVictoryPixels
        RepresentativeReadyPixels = $representativeReadyPixels
        RepresentativeCountdownPixels = $representativeCountdownPixels
        OuterFrameCoverage100Percent = $frameCoverage100
        OuterFrameCoverage150Percent = $frameCoverage150
        FooterMinimumActionWidth100Dip = $footerMinimumActionWidth100
        FooterMaximumActionWidthSpread100Pixels = $footerMaximumActionWidthSpread100
        FooterMaximumSeparatorCoverage100Percent = $footerMaximumSeparatorCoverage100
        FooterMinimumActionWidth150Dip = $scaledFooterEvidence.MinimumActionWidthDip
        FooterActionWidthSpread150Pixels = $scaledFooterEvidence.ActionWidthSpreadPixels
        FooterSeparatorCoverage150Percent = $scaledFooterEvidence.SeparatorMaximumCoveragePercent
        CloseBounds = $editorClose.Bounds
    }
}

function Get-CaptionCloseGlyphEvidence {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string] $Path
    )

    $resolvedPath = [IO.Path]::GetFullPath($Path)
    $bitmap = [System.Drawing.Bitmap]::new($resolvedPath)
    try {
        if ($bitmap.Width -lt 46 -or $bitmap.Height -lt 32) {
            throw "UI_CAPTION_REGION_MISSING bitmap=$($bitmap.Width)x$($bitmap.Height)"
        }

        $minimumX = 46
        $maximumX = -1
        $minimumY = 32
        $maximumY = -1
        $startX = $bitmap.Width - 46
        for ($y = 0; $y -lt 32; $y++) {
            for ($x = $startX; $x -lt $bitmap.Width; $x++) {
                $pixel = $bitmap.GetPixel($x, $y)
                if ($pixel.R -ge 200 -and $pixel.G -ge 200 -and $pixel.B -ge 200) {
                    $relativeX = $x - $startX
                    $minimumX = [Math]::Min($minimumX, $relativeX)
                    $maximumX = [Math]::Max($maximumX, $relativeX)
                    $minimumY = [Math]::Min($minimumY, $y)
                    $maximumY = [Math]::Max($maximumY, $y)
                }
            }
        }

        if ($maximumX -lt 0 -or $maximumY -lt 0) {
            throw 'UI_CAPTION_CLOSE_GLYPH_MISSING'
        }

        return [pscustomobject]@{
            Bounds = "$minimumX..$maximumX,$minimumY..$maximumY"
            CenterX = ($minimumX + $maximumX) / 2d
            CenterY = ($minimumY + $maximumY) / 2d
        }
    }
    finally {
        $bitmap.Dispose()
    }
}
