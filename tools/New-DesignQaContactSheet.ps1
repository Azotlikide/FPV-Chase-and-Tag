[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $ReferencePath,

    [Parameter(Mandatory)]
    [string] $ImplementationPath,

    [Parameter(Mandatory)]
    [string] $OutputPath,

    [ValidateRange(200, 1200)]
    [int] $ImageHeight = 540
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$reference = [System.Drawing.Image]::FromFile([System.IO.Path]::GetFullPath($ReferencePath))
$implementation = [System.Drawing.Image]::FromFile([System.IO.Path]::GetFullPath($ImplementationPath))

try {
    $labelHeight = 38
    $gap = 16
    $referenceWidth = [Math]::Max(1, [int][Math]::Round($reference.Width * $ImageHeight / $reference.Height))
    $implementationWidth = [Math]::Max(1, [int][Math]::Round($implementation.Width * $ImageHeight / $implementation.Height))
    $outputWidth = $referenceWidth + $implementationWidth + $gap
    $outputHeight = $ImageHeight + $labelHeight
    $bitmap = [System.Drawing.Bitmap]::new($outputWidth, $outputHeight)

    try {
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        try {
            $graphics.Clear([System.Drawing.Color]::FromArgb(17, 21, 27))
            $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $graphics.DrawImage($reference, 0, $labelHeight, $referenceWidth, $ImageHeight)
            $graphics.DrawImage($implementation, $referenceWidth + $gap, $labelHeight, $implementationWidth, $ImageHeight)
            $font = [System.Drawing.Font]::new('Segoe UI', 11, [System.Drawing.FontStyle]::Bold)
            $brush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::White)
            try {
                $graphics.DrawString('REFERENCE', $font, $brush, 10, 9)
                $graphics.DrawString('IMPLEMENTATION', $font, $brush, $referenceWidth + $gap + 10, 9)
            }
            finally {
                $brush.Dispose()
                $font.Dispose()
            }
        }
        finally {
            $graphics.Dispose()
        }

        $fullOutputPath = [System.IO.Path]::GetFullPath($OutputPath)
        $parent = [System.IO.Path]::GetDirectoryName($fullOutputPath)
        [System.IO.Directory]::CreateDirectory($parent) | Out-Null
        if ([System.IO.File]::Exists($fullOutputPath)) {
            throw "Refusing to overwrite existing comparison: $fullOutputPath"
        }

        $bitmap.Save($fullOutputPath, [System.Drawing.Imaging.ImageFormat]::Png)
        Write-Host $fullOutputPath
    }
    finally {
        $bitmap.Dispose()
    }
}
finally {
    $reference.Dispose()
    $implementation.Dispose()
}
