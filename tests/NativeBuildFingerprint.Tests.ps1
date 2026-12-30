[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$networkingProject = Get-Content -LiteralPath (Join-Path $root 'src\FPVChaseAndTag.Networking\FPVChaseAndTag.Networking.csproj') -Raw
$nativeGate = Get-Content -LiteralPath (Join-Path $root 'src\FPVChaseAndTag.Networking\Transport\NativeLibraryGate.cs') -Raw
$directTransports = @(
    Get-Content -LiteralPath (Join-Path $root 'src\FPVChaseAndTag.Networking\Transport\GnsDirectHost.cs') -Raw
    Get-Content -LiteralPath (Join-Path $root 'src\FPVChaseAndTag.Networking\Transport\GnsDirectClient.cs') -Raw
) -join [Environment]::NewLine
$aggregate = Get-Content -LiteralPath (Join-Path $root 'tools\test.ps1') -Raw
$buildTool = Get-Content -LiteralPath (Join-Path $root 'tools\build.ps1') -Raw
$runtimeFixture = Get-Content -LiteralPath (Join-Path $root 'tests\NetworkingDemoRuntime.ps1') -Raw
$demoSource = Get-Content -LiteralPath (Join-Path $root 'src\FPVChaseAndTag.NetworkingDemo\Program.cs') -Raw

foreach ($required in @(
    '<AssemblyMetadata Include="FPVCT.GnsSha256" Value="$(FPVCTGnsSha256)" />',
    '<AssemblyMetadata Include="FPVCT.AbseilSha256" Value="$(FPVCTAbseilSha256)" />',
    '<AssemblyMetadata Include="FPVCT.CryptoSha256" Value="$(FPVCTCryptoSha256)" />',
    '<AssemblyMetadata Include="FPVCT.ProtobufSha256" Value="$(FPVCTProtobufSha256)" />',
    'ValidateGnsSha256',
    '^[A-Fa-f0-9]{64}$'
)) {
    if (-not $networkingProject.Contains($required, [StringComparison]::Ordinal)) {
        throw "Networking project is missing native fingerprint metadata or validation: $required"
    }
}

foreach ($required in @(
    'GetCustomAttributes<AssemblyMetadataAttribute>()',
    '"FPVCT.GnsSha256"',
    'PinnedIceSha256 = ReadPinnedIceSha256()',
    'PinnedDependencySha256',
    'CryptographicOperations.FixedTimeEquals(actual, expected)',
    'FileAttributes.ReparsePoint'
)) {
    if (-not $nativeGate.Contains($required, [StringComparison]::Ordinal)) {
        throw "Native resolver is not paired to the compiled fingerprint: $required"
    }
}

$directReliableFlushes = [regex]::Matches(
    $directTransports,
    [regex]::Escape('_sockets.FlushMessagesOnConnection(_connection)')).Count
if ($directReliableFlushes -ne 2) {
    throw "Direct host/client reliable sends must each flush exactly once; found $directReliableFlushes flush calls."
}

foreach ($required in @(
    'new GoodbyeMessage("demo-complete")',
    'metrics.SentUnacknowledgedReliableBytes == 0',
    'case GoodbyeMessage goodbye when awaitingCompletion && goodbye.Reason == "demo-complete"'
)) {
    if (-not $demoSource.Contains($required, [StringComparison]::Ordinal)) {
        throw "Native process completion proof is missing: $required"
    }
}

foreach ($required in @(
    'WriteInvitationAtomically(path, bytes)',
    'WriteInvitationAtomically(path, invitation)',
    'FileMode.CreateNew',
    'options: FileOptions.WriteThrough',
    'stream.Flush(flushToDisk: true)',
    'File.Move(temporaryPath, fullPath, overwrite: false)',
    'File.Delete(temporaryPath)',
    'CryptographicOperations.ZeroMemory(bytes)'
)) {
    if (-not $demoSource.Contains($required, [StringComparison]::Ordinal)) {
        throw "Native invitation publication is missing its atomic-write marker: $required"
    }
}
if ($demoSource.Contains('File.WriteAllText(fullPath, invitation', [StringComparison]::Ordinal)) {
    throw 'Native invitation publication must not expose a partially written destination file.'
}
$invitationFlushIndex = $demoSource.IndexOf('stream.Flush(flushToDisk: true)', [StringComparison]::Ordinal)
$invitationMoveIndex = $demoSource.IndexOf('File.Move(temporaryPath, fullPath, overwrite: false)', [StringComparison]::Ordinal)
if ($invitationFlushIndex -lt 0 -or $invitationMoveIndex -le $invitationFlushIndex) {
    throw 'Native invitation publication must flush the temporary file before its same-directory move.'
}

foreach ($required in @(
    "GnsSha256      = 'GameNetworkingSockets.dll'",
    "AbseilSha256   = 'abseil_dll.dll'",
    "CryptoSha256   = 'libcrypto-3-x64.dll'",
    "ProtobufSha256 = 'libprotobuf.dll'",
    'Remove-Item -LiteralPath "Env:$nativeHashEnvironmentVariable" -ErrorAction SilentlyContinue',
    '$nativeProcessHashes[$nativeProcessFile.Key] = $nativeProcessSha256.ToUpperInvariant()',
    '$env:FPVCT_GNS_SHA256 = $nativeProcessHashes.GnsSha256',
    '$env:FPVCT_ABSEIL_SHA256 = $nativeProcessHashes.AbseilSha256',
    '$env:FPVCT_CRYPTO_SHA256 = $nativeProcessHashes.CryptoSha256',
    '$env:FPVCT_PROTOBUF_SHA256 = $nativeProcessHashes.ProtobufSha256',
    '$buildParameters[$nativeProcessHash.Key] = $nativeProcessHash.Value',
    "@buildParameters"
)) {
    if (-not $aggregate.Contains($required, [StringComparison]::Ordinal)) {
        throw "Aggregate does not propagate its native fixture fingerprint: $required"
    }
}

foreach ($required in @(
    "Name = 'GnsSha256'; Property = 'FPVCTGnsSha256'",
    "Name = 'AbseilSha256'; Property = 'FPVCTAbseilSha256'",
    "Name = 'CryptoSha256'; Property = 'FPVCTCryptoSha256'",
    "Name = 'ProtobufSha256'; Property = 'FPVCTProtobufSha256'",
    '$providedNativeFingerprints.Count -ne 0',
    '$providedNativeFingerprints.Count -ne $nativeFingerprintParameters.Count',
    "must be supplied together",
    "must be an exact 64-character SHA-256 value",
    '-p:$($fingerprint.Property)='
)) {
    if (-not $buildTool.Contains($required, [StringComparison]::Ordinal)) {
        throw "Build tool does not enforce and propagate the complete native fingerprint set: $required"
    }
}

foreach ($required in @(
    '[string] $GnsSha256 = $env:FPVCT_GNS_SHA256',
    '$actualGnsSha256 -ne $GnsSha256'
)) {
    if (-not $runtimeFixture.Contains($required, [StringComparison]::Ordinal)) {
        throw "Native process staging is not paired to the current build: $required"
    }
}

$legacyHash = '9C7E712C295DD125B74329C382656058F5CF82E1F5E3DE55135E10BC5951FACD'
foreach ($relative in @(
    'tools\package-app.ps1',
    'tools\package-network-test.ps1',
    'tools\package-private-match-test.ps1',
    'tests\NetworkingDemoRuntime.ps1',
    'tests\AppPackage.Tests.ps1',
    'tests\NetworkTestPackage.Tests.ps1',
    'tests\PrivateMatchPackage.Tests.ps1'
)) {
    $text = Get-Content -LiteralPath (Join-Path $root $relative) -Raw
    if ($text.Contains($legacyHash, [StringComparison]::Ordinal)) {
        throw "Generated native outputs must not be restricted to the historic compiler hash: $relative"
    }
    if ($relative.StartsWith('tools\package-', [StringComparison]::Ordinal) -and
        (-not $text.Contains('-p:FPVCTGnsSha256=$nativeHash', [StringComparison]::Ordinal) -or
         -not $text.Contains('-p:FPVCTAbseilSha256=', [StringComparison]::Ordinal) -or
         -not $text.Contains('-p:FPVCTCryptoSha256=', [StringComparison]::Ordinal) -or
         -not $text.Contains('-p:FPVCTProtobufSha256=', [StringComparison]::Ordinal) -or
         -not $text.Contains('gameNetworkingSocketsSha256 = $nativeHash', [StringComparison]::Ordinal))) {
        throw "Package script does not compile and record its current native fingerprint: $relative"
    }
}

Write-Host 'PASS native build fingerprint policy: each managed/package build is paired to its generated pinned ICE runtime.'
