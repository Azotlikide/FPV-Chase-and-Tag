[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
& {
    $path = Join-Path $root 'tools/bootstrap.ps1'
    $source = Get-Content -LiteralPath $path -Raw
    $previous = -1
    foreach ($required in @(
        '3BB07BC8025211836C1E4F9D3F6A044E55B1FB6EEC518A6C78851D04E210442B',
        'if (-not $sdkVersion -and $InstallLocalSdk)',
        'https://raw.githubusercontent.com/dotnet/install-scripts/ee83f9c42135205be4e0503bd472b6f99c9b7d51/src/dotnet-install.ps1',
        '$handler.AllowAutoRedirect = $false',
        '$client.MaxResponseContentBufferSize = 60817',
        'Assert-DotnetInstaller $bytes',
        '$locked = [IO.File]::OpenRead($installer)',
        'Assert-DotnetInstaller ([IO.File]::ReadAllBytes($installer))',
        "& `$installer -Channel '10.0' -Quality 'GA' -Architecture 'x64'"
    )) {
        $position = $source.IndexOf($required, [StringComparison]::Ordinal)
        if ($position -le $previous) { throw 'Review the .NET bootstrap pin and verification order.' }
        $previous = $position
    }
    . $path
    $versions = @('10.0.402', '10.0.405', '10.0.406-preview.1', '11.0.100')
    if ((Select-CompatibleSdk -Versions $versions -Minimum '10.0.405') -cne '10.0.405' -or
        (Select-CompatibleSdk -Versions $versions -Minimum '10.0.406')) {
        throw 'Bootstrap accepted an outdated, prerelease or incompatible SDK.'
    }
    foreach ($length in 60816, 60817, 60818) {
        $rejected = $false
        try { Assert-DotnetInstaller ([byte[]]::new($length)) }
        catch { $rejected = $_.Exception.Message -eq 'The .NET installation script does not match the reviewed size and SHA-256.' }
        if (-not $rejected) { throw 'The SDK bootstrap must reject unreviewed installer bytes.' }
    }
}

$nodeVersion = (Get-Content -LiteralPath (Join-Path $root '.node-version') -Raw).Trim()
if ($nodeVersion -ne '22.23.4') {
    throw 'The reviewed Node.js security release must be pinned exactly.'
}

$workflowFiles = @(Get-ChildItem -LiteralPath (Join-Path $root '.github\workflows') -File |
    Where-Object Extension -in @('.yml', '.yaml'))
$actionPins = @{}
foreach ($workflowFile in $workflowFiles) {
    $text = Get-Content -LiteralPath $workflowFile.FullName -Raw
    if ($text -match '(?m)^\s*(?:pull_request_target|continue-on-error):' -or
        $text -match 'permissions:\s*write-all' -or $text -notmatch '(?m)^  workflow_dispatch:') {
        throw "Unsafe trigger, suppressed error, excessive permissions or missing manual run in $($workflowFile.Name)."
    }
    foreach ($step in [regex]::Matches($text, '(?m)^\s*(?:- )?uses:\s*(?<action>[^\s#]+)')) {
        $action = $step.Groups['action'].Value
        if ($action -cnotmatch '\A(?<name>(?:actions/[a-z0-9-]+|github/codeql-action/(?:init|analyze)))@(?<sha>[0-9a-f]{40})\z') {
            throw "Review the action owner and full SHA in $($workflowFile.Name)."
        }
        if ($actionPins.ContainsKey($Matches.name) -and $actionPins[$Matches.name] -cne $Matches.sha) {
            throw "Inconsistent action pin for $($Matches.name)."
        }
        $actionPins[$Matches.name] = $Matches.sha
    }
    $checkoutCount = [regex]::Matches($text, 'uses: actions/checkout@').Count
    if ($checkoutCount -ne [regex]::Matches($text, '(?m)^ +persist-credentials: false\r?$').Count -or
        $text -match 'persist-credentials: true') {
        throw "Checkouts must not leave credentials in $($workflowFile.Name)."
    }
    if ($workflowFile.BaseName -in @('ci', 'quality', 'ui-compatibility', 'dependency-audit')) {
        if ($text -notmatch '(?m)^permissions:\r?\n  contents: read\r?$' -or
            $text -match '(?m)^\s+[\w-]+: write\s*$') {
            throw "The repository token must be read-only in $($workflowFile.Name)."
        }
    }
    if ($workflowFile.BaseName -in @('ci', 'quality', 'ui-compatibility', 'codeql')) {
        if ($text -notmatch '(?m)^  push:\s+branches:\s+- main\r?$' -or
            $text -notmatch '(?m)^  pull_request:' -or
            -not $text.Contains('${{ github.event_name }}-${{ github.ref }}') -or
            -not $text.Contains('cancel-in-progress: true')) {
            throw "Keep required push runs separate from PR, manual and scheduled runs in $($workflowFile.Name)."
        }
    }
    if ($text -match '(?m)^ +repository:\s*\S') {
        throw "Keep external repository checkouts out of public workflows in $($workflowFile.Name)."
    }
    foreach ($match in [regex]::Matches($text, '(?m)^\s*node-version:\s*["'']?(?<version>[^\s"'']+)')) {
        if ($match.Groups['version'].Value -ne $nodeVersion) {
            throw "Workflow $($workflowFile.Name) uses moving or inconsistent Node.js version $($match.Groups['version'].Value)."
        }
    }
}

$packageBuilder = Get-Content -LiteralPath (Join-Path $root 'tools\package-app.ps1') -Raw
foreach ($required in @('dotnetSdk = $dotnetSdkVersion', 'requestedDotnetSdk = $requestedDotnetSdk', 'nativeDependencies = @(')) {
    if (-not $packageBuilder.Contains($required, [StringComparison]::Ordinal)) {
        throw "Package provenance does not record a required toolchain/native field: $required"
    }
}

Write-Host "PASS toolchain policy: $($workflowFiles.Count) workflows, $($actionPins.Count) pinned action references, scoped permissions and recorded .NET/native provenance."
