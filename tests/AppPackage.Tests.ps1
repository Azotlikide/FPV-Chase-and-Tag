[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
. (Join-Path $PSScriptRoot 'UiPreviewAssertions.ps1')
[xml] $versionProps = Get-Content -LiteralPath (Join-Path $root 'build\Version.props') -Raw
$version = [string] $versionProps.Project.PropertyGroup.FPVCTApplicationVersion
$zip = [IO.Path]::GetFullPath((Join-Path $root "dist\FPVChaseAndTag-$version-win-x64.zip"))
$testRoot = [IO.Path]::GetFullPath((Join-Path $root 'artifacts\tests\app-package'))
$packageFolderName = 'FPV Chase & Tag'
$extractContainer = Join-Path $testRoot 'extracted'
$extractRoot = Join-Path $extractContainer $packageFolderName
$previewRoot = Join-Path $testRoot 'rendered'
$localPreviewRoot = Join-Path $testRoot 'local-rendered'
$bundleExtractRoot = Join-Path $testRoot 'bundle-cache'
$localExecutable = [IO.Path]::GetFullPath((Join-Path $root "artifacts\package\app-$version\publish\FPVChaseAndTag.exe"))
$localUpdaterExecutable = [IO.Path]::GetFullPath((Join-Path $root "artifacts\package\app-$version\publish\FPVChaseAndTag.Updater.exe"))
$previewExecutable = [IO.Path]::GetFullPath((Join-Path $root 'tests\FPVChaseAndTag.UiPreview\bin\Release\net10.0-windows\win-x64\FPVChaseAndTag.UiPreview.exe'))

foreach ($path in @($testRoot, $extractContainer, $extractRoot, $previewRoot, $localPreviewRoot, $bundleExtractRoot, $localExecutable, $localUpdaterExecutable, $previewExecutable)) {
    if (-not $path.StartsWith($root + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to test outside the repository: $path"
    }
}
if (-not (Test-Path -LiteralPath $zip -PathType Leaf)) {
    throw "Portable app preview ZIP is missing: $zip"
}
if (Test-Path -LiteralPath $testRoot -PathType Container) {
    Remove-Item -LiteralPath $testRoot -Recurse -Force
}
New-Item -ItemType Directory -Path $extractContainer -Force | Out-Null
New-Item -ItemType Directory -Path $localPreviewRoot -Force | Out-Null
New-Item -ItemType Directory -Path $bundleExtractRoot -Force | Out-Null
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = $bundleExtractRoot

Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    $archivePrefix = "$packageFolderName/"
    if ($archive.Entries.Count -le 1 -or
        $archive.Entries[0].FullName -ne $archivePrefix -or
        @($archive.Entries | Where-Object {
            -not $_.FullName.StartsWith($archivePrefix, [StringComparison]::Ordinal)
        }).Count -ne 0) {
        throw 'The portable ZIP must contain exactly one explicit top-level FPV Chase & Tag folder.'
    }

    $rootEntryAttributes = $archive.Entries[0].ExternalAttributes
    if (($rootEntryAttributes -band [int][IO.FileAttributes]::Directory) -eq 0 -or
        ($rootEntryAttributes -band [int][IO.FileAttributes]::System) -eq 0) {
        throw 'The portable ZIP root folder must retain the Windows System attribute required for desktop.ini.'
    }

    $folderViewEntry = $archive.GetEntry("${archivePrefix}desktop.ini")
    if ($null -eq $folderViewEntry -or
        ($folderViewEntry.ExternalAttributes -band [int][IO.FileAttributes]::Hidden) -eq 0 -or
        ($folderViewEntry.ExternalAttributes -band [int][IO.FileAttributes]::System) -eq 0) {
        throw 'The portable ZIP must retain hidden and system metadata for desktop.ini.'
    }
}
finally {
    $archive.Dispose()
}

Expand-Archive -LiteralPath $zip -DestinationPath $extractContainer
if (-not (Test-Path -LiteralPath $extractRoot -PathType Container)) {
    throw 'The portable ZIP did not extract its single FPV Chase & Tag root folder.'
}

$packagedRelativePaths = @(Get-ChildItem -LiteralPath $extractRoot -Recurse -Force | ForEach-Object {
    $_.FullName.Substring($extractRoot.Length + 1).Replace('\', '/')
})
foreach ($forbiddenProbeFragment in @(
    'FPVChaseAndTagDroneProfileProbe',
    'drone-profile-probe',
    'drone-profile-v1',
    'drone-profile-preview',
    'drone-image-capture',
    'DroneCardExtractor',
    'current-drone-v1',
    'current-drone.png',
    'FPVChaseAndTag.Testing',
    'FPVChaseAndTag.UiPreview'
)) {
    if (@($packagedRelativePaths | Where-Object {
        $_.IndexOf($forbiddenProbeFragment, [StringComparison]::OrdinalIgnoreCase) -ge 0
    }).Count -ne 0) {
        throw "The developer-only drone-profile probe must not enter the portable package: $forbiddenProbeFragment"
    }
}

$folderViewPath = Join-Path $extractRoot 'desktop.ini'
$expectedFolderView = "[.ShellClassInfo]`r`nConfirmFileOp=0`r`n`r`n[ViewState]`r`nMode=`r`nVid=`r`nFolderType=Generic`r`n"
if (-not (Test-Path -LiteralPath $folderViewPath -PathType Leaf) -or
    [IO.File]::ReadAllText($folderViewPath) -ne $expectedFolderView) {
    throw 'The extracted folder does not contain the exact Generic Windows Explorer view template.'
}

$manifestPath = Join-Path $extractRoot 'MANIFEST.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if (Test-Path -LiteralPath (Join-Path $extractRoot 'OrganizerCredential.dpapi') -PathType Leaf) {
    throw 'The shareable ZIP must never contain the organizer credential, even in DPAPI-protected form.'
}
foreach ($removedField in @('simulationDemo', 'simulationDemoIncluded', 'simulationDemoLauncher')) {
    if ($manifest.PSObject.Properties.Name -contains $removedField) {
        throw "Portable app manifest must not expose the removed demo field: $removedField"
    }
}
if ($manifest.application -ne 'FPV Chase & Tag' -or
    $manifest.version -ne $version -or
    $manifest.projectLicense -ne 'GPL-3.0-only' -or
    $manifest.signed -ne $false -or
    $manifest.realGameIntegrationValidated -ne $false -or
    $manifest.telemetrySetupIncluded -ne $true -or
    $manifest.telemetryInstallerVersion -ne '0.8.10' -or
    $manifest.localInstallConsentRequired -ne $true -or
    $manifest.telemetryDiagnosticsIncluded -ne $true -or
    $manifest.detailedMatchTraceExportIncluded -ne $true -or
    $manifest.roleTransitionAudioIncluded -ne $true -or
    $manifest.roleTransitionSoundPairCount -ne 13 -or
    $manifest.matchResultAudioIncluded -ne $true -or
    $manifest.matchResultSoundCount -ne 2 -or
    $manifest.audioVolumeChannelCount -ne 4 -or
    $manifest.masterAudioVolumeIncluded -ne $true -or
    $manifest.applicationUpdateChecksIncluded -ne $true -or
    $manifest.applicationUpdateInstallerAsset -ne 'FPVChaseAndTag-Setup.exe' -or
    $manifest.applicationUpdatePortableAsset -ne 'FPVChaseAndTag-{version}-win-x64.zip' -or
    $manifest.applicationUpdatePortableHelper -ne 'FPVChaseAndTag.Updater.exe' -or
    $manifest.applicationUpdatePortableHelperProtocol -ne 1 -or
    $null -eq $manifest.applicationUpdateRepositoryConfigured -or
    $null -eq $manifest.applicationUpdateSignerCertificatePinned -or
    $null -eq $manifest.publicServiceConfigurationIncluded -or
    $null -eq $manifest.signalingEndpointConfigured -or
    $manifest.privateMatchProtocolVersion -ne 8 -or
    $manifest.p2pLobbyRuntimeIncluded -ne $true -or
    $manifest.realPrivateMatchRuntimeIncluded -ne $true -or
    $manifest.groupPrivateMatchRuntimeIncluded -ne $true -or
    $manifest.minimumPrivateMatchPlayers -ne 2 -or
    $manifest.maximumPrivateMatchPlayers -ne 8 -or
    $manifest.gameNetworkingSocketsIce -ne $true -or
    $manifest.gameNetworkingSocketsSha256 -notmatch '^[A-Fa-f0-9]{64}$' -or
    $manifest.peerAuthenticationRequired -ne $true -or
    $manifest.authenticatedEncryptionRequired -ne $true -or
    $manifest.requiresRealTelemetry -ne $true -or
    $manifest.privateTwoPlayerOnly -ne $false -or
    $manifest.groupPrivateMatchTransportValidated -ne $false -or
    $manifest.turnRelayIncluded -ne $false -or
    $manifest.packageLayout -ne 'single top-level FPV Chase & Tag folder containing the single-file managed application, dedicated non-WPF updater, external native runtime, Documentation and InstallerPayload folders') {
    throw 'Portable app manifest truthfulness fields are invalid.'
}

$invitationSource = Get-Content -LiteralPath (Join-Path $root 'src/FPVChaseAndTag.Integration/PrivateMatchInvitationCode.cs') -Raw
if (-not $invitationSource.Contains("VersionMarker = `"-MATCH$($manifest.privateMatchProtocolVersion).`";", [StringComparison]::Ordinal)) {
    throw 'The documented package protocol must match the invitation protocol.'
}

$expectedSourceCommit = (& git -C $root rev-parse --verify 'HEAD^{commit}').Trim().ToLowerInvariant()
if ($LASTEXITCODE -ne 0 -or
    $manifest.source.repository -ne 'Azotlikide/FPV-Chase-and-Tag' -or
    [string] $manifest.source.commit -ne $expectedSourceCommit -or
    [string] $manifest.source.treeState -notin @('clean', 'dirty') -or
    [string] $manifest.source.channel -notin @('development', 'release-candidate', 'stable') -or
    ($manifest.source.channel -ne 'development' -and
        ($manifest.source.treeState -ne 'clean' -or $manifest.source.tag -cne "v$version")) -or
    ($manifest.source.channel -eq 'development' -and $null -ne $manifest.source.tag) -or
    [string] $manifest.toolchain.dotnetSdk -notmatch '^[0-9]+\.[0-9]+\.[0-9]+' -or
    [string] $manifest.toolchain.requestedDotnetSdk -notmatch '^[0-9]+\.[0-9]+\.[0-9]+$' -or
    $manifest.toolchain.targetFramework -ne 'net10.0-windows' -or
    $manifest.toolchain.runtimeIdentifier -ne 'win-x64' -or
    $manifest.toolchain.packageScript -ne 'tools/package-app.ps1' -or
    $manifest.provenance.checksumFile -ne 'SHA256SUMS.txt' -or
    $manifest.provenance.immutableReleaseWorkflowRequired -ne $true -or
    $manifest.provenance.githubAttestationRequiredForPublicRepository -ne $true) {
    throw 'Portable app manifest source, toolchain or provenance fields are invalid.'
}
if ($null -ne $manifest.source.tag -and
    [string] $manifest.source.tag -notmatch '^v[0-9]+\.[0-9]+\.[0-9]+(?:-rc\.[1-9][0-9]*)?$') {
    throw 'Portable app manifest contains an invalid source tag.'
}

$expectedNativeNames = @('GameNetworkingSockets.dll', 'abseil_dll.dll', 'libcrypto-3-x64.dll', 'libprotobuf.dll')
if (@($manifest.nativeDependencies).Count -ne $expectedNativeNames.Count) {
    throw 'Portable app manifest must bind every native transport dependency.'
}
foreach ($name in $expectedNativeNames) {
    $records = @($manifest.nativeDependencies | Where-Object { $_.name -eq $name })
    $nativePath = Join-Path $extractRoot $name
    if ($records.Count -ne 1 -or
        [long] $records[0].bytes -ne (Get-Item -LiteralPath $nativePath).Length -or
        [string] $records[0].sha256 -ne (Get-FileHash -LiteralPath $nativePath -Algorithm SHA256).Hash) {
        throw "Portable app manifest native dependency provenance is invalid: $name"
    }
}

if (-not (Test-Path -LiteralPath (Join-Path $extractRoot 'START-HERE.txt') -PathType Leaf)) {
    throw 'The portable package must expose an obvious start-here file beside the executable.'
}

foreach ($required in @(
    'GameNetworkingSockets.dll',
    'abseil_dll.dll',
    'D3DCompiler_47_cor3.dll',
    'libcrypto-3-x64.dll',
    'libprotobuf.dll',
    'libsodium.dll',
    'PenImc_cor3.dll',
    'PresentationNative_cor3.dll',
    'vcruntime140_cor3.dll',
    'wpfgfx_cor3.dll',
    'InstallerPayload\tools\install-telemetry-mod.ps1',
    'InstallerPayload\tools\uninstall-telemetry-mod.ps1',
    'InstallerPayload\mods\FPVChaseAndTagTelemetry\scripts\main.lua',
    'Documentation\README-EN.txt',
    'Documentation\COPYRIGHT.md',
    'Documentation\LICENSE',
    'Documentation\THIRD_PARTY_NOTICES.md',
    'Documentation\UE4SS-LICENSE.txt',
    'Documentation\GENTLEFACE-LICENSE.txt'
)) {
    if (-not (Test-Path -LiteralPath (Join-Path $extractRoot $required) -PathType Leaf)) {
        throw "Portable app telemetry payload is missing: $required"
    }
}

foreach ($guide in @('START-HERE.txt', 'README-EN.txt', 'WINDOWS-COMPONENTS.txt')) {
    $source = Join-Path $root "packaging/app/$guide"
    $destination = if ($guide -eq 'START-HERE.txt') { $extractRoot } else { Join-Path $extractRoot 'Documentation' }
    if ((Get-FileHash -LiteralPath (Join-Path $destination $guide)).Hash -ne (Get-FileHash -LiteralPath $source).Hash) {
        throw "The portable package has a stale end-user guide: $guide"
    }
}

# Keep the package's embedded telemetry payload byte-for-byte aligned with the
# integrity metadata enforced by TelemetryInstallationManager. A stale length
# or hash makes installation impossible even though the ZIP itself is valid.
$installerManagerSource = Get-Content -LiteralPath (Join-Path $root 'src\FPVChaseAndTag.Installation\TelemetryInstallationManager.cs') -Raw
$payloadMatches = [regex]::Matches(
    $installerManagerSource,
    'new\("([^"]+)",\s*([0-9_]+),\s*"([A-F0-9]{64})"\)')
if ($payloadMatches.Count -ne 4) {
    throw "Expected exactly four telemetry payload integrity descriptors, found $($payloadMatches.Count)."
}
foreach ($relativeScript in @(
    'InstallerPayload\tools\install-telemetry-mod.ps1',
    'InstallerPayload\tools\uninstall-telemetry-mod.ps1'
)) {
    $scriptBytes = [IO.File]::ReadAllBytes((Join-Path $extractRoot $relativeScript))
    $scriptText = [Text.UTF8Encoding]::new($false, $true).GetString($scriptBytes)
    if ($scriptText -match "(?<!`r)`n") {
        throw "Packaged PowerShell payload must use deterministic CRLF endings: $relativeScript"
    }
}
if (Get-ChildItem -LiteralPath $extractRoot -Recurse -File -Filter '*.zip') {
    throw 'The primary package must not redistribute a nested archive.'
}
foreach ($payloadMatch in $payloadMatches) {
    $relative = $payloadMatch.Groups[1].Value.Replace('/', [IO.Path]::DirectorySeparatorChar)
    $expectedLength = [long]$payloadMatch.Groups[2].Value.Replace('_', '')
    $expectedHash = $payloadMatch.Groups[3].Value
    if ($payloadMatch.Groups[1].Value -ceq 'artifacts/downloads/UE4SS_v3.0.1.zip') {
        if ($expectedLength -ne 5523402 -or $expectedHash -cne '4B47D4BCEDDD2F561A4E395BFA00924CCFC945AF576A2D0C613E6537846C57EC') {
            throw 'The separate UE4SS download no longer matches the reviewed release.'
        }
        continue
    }
    $packagedPayload = Join-Path (Join-Path $extractRoot 'InstallerPayload') $relative
    $payloadFile = Get-Item -LiteralPath $packagedPayload
    if ($payloadFile.Length -ne $expectedLength) {
        throw "Telemetry payload length does not match installer metadata: $relative"
    }
    if ((Get-FileHash -LiteralPath $payloadFile.FullName -Algorithm SHA256).Hash -ne $expectedHash) {
        throw "Telemetry payload hash does not match installer metadata: $relative"
    }
}

$sourceLicense = Join-Path $root 'LICENSE'
$packagedLicense = Join-Path $extractRoot 'Documentation\LICENSE'
$sourceNotices = Join-Path $root 'THIRD_PARTY_NOTICES.md'
$packagedNotices = Join-Path $extractRoot 'Documentation\THIRD_PARTY_NOTICES.md'
$sourceGentlefaceLicense = Join-Path $root 'third_party\GENTLEFACE-LICENSE.txt'
$packagedGentlefaceLicense = Join-Path $extractRoot 'Documentation\GENTLEFACE-LICENSE.txt'
if ((Get-FileHash -LiteralPath $sourceLicense -Algorithm SHA256).Hash -ne
        (Get-FileHash -LiteralPath $packagedLicense -Algorithm SHA256).Hash) {
    throw 'The packaged GPL license is not byte-identical to the repository license.'
}
if ((Get-FileHash -LiteralPath $sourceNotices -Algorithm SHA256).Hash -ne
        (Get-FileHash -LiteralPath $packagedNotices -Algorithm SHA256).Hash) {
    throw 'The packaged third-party notices are not byte-identical to the repository notices.'
}
if ((Get-FileHash -LiteralPath $sourceGentlefaceLicense -Algorithm SHA256).Hash -ne
        (Get-FileHash -LiteralPath $packagedGentlefaceLicense -Algorithm SHA256).Hash) {
    throw 'The packaged Gentleface MIT license is not byte-identical to the repository license text.'
}

$roleAudioFiles = @(Get-ChildItem -LiteralPath (Join-Path $extractRoot 'Assets\Audio') -Filter '*.wav' -File)
if ($roleAudioFiles.Count -ne 26 -or
    @($roleAudioFiles | Where-Object { $_.Length -le 44 -or $_.Length -gt 1MB }).Count -ne 0 -or
    @($roleAudioFiles | Where-Object { $_.Name -notmatch '^[0-9]{3}_[a-z]+_(evader|hunter)\.wav$' }).Count -ne 0) {
    throw 'The package must contain exactly thirteen bounded Evader/Hunter WAV pairs.'
}
foreach ($audioFile in $roleAudioFiles) {
    $header = ([IO.File]::ReadAllBytes($audioFile.FullName))[0..11]
    if ([Text.Encoding]::ASCII.GetString($header, 0, 4) -ne 'RIFF' -or
        [Text.Encoding]::ASCII.GetString($header, 8, 4) -ne 'WAVE') {
        throw "Packaged role sound is not a RIFF/WAVE file: $($audioFile.Name)"
    }
}

$resultAudioFiles = @(Get-ChildItem -LiteralPath (Join-Path $extractRoot 'Assets\Audio\Results') -Filter '*.wav' -File)
if ($resultAudioFiles.Count -ne 2 -or
    @($resultAudioFiles | Where-Object { $_.Length -le 44 -or $_.Length -gt 1MB }).Count -ne 0 -or
    @($resultAudioFiles | Where-Object { $_.Name -notin @('result-win.wav', 'result-loss.wav') }).Count -ne 0) {
    throw 'The package must contain exactly one bounded victory cue and one bounded defeat cue.'
}
$expectedResultAudioHashes = @{
    'result-win.wav' = 'DACFD76B209EA141FCBA1C1643C30CFD291015D45C919F11DD8993D423A37CE5'
    'result-loss.wav' = '8C90EFD41D5DDCA841B75C037D3A31FE5025D6CC46FFBBEF2BD8580B535A63C1'
}
foreach ($audioFile in $resultAudioFiles) {
    $bytes = [IO.File]::ReadAllBytes($audioFile.FullName)
    if ([Text.Encoding]::ASCII.GetString($bytes, 0, 4) -ne 'RIFF' -or
        [Text.Encoding]::ASCII.GetString($bytes, 8, 4) -ne 'WAVE' -or
        [BitConverter]::ToUInt16($bytes, 20) -ne 1 -or
        [BitConverter]::ToUInt16($bytes, 22) -ne 2 -or
        [BitConverter]::ToUInt32($bytes, 24) -ne 44100 -or
        [BitConverter]::ToUInt16($bytes, 34) -ne 16) {
        throw "Packaged result sound is not stereo 44.1-kHz 16-bit PCM WAV: $($audioFile.Name)"
    }
    $hash = (Get-FileHash -LiteralPath $audioFile.FullName -Algorithm SHA256).Hash
    if ($hash -ne $expectedResultAudioHashes[$audioFile.Name]) {
        throw "Packaged result sound hash changed unexpectedly: $($audioFile.Name)"
    }
}

$expectedRootFiles = @(
    'abseil_dll.dll',
    'D3DCompiler_47_cor3.dll',
    'desktop.ini',
    'FPVChaseAndTag.exe',
    'FPVChaseAndTag.Updater.exe',
    'GameNetworkingSockets.dll',
    'libcrypto-3-x64.dll',
    'libprotobuf.dll',
    'libsodium.dll',
    'MANIFEST.json',
    'PenImc_cor3.dll',
    'PresentationNative_cor3.dll',
    'START-HERE.txt',
    'vcruntime140_cor3.dll',
    'wpfgfx_cor3.dll'
)
if ($manifest.publicServiceConfigurationIncluded -eq $true) {
    $expectedRootFiles += 'PublicServices.json'
    $publicServicesPath = Join-Path $extractRoot 'PublicServices.json'
    if (-not (Test-Path -LiteralPath $publicServicesPath -PathType Leaf)) {
        throw 'The manifest reports public-service configuration, but PublicServices.json is missing.'
    }

    $publicServices = Get-Content -LiteralPath $publicServicesPath -Raw | ConvertFrom-Json
    $expectedPublicServiceProperties = @('githubAppClientId', 'githubRepository', 'schemaVersion', 'signalingEndpoint', 'updateSignerSha256')
    $actualPublicServiceProperties = @($publicServices.PSObject.Properties.Name | Sort-Object)
    if (Compare-Object -ReferenceObject $expectedPublicServiceProperties -DifferenceObject $actualPublicServiceProperties) {
        throw 'PublicServices.json contains missing or unexpected properties.'
    }
    if ($publicServices.schemaVersion -ne 1 -or
        $publicServices.signalingEndpoint -notmatch '^https://[A-Za-z0-9.-]+\.workers\.dev$' -or
        $publicServices.githubRepository -notmatch '^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$' -or
        ($null -ne $publicServices.githubAppClientId -and
            $publicServices.githubAppClientId -notmatch '^[A-Za-z0-9.-]{5,128}$') -or
        ($null -ne $publicServices.updateSignerSha256 -and
            $publicServices.updateSignerSha256 -notmatch '^[A-Fa-f0-9]{64}$')) {
        throw 'PublicServices.json contains invalid or unsafe public configuration.'
    }
}
$rootFiles = @(Get-ChildItem -LiteralPath $extractRoot -File -Force)
$actualRootFiles = @($rootFiles.Name | Sort-Object)
if (Compare-Object -ReferenceObject @($expectedRootFiles | Sort-Object) -DifferenceObject $actualRootFiles) {
    throw 'The portable package root must keep the app executable obvious, retain only required native runtime support files beside it, and move documentation or implementation clutter into dedicated folders.'
}

$gameNetworkingSocketsHash = (Get-FileHash -LiteralPath (Join-Path $extractRoot 'GameNetworkingSockets.dll') -Algorithm SHA256).Hash
if ($gameNetworkingSocketsHash -ne [string]$manifest.gameNetworkingSocketsSha256) {
    throw "The portable package runtime does not match its compiled native fingerprint: $gameNetworkingSocketsHash"
}

foreach ($entry in $manifest.files) {
    $relative = [string]$entry.name
    if ([IO.Path]::IsPathRooted($relative) -or $relative.IndexOf('..', [StringComparison]::Ordinal) -ge 0) {
        throw "Unsafe manifest path: $relative"
    }
    $path = [IO.Path]::GetFullPath((Join-Path $extractRoot $relative))
    if (-not $path.StartsWith($extractRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Manifest path escaped extraction root: $relative"
    }
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Manifest file is missing: $relative"
    }
    $file = Get-Item -LiteralPath $path
    if ($file.Length -ne [long]$entry.bytes) {
        throw "Manifest size mismatch: $relative"
    }
    $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    if ($hash -ne [string]$entry.sha256) {
        throw "Manifest hash mismatch: $relative"
    }
}

$executable = Join-Path $extractRoot 'FPVChaseAndTag.exe'
if (-not (Test-Path -LiteralPath $executable -PathType Leaf)) {
    throw 'FPVChaseAndTag.exe is missing from the portable ZIP.'
}
if (-not (Test-Path -LiteralPath $localExecutable -PathType Leaf)) {
    throw 'The local packaged FPVChaseAndTag.exe is missing.'
}
if (-not (Test-Path -LiteralPath $localUpdaterExecutable -PathType Leaf)) {
    throw 'The local packaged dedicated updater is missing.'
}
if (-not (Test-Path -LiteralPath $previewExecutable -PathType Leaf)) {
    throw 'The separate test-only UI preview executable is missing.'
}
$packagedExecutableHash = (Get-FileHash -LiteralPath $executable -Algorithm SHA256).Hash
$localExecutableHash = (Get-FileHash -LiteralPath $localExecutable -Algorithm SHA256).Hash
if ($packagedExecutableHash -ne $localExecutableHash) {
    throw 'The extracted application executable is not byte-identical to the locally packaged executable.'
}
$updaterExecutable = Join-Path $extractRoot 'FPVChaseAndTag.Updater.exe'
$packagedUpdaterHash = (Get-FileHash -LiteralPath $updaterExecutable -Algorithm SHA256).Hash
$localUpdaterHash = (Get-FileHash -LiteralPath $localUpdaterExecutable -Algorithm SHA256).Hash
if ($packagedUpdaterHash -ne $localUpdaterHash -or
    (Get-Item -LiteralPath $updaterExecutable).Length -le 0) {
    throw 'The extracted dedicated updater is not byte-identical to the isolated packaged updater.'
}
$executableBytes = [IO.File]::ReadAllBytes($executable)
$executableLatin1 = [Text.Encoding]::Latin1.GetString($executableBytes)
$executableUnicode = [Text.Encoding]::Unicode.GetString($executableBytes)
foreach ($forbiddenProductMarker in @(
    '--render-previews',
    '--render-hud-previews',
    '--render-latency-variants',
    '--render-interaction-previews',
    '--render-display-catalog',
    '--validate-organizer-room',
    'SimulatedTelemetryProvider',
    'FPVChaseAndTag.Networking.Testing',
    'TcpLoopbackTestHost',
    'LayoutInspectorOverlay'
)) {
    if ($executableLatin1.Contains($forbiddenProductMarker, [StringComparison]::Ordinal) -or
        $executableUnicode.Contains($forbiddenProductMarker, [StringComparison]::Ordinal)) {
        throw "The primary executable contains a forbidden test or simulation marker: $forbiddenProductMarker"
    }
}
$executableBytes = $null
$executableLatin1 = $null
$executableUnicode = $null
New-Item -ItemType Directory -Path $previewRoot -Force | Out-Null
foreach ($renderDirectory in @($previewRoot, $localPreviewRoot)) {
    $start = [Diagnostics.ProcessStartInfo]::new($previewExecutable)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
    $start.ArgumentList.Add('--render-previews')
    $start.ArgumentList.Add($renderDirectory)
    $renderer = [Diagnostics.Process]::Start($start)
    try {
        if (-not $renderer.WaitForExit(60000)) {
            $renderer.Kill($true)
            $null = $renderer.WaitForExit(5000)
            throw 'Test-only WPF preview rendering timed out.'
        }
        if ($renderer.ExitCode -ne 0) {
            throw (Get-PreviewFailureCode -RenderDirectory $renderDirectory)
        }
    }
    finally {
        $renderer.Dispose()
    }
}

$mainPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'main-window.png')
$mainDpi150Preview = Get-Item -LiteralPath (Join-Path $previewRoot 'main-window-dpi-150.png')
$mainUpdateAvailableDpi150Preview = Get-Item -LiteralPath (Join-Path $previewRoot 'main-window-update-available-dpi-150.png')
$joinDpi150Preview = Get-Item -LiteralPath (Join-Path $previewRoot 'join-window-dpi-150.png')
$joinInvalidFocusedPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'join-invalid-focused.png')
$createAfterInvalidJoinPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'create-after-invalid-join.png')
$connectionFailedPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'connection-failed-window.png')
$invalidDroneProfilePreview = Get-Item -LiteralPath (Join-Path $previewRoot 'drone-profile-invalid-name-window.png')
$numericDroneProfilePreview = Get-Item -LiteralPath (Join-Path $previewRoot 'drone-profile-numeric-name-window.png')
$droneProfilePreview = Get-Item -LiteralPath (Join-Path $previewRoot 'drone-profile-window.png')
$dronePreviewOpen = Get-Item -LiteralPath (Join-Path $previewRoot 'drone-profile-preview-open.png')
$dronePreviewOpenDpi150 = Get-Item -LiteralPath (Join-Path $previewRoot 'drone-profile-preview-open-dpi-150.png')
$disconnectedFinishedPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'connection-closed-finished-window.png')
$readyPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'ready-window.png')
$settingsPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'application-settings.png')
$settingsScaledPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'application-settings-scale-150.png')
$waitingPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'waiting-window.png')
$waitingDpiCases = @(
    @{ File = $waitingPreview; Percent = 100; Dpi = 96.0 },
    @{ File = Get-Item -LiteralPath (Join-Path $previewRoot 'waiting-window-dpi-125.png'); Percent = 125; Dpi = 120.0 },
    @{ File = Get-Item -LiteralPath (Join-Path $previewRoot 'waiting-window-dpi-150.png'); Percent = 150; Dpi = 144.0 },
    @{ File = Get-Item -LiteralPath (Join-Path $previewRoot 'waiting-window-dpi-175.png'); Percent = 175; Dpi = 168.0 },
    @{ File = Get-Item -LiteralPath (Join-Path $previewRoot 'waiting-window-dpi-200.png'); Percent = 200; Dpi = 192.0 },
    @{ File = Get-Item -LiteralPath (Join-Path $previewRoot 'waiting-window-dpi-250.png'); Percent = 250; Dpi = 240.0 },
    @{ File = Get-Item -LiteralPath (Join-Path $previewRoot 'waiting-window-dpi-300.png'); Percent = 300; Dpi = 288.0 },
    @{ File = Get-Item -LiteralPath (Join-Path $previewRoot 'waiting-window-dpi-400.png'); Percent = 400; Dpi = 384.0 }
)
$waitingDesignPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'waiting-design-surface.png')
$waitingDesignDpiCases = @(
    @{ File = $waitingDesignPreview; Percent = 100; Dpi = 96.0 },
    @{ File = Get-Item -LiteralPath (Join-Path $previewRoot 'waiting-design-surface-dpi-125.png'); Percent = 125; Dpi = 120.0 },
    @{ File = Get-Item -LiteralPath (Join-Path $previewRoot 'waiting-design-surface-dpi-150.png'); Percent = 150; Dpi = 144.0 },
    @{ File = Get-Item -LiteralPath (Join-Path $previewRoot 'waiting-design-surface-dpi-175.png'); Percent = 175; Dpi = 168.0 },
    @{ File = Get-Item -LiteralPath (Join-Path $previewRoot 'waiting-design-surface-dpi-200.png'); Percent = 200; Dpi = 192.0 },
    @{ File = Get-Item -LiteralPath (Join-Path $previewRoot 'waiting-design-surface-dpi-250.png'); Percent = 250; Dpi = 240.0 },
    @{ File = Get-Item -LiteralPath (Join-Path $previewRoot 'waiting-design-surface-dpi-300.png'); Percent = 300; Dpi = 288.0 },
    @{ File = Get-Item -LiteralPath (Join-Path $previewRoot 'waiting-design-surface-dpi-400.png'); Percent = 400; Dpi = 384.0 }
)
$gameRunningPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'game-running-window.png')
$numericMaximumPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'numeric-maximum-window.png')
$overlayPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'overlay.png')
$overlayHudPreviews = @(
    'overlay-hud-running.png',
    'overlay-hud-countdown.png',
    'overlay-hud-avatars-only.png',
    'overlay-hud-gap-previous.png',
    'overlay-hud-victory.png',
    'overlay-hud-victory-ready.png',
    'overlay-hud-victory-progress.png',
    'overlay-hud-victory-rain.png',
    'overlay-hud-victory-ambient.png',
    'overlay-hud-defeat.png',
    'overlay-hud-draw.png',
    'overlay-hud-edit-top-left.png',
    'overlay-hud-edit-bottom-right.png'
) | ForEach-Object { Get-Item -LiteralPath (Join-Path $previewRoot $_) }
$telemetrySetupPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'telemetry-setup.png')
$telemetrySettingsPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'telemetry-settings.png')
$applicationUpdatesPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'application-settings-updates.png')
$applicationUpdateResultPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'application-update-completed.png')
$applicationUpdateRelaunchFailedPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'application-update-relaunch-failed.png')
$applicationUpdateFailedPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'application-update-failed.png')
$settingsUpdateNotificationPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'settings-update-notification-dpi-150.png')
$settingsUpdateMenuPreview = Get-Item -LiteralPath (Join-Path $previewRoot 'settings-update-available-menu-dpi-150.png')
if (@(Get-ChildItem -LiteralPath $previewRoot -Filter '*.png' -File).Count -ne 104) {
    throw 'The separate test-only harness must produce exactly 104 deterministic UI previews.'
}
if ($mainPreview.Length -lt 20000 -or $mainDpi150Preview.Length -lt 40000 -or $mainUpdateAvailableDpi150Preview.Length -lt 40000 -or $joinDpi150Preview.Length -lt 40000 -or $joinInvalidFocusedPreview.Length -lt 20000 -or $createAfterInvalidJoinPreview.Length -lt 20000 -or $connectionFailedPreview.Length -lt 20000 -or $invalidDroneProfilePreview.Length -lt 20000 -or $numericDroneProfilePreview.Length -lt 20000 -or $droneProfilePreview.Length -lt 20000 -or $dronePreviewOpen.Length -lt 5000 -or $dronePreviewOpenDpi150.Length -lt 7000 -or $disconnectedFinishedPreview.Length -lt 20000 -or $waitingPreview.Length -lt 20000 -or @($waitingDpiCases | Where-Object { $_.File.Length -lt 20000 }).Count -ne 0 -or @($waitingDesignDpiCases | Where-Object { $_.File.Length -lt 20000 }).Count -ne 0 -or $gameRunningPreview.Length -lt 20000 -or $numericMaximumPreview.Length -lt 20000 -or $overlayPreview.Length -lt 10000 -or @($overlayHudPreviews | Where-Object { $_.Length -lt 10000 }).Count -ne 0 -or
    $telemetrySetupPreview.Length -lt 15000 -or $telemetrySettingsPreview.Length -lt 15000 -or
    $applicationUpdatesPreview.Length -lt 15000 -or $applicationUpdateResultPreview.Length -lt 6000 -or
    $applicationUpdateRelaunchFailedPreview.Length -lt 6000 -or $applicationUpdateFailedPreview.Length -lt 9000 -or
    $settingsUpdateNotificationPreview.Length -lt 500 -or $settingsUpdateMenuPreview.Length -lt 3000) {
    throw 'Portable app produced incomplete visual previews.'
}

function Assert-ScaledPreviewDimensions {
    param(
        [int] $BaseWidth,
        [int] $BaseHeight,
        [int] $ScaledWidth,
        [int] $ScaledHeight,
        [double] $Scale,
        [string] $Label
    )

    if ($BaseWidth -le 0 -or $BaseHeight -le 0 -or
        -not [double]::IsFinite($Scale) -or $Scale -lt 1d) {
        throw "Invalid preview scale assertion for $Label."
    }

    # RenderElement independently rounds the base and scaled physical bitmap
    # dimensions upward. Comparing physical pixels directly therefore permits
    # a legitimate difference approaching one scaled DIP (for example,
    # 671 * 2.5 = 1677.5 while the same fractional layout renders at 1676).
    # Normalize the scaled bitmap back to DIPs before comparing it with the
    # fitted base frame. A real crop remains larger than the one-DIP rounding
    # envelope at every requested DPI.
    $normalizedWidth = $ScaledWidth / $Scale
    $normalizedHeight = $ScaledHeight / $Scale
    if ([Math]::Abs($normalizedWidth - $BaseWidth) -gt 1d -or
        [Math]::Abs($normalizedHeight - $BaseHeight) -gt 1d) {
        $normalizedSize = '{0:F2}x{1:F2}' -f $normalizedWidth, $normalizedHeight
        throw "$Label preview does not preserve the fitted base frame: base=$($BaseWidth)x$($BaseHeight), scaled=$($ScaledWidth)x$($ScaledHeight), normalized=$normalizedSize."
    }
}

# Preserve the exact fractional-frame case observed on the hosted runner while
# proving that the normalized tolerance still rejects a materially cropped
# frame. These checks do not depend on the local desktop's work area.
Assert-ScaledPreviewDimensions 671 688 1676 1720 2.5d '250-percent rounding regression'
$croppedFrameRejected = $false
try {
    Assert-ScaledPreviewDimensions 671 688 1660 1720 2.5d '250-percent crop regression'
}
catch {
    $croppedFrameRejected = $true
}
if (-not $croppedFrameRejected) {
    throw 'Normalized DPI dimension validation accepted a materially cropped frame.'
}

$baseDpiBitmap = [System.Drawing.Bitmap]::new($mainPreview.FullName)
$dpiBitmap = [System.Drawing.Bitmap]::new($mainDpi150Preview.FullName)
try {
    # The waiting matrix below covers cropped viewports. Caption comparisons require the full design.
    if ($baseDpiBitmap.Width -ne 760 -or $baseDpiBitmap.Height -ne 780) {
        throw 'Main window caption reference must include the entire 760 by 780 design.'
    }
    Assert-ScaledPreviewDimensions $baseDpiBitmap.Width $baseDpiBitmap.Height $dpiBitmap.Width $dpiBitmap.Height 1.5d '150-percent'
}
finally {
    $dpiBitmap.Dispose()
    $baseDpiBitmap.Dispose()
}

$settingsBitmap = [System.Drawing.Bitmap]::new($settingsPreview.FullName)
$settingsScaledBitmap = [System.Drawing.Bitmap]::new($settingsScaledPreview.FullName)
try {
    # Interface scaling is capped to the current monitor work area so a larger
    # setting can never make the window inaccessible. On a spacious desktop the
    # 150-percent preview is 1.5 times the base image; on a smaller hosted runner
    # it can remain at the largest fitted size. Validate that adaptive contract
    # instead of requiring dimensions that cannot fit every virtual display.
    $maximumSettingsWidth = [Math]::Ceiling($settingsBitmap.Width * 1.5)
    $maximumSettingsHeight = [Math]::Ceiling($settingsBitmap.Height * 1.5)
    if ($settingsScaledBitmap.Width -lt $settingsBitmap.Width -or
        $settingsScaledBitmap.Height -lt $settingsBitmap.Height -or
        $settingsScaledBitmap.Width -gt $maximumSettingsWidth -or
        $settingsScaledBitmap.Height -gt $maximumSettingsHeight) {
        throw "150-percent Settings preview is outside its adaptive bounds: base=$($settingsBitmap.Width)x$($settingsBitmap.Height), scaled=$($settingsScaledBitmap.Width)x$($settingsScaledBitmap.Height)."
    }

    $settingsWidthScale = $settingsScaledBitmap.Width / $settingsBitmap.Width
    $settingsHeightScale = $settingsScaledBitmap.Height / $settingsBitmap.Height
    if ([Math]::Abs($settingsWidthScale - $settingsHeightScale) -gt 0.01) {
        throw "150-percent Settings preview uses non-uniform scaling: base=$($settingsBitmap.Width)x$($settingsBitmap.Height), scaled=$($settingsScaledBitmap.Width)x$($settingsScaledBitmap.Height)."
    }
}
finally {
    $settingsScaledBitmap.Dispose()
    $settingsBitmap.Dispose()
}

$null = Assert-ReadyPreviewSuccessColor -Path $readyPreview.FullName
$null = Assert-UpdateAvailableVisuals `
    -NotificationPath $settingsUpdateNotificationPreview.FullName `
    -MenuPath $settingsUpdateMenuPreview.FullName
$null = Assert-CompactUpdateCompletionVisual `
    -Path $applicationUpdateResultPreview.FullName `
    -MainWindowPath $mainPreview.FullName
$null = Assert-UpdateResultStateVisual `
    -Path $applicationUpdateRelaunchFailedPreview.FullName `
    -MainWindowPath $mainPreview.FullName `
    -ExpectedWidth 560 -ExpectedHeight 176 -IconKind Information `
    -SemanticRed 8 -SemanticGreen 127 -SemanticBlue 245
$null = Assert-UpdateResultStateVisual `
    -Path $applicationUpdateFailedPreview.FullName `
    -MainWindowPath $mainPreview.FullName `
    -ExpectedWidth 452 -ExpectedHeight 176 -IconKind Failure `
    -SemanticRed 255 -SemanticGreen 100 -SemanticBlue 112
$invalidBitmap = [System.Drawing.Bitmap]::new($joinInvalidFocusedPreview.FullName)
$mainBitmap = [System.Drawing.Bitmap]::new($mainPreview.FullName)
try {
    # Every 100-percent semantic preview keeps its design content unscaled when
    # the hosted work area crops the viewport. Use the shared absolute sampler
    # for all point probes, not only for the Ready region above.
    $invalidPixel = Get-AbsoluteDesignPixel -Bitmap $invalidBitmap -X 400 -Y 205
    $logoBackgroundPixel = Get-AbsoluteDesignPixel -Bitmap $mainBitmap -X 40 -Y 50
    $logoCenterPixel = Get-AbsoluteDesignPixel -Bitmap $mainBitmap -X 62 -Y 51
    if ($invalidPixel.R -ne 42 -or $invalidPixel.G -ne 25 -or $invalidPixel.B -ne 29) {
        throw 'Malformed Join input is no longer red.'
    }
    if ($logoBackgroundPixel.R -ne 17 -or $logoBackgroundPixel.G -ne 18 -or $logoBackgroundPixel.B -ne 20 -or
        $logoCenterPixel.R -ne 255 -or $logoCenterPixel.G -ne 255 -or $logoCenterPixel.B -ne 255) {
        throw 'The original white application mark has regained a colored tile.'
    }
}
finally {
    $invalidBitmap.Dispose()
    $mainBitmap.Dispose()
}

$waitingBaseBitmap = [System.Drawing.Bitmap]::new($waitingPreview.FullName)
try {
    $waitingBaseWidth = $waitingBaseBitmap.Width
    $waitingBaseHeight = $waitingBaseBitmap.Height
}
finally {
    $waitingBaseBitmap.Dispose()
}

foreach ($case in $waitingDpiCases) {
    $dpiScale = $case.Dpi / 96.0
    $bitmap = [System.Drawing.Bitmap]::new($case.File.FullName)
    try {
        # The real ScrollViewer viewport may be cropped by the runner work area,
        # but its normalized visible frame must remain stable across DPI.
        Assert-ScaledPreviewDimensions $waitingBaseWidth $waitingBaseHeight $bitmap.Width $bitmap.Height $dpiScale "$($case.Percent)-percent"
    }
    finally {
        $bitmap.Dispose()
    }
}

$null = Assert-BorderlessDesignMatrix -RenderRoot $previewRoot
$null = Assert-InfectionSeriesVisualMatrix -RenderRoot $previewRoot
$null = Assert-HudEditorVisualMatrix -RenderRoot $previewRoot
Assert-FlightNameAlignment -RenderRoot $previewRoot

$packagedRenders = @(Get-ChildItem -LiteralPath $previewRoot -Filter '*.png' -File | Sort-Object Name)
$localRenders = @(Get-ChildItem -LiteralPath $localPreviewRoot -Filter '*.png' -File | Sort-Object Name)
if ($packagedRenders.Count -ne $localRenders.Count) {
    throw 'Local and extracted packages produced different preview counts.'
}

function Assert-EquivalentPreview {
    param(
        [Parameter(Mandatory)] [string] $PackagedPath,
        [Parameter(Mandatory)] [string] $LocalPath,
        [Parameter(Mandatory)] [string] $Name
    )

    $packagedBitmap = [System.Drawing.Bitmap]::new($PackagedPath)
    $localBitmap = [System.Drawing.Bitmap]::new($LocalPath)
    try {
        if ($packagedBitmap.Width -ne $localBitmap.Width -or
            $packagedBitmap.Height -ne $localBitmap.Height) {
            throw "Local and extracted render dimensions differ: $Name"
        }

        # WPF may rasterize a small number of antialiased glyph or focus-edge
        # pixels differently in two otherwise identical processes on the same
        # hosted Windows runner. The executable hash above proves that both
        # renders came from the exact same application bytes. Keep the visual
        # comparison strict enough to reject a shifted, cropped or restyled UI
        # while tolerating that bounded process-local rasterization noise.
        $materiallyDifferentPixels = 0L
        $absoluteChannelDifference = 0L
        $pixelCount = [long]$packagedBitmap.Width * $packagedBitmap.Height
        for ($y = 0; $y -lt $packagedBitmap.Height; $y++) {
            for ($x = 0; $x -lt $packagedBitmap.Width; $x++) {
                $packagedPixel = $packagedBitmap.GetPixel($x, $y)
                $localPixel = $localBitmap.GetPixel($x, $y)
                $redDifference = [Math]::Abs([int]$packagedPixel.R - [int]$localPixel.R)
                $greenDifference = [Math]::Abs([int]$packagedPixel.G - [int]$localPixel.G)
                $blueDifference = [Math]::Abs([int]$packagedPixel.B - [int]$localPixel.B)
                $absoluteChannelDifference += $redDifference + $greenDifference + $blueDifference
                if ([Math]::Max($redDifference, [Math]::Max($greenDifference, $blueDifference)) -gt 8) {
                    $materiallyDifferentPixels++
                }
            }
        }

        $differentRatio = $materiallyDifferentPixels / [double]$pixelCount
        $meanChannelDifference = $absoluteChannelDifference / [double]($pixelCount * 3L)
        if ($differentRatio -gt 0.005d -or $meanChannelDifference -gt 0.25d) {
            $detail = 'pixels={0:P3}, mean-channel-delta={1:F4}' -f $differentRatio, $meanChannelDifference
            throw "Local and extracted render differ materially: $Name ($detail)"
        }
    }
    finally {
        $localBitmap.Dispose()
        $packagedBitmap.Dispose()
    }
}

# Exercise both sides of the bounded comparison independently of WPF. A
# single antialias-like pixel must be accepted, while a visible 10x10 block in
# the same 100x100 frame must fail closed.
$comparisonProbeA = Join-Path $testRoot 'comparison-probe-a.png'
$comparisonProbeB = Join-Path $testRoot 'comparison-probe-b.png'
$probeA = [System.Drawing.Bitmap]::new(100, 100)
$probeB = [System.Drawing.Bitmap]::new(100, 100)
try {
    $probeGraphicsA = [System.Drawing.Graphics]::FromImage($probeA)
    $probeGraphicsB = [System.Drawing.Graphics]::FromImage($probeB)
    try {
        $probeGraphicsA.Clear([System.Drawing.Color]::Black)
        $probeGraphicsB.Clear([System.Drawing.Color]::Black)
    }
    finally {
        $probeGraphicsB.Dispose()
        $probeGraphicsA.Dispose()
    }
    $probeB.SetPixel(0, 0, [System.Drawing.Color]::FromArgb(16, 16, 16))
    $probeA.Save($comparisonProbeA, [System.Drawing.Imaging.ImageFormat]::Png)
    $probeB.Save($comparisonProbeB, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $probeB.Dispose()
    $probeA.Dispose()
}
Assert-EquivalentPreview -PackagedPath $comparisonProbeA -LocalPath $comparisonProbeB -Name 'bounded-noise-probe.png'

$materialProbe = [System.Drawing.Bitmap]::new($comparisonProbeB)
try {
    for ($y = 0; $y -lt 10; $y++) {
        for ($x = 0; $x -lt 10; $x++) {
            $materialProbe.SetPixel($x, $y, [System.Drawing.Color]::White)
        }
    }
    $materialProbe.Save($comparisonProbeB + '.material.png', [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $materialProbe.Dispose()
}
$materialDifferenceRejected = $false
try {
    Assert-EquivalentPreview -PackagedPath $comparisonProbeA -LocalPath ($comparisonProbeB + '.material.png') -Name 'material-difference-probe.png'
}
catch {
    $materialDifferenceRejected = $_.Exception.Message -match 'differ materially'
}
if (-not $materialDifferenceRejected) {
    throw 'The bounded preview comparison accepted a material visual change.'
}

for ($index = 0; $index -lt $packagedRenders.Count; $index++) {
    if ($packagedRenders[$index].Name -ne $localRenders[$index].Name) {
        throw "Local and extracted render names differ at index $index."
    }
    if ((Get-FileHash -LiteralPath $packagedRenders[$index].FullName -Algorithm SHA256).Hash -ne
        (Get-FileHash -LiteralPath $localRenders[$index].FullName -Algorithm SHA256).Hash) {
        Assert-EquivalentPreview `
            -PackagedPath $packagedRenders[$index].FullName `
            -LocalPath $localRenders[$index].FullName `
            -Name $packagedRenders[$index].Name
    }
}

