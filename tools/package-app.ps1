[CmdletBinding()]
param(
    [string] $Configuration = 'Release'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$versionPropsPath = Join-Path $projectRoot 'build\Version.props'
[xml] $versionProps = Get-Content -LiteralPath $versionPropsPath -Raw
$version = [string] $versionProps.Project.PropertyGroup.FPVCTApplicationVersion
$applicationVersionPattern = '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-[0-9A-Za-z][0-9A-Za-z.-]{0,63})?$'
if ($version -notmatch $applicationVersionPattern) {
    throw "Invalid application version in build/Version.props."
}
$artifactRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot "artifacts\package\app-$version"))
$publishRoot = [IO.Path]::GetFullPath((Join-Path $artifactRoot 'publish'))
$updaterPublishRoot = [IO.Path]::GetFullPath((Join-Path $artifactRoot 'updater-publish'))
$sdkArtifactsRoot = [IO.Path]::GetFullPath((Join-Path $artifactRoot 'sdk-artifacts'))
$distRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'dist'))
$nativeSource = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\research\GameNetworkingSockets.Net\artifacts\native\win-x64'))
$publicServicesSource = [IO.Path]::GetFullPath((Join-Path $projectRoot 'config\PublicServices.local.json'))
$project = Join-Path $projectRoot 'src\FPVChaseAndTag.App\FPVChaseAndTag.App.csproj'
$updaterProject = Join-Path $projectRoot 'src\FPVChaseAndTag.Updater\FPVChaseAndTag.Updater.csproj'
$localDotnet = Join-Path $projectRoot '.dotnet\dotnet.exe'
$dotnet = if (Test-Path -LiteralPath $localDotnet -PathType Leaf) { $localDotnet } else { 'dotnet' }
$packageFolderName = 'FPV Chase & Tag'

$sourceCommit = (& git -C $projectRoot rev-parse --verify 'HEAD^{commit}').Trim().ToLowerInvariant()
if ($LASTEXITCODE -ne 0 -or $sourceCommit -notmatch '^[a-f0-9]{40}$') {
    throw 'Packaging requires an exact Git source commit.'
}
$sourceStatus = (& git -C $projectRoot status --porcelain=v1 --untracked-files=all) -join "`n"
if ($LASTEXITCODE -ne 0) {
    throw 'Packaging could not determine the Git source-tree state.'
}
$sourceTreeDirty = -not [string]::IsNullOrWhiteSpace($sourceStatus)
$releaseTag = [string] $env:RELEASE_TAG
if (-not [string]::IsNullOrWhiteSpace($releaseTag)) {
    if ($releaseTag -cnotmatch '\Av(?:0|[1-9][0-9]{0,2})(?:\.(?:0|[1-9][0-9]{0,2})){2}(?:-rc\.[1-9][0-9]*)?\z') {
        throw 'RELEASE_TAG must be an exact stable or release-candidate tag.'
    }
    if ($sourceTreeDirty) {
        throw 'Release packaging requires a clean Git source tree, including untracked files.'
    }
    $tagCommit = (& git -C $projectRoot rev-list -n 1 "refs/tags/$releaseTag").Trim().ToLowerInvariant()
    if ($LASTEXITCODE -ne 0 -or $tagCommit -ne $sourceCommit) {
        throw 'RELEASE_TAG does not resolve to the exact packaged source commit.'
    }
    if ($releaseTag.Substring(1) -cne $version) {
        throw 'RELEASE_TAG version does not exactly match build/Version.props.'
    }
}
else {
    $releaseTag = $null
}
if ($null -eq $releaseTag -and $version -notmatch '-') {
    throw 'Development packages require an explicit prerelease version in build/Version.props.'
}
$releaseChannel = if ($null -eq $releaseTag) {
    'development'
}
elseif ($releaseTag -match '-rc\.') {
    'release-candidate'
}
else {
    'stable'
}
$dotnetSdkVersion = (& $dotnet --version).Trim()
if ($LASTEXITCODE -ne 0 -or $dotnetSdkVersion -notmatch '^[0-9]+\.[0-9]+\.[0-9]+(?:[-+][0-9A-Za-z.-]+)?$') {
    throw 'Packaging could not determine the exact .NET SDK version.'
}
$globalJsonDocument = Get-Content -LiteralPath (Join-Path $projectRoot 'global.json') -Raw | ConvertFrom-Json
$requestedDotnetSdk = [string] $globalJsonDocument.sdk.version
if ($requestedDotnetSdk -notmatch '^[0-9]+\.[0-9]+\.[0-9]+$') {
    throw 'global.json does not contain an exact baseline .NET SDK version.'
}

