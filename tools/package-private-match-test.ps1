[CmdletBinding()]
param(
    [ValidateSet('Release', 'Debug')] [string] $Configuration = 'Release',
    [string] $RunId,
    [switch] $Offline
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
. (Join-Path $PSScriptRoot 'HarnessPackage.ps1')
$layout = Get-HarnessLayout $projectRoot 'private-match-test' $RunId
$artifactRoot = $layout.Artifact
$publishRoot = $layout.Publish
$distRoot = $layout.Dist
$nativeSource = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\research\GameNetworkingSockets.Net\artifacts\native\win-x64'))
$project = Join-Path $projectRoot 'src\FPVChaseAndTag.PrivateMatchTest\FPVChaseAndTag.PrivateMatchTest.csproj'
$localDotnet = Join-Path $projectRoot '.dotnet\dotnet.exe'
$dotnet = if (Test-Path -LiteralPath $localDotnet -PathType Leaf) { $localDotnet } else { 'dotnet' }

$nativeFiles = @('GameNetworkingSockets.dll', 'abseil_dll.dll', 'libcrypto-3-x64.dll', 'libprotobuf.dll')
$nativeHashes = @{}
foreach ($name in $nativeFiles) {
    $nativePath = Join-Path $nativeSource $name
    if (-not (Test-Path -LiteralPath $nativePath -PathType Leaf)) {
        throw "The locked ENABLE_ICE=ON native dependency is missing: $name. Run tools/build-gns-ice.ps1 first."
    }
    $nativeHashes[$name] = (Get-FileHash -LiteralPath $nativePath -Algorithm SHA256).Hash
}
$nativeHash = $nativeHashes['GameNetworkingSockets.dll']
if ($nativeHash -notmatch '^[A-Fa-f0-9]{64}$') {
    throw 'The generated ENABLE_ICE=ON runtime has an invalid SHA-256 value.'
}

if ($RunId -and (Test-Path -LiteralPath $artifactRoot)) {
    throw 'Use a fresh harness run ID to preserve earlier package evidence.'
}
if (Test-Path -LiteralPath $publishRoot -PathType Container) {
    if ((Resolve-Path -LiteralPath $publishRoot).Path -cne $publishRoot -or
        @(Get-ChildItem -LiteralPath $publishRoot -Recurse -Force -Attributes ReparsePoint).Count -gt 0) {
        throw 'Refusing to clean a linked harness publish directory.'
    }
    Remove-Item -LiteralPath $publishRoot -Recurse -Force
}
$null = [IO.Directory]::CreateDirectory($publishRoot)
$null = [IO.Directory]::CreateDirectory($distRoot)

$env:DOTNET_CLI_HOME = Join-Path $projectRoot 'artifacts\dotnet-cli-home'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$sdkRoot = Join-Path $artifactRoot 'sdk'
$restoreOptions = @()
if ($Offline) {
    $feed = [IO.Directory]::CreateDirectory((Join-Path $artifactRoot 'offline-feed'))
    $restoreOptions = @('--source', $feed.FullName, '-p:NuGetAudit=false')
}
& $dotnet restore $project --runtime win-x64 --locked-mode --artifacts-path $sdkRoot -m:1 @restoreOptions
if ($LASTEXITCODE -ne 0) {
    throw "Private-match test restore failed with exit code $LASTEXITCODE."
}
& $dotnet publish $project `
    --configuration $Configuration `
    --runtime win-x64 `
    --self-contained true `
    --artifacts-path $sdkRoot `
    --output $publishRoot `
    --no-restore `
    -m:1 `
    -p:DebugType=None -p:DebugSymbols=false `
    -p:PublishSingleFile=false `
    -p:PublishTrimmed=false `
    -p:PublishReadyToRun=false `
    "-p:FPVCTGnsSha256=$nativeHash" `
    "-p:FPVCTAbseilSha256=$($nativeHashes['abseil_dll.dll'])" `
    "-p:FPVCTCryptoSha256=$($nativeHashes['libcrypto-3-x64.dll'])" `
    "-p:FPVCTProtobufSha256=$($nativeHashes['libprotobuf.dll'])" `
    -p:FPVCTGnsNativeIce=true
if ($LASTEXITCODE -ne 0) {
    throw "Private-match test publication failed with exit code $LASTEXITCODE."
}

foreach ($name in $nativeFiles) {
    Copy-Item -LiteralPath (Join-Path $nativeSource $name) -Destination (Join-Path $publishRoot $name) -Force
}
Copy-Item -LiteralPath (Join-Path $projectRoot 'packaging\private-match-test\README-EN.txt') -Destination $publishRoot
Copy-HarnessDocuments $projectRoot $publishRoot
Assert-HarnessNativeRuntime $publishRoot

$payloadRoot = Join-Path $publishRoot 'InstallerPayload'
foreach ($relativePath in @(
    'tools\install-telemetry-mod.ps1',
    'tools\uninstall-telemetry-mod.ps1',
    'mods\FPVChaseAndTagTelemetry\scripts\main.lua'
)) {
    $source = Join-Path $projectRoot $relativePath
    if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
        throw "Installer payload is missing: $relativePath"
    }
    $destination = Join-Path $payloadRoot $relativePath
    New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
    if ($relativePath.EndsWith('.ps1')) {
        [IO.File]::WriteAllText($destination, [IO.File]::ReadAllText($source).ReplaceLineEndings("`r`n"))
    }
    else {
        Copy-Item -LiteralPath $source -Destination $destination
    }
}