Write-Host "PASS portable app manifest: $($manifest.files.Count) files verified"
Write-Host 'PASS portable app folder view: one explicit System folder and exact Generic Explorer template metadata retained'
Write-Host 'PASS portable app executable: extracted executable SHA-256 is exact and the primary executable contains no test, simulation, preview or layout-inspector marker'
Write-Host 'PASS separate test-only UI harness: 104 WPF renders are pixel-equivalent, including the HUD editor scenes and canvas states, invalid punctuation rejection, numeric drone names, drone cropping, click enlargement, terminal disconnects, Infection settings, rounds, intermissions, final outcomes, player densities and the full 100-400-percent DPI matrix'
Write-Host 'PASS semantic visuals: unboxed white mark, green Ready, red invalid invitation and complete 150-percent Settings frame'
Write-Host 'PASS borderless geometry: Create, invitation actions, Copy, footer Ready and Match settings keep solid fills with zero sampled persistent-outline pixels at every tested DPI'
Write-Host 'PASS portable app telemetry payload: consented setup, repair, update, removal and diagnostics included'
Write-Host 'PASS portable app runtime inventory: GNS/ICE, authenticated-encryption support and real-telemetry support are present; this is not real-game or multiplayer validation'
Write-Host 'LIMITATION Physics 3.0 compatibility is locally validated but still requires a new real two-PC match; this packaging test does not claim it.'
