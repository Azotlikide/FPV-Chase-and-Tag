#requires -Version 7.4
[CmdletBinding()]
param(
    [string] $AssetRegisterPath,
    [string] $AudioInventoryPath,
    [switch] $VerifySdk,
    [switch] $VerifyPackage
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$app = Join-Path $root 'src/FPVChaseAndTag.App'
$legal = Join-Path $root 'docs/legal'
if (!$AssetRegisterPath) { $AssetRegisterPath = Join-Path $legal 'asset-provenance.md' }
if (!$AudioInventoryPath) { $AudioInventoryPath = Join-Path $legal 'audio-inventory.json' }

function Get-NoticeDigest([string] $Path) {
    # Git can check out .txt files with CRLF. In the ZIP compare the actual bytes.
    $text = [IO.File]::ReadAllText($Path).Replace("`r`n", "`n")
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($text)))
}

function Assert-AssetRegister([string] $Path) {
    # Markdown accepts a table row without leading and trailing pipes.
    $rows = @(Get-Content -LiteralPath $Path | Where-Object { $_.Contains('|') })
    $families = @{}
    foreach ($row in $rows) {
        $columns = $row.Trim().Trim('|').Split('|', [StringSplitOptions]::TrimEntries)
        if ($columns.Count -ne 5) { throw 'Public release asset inventory gate failed. Malformed register row.' }
        if (($columns -join '|') -ceq 'Asset family|Repository path|Evidence|Status|Action' -or
            ($columns -join '|') -match '^(:?-+:?\|){4}:?-+:?$') { continue }
        if ($columns[3] -cnotin @('Cleared', 'Excluded') -or $columns -contains '' -or $families.ContainsKey($columns[0])) {
            throw "Public release asset inventory gate failed. Review the status and evidence for $($columns[0])."
        }
        $families[$columns[0]] = $columns[3]
    }
    foreach ($family in 'Application mark', 'Role-transition audio bank', 'Victory and defeat audio',
                          'Random dice icon', 'Update-result status icons', 'HUD artwork',
                          'Repository presentation SVGs', 'Social preview', 'Documentation screenshots', 'Chase illustrations') {
        if ($families[$family] -cne 'Cleared') { throw "Missing cleared asset register row for $family." }
    }
    foreach ($family in 'Upstream UE4SS archive and binaries', 'Superseded update artwork', 'Superseded drone thumbnail',
                          'Font binaries and local drafts') {
        if ($families[$family] -cne 'Excluded') { throw "Missing asset register exclusion for $family." }
    }
}

function Get-ReviewedAudio([string] $Path) {
    $inventory = Get-Content -Raw -LiteralPath $Path | ConvertFrom-Json -AsHashtable -Depth 8
    $audio = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    if ($inventory.schemaVersion -ne 1 -or $inventory.assets -isnot [array] -or $inventory.assets.Count -eq 0) {
        throw 'Invalid or empty audio inventory.'
    }
    foreach ($entry in $inventory.assets) {
        if ($entry.path -isnot [string] -or $entry.sha256 -isnot [string] -or $entry.sha256 -cnotmatch '^[0-9A-F]{64}\z' -or
            $entry.status -isnot [string] -or $entry.status -cne 'cleared' -or
            $entry.releaseAction -isnot [string] -or $entry.releaseAction -cne 'retain' -or
            $entry.path -cnotmatch '^src/FPVChaseAndTag\.App/(Assets/Audio/(?:Results/)?[A-Za-z0-9_-]+\.wav)\z' -or
            !$audio.TryAdd($Matches[1], $entry.sha256)) {
            throw 'Audio inventory requires unique, cleared, retained WAV files.'
        }
    }
    return $audio
}

function Assert-WindowsTerms([xml] $Project, [string] $Digest) {
    $terms = $Project.SelectNodes('//EmbeddedResource')
    if ($terms.Count -ne 1 -or
        $terms[0].GetAttribute('Include') -cne '../../packaging/app/WINDOWS-COMPONENTS.txt' -or
        $terms[0].GetAttribute('LogicalName') -cne 'WindowsComponentTerms.txt' -or
        (Get-NoticeDigest (Join-Path $root 'packaging/app/WINDOWS-COMPONENTS.txt')) -cne $Digest) {
        throw 'Review the embedded Windows terms and any new embedded resource.'
    }
}

