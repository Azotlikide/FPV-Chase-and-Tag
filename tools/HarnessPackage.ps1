#requires -Version 7.4

function Get-HarnessLayout {
    param([string] $Root, [ValidateSet('private-match-test', 'network-test')] [string] $Harness, [string] $RunId)
    $artifact = Join-Path $Root "artifacts/package/$Harness"
    $dist = Join-Path $Root 'dist'
    if ($RunId) {
        if ($RunId -cnotmatch '\A[a-zA-Z0-9][a-zA-Z0-9_-]{0,39}\z') { throw 'Invalid harness run ID.' }
        $artifact = Join-Path $Root "artifacts/tests/harness-$RunId/$Harness"
        $dist = Join-Path $artifact 'dist'
    }
    foreach ($directory in $artifact, $dist, (Join-Path $artifact 'publish')) {
        for ($parent = [IO.DirectoryInfo]::new($directory); $parent; $parent = $parent.Parent) {
            if ($parent.Exists -and ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw 'Harness output must not traverse links.'
            }
        }
    }
    return @{ Artifact = $artifact; Publish = (Join-Path $artifact 'publish'); Dist = $dist }
}

function Get-HarnessDocuments {
    param([string] $Root)
    $policy = Get-Content -LiteralPath (Join-Path $Root 'docs/legal/release-inventory.json') -Raw | ConvertFrom-Json -AsHashtable
    $documents = @{}
    foreach ($name in 'COPYRIGHT.md', 'LICENSE', 'THIRD_PARTY_NOTICES.md') {
        $documents[$name] = Join-Path $Root $name
    }
    $thirdParty = Join-Path $Root 'third_party'
    $notices = @(Get-ChildItem -LiteralPath (Join-Path $thirdParty 'release') -File -Force)
    $notices += Get-Item -LiteralPath (Join-Path $thirdParty 'UE4SS-LICENSE.txt'), (Join-Path $thirdParty 'GENTLEFACE-LICENSE.txt')
    if ($policy.schemaVersion -ne 1 -or $notices.Count -ne $policy.noticeSha256Lf.Count -or $notices.Count -le 2) {
        throw 'Review the harness notice inventory before packaging.'
    }
    foreach ($notice in $notices) {
        if ($notice.Name -cnotmatch '\A[A-Za-z0-9][A-Za-z0-9._-]*\.txt\z' -or
            ($notice.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $notice.Length -le 0 -or $notice.Length -gt 8MB) {
            throw 'Invalid harness notice file.'
        }
        $text = [IO.File]::ReadAllText($notice.FullName).Replace("`r`n", "`n")
        $digest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($text)))
        if ($digest -cne $policy.noticeSha256Lf[$notice.Name]) { throw 'Harness notice differs from the reviewed text.' }
        $documents.Add($notice.Name, $notice.FullName)
    }
    return $documents
}

function Copy-HarnessDocuments {
    param([string] $Root, [string] $Publish)
    $docs = Join-Path $Publish 'Documentation'
    $null = [IO.Directory]::CreateDirectory($docs)
    foreach ($document in (Get-HarnessDocuments $Root).GetEnumerator()) {
        [IO.File]::Copy($document.Value, (Join-Path $docs $document.Key))
    }
}

function Get-HarnessFiles {
    param([string] $Publish)
    foreach ($item in Get-ChildItem -LiteralPath $Publish -Recurse -Force) {
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $item.Extension -eq '.zip' -or
            $item.Name -in 'UE4SS.dll', 'dwmapi.dll', 'xinput1_3.dll', 'UE4SS-settings.ini', 'Uncrashed-Win64-Shipping.exe') {
            throw 'Links, nested archives, UE4SS and game files are forbidden in harness packages.'
        }
        if (-not $item.PSIsContainer) { $item }
    }
}

function New-HarnessArchive {
    param([string] $Publish, [string] $Zip)
    $temporary = Join-Path (Split-Path -Parent $Zip) ('.harness-' + [guid]::NewGuid().ToString('N') + '.tmp')
    try {
        [IO.Compression.ZipFile]::CreateFromDirectory($Publish, $temporary, [IO.Compression.CompressionLevel]::Optimal, $false)
        [IO.File]::Move($temporary, $Zip, $true)
    }
    finally {
        if ([IO.File]::Exists($temporary)) { [IO.File]::Delete($temporary) }
    }
}