foreach ($path in @($artifactRoot, $publishRoot, $updaterPublishRoot, $sdkArtifactsRoot, $distRoot)) {
    if (-not $path.StartsWith($projectRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to package outside the repository: $path"
    }
}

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
$embeddedUpdateSignerSha256 = [string] $env:FPVCT_UPDATE_SIGNER_SHA256
if (-not [string]::IsNullOrWhiteSpace($embeddedUpdateSignerSha256)) {
    if ($embeddedUpdateSignerSha256 -notmatch '^[A-Fa-f0-9]{64}$') {
        throw 'FPVCT_UPDATE_SIGNER_SHA256 must be an exact SHA-256 certificate fingerprint.'
    }
    $embeddedUpdateSignerSha256 = $embeddedUpdateSignerSha256.ToUpperInvariant()
}

if (Test-Path -LiteralPath $artifactRoot -PathType Container) {
    Remove-Item -LiteralPath $artifactRoot -Recurse -Force
}
New-Item -ItemType Directory -Path $publishRoot -Force | Out-Null
New-Item -ItemType Directory -Path $updaterPublishRoot -Force | Out-Null
New-Item -ItemType Directory -Path $sdkArtifactsRoot -Force | Out-Null
New-Item -ItemType Directory -Path $distRoot -Force | Out-Null

$env:DOTNET_CLI_HOME = Join-Path $projectRoot 'artifacts\dotnet-cli-home'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
& $dotnet restore $project --runtime win-x64 --locked-mode -m:1 `
    --artifacts-path $sdkArtifactsRoot
if ($LASTEXITCODE -ne 0) {
    throw "Application restore failed with exit code $LASTEXITCODE."
}
& $dotnet restore $updaterProject --runtime win-x64 --locked-mode -m:1 `
    --artifacts-path $sdkArtifactsRoot
if ($LASTEXITCODE -ne 0) {
    throw "Dedicated updater restore failed with exit code $LASTEXITCODE."
}

$publishArguments = @(
    'publish',
    $project,
    '--configuration', $Configuration,
    '--runtime', 'win-x64',
    '--self-contained', 'true',
    '--output', $publishRoot,
    '--artifacts-path', $sdkArtifactsRoot,
    '--no-restore',
    '-t:Rebuild',
    '-m:1',
    '-p:Deterministic=true',
    '-p:ContinuousIntegrationBuild=true',
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=false',
    '-p:EnableCompressionInSingleFile=false',
    '-p:DebugType=None',
    '-p:DebugSymbols=false',
    '-p:PublishTrimmed=false',
    '-p:PublishReadyToRun=false',
    "-p:FPVCTGnsSha256=$nativeHash",
    "-p:FPVCTAbseilSha256=$($nativeHashes['abseil_dll.dll'])",
    "-p:FPVCTCryptoSha256=$($nativeHashes['libcrypto-3-x64.dll'])",
    "-p:FPVCTProtobufSha256=$($nativeHashes['libprotobuf.dll'])",
    '-p:FPVCTGnsNativeIce=true'
)
if (-not [string]::IsNullOrWhiteSpace($embeddedUpdateSignerSha256)) {
    $publishArguments += "-p:FPVCTUpdateSignerSha256=$embeddedUpdateSignerSha256"
}
& $dotnet @publishArguments
if ($LASTEXITCODE -ne 0) {
    throw "Application publication failed with exit code $LASTEXITCODE."
}

$updaterPublishArguments = @(
    'publish',
    $updaterProject,
    '--configuration', $Configuration,
    '--runtime', 'win-x64',
    '--self-contained', 'true',
    '--output', $updaterPublishRoot,
    '--artifacts-path', $sdkArtifactsRoot,
    '--no-restore',
    '-t:Rebuild',
    '-m:1',
    '-p:Deterministic=true',
    '-p:ContinuousIntegrationBuild=true',
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:EnableCompressionInSingleFile=true',
    '-p:DebugType=None',
    '-p:DebugSymbols=false',
    '-p:PublishTrimmed=false',
    '-p:PublishReadyToRun=false'
)
& $dotnet @updaterPublishArguments
if ($LASTEXITCODE -ne 0) {
    throw "Dedicated updater publication failed with exit code $LASTEXITCODE."
}
$publishedUpdaterSource = Join-Path $updaterPublishRoot 'FPVChaseAndTag.Updater.exe'
if (-not (Test-Path -LiteralPath $publishedUpdaterSource -PathType Leaf) -or
    (Get-Item -LiteralPath $publishedUpdaterSource).Length -le 0) {
    throw 'The dedicated non-WPF updater executable was not produced.'
}
$unexpectedUpdaterFiles = @(Get-ChildItem -LiteralPath $updaterPublishRoot -File -Force | Where-Object {
    $_.Name -ne 'FPVChaseAndTag.Updater.exe'
})
if ($unexpectedUpdaterFiles.Count -ne 0) {
    throw "The dedicated updater publication is not an isolated single file: $($unexpectedUpdaterFiles.Name -join ', ')"
}
& (Join-Path $projectRoot 'tests\PortableUpdaterProcess.Tests.ps1') `
    -UpdaterPath $publishedUpdaterSource
if ($LASTEXITCODE -ne 0) {
    throw "Dedicated updater process lifecycle tests failed with exit code $LASTEXITCODE."
}
Copy-Item -LiteralPath $publishedUpdaterSource `
    -Destination (Join-Path $publishRoot 'FPVChaseAndTag.Updater.exe') -Force

# Git and editor settings can leave a pre-existing Windows checkout with LF-only
# PowerShell files even though .gitattributes requests CRLF. Normalize the two
# embedded scripts so their release bytes and installer integrity metadata are
# identical on every Windows build machine.
$utf8WithoutBom = [Text.UTF8Encoding]::new($false)
foreach ($relativeScript in @(
    'InstallerPayload\tools\install-telemetry-mod.ps1',
    'InstallerPayload\tools\uninstall-telemetry-mod.ps1'
)) {
    $payloadScript = Join-Path $publishRoot $relativeScript
    if (-not (Test-Path -LiteralPath $payloadScript -PathType Leaf)) {
        throw "Published telemetry script is missing: $relativeScript"
    }
    $scriptText = [IO.File]::ReadAllText($payloadScript)
    $scriptText = $scriptText -replace "`r?`n", "`r`n"
    [IO.File]::WriteAllText($payloadScript, $scriptText, $utf8WithoutBom)
}

$installerScript = Get-Content -LiteralPath (Join-Path $publishRoot 'InstallerPayload\tools\install-telemetry-mod.ps1') -Raw
$installerVersions = [regex]::Matches($installerScript, "(?m)^ +installerVersion = '(?<version>[0-9]+\.[0-9]+\.[0-9]+)'\r?$")
$managerSource = Get-Content -LiteralPath (Join-Path $projectRoot 'src\FPVChaseAndTag.Installation\TelemetryInstallationManager.cs') -Raw
if ($installerVersions.Count -ne 1 -or
    -not $managerSource.Contains(('public const string CurrentInstallerVersion = "{0}";' -f $installerVersions[0].Groups['version'].Value), [StringComparison]::Ordinal)) {
    throw 'The packaged telemetry installer and installation manager must identify the same version.'
}

foreach ($name in $nativeFiles) {
    Copy-Item -LiteralPath (Join-Path $nativeSource $name) -Destination (Join-Path $publishRoot $name) -Force
}
$publishedNativeHash = (Get-FileHash -LiteralPath (Join-Path $publishRoot 'GameNetworkingSockets.dll') -Algorithm SHA256).Hash
if ($publishedNativeHash -ne $nativeHash) {
    throw "Published GameNetworkingSockets does not match the runtime fingerprint compiled into the application."
}

$documentationRoot = Join-Path $publishRoot 'Documentation'
New-Item -ItemType Directory -Path $documentationRoot -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $projectRoot 'packaging\app\README-EN.txt') -Destination $documentationRoot
Copy-Item -LiteralPath (Join-Path $projectRoot 'packaging\app\WINDOWS-COMPONENTS.txt') -Destination $documentationRoot
Copy-Item -LiteralPath (Join-Path $projectRoot 'LICENSE') -Destination $documentationRoot
Copy-Item -LiteralPath (Join-Path $projectRoot 'COPYRIGHT.md') -Destination $documentationRoot
Copy-Item -LiteralPath (Join-Path $projectRoot 'THIRD_PARTY_NOTICES.md') -Destination $documentationRoot
Copy-Item -LiteralPath (Join-Path $projectRoot 'packaging\app\START-HERE.txt') -Destination $publishRoot
foreach ($licenseName in @('UE4SS-LICENSE.txt', 'GENTLEFACE-LICENSE.txt')) {
    $licensePath = Join-Path $publishRoot $licenseName
    if (Test-Path -LiteralPath $licensePath -PathType Leaf) {
        Move-Item -LiteralPath $licensePath -Destination $documentationRoot
    }
}

