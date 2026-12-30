[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$fetcher = Get-Content -LiteralPath (Join-Path $projectRoot 'tools\fetch-package-dependencies.ps1') -Raw
$nativeBuilder = Get-Content -LiteralPath (Join-Path $projectRoot 'tools\build-gns-ice.ps1') -Raw
$packageBuilder = Get-Content -LiteralPath (Join-Path $projectRoot 'tools\package-app.ps1') -Raw
$appProject = Get-Content -LiteralPath (Join-Path $projectRoot 'src\FPVChaseAndTag.App\FPVChaseAndTag.App.csproj') -Raw
$publicServiceConfiguration = Get-Content -LiteralPath (Join-Path $projectRoot 'src\FPVChaseAndTag.App\Services\PublicServiceConfiguration.cs') -Raw
$releaseWorkflow = Get-Content -LiteralPath (Join-Path $projectRoot '.github\workflows\release-draft.yml') -Raw

foreach ($fragment in @(
    'https://github.com/UE4SS-RE/RE-UE4SS/releases/download/v3.0.1/UE4SS_v3.0.1.zip',
    '4B47D4BCEDDD2F561A4E395BFA00924CCFC945AF576A2D0C613E6537846C57EC',
    '[long] $expectedBytes = 5523402',
    '[Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(90))',
    '[IO.FileMode]::CreateNew',
    '[IO.FileAttributes]::ReparsePoint',
    'HttpCompletionOption]::ResponseHeadersRead',
    "'objects.githubusercontent.com'",
    "'release-assets.githubusercontent.com'",
    "`$destination + '.partial-'",
    '[IO.File]::Move($temporary, $destination)'
)) {
    if (-not $fetcher.Contains($fragment, [StringComparison]::Ordinal)) {
        throw 'Package-dependency fetcher is missing required bounded or pinned behavior.'
    }
}

. (Join-Path $projectRoot 'tools/fetch-package-dependencies.ps1')

class FixtureTransport : Net.Http.HttpMessageHandler {
    [Collections.Generic.Queue[Net.Http.HttpResponseMessage]] $Replies = [Collections.Generic.Queue[Net.Http.HttpResponseMessage]]::new()
    [Collections.Generic.List[Uri]] $Requests = [Collections.Generic.List[Uri]]::new()

    [Threading.Tasks.Task[Net.Http.HttpResponseMessage]] SendAsync(
        [Net.Http.HttpRequestMessage] $Request, [Threading.CancellationToken] $Token) {
        $this.Requests.Add($Request.RequestUri)
        if (-not $Token.CanBeCanceled -or $this.Replies.Count -eq 0) { throw 'Unexpected fixture request.' }
        return [Threading.Tasks.Task]::FromResult($this.Replies.Dequeue())
    }
}

class InterruptedFixtureStream : IO.MemoryStream {
    [bool] $HadDeadline
    [Threading.Tasks.Task[int]] ReadAsync(
        [byte[]] $Buffer, [int] $Offset, [int] $Count, [Threading.CancellationToken] $Token) {
        $this.HadDeadline = $Token.CanBeCanceled
        throw [OperationCanceledException]::new()
    }
}

function New-FixtureReply {
    param([int] $Status = 200, [string] $Location)
    $reply = [Net.Http.HttpResponseMessage]::new([Net.HttpStatusCode]$Status)
    if ($Location) { $reply.Headers.Location = [Uri]::new($Location, [UriKind]::RelativeOrAbsolute) }
    return $reply
}

function Assert-FixtureRefused {
    param([string] $Scenario, [Net.Http.HttpResponseMessage[]] $Replies = @(), [switch] $Existing)
    $mock = [FixtureTransport]::new()
    foreach ($reply in $Replies) { $mock.Replies.Enqueue($reply) }
    $failure = $null
    try { $null = Invoke-Ue4ssFixtureFetch $fixtureRoot $mock }
    catch { $failure = $_.Exception.Message }

    if ($failure -cne 'UE4SS fixture retrieval or verification failed.' -or
        $mock.Requests.Count -ne $Replies.Count -or $mock.Replies.Count -ne 0 -or
        ($Replies.Count -gt 0 -and $mock.Requests[0].AbsoluteUri -cne $pinnedOrigin) -or
        [IO.File]::Exists($localArchive) -ne $Existing.IsPresent -or
        @(Get-ChildItem -LiteralPath $fixtureCache -Filter '*.partial-*').Count -ne 0) {
        throw "Fixture refusal failed for $Scenario."
    }
}

$pinHandler = New-Ue4ssFixtureHandler
try {
    if ($pinHandler.AllowAutoRedirect -or $pinHandler.UseCookies -or $null -ne $pinHandler.Credentials -or
        $pinHandler.AutomaticDecompression -ne [Net.DecompressionMethods]::None -or
        $pinHandler.ConnectTimeout.TotalSeconds -ne 15 -or $pinHandler.MaxResponseHeadersLength -ne 32) {
        throw 'The pinned fixture handler must restrict network behavior before any request.'
    }
}
finally { $pinHandler.Dispose() }

$fixtureRoot = Join-Path $projectRoot ('artifacts/fixture-fetch-' + [Guid]::NewGuid().ToString('N'))
$fixtureCache = Join-Path $fixtureRoot 'artifacts/downloads'
$localArchive = Join-Path $fixtureCache 'UE4SS_v3.0.1.zip'
$pinnedOrigin = 'https://github.com/UE4SS-RE/RE-UE4SS/releases/download/v3.0.1/UE4SS_v3.0.1.zip'
$approvedLocation = 'https://release-assets.githubusercontent.com/asset?signature=fixture'
try {
    foreach ($target in @(
        '', '/relative', 'http://objects.githubusercontent.com/archive',
        'https://objects.githubusercontent.com:8443/archive', 'https://objects.githubusercontent.com/a#section',
        'https://name@objects.githubusercontent.com/archive', 'https://github.com/archive',
        'https://objects.githubusercontent.com.example.test/archive'
    )) {
        Assert-FixtureRefused 'redirect destination' (New-FixtureReply 302 $target)
    }
    foreach ($status in 204, 206, 301, 303, 308, 404) {
        Assert-FixtureRefused "status $status" (New-FixtureReply $status $approvedLocation)
    }
    Assert-FixtureRefused 'second redirect' @(
        (New-FixtureReply 307 'https://objects.githubusercontent.com/asset')
        (New-FixtureReply 302 $approvedLocation)
    )

    foreach ($length in 5523401, 5523402, 5523403) {
        $rejectedBody = [InterruptedFixtureStream]::new()
        $reply = New-FixtureReply
        $reply.Content = [Net.Http.StreamContent]::new($rejectedBody)
        $reply.Content.Headers.ContentLength = $length
        if ($length -eq 5523402) { $reply.Content.Headers.ContentEncoding.Add('gzip') }
        Assert-FixtureRefused 'content encoding or declared length' $reply
        if ($rejectedBody.HadDeadline) { throw 'An invalid response body was read.' }
    }

    $interrupted = [InterruptedFixtureStream]::new()
    $reply = New-FixtureReply
    $reply.Content = [Net.Http.StreamContent]::new($interrupted)
    $reply.Content.Headers.ContentLength = $null
    Assert-FixtureRefused 'interrupted stream' $reply
    if (-not $interrupted.HadDeadline) { throw 'The body read needs the operation deadline.' }

    foreach ($length in 0, 5523401, 5523402, 5523403) {
        $reply = New-FixtureReply
        $reply.Content = [Net.Http.ByteArrayContent]::new([byte[]]::new($length))
        $reply.Content.Headers.ContentLength = $null
        Assert-FixtureRefused "stream length or digest $length" $reply
    }
    foreach ($length in 0, 5523402) {
        [IO.File]::WriteAllBytes($localArchive, [byte[]]::new($length))
        Assert-FixtureRefused 'invalid local cache' -Existing
        if ((Get-Item -LiteralPath $localArchive).Length -ne $length) { throw 'The existing fixture changed.' }
    }
    [IO.File]::Delete($localArchive)
    Write-Host 'PASS offline UE4SS fixture redirect, body, deadline, digest, cleanup and cache refusal checks.'

    $pinnedFixture = Join-Path $projectRoot 'artifacts/downloads/UE4SS_v3.0.1.zip'
    if ([IO.File]::Exists($pinnedFixture)) {
        Assert-Ue4ssFixture $pinnedFixture 5523402 ([Threading.CancellationToken]::None)
        $extraByte = [byte[]]::new(5523403)
        $stream = [IO.File]::OpenRead($pinnedFixture)
        try { $stream.ReadExactly($extraByte, 0, 5523402) }
        finally { $stream.Dispose() }
        $reply = New-FixtureReply
        $reply.Content = [Net.Http.ByteArrayContent]::new($extraByte)
        $reply.Content.Headers.ContentLength = $null
        Assert-FixtureRefused 'trailing data after pinned bytes' $reply

        $mock = [FixtureTransport]::new()
        $mock.Replies.Enqueue((New-FixtureReply 302 $approvedLocation))
        $reply = New-FixtureReply
        $reply.Content = [Net.Http.StreamContent]::new([IO.File]::OpenRead($pinnedFixture))
        $mock.Replies.Enqueue($reply)
        if ((Invoke-Ue4ssFixtureFetch $fixtureRoot $mock) -ne 'fetched' -or $mock.Requests.Count -ne 2 -or
            $mock.Requests[1].AbsoluteUri -cne $approvedLocation) {
            throw 'The pinned fixture did not promote after one approved redirect.'
        }
        $offline = [FixtureTransport]::new()
        if ((Invoke-Ue4ssFixtureFetch $fixtureRoot $offline) -ne 'cached' -or $offline.Requests.Count -ne 0) {
            throw 'A valid cached fixture must work offline.'
        }
        Write-Host 'PASS pinned local fixture promotion and offline reuse.'
    }
}
finally {
    if ([IO.Directory]::Exists($fixtureRoot)) {
        $resolvedRoot = (Resolve-Path -LiteralPath $fixtureRoot).Path
        if ($resolvedRoot -ne $fixtureRoot -or -not $resolvedRoot.StartsWith(
            (Join-Path $projectRoot 'artifacts/fixture-fetch-'), [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Unexpected fixture test directory.'
        }
        Remove-Item -LiteralPath $resolvedRoot -Recurse -Force
    }
}

foreach ($fragment in @(
    '-p:FPVCTUpdateSignerSha256=',
    'The public-services update signer does not match the trust anchor embedded in the application.',
    "'-t:Rebuild'",
    "'-p:Deterministic=true'",
    "'-p:ContinuousIntegrationBuild=true'"
)) {
    if (-not $packageBuilder.Contains($fragment, [StringComparison]::Ordinal)) {
        throw "Application package builder is missing required trust or reproducibility behavior: $fragment"
    }
}
if ($packageBuilder -match 'UE4SS_v[^\s]+\.zip|\$telemetryArchive(Source|Destination)' -or
    $appProject -match 'UE4SS_v[^\s]+\.zip' -or
    -not $packageBuilder.Contains('ue4ssArchiveIncluded = $false') -or
    -not $packageBuilder.Contains("if (`$_.Extension -eq '.zip'") -or
    -not $packageBuilder.Contains('UE4SS-LICENSE.txt') -or
    -not $packageBuilder.Contains('A nested archive or UE4SS runtime entered the portable package.')) {
    throw 'Keep the pinned UE4SS fetch outside the product package and retain the upstream license.'
}
if (([regex]::Matches($packageBuilder, '--artifacts-path')).Count -ne 4) {
    throw 'Application and dedicated-updater restore and publish must all use the isolated SDK artifacts path.'
}
if (-not $appProject.Contains('AssemblyMetadata Include="FPVCTUpdateSignerSha256"', [StringComparison]::Ordinal) -or
    -not $publicServiceConfiguration.Contains('GetCustomAttributes<AssemblyMetadataAttribute>()', [StringComparison]::Ordinal)) {
    throw 'The update signer trust anchor must be compiled into the application assembly rather than read from user-writable configuration.'
}

foreach ($fragment in @(
    '[string] $VcpkgCommit = $env:FPVCT_VCPKG_COMMIT',
    "-notmatch '^[A-Fa-f0-9]{40}$'",
    'No moving vcpkg branch is accepted.',
    'git -C $VcpkgRoot checkout --detach $VcpkgCommit',
    'https://github\.com/microsoft/vcpkg',
    'VCPKG_HOST_TRIPLET=$targetTriplet',
    'Find-DumpbinInVisualStudioInstallation',
    'vswhere.exe',
    'Microsoft.VisualStudio.Component.VC.Tools.x86.x64',
    'bin\Hostx64\x64\dumpbin.exe',
    '(Join-Path $env:ProgramFiles ''Microsoft Visual Studio'')',
    '(Join-Path ${env:ProgramFiles(x86)} ''Microsoft Visual Studio'')'
)) {
    if (-not $nativeBuilder.Contains($fragment, [StringComparison]::Ordinal)) {
        throw "Native dependency builder is missing required vcpkg pinning behavior: $fragment"
    }
}

foreach ($fragment in @(
    'persist-credentials: false',
    'fetch-depth: 0',
    'PUBLIC_RELEASE_ASSETS_APPROVED',
    'PINNED_VCPKG_COMMIT',
    'The requested tag does not exactly match build/Version.props.',
    '^v(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})$',
    'TAG_VERSION=${RELEASE_TAG#v}',
    'Version 1.0.0 and later require a public repository',
    "TAG_COMMIT=`$(git rev-parse --verify 'HEAD^{commit}')",
    'release-sha: ${{ steps.resolve-release-sha.outputs.release-sha }}',
    'ref: ${{ needs.release-gate.outputs.release-sha }}',
    'EXPECTED_RELEASE_SHA: ${{ needs.release-gate.outputs.release-sha }}',
    'git show-ref --verify --quiet refs/remotes/origin/main',
    'git merge-base --is-ancestor "$TAG_COMMIT" refs/remotes/origin/main',
    'The release tag must point to a commit contained in main.',
    './tools/fetch-package-dependencies.ps1',
    'git config --global core.longpaths true',
    'actions/cache@55cc8345863c7cc4c66a329aec7e433d2d1c52a9',
    '~\AppData\Local\vcpkg\archives',
    './tools/build-gns-ice.ps1 -BootstrapSource -VcpkgCommit',
    'WINDOWS_SIGNING_PFX_BASE64',
    'updateSignerSha256 = $signerSha256',
    'default: portable-release',
    "if: `${{ inputs.kind == 'portable-release' }}",
    'updateSignerSha256 = $null',
    'unsigned portable release',
    'actions/attest@1e69f48acb82d1966a394da916b4c1698aa569d6',
    'if: ${{ github.event.repository.private == false }}',
    "(github.event.repository.private == false && needs.attest.result == 'success')",
    "(github.event.repository.private == true && needs.attest.result == 'skipped')",
    'GitHub artifact attestations are unavailable for user-owned private repositories.',
    'Verify the immutable tag still targets the approved commit',
    'gh api "repos/${{ github.repository }}/git/ref/tags/$RELEASE_TAG"',
    'subject-checksums: release-assets/SHA256SUMS.txt',
    '--notes-file release-notes.md',
    '--latest',
    './tools/build-installer.ps1 -RequireSigned',
    'FPVChaseAndTag-Setup.exe',
    'needs: build',
    'contents: write',
    '--draft',
    '--verify-tag'
)) {
    if (-not $releaseWorkflow.Contains($fragment, [StringComparison]::Ordinal)) {
        throw "Release workflow is missing required clean-clone or privilege-separation behavior: $fragment"
    }
}
if ($releaseWorkflow.Contains('git merge-base --is-ancestor "$GITHUB_SHA"', [StringComparison]::Ordinal)) {
    throw 'Release workflow must validate the checked-out tag commit, not the workflow-dispatch SHA.'
}
if ($releaseWorkflow.Contains('--prerelease', [StringComparison]::Ordinal) -or
    $releaseWorkflow.Contains('-rc.', [StringComparison]::Ordinal)) {
    throw 'New releases must use a bare vMAJOR.MINOR.PATCH tag without a GitHub prerelease flag.'
}
if ($releaseWorkflow.Contains('git fetch origin', [StringComparison]::Ordinal)) {
    throw 'Release workflow must not perform an unauthenticated network fetch after checkout removes credentials.'
}
if ($releaseWorkflow.Contains('continue-on-error:', [StringComparison]::Ordinal)) {
    throw 'The release workflow must not hide a failed public-repository provenance attestation.'
}
if (([regex]::Matches($releaseWorkflow, '(?m)^\s+environment: public-release\s*$')).Count -lt 2) {
    throw 'Both the build and contents-write publisher jobs must use the protected public-release environment.'
}
if (([regex]::Matches($releaseWorkflow, '(?m)^permissions:\s*\r?\n\s+contents: write\s*$')).Count -gt 0) {
    throw 'Release workflow must not grant write permission globally.'
}

$workflowFiles = @(Get-ChildItem -LiteralPath (Join-Path $projectRoot '.github\workflows') -Filter '*.yml' -File)
foreach ($workflowFile in $workflowFiles) {
    $workflowText = Get-Content -LiteralPath $workflowFile.FullName -Raw
    $unpinnedAction = [regex]::Match($workflowText, '(?m)^\s*uses:\s*[^\s#]+@(?![A-Fa-f0-9]{40}(?:\s*(?:#.*)?)?$)[^\r\n]+')
    if ($unpinnedAction.Success) {
        throw "Workflow $($workflowFile.Name) contains an action that is not pinned to a full commit SHA."
    }
}

Write-Host 'PASS package dependency policy: official bounded UE4SS fetch, immutable vcpkg revision and SHA-pinned actions.'