function Assert-AssetInventory($Visuals, $Audio) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $app 'Assets') -Recurse -File -Force)
    $count = 0
    foreach ($file in $files) {
        $relative = [IO.Path]::GetRelativePath($app, $file.FullName).Replace('\', '/')
        if ($relative -ceq 'Assets/Audio/README.txt') { continue }
        $hash = if ($Audio.ContainsKey($relative)) { $Audio[$relative] } else { $Visuals[$relative] }
        if (!$hash -or $hash -cne (Get-FileHash -LiteralPath $file.FullName).Hash) {
            throw "Unreviewed or modified application asset. Check $relative."
        }
        $count++
    }
    if ($count -ne $Visuals.Count + $Audio.Count) { throw 'The media inventory contains missing files.' }

    [xml] $project = Get-Content -Raw -LiteralPath (Join-Path $app 'FPVChaseAndTag.App.csproj')
    Assert-WindowsTerms $project $policy.windowsTermsSha256Lf
    foreach ($item in $project.SelectNodes('//Resource/@Include|//ApplicationIcon/text()')) {
        if (!$Visuals.Contains($item.Value)) { throw 'Review the new embedded resource or application icon.' }
    }
    if ($project.OuterXml -match 'UE4SS[^"<]*\.zip|\.ttf|\.woff2?|\.otf') {
        throw 'An external archive or font entered the application project.'
    }
}

