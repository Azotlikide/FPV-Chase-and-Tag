[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $InputPath,

    [Parameter(Mandatory)]
    [string] $OutputPath,

    [Parameter(Mandatory)]
    [ValidateRange(0, 10000)]
    [int] $X,

    [Parameter(Mandatory)]
    [ValidateRange(0, 10000)]
    [int] $Y,

    [Parameter(Mandatory)]
    [ValidateRange(1, 10000)]
    [int] $Width,

    [Parameter(Mandatory)]
    [ValidateRange(1, 10000)]
    [int] $Height
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sourcePath = [System.IO.Path]::GetFullPath($InputPath)
$destinationPath = [System.IO.Path]::GetFullPath($OutputPath)
$source = [System.Drawing.Bitmap]::FromFile($sourcePath)

try {
    if ($X + $Width -gt $source.Width -or $Y + $Height -gt $source.Height) {
        throw "Crop $X,$Y ${Width}x${Height} exceeds source $($source.Width)x$($source.Height)."
    }
    if ([System.IO.File]::Exists($destinationPath)) {
        throw "Refusing to overwrite existing crop: $destinationPath"
    }

    $parent = [System.IO.Path]::GetDirectoryName($destinationPath)
    [System.IO.Directory]::CreateDirectory($parent) | Out-Null
    $crop = $source.Clone(
        [System.Drawing.Rectangle]::new($X, $Y, $Width, $Height),
        [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        $crop.Save($destinationPath, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $crop.Dispose()
    }
    Write-Host $destinationPath
}
finally {
    $source.Dispose()
}
