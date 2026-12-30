#requires -Version 7.4
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$version = '1.25.0'
$packageBytes = 14658674L
$packageSha256 = '14E634C828EB98EFB9F40B2918BA90F139ED5ECCDF663A2A747736D996995D60'
$toolRoot = Join-Path $projectRoot "artifacts/tools/PSScriptAnalyzer-$version"
$packagePath = Join-Path $toolRoot "PSScriptAnalyzer.$version.nupkg"
$moduleRoot = Join-Path $toolRoot 'module'
$manifestPath = Join-Path $moduleRoot 'PSScriptAnalyzer.psd1'
$packageUri = "https://github.com/PowerShell/PSScriptAnalyzer/releases/download/$version/PSScriptAnalyzer.$version.nupkg"

foreach ($path in @($toolRoot, $packagePath, $moduleRoot, $manifestPath)) {
    if (-not [IO.Path]::GetFullPath($path).StartsWith(
            $projectRoot + [IO.Path]::DirectorySeparatorChar,
            [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Refusing to install the analyzer cache outside the repository.'
    }
}

[IO.Directory]::CreateDirectory($toolRoot) | Out-Null
if (Test-Path -LiteralPath $packagePath -PathType Leaf) {
    $package = Get-Item -LiteralPath $packagePath
    if ($package.Length -ne $packageBytes -or
        (Get-FileHash -LiteralPath $packagePath -Algorithm SHA256).Hash -ne $packageSha256) {
        throw 'The cached PSScriptAnalyzer package does not match its pinned fingerprint.'
    }
}
else {
    $temporaryPackage = Join-Path $toolRoot ('.download-' + [Guid]::NewGuid().ToString('N') + '.tmp')
    try {
        Invoke-WebRequest `
            -Uri $packageUri `
            -OutFile $temporaryPackage `
            -MaximumRedirection 5 `
            -TimeoutSec 300
        $download = Get-Item -LiteralPath $temporaryPackage
        if ($download.Length -ne $packageBytes -or
            (Get-FileHash -LiteralPath $temporaryPackage -Algorithm SHA256).Hash -ne $packageSha256) {
            throw 'The downloaded PSScriptAnalyzer package failed its pinned size or SHA-256 check.'
        }
        Move-Item -LiteralPath $temporaryPackage -Destination $packagePath
    }
    finally {
        if (Test-Path -LiteralPath $temporaryPackage -PathType Leaf) {
            Remove-Item -LiteralPath $temporaryPackage -Force
        }
    }
}

if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) {
    $temporaryModule = Join-Path $toolRoot ('.module-' + [Guid]::NewGuid().ToString('N'))
    try {
        Expand-Archive -LiteralPath $packagePath -DestinationPath $temporaryModule
        if (-not (Test-Path -LiteralPath (Join-Path $temporaryModule 'PSScriptAnalyzer.psd1') -PathType Leaf)) {
            throw 'The pinned PSScriptAnalyzer package has an unexpected layout.'
        }
        if (Test-Path -LiteralPath $moduleRoot -PathType Container) {
            Remove-Item -LiteralPath $moduleRoot -Recurse -Force
        }
        Move-Item -LiteralPath $temporaryModule -Destination $moduleRoot
    }
    finally {
        if (Test-Path -LiteralPath $temporaryModule -PathType Container) {
            Remove-Item -LiteralPath $temporaryModule -Recurse -Force
        }
    }
}

Import-Module -Name $manifestPath -Force
$trackedScripts = @(
    & git -C $projectRoot ls-files --cached --others --exclude-standard '*.ps1' |
        Where-Object { -not [string]::IsNullOrWhiteSpace($_) } |
        Sort-Object -Unique
)
if ($LASTEXITCODE -ne 0 -or $trackedScripts.Count -eq 0 -or $trackedScripts.Count -gt 512) {
    throw 'Unable to enumerate a bounded tracked PowerShell script set.'
}

$findings = [System.Collections.Generic.List[object]]::new()
foreach ($relativePath in $trackedScripts) {
    $path = Join-Path $projectRoot $relativePath
    foreach ($finding in @(Invoke-ScriptAnalyzer -Path $path -Severity Error)) {
        $findings.Add($finding)
    }
}
if ($findings.Count -gt 0) {
    $findings | Select-Object RuleName, Severity, ScriptName, Line, Message | Format-Table -AutoSize | Out-String | Write-Error
    throw "PSScriptAnalyzer reported $($findings.Count) error-severity finding(s)."
}

Write-Host "PSScriptAnalyzer $version passed for $($trackedScripts.Count) tracked PowerShell scripts."