# Package only reviewed, flat release notices. Never copy ignored files from a local checkout.
$noticePaths = @(& git -C $projectRoot ls-files -- ':(glob)third_party/release/*.txt')
if ($LASTEXITCODE -ne 0 -or $noticePaths.Count -eq 0) {
    throw 'Packaging requires tracked release notices.'
}
$noticeNames = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($noticePath in $noticePaths) {
    if ($noticePath -cnotmatch '\Athird_party/release/(?<name>[A-Za-z0-9][A-Za-z0-9._-]*\.txt)\z') {
        throw 'Invalid release notice path.'
    }
    $name = $Matches.name
    $destination = Join-Path $documentationRoot $name
    if (-not $noticeNames.Add($name) -or (Test-Path -LiteralPath $destination)) {
        throw 'Duplicate release documentation filename.'
    }
    $notice = Get-Item -LiteralPath (Join-Path $projectRoot $noticePath)
    if ($notice.PSIsContainer -or ($notice.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $notice.Length -eq 0) {
        throw 'Expected a nonempty regular release notice.'
    }
    Copy-Item -LiteralPath $notice.FullName -Destination $destination
}

# A Generic folder template avoids Downloads-style date grouping for a newly
# extracted portable package on the default Windows Explorer profile. The
# archive writer below preserves both this file's attributes and the package
# folder's System attribute; Compress-Archive cannot include hidden files.
$folderViewPath = Join-Path $publishRoot 'desktop.ini'
$folderViewText = "[.ShellClassInfo]`r`nConfirmFileOp=0`r`n`r`n[ViewState]`r`nMode=`r`nVid=`r`nFolderType=Generic`r`n"
[IO.File]::WriteAllText(
    $folderViewPath,
    $folderViewText,
    [Text.UnicodeEncoding]::new($false, $true))
[IO.File]::SetAttributes(
    $folderViewPath,
    [IO.FileAttributes]::Hidden -bor
        [IO.FileAttributes]::System -bor
        [IO.FileAttributes]::Archive)

$publicServicesIncluded = $false
$signalingConfigured = $false
$applicationUpdatesConfigured = $false
$updateSignerConfigured = $false
if (Test-Path -LiteralPath $publicServicesSource -PathType Leaf) {
    $publicServicesInfo = Get-Item -LiteralPath $publicServicesSource
    if ($publicServicesInfo.Length -le 0 -or $publicServicesInfo.Length -gt 16KB) {
        throw 'The local public-services configuration exceeds its bounded size.'
    }
    $publicServices = Get-Content -LiteralPath $publicServicesSource -Raw | ConvertFrom-Json
    if ($publicServices.schemaVersion -ne 1) {
        throw 'The local public-services configuration has an unsupported schema.'
    }
    $allowedPublicServiceProperties = @(
        'schemaVersion',
        'signalingEndpoint',
        'githubRepository',
        'githubAppClientId',
        'updateSignerSha256'
    )
    $unexpectedPublicServiceProperties = @($publicServices.PSObject.Properties.Name | Where-Object {
        $_ -notin $allowedPublicServiceProperties
    })
    if ($unexpectedPublicServiceProperties.Count -ne 0) {
        throw 'The local public-services configuration contains an unknown property.'
    }
    $signalingEndpointProperty = $publicServices.PSObject.Properties['signalingEndpoint']
    $githubRepositoryProperty = $publicServices.PSObject.Properties['githubRepository']
    $githubAppClientIdProperty = $publicServices.PSObject.Properties['githubAppClientId']
    $updateSignerSha256Property = $publicServices.PSObject.Properties['updateSignerSha256']
    $signalingEndpoint = if ($null -eq $signalingEndpointProperty) { '' } else { [string] $signalingEndpointProperty.Value }
    $githubRepository = if ($null -eq $githubRepositoryProperty) { '' } else { [string] $githubRepositoryProperty.Value }
    $githubAppClientId = if ($null -eq $githubAppClientIdProperty) { '' } else { [string] $githubAppClientIdProperty.Value }
    $updateSignerSha256 = if ($null -eq $updateSignerSha256Property) { '' } else { [string] $updateSignerSha256Property.Value }
    $signalingConfigured = $signalingEndpoint -match '^https://[A-Za-z0-9.-]+\.workers\.dev/?$'
    $updateSignerConfigured = $updateSignerSha256 -match '^[A-Fa-f0-9]{64}$'
    if (-not [string]::IsNullOrWhiteSpace($githubAppClientId) -and
        $githubAppClientId -notmatch '^[A-Za-z0-9.-]{5,128}$') {
        throw 'The local public-services GitHub App client ID is invalid.'
    }
    if ($updateSignerConfigured -and
        ([string]::IsNullOrWhiteSpace($embeddedUpdateSignerSha256) -or
         -not [string]::Equals(
             $updateSignerSha256.ToUpperInvariant(),
             $embeddedUpdateSignerSha256,
             [StringComparison]::Ordinal))) {
        throw 'The public-services update signer does not match the trust anchor embedded in the application.'
    }
    if (-not $updateSignerConfigured -and -not [string]::IsNullOrWhiteSpace($embeddedUpdateSignerSha256)) {
        throw 'An embedded update signer requires the same fingerprint in PublicServices.json.'
    }
    $applicationUpdatesConfigured =
        $githubRepository -match '^[A-Za-z0-9._-]+/[A-Za-z0-9._-]+$'
    if (-not $signalingConfigured -and -not $applicationUpdatesConfigured) {
        throw 'The local public-services configuration does not contain a valid public service.'
    }
    $packagedPublicServices = [ordered]@{
        schemaVersion = 1
        signalingEndpoint = $(if ([string]::IsNullOrWhiteSpace($signalingEndpoint)) { $null } else { $signalingEndpoint })
        githubRepository = $(if ([string]::IsNullOrWhiteSpace($githubRepository)) { $null } else { $githubRepository })
        githubAppClientId = $(if ([string]::IsNullOrWhiteSpace($githubAppClientId)) { $null } else { $githubAppClientId })
        updateSignerSha256 = $(if ([string]::IsNullOrWhiteSpace($updateSignerSha256)) { $null } else { $updateSignerSha256 })
    }
    [IO.File]::WriteAllText(
        (Join-Path $publishRoot 'PublicServices.json'),
        (($packagedPublicServices | ConvertTo-Json -Depth 3) + [Environment]::NewLine),
        [Text.UTF8Encoding]::new($false))
    $publicServicesIncluded = $true
}

$executable = Join-Path $publishRoot 'FPVChaseAndTag.exe'
if (-not (Test-Path -LiteralPath $executable -PathType Leaf)) {
    throw 'The portable app executable was not produced.'
}
$updaterExecutable = Join-Path $publishRoot 'FPVChaseAndTag.Updater.exe'
if (-not (Test-Path -LiteralPath $updaterExecutable -PathType Leaf)) {
    throw 'The dedicated portable updater executable was not produced.'
}

$manifest = [ordered]@{
    schemaVersion = 1
    application = 'FPV Chase & Tag'
    version = $version
    projectLicense = 'GPL-3.0-only'
    target = 'Windows x64 self-contained'
    packageLayout = 'single top-level FPV Chase & Tag folder containing the single-file managed application, dedicated non-WPF updater, external native runtime, Documentation and InstallerPayload folders'
    signed = $false
    realGameIntegrationValidated = $false
    telemetrySetupIncluded = $true
    ue4ssArchiveIncluded = $false
    telemetryInstallerVersion = $installerVersions[0].Groups['version'].Value
    localInstallConsentRequired = $true
    telemetryDiagnosticsIncluded = $true
    detailedMatchTraceExportIncluded = $true
    roleTransitionAudioIncluded = $true
    roleTransitionSoundPairCount = 13
    matchResultAudioIncluded = $true
    matchResultSoundCount = 2
    audioVolumeChannelCount = 4
    masterAudioVolumeIncluded = $true
    applicationUpdateChecksIncluded = $true
    applicationUpdateRepositoryConfigured = $applicationUpdatesConfigured
    applicationUpdateSignerCertificatePinned = $updateSignerConfigured
    applicationUpdateInstallerAsset = 'FPVChaseAndTag-Setup.exe'
    applicationUpdatePortableAsset = 'FPVChaseAndTag-{version}-win-x64.zip'
    applicationUpdatePortableHelper = 'FPVChaseAndTag.Updater.exe'
    applicationUpdatePortableHelperProtocol = 1
    publicServiceConfigurationIncluded = $publicServicesIncluded
    signalingEndpointConfigured = $signalingConfigured
    privateMatchProtocolVersion = 8
    p2pLobbyRuntimeIncluded = $true
    realPrivateMatchRuntimeIncluded = $true
    groupPrivateMatchRuntimeIncluded = $true
    minimumPrivateMatchPlayers = 2
    maximumPrivateMatchPlayers = 8
    gameNetworkingSocketsIce = $true
    gameNetworkingSocketsSha256 = $nativeHash
    peerAuthenticationRequired = $true
    authenticatedEncryptionRequired = $true
    requiresRealTelemetry = $true
    privateTwoPlayerOnly = $false
    groupPrivateMatchTransportValidated = $false
    turnRelayIncluded = $false
    source = [ordered]@{
        repository = 'Azotlikide/FPV-Chase-and-Tag'
        commit = $sourceCommit
        treeState = if ($sourceTreeDirty) { 'dirty' } else { 'clean' }
        tag = $releaseTag
        channel = $releaseChannel
    }
    toolchain = [ordered]@{
        dotnetSdk = $dotnetSdkVersion
        requestedDotnetSdk = $requestedDotnetSdk
        targetFramework = 'net10.0-windows'
        runtimeIdentifier = 'win-x64'
        powershell = $PSVersionTable.PSVersion.ToString()
        packageScript = 'tools/package-app.ps1'
    }
    nativeDependencies = @($nativeFiles | Sort-Object | ForEach-Object {
        $nativePath = Join-Path $publishRoot $_
        [ordered]@{
            name = $_
            bytes = (Get-Item -LiteralPath $nativePath).Length
            sha256 = (Get-FileHash -LiteralPath $nativePath -Algorithm SHA256).Hash
        }
    })
    provenance = [ordered]@{
        checksumFile = 'SHA256SUMS.txt'
        immutableReleaseWorkflowRequired = $true
        githubAttestationRequiredForPublicRepository = $true
    }
    files = @(Get-ChildItem -LiteralPath $publishRoot -File -Recurse -Force | Sort-Object FullName | ForEach-Object {
        if ($_.Extension -eq '.zip' -or $_.Name -in @('UE4SS.dll', 'dwmapi.dll', 'xinput1_3.dll', 'UE4SS-settings.ini')) {
            throw 'A nested archive or UE4SS runtime entered the portable package.'
        }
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

if ($null -ne $releaseTag) {
    $finalStatus = @(& git -C $projectRoot status --porcelain=v1 --untracked-files=all)
    if ($LASTEXITCODE -ne 0 -or $finalStatus.Count -ne 0) {
        throw 'Release source tree changed during packaging.'
    }
    $finalCommit = & git -C $projectRoot rev-parse --verify 'HEAD^{commit}'
    if ($LASTEXITCODE -ne 0 -or $finalCommit -ne $sourceCommit) {
        throw 'Release source commit changed during packaging.'
    }
}
$zip = Join-Path $distRoot "FPVChaseAndTag-$version-win-x64.zip"
if (Test-Path -LiteralPath $zip -PathType Leaf) {
    Remove-Item -LiteralPath $zip -Force
}
& (Join-Path $projectRoot 'tools\new-deterministic-zip.ps1') `
    -SourceDirectory $publishRoot `
    -DestinationPath $zip `
    -RootFolderName $packageFolderName

$zipHash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
$checksumPath = Join-Path $distRoot 'SHA256SUMS.txt'
$checksumLine = "$($zipHash.ToLowerInvariant())  $([IO.Path]::GetFileName($zip))$([Environment]::NewLine)"
[IO.File]::WriteAllText($checksumPath, $checksumLine, [Text.UTF8Encoding]::new($false))
Write-Host "PASS portable app package: $zip"
Write-Host "SHA256=$zipHash"
Write-Host "CHECKSUMS=$checksumPath"
Write-Host "APP_EXE=$(Join-Path $publishRoot 'FPVChaseAndTag.exe')"
Write-Host "UPDATER_EXE=$(Join-Path $publishRoot 'FPVChaseAndTag.Updater.exe')"
Write-Host 'LIMITATION unsigned release; Physics 3.0 compatibility is locally validated, while group transport beyond the tested pair remains unvalidated.'