function Expand-VerifiedHarness {
    param([string] $Root, [string] $Publish, [string] $Zip, [string] $Destination)
    # Trust the local publish tree, never the archive's own file list or executable.
    $expected = [Collections.Generic.Dictionary[string,IO.FileInfo]]::new([StringComparer]::Ordinal)
    foreach ($file in Get-HarnessFiles $Publish) {
        $expected.Add([IO.Path]::GetRelativePath($Publish, $file.FullName).Replace('\', '/'), $file)
    }
    if ($expected.Count -gt 1024 -or (Get-Item -LiteralPath $Zip).Length -gt 384MB) {
        throw 'Excessive harness archive size or file count.'
    }
    $archive = [IO.Compression.ZipFile]::OpenRead($Zip)
    try {
        if ($archive.Entries.Count -ne $expected.Count) { throw 'Unexpected harness archive count.' }
        $total = 0L
        foreach ($entry in $archive.Entries) {
            $file = $null
            $total += $entry.Length
            if (-not $expected.Remove($entry.FullName, [ref] $file) -or $entry.Length -ne $file.Length -or
                $entry.Length -gt 128MB -or $total -gt 768MB) {
                throw 'Unexpected, repeated or oversized harness entry.'
            }
            $stream = $entry.Open()
            try {
                $bytes = [byte[]]::new($entry.Length)
                $stream.ReadExactly($bytes, 0, $bytes.Length)
                if ($stream.ReadByte() -ne -1 -or
                    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)) -cne (Get-FileHash -LiteralPath $file.FullName).Hash) {
                    throw 'Harness ZIP bytes differ from the local publish tree.'
                }
            }
            finally { $stream.Dispose() }
            $target = Join-Path $Destination ([IO.Path]::GetRelativePath($Publish, $file.FullName))
            $null = [IO.Directory]::CreateDirectory((Split-Path -Parent $target))
            $output = [IO.File]::Open($target, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
            try { $output.Write($bytes, 0, $bytes.Length) }
            finally { $output.Dispose() }
        }
    }
    finally { $archive.Dispose() }

    $documents = Get-HarnessDocuments $Root
    foreach ($document in $documents.GetEnumerator()) {
        $copy = Join-Path $Destination ('Documentation/' + $document.Key)
        if (-not [IO.File]::Exists($copy) -or (Get-FileHash -LiteralPath $copy).Hash -cne (Get-FileHash -LiteralPath $document.Value).Hash) {
            throw 'Harness license or notice bytes differ from source.'
        }
    }
    $manifest = Get-Content -LiteralPath (Join-Path $Destination 'MANIFEST.json') -Raw | ConvertFrom-Json -Depth 8
    $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($file in Get-HarnessFiles $Destination) {
        $name = [IO.Path]::GetRelativePath($Destination, $file.FullName).Replace('\', '/')
        if ($name -cne 'MANIFEST.json') { $null = $names.Add($name) }
    }
    foreach ($item in $manifest.files) {
        if (-not $names.Remove($item.name)) { throw 'Unexpected or duplicate harness manifest path.' }
        $file = Get-Item -LiteralPath (Join-Path $Destination $item.name)
        if ($file.Length -ne $item.bytes -or (Get-FileHash -LiteralPath $file.FullName).Hash -ne $item.sha256) {
            throw 'Harness file differs from its manifest.'
        }
    }
    if ($names.Count -ne 0) { throw 'Harness manifest omitted a file.' }
    Write-Host "PASS $($manifest.files.Count) manifest entries and $($documents.Count) legal documents."
    return $manifest
}

function Assert-HarnessNativeRuntime {
    param([string] $Directory)
    $expected = @{
        'FPVCT.GnsNativeIce' = 'true'
        'FPVCT.GnsSha256' = (Get-FileHash -LiteralPath (Join-Path $Directory 'GameNetworkingSockets.dll')).Hash
        'FPVCT.AbseilSha256' = (Get-FileHash -LiteralPath (Join-Path $Directory 'abseil_dll.dll')).Hash
        'FPVCT.CryptoSha256' = (Get-FileHash -LiteralPath (Join-Path $Directory 'libcrypto-3-x64.dll')).Hash
        'FPVCT.ProtobufSha256' = (Get-FileHash -LiteralPath (Join-Path $Directory 'libprotobuf.dll')).Hash
    }
    $file = Join-Path $Directory 'FPVChaseAndTag.Networking.dll'
    $pe = [Reflection.PortableExecutable.PEReader]::new([IO.File]::OpenRead($file))
    try {
        $reader = [Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
        foreach ($handle in $reader.GetAssemblyDefinition().GetCustomAttributes()) {
            $attribute = $reader.GetCustomAttribute($handle)
            if ($attribute.Constructor.Kind -ne 'MemberReference') { continue }
            $member = $reader.GetMemberReference([Reflection.Metadata.MemberReferenceHandle] $attribute.Constructor)
            if ($member.Parent.Kind -ne 'TypeReference') { continue }
            $type = $reader.GetTypeReference([Reflection.Metadata.TypeReferenceHandle] $member.Parent)
            if ($reader.GetString($type.Name) -cne 'AssemblyMetadataAttribute') { continue }
            $blob = $reader.GetBlobReader($attribute.Value)
            if ($blob.ReadUInt16() -ne 1) { throw 'Invalid harness assembly metadata.' }
            $key = $blob.ReadSerializedString()
            if ($key -notlike 'FPVCT.*') { continue }
            if ($expected[$key] -cne $blob.ReadSerializedString()) {
                throw 'The compiled harness configuration differs from its packaged ICE runtime.'
            }
            $expected.Remove($key)
        }
    }
    finally { $pe.Dispose() }
    if ($expected.Count -ne 0) { throw 'Missing ICE runtime metadata in the networking assembly.' }
}