function Get-LegalDocumentMap($Digests) {
    $documents = @{}
    $documents['Documentation/WINDOWS-COMPONENTS.txt'] = (Get-FileHash -LiteralPath (Join-Path $root 'packaging/app/WINDOWS-COMPONENTS.txt')).Hash
    foreach ($name in 'LICENSE', 'COPYRIGHT.md', 'THIRD_PARTY_NOTICES.md') {
        $documents["Documentation/$name"] = (Get-FileHash -LiteralPath (Join-Path $root $name)).Hash
    }
    if ($documents['Documentation/LICENSE'] -cne '3972DC9744F6499F0F9B2DBF76696F2AE7AD8AF9B23DDE66D6AF86C9DFB36986') {
        throw 'The canonical GNU GPL v3 text changed.'
    }
    $thirdParty = Join-Path $root 'third_party'
    $notices = @(Get-ChildItem -LiteralPath (Join-Path $thirdParty 'release') -File -Force)
    $notices += Get-Item -LiteralPath (Join-Path $thirdParty 'UE4SS-LICENSE.txt'), (Join-Path $thirdParty 'GENTLEFACE-LICENSE.txt')
    $index = Get-Content -Raw -LiteralPath (Join-Path $root 'THIRD_PARTY_NOTICES.md')
    if ($notices.Count -ne $Digests.Count) { throw 'The release notice list changed. Review its inventory.' }
    foreach ($notice in $notices) {
        if (!$notice.Length -or $notice.Length -gt 8MB -or ($notice.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $notice.Name -cnotmatch '^[A-Za-z0-9][A-Za-z0-9._-]*\.txt\z' -or !$index.Contains($notice.Name) -or
            $Digests[$notice.Name] -cne (Get-NoticeDigest $notice.FullName)) {
            throw "Missing attribution or changed upstream text for $($notice.Name)."
        }
        $documents.Add("Documentation/$($notice.Name)", (Get-FileHash -LiteralPath $notice.FullName).Hash)
    }
    return $documents
}

function Assert-DependencyInventory($Policy) {
    $lock = Get-Content -LiteralPath (Join-Path $root 'src/FPVChaseAndTag.Networking/packages.lock.json') -Raw |
        ConvertFrom-Json -AsHashtable
    $seen = @{}
    foreach ($target in $lock.dependencies.Values) {
        foreach ($id in $target.Keys) {
            $entry = $target[$id]
            if ($entry.type -eq 'Project') { continue }
            $key = "$id/$($entry.resolved)"
            if (!$Policy.managedPackages.Contains($key) -or $Policy.managedPackages[$key] -cne $entry.contentHash) {
                throw "Review the license and content hash for $key."
            }
            $seen[$key] = $true
        }
    }
    if ($seen.Count -ne $Policy.managedPackages.Count) { throw 'Managed package inventory no longer matches the lock.' }
    $build = Get-Content -LiteralPath (Join-Path $root 'tools/build-gns-ice.ps1') -Raw
    foreach ($pin in $Policy.nativeSources.GetEnumerator()) {
        if (!$build.Contains('$' + $pin.Key + " = '$($pin.Value)'")) { throw "Review changed native source pin $($pin.Key)." }
    }
}

function Assert-ReviewedRuntime($Policy, [string] $Runtime) {
    if ($Runtime -cnotmatch '^10\.0\.\d+\z' -or $Runtime -cne $Policy.reviewedRuntimeVersion) {
        throw 'Unreviewed .NET runtime. Check the runtime, desktop, WPF and Windows Forms notices before packaging.'
    }
}

function Get-ManagedInputMap($Policy, [string] $ObjectRoot) {
    # These are the two actual .deps.json files generated for single-file publication.
    $runtime = $null
    foreach ($project in 'FPVChaseAndTag.App', 'FPVChaseAndTag.Updater') {
        $desktop = $project -ceq 'FPVChaseAndTag.App'
        $assembly = if ($desktop) { 'FPVChaseAndTag' } else { $project }
        $deps = Get-Content -LiteralPath (Join-Path $ObjectRoot "$project/release_win-x64/$assembly.deps.json") -Raw |
            ConvertFrom-Json -AsHashtable
        $packs = @()
        $packages = 0
        foreach ($library in $deps.libraries.GetEnumerator()) {
            $key = $library.Key
            if ($library.Value.type -ceq 'project' -and $key -cmatch '^FPVChaseAndTag(?:\.[A-Za-z]+)?/') { continue }
            if ($library.Value.type -ceq 'runtimepack' -and
                $key -cmatch '^runtimepack\.Microsoft\.(NETCore|WindowsDesktop)\.App\.Runtime\.win-x64/(10\.0\.\d+)\z') {
                $packs += $Matches[1]
                if ($runtime -and $runtime -cne $Matches[2]) { throw 'Runtime pack versions disagree.' }
                $runtime = $Matches[2]
                continue
            }
            if (!$desktop -or $library.Value.type -cne 'package' -or !$Policy.managedPackages.Contains($key) -or
                $library.Value.sha512 -cne "sha512-$($Policy.managedPackages[$key])") {
                throw "Unreviewed published dependency for $project. Check $key."
            }
            $packages++
        }
        $expectedPacks = if ($desktop) { 'NETCore,WindowsDesktop' } else { 'NETCore' }
        if (($packs | Sort-Object) -join ',' -cne $expectedPacks -or ($desktop -and $packages -ne $Policy.managedPackages.Count)) {
            throw "Incomplete dependency evidence for $project."
        }
    }

    Assert-ReviewedRuntime $Policy $runtime
    $assets = Get-Content -LiteralPath (Join-Path $ObjectRoot 'FPVChaseAndTag.App/project.assets.json') -Raw |
        ConvertFrom-Json -AsHashtable
    $sources = @{}
    $folders = @($assets.packageFolders.Keys)
    $required = @{
        "microsoft.netcore.app.runtime.win-x64/$runtime/LICENSE.TXT" = 'DOTNET-RUNTIME-LICENSE.txt'
        "microsoft.netcore.app.runtime.win-x64/$runtime/THIRD-PARTY-NOTICES.TXT" = 'DOTNET-RUNTIME-NOTICES.txt'
        "microsoft.windowsdesktop.app.runtime.win-x64/$runtime/LICENSE" = 'DOTNET-DESKTOP-LICENSE.txt'
    }
    $sodium = @($Policy.managedPackages.Keys | Where-Object { $_ -clike 'libsodium/*' })
    if ($sodium.Count -ne 1) { throw 'Expected a single libsodium package pin.' }
    $required["$($sodium[0])/runtimes/win-x64/native/libsodium.dll"] = $null
    foreach ($name in 'D3DCompiler_47_cor3.dll', 'PenImc_cor3.dll', 'PresentationNative_cor3.dll', 'vcruntime140_cor3.dll', 'wpfgfx_cor3.dll') {
        $required["microsoft.windowsdesktop.app.runtime.win-x64/$runtime/runtimes/win-x64/native/$name"] = $null
    }
    foreach ($relative in $required.Keys) {
        $file = $folders | ForEach-Object { Join-Path $_ $relative } | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } |
            Select-Object -First 1
        if (!$file) { throw "Missing restored package evidence for $relative." }
        $notice = $required[$relative]
        if (!$notice) { $sources[[IO.Path]::GetFileName($file)] = (Get-FileHash -LiteralPath $file).Hash }
        elseif ((Get-NoticeDigest $file) -cne $Policy.noticeSha256Lf[$notice]) {
            throw "The runtime notice changed. Review $relative."
        }
    }
    Write-Information -InformationAction Continue "Verified .NET runtime $runtime and both published dependency graphs."
    return $sources
}