$executable = Join-Path $publishRoot 'FPVChaseAndTag-PrivateMatchTest.exe'
if (-not (Test-Path -LiteralPath $executable -PathType Leaf)) {
    throw 'The private-match test executable was not produced.'
}
$publishedNativeHash = (Get-FileHash -LiteralPath (Join-Path $publishRoot 'GameNetworkingSockets.dll') -Algorithm SHA256).Hash
if ($publishedNativeHash -ne $nativeHash) {
    throw 'Published GameNetworkingSockets does not match the runtime fingerprint compiled into the private-match test.'
}

[xml] $projectInfo = Get-Content -LiteralPath $project -Raw
$manifest = [ordered]@{
    schemaVersion = 1
    application = 'FPV Chase & Tag — Private Match Test'
    version = [string] $projectInfo.Project.PropertyGroup.Version
    projectLicense = 'GPL-3.0-only'
    target = 'Windows x64 self-contained'
    signed = $false
    ue4ssArchiveIncluded = $false
    requiresRealTelemetry = $true
    simulationAccepted = $false
    gameNetworkingSocketsIce = $true
    gameNetworkingSocketsSha256 = $nativeHash
    turnRelayIncluded = $false
    multiplayerGameValidation = $false
    telemetrySetupIncluded = $true
    localInstallConsentRequired = $true
    validationBoundary = 'approved-solo-telemetry-only'
    files = @(Get-HarnessFiles $publishRoot | Sort-Object FullName | ForEach-Object {
        $publishPrefix = $publishRoot + [IO.Path]::DirectorySeparatorChar
        if (-not $_.FullName.StartsWith($publishPrefix, [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Published file escaped the bounded package directory.'
        }
        [ordered]@{
            name = $_.FullName.Substring($publishPrefix.Length).Replace('\', '/')
            bytes = $_.Length
            sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
        }
    })
}
$manifestJson = ($manifest | ConvertTo-Json -Depth 5) + [Environment]::NewLine
[IO.File]::WriteAllText(
    (Join-Path $publishRoot 'MANIFEST.json'),
    $manifestJson,
    [Text.UTF8Encoding]::new($false))

$zip = Join-Path $distRoot 'FPVChaseAndTag-PrivateMatchTest-win-x64.zip'
New-HarnessArchive $publishRoot $zip
$zipHash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
Write-Host 'PASS standalone private test harness packaged.'
Write-Host "SHA256=$zipHash"
Write-Host 'Telemetry is restricted to approved solo tests. No multiplayer validation is implied.'