function Get-NativeInputMap($Policy) {
    $gns = Join-Path $root 'artifacts/research/GameNetworkingSockets.Net'
    $installed = Join-Path $gns 'build/build-win-x64/vcpkg_installed/x64-windows-release'
    $sources = @{ 'GameNetworkingSockets.dll' = (Get-FileHash -LiteralPath (Join-Path $gns 'artifacts/native/win-x64/GameNetworkingSockets.dll')).Hash }
    if ((Get-NoticeDigest (Join-Path $gns 'external/GameNetworkingSockets/LICENSE')) -cne $Policy.noticeSha256Lf['GNS-LICENSE.txt']) {
        throw 'Review the native GameNetworkingSockets license.'
    }
    foreach ($port in $Policy.nativePorts.GetEnumerator()) {
        $dir = Join-Path $installed "share/$($port.Key)"
        $spdx = Get-Content -Raw -LiteralPath (Join-Path $dir 'vcpkg.spdx.json') | ConvertFrom-Json -AsHashtable
        $source = @($spdx.packages | Where-Object { $_.name -ceq $port.Key })
        if ($source.Count -ne 1 -or $source[0].versionInfo -cne $port.Value.version -or
            (Get-NoticeDigest (Join-Path $dir 'copyright')) -cne $Policy.noticeSha256Lf[$port.Value.notice]) {
            throw "Review changed vcpkg version or license for $($port.Key)."
        }
        $name = $port.Value.binary
        if ($name) { $sources[$name] = (Get-FileHash -LiteralPath (Join-Path $installed "bin/$name")).Hash }
    }
    return $sources
}

function Assert-ReviewedArchive([string] $Path, $Expected) {
    # Never extract a ZIP or turn an entry name into a filesystem path.
    $prefix = 'FPV Chase & Tag/'
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    if ((Get-Item -LiteralPath $Path).Length -gt 512MB) { throw 'Oversized portable ZIP.' }
    [long] $remaining = 2GB
    $buffer = [byte[]]::new(65536)
    $archive = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        if ($archive.Entries.Count -gt 4097) { throw 'Too many ZIP entries.' }
        foreach ($entry in $archive.Entries) {
            if (!$entry.FullName.StartsWith($prefix, [StringComparison]::Ordinal) -or !$seen.Add($entry.FullName)) {
                throw 'Invalid package root or duplicate ZIP entry.'
            }
            $relative = $entry.FullName.Substring($prefix.Length)
            if (!$relative -and $entry.Length -eq 0) { continue }
            if (!$Expected.ContainsKey($relative)) { throw 'Unreviewed package entry. Exclude nested archives and undeclared files.' }
            if ($entry.Length -le 0 -or $entry.Length -gt $remaining) {
                throw "Invalid package entry size for $relative."
            }
            $remaining -= $entry.Length
            $stream = $entry.Open()
            $hash = [Security.Cryptography.IncrementalHash]::CreateHash([Security.Cryptography.HashAlgorithmName]::SHA256)
            try {
                [long] $left = $entry.Length
                while (($read = $stream.Read($buffer, 0, $buffer.Length)) -gt 0) {
                    $left -= $read
                    if ($left -lt 0) { throw "Excess data in $relative." }
                    $hash.AppendData($buffer, 0, $read)
                }
                if ($left -ne 0) { throw "Incomplete data in $relative." }
                $digest = [Convert]::ToHexString($hash.GetHashAndReset())
            }
            finally {
                $hash.Dispose()
                $stream.Dispose()
            }
            if ($digest -cne $Expected[$relative]) { throw "Packaged bytes do not match the reviewed input for $relative." }
        }
        if ($seen.Count -ne $Expected.Count + 1) { throw 'Missing reviewed package files or explicit root directory.' }
    }
    finally { $archive.Dispose() }
}

function Assert-ReleasePackage($Policy, $Documents, $Audio) {
    [xml] $props = Get-Content -Raw -LiteralPath (Join-Path $root 'build/Version.props')
    $version = $props.Project.PropertyGroup.FPVCTApplicationVersion
    if ($version -cnotmatch '^\d+\.\d+\.\d+(?:-[A-Za-z0-9.-]+)?\z') { throw 'Invalid package version.' }
    $buildRoot = Join-Path $root "artifacts/package/app-$version"
    $publish = Join-Path $buildRoot 'publish'
    $zip = Join-Path $root "dist/FPVChaseAndTag-$version-win-x64.zip"
    $expected = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    $managed = Get-ManagedInputMap $Policy (Join-Path $buildRoot 'sdk-artifacts/obj')
    $native = Get-NativeInputMap $Policy
    foreach ($group in $Documents, $Audio, $managed, $native) {
        foreach ($pair in $group.GetEnumerator()) { $expected.Add($pair.Key, $pair.Value) }
    }
    $files = @(
        'FPVChaseAndTag.exe', 'FPVChaseAndTag.Updater.exe', 'MANIFEST.json', 'desktop.ini',
        'Documentation/README-EN.txt', 'START-HERE.txt',
        'InstallerPayload/tools/install-telemetry-mod.ps1', 'InstallerPayload/tools/uninstall-telemetry-mod.ps1',
        'InstallerPayload/mods/FPVChaseAndTagTelemetry/scripts/main.lua'
    )
    if (Test-Path -LiteralPath (Join-Path $publish 'PublicServices.json') -PathType Leaf) { $files += 'PublicServices.json' }
    foreach ($name in $files) { $expected.Add($name, (Get-FileHash -LiteralPath (Join-Path $publish $name)).Hash) }
    Assert-ReviewedArchive $zip $expected
    $manifest = Get-Content -Raw -LiteralPath (Join-Path $publish 'MANIFEST.json') | ConvertFrom-Json -AsHashtable
    if ($manifest.projectLicense -cne 'GPL-3.0-only' -or $manifest.ue4ssArchiveIncluded -isnot [bool] -or $manifest.ue4ssArchiveIncluded) {
        throw 'Incorrect package license or UE4SS redistribution declaration.'
    }
    Write-Information -InformationAction Continue "Verified $($expected.Count) ZIP files against the reviewed sources and publish outputs."
}

Assert-AssetRegister $AssetRegisterPath
$audioFiles = Get-ReviewedAudio $AudioInventoryPath
$policy = Get-Content -LiteralPath (Join-Path $legal 'release-inventory.json') -Raw | ConvertFrom-Json -AsHashtable -Depth 8
if ($policy.schemaVersion -ne 1) { throw 'Unknown release license inventory format.' }
Assert-AssetInventory $policy.visuals $audioFiles
Assert-DependencyInventory $policy
$documents = Get-LegalDocumentMap $policy.noticeSha256Lf
if ($VerifySdk) {
    $output = @(& dotnet msbuild (Join-Path $app 'FPVChaseAndTag.App.csproj') -nologo -getProperty:BundledNETCoreAppPackageVersion)
    if ($LASTEXITCODE -ne 0 -or $output.Count -eq 0) { throw 'Could not resolve the selected SDK runtime.' }
    $runtime = $output[-1].Trim()
    Assert-ReviewedRuntime $policy $runtime
    Write-Information -InformationAction Continue "Verified SDK runtime against the notice review for .NET $runtime."
}
if ($VerifyPackage) { Assert-ReleasePackage $policy $documents $audioFiles }
Write-Information -InformationAction Continue "PASS license inventory for $($audioFiles.Count) WAVs, $($policy.visuals.Count) visual assets and $($documents.Count) legal documents."
$global:LASTEXITCODE = 0
