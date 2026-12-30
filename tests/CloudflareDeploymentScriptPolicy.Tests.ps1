[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$deploymentScriptPath = Join-Path $projectRoot 'tools\deploy-cloudflare-signaling.ps1'
$deployedSignalingTestPath = Join-Path $projectRoot 'tests\CloudflareDeployedSignaling.Tests.ps1'
$aggregatePath = Join-Path $projectRoot 'tools\test.ps1'

foreach ($requiredPath in @($deploymentScriptPath, $deployedSignalingTestPath, $aggregatePath)) {
    if (-not (Test-Path -LiteralPath $requiredPath -PathType Leaf)) {
        throw "Required Cloudflare deployment policy file is missing: $requiredPath"
    }
}

$deploymentScript = Get-Content -LiteralPath $deploymentScriptPath -Raw
$deployedSignalingTest = Get-Content -LiteralPath $deployedSignalingTestPath -Raw
$aggregate = Get-Content -LiteralPath $aggregatePath -Raw

$workerPackage = Get-Content -LiteralPath (Join-Path $projectRoot 'deploy/cloudflare-signaling/package.json') -Raw | ConvertFrom-Json
if ($workerPackage.engines.node -ne '^22.19.0 || ^24.0.0 || >=26.0.0' -or
    -not $deploymentScript.Contains('Test-WorkerNodeVersion $nodeVersion')) {
    throw 'The deployment helper and Worker manifest must require the reviewed Node.js versions.'
}
$parsed = [Management.Automation.Language.Parser]::ParseFile($deploymentScriptPath, [ref]$null, [ref]$null)
$check = $parsed.Find({
    param($element)
    $element -is [Management.Automation.Language.FunctionDefinitionAst] -and $element.Name -eq 'Test-WorkerNodeVersion'
}, $false)
if ($null -eq $check) { throw 'Worker Node.js version check missing.' }
. ([scriptblock]::Create($check.Extent.Text))
foreach ($allowed in '22.19.0', '22.23.4', '24.0.0', '24.21.0', '26.0.0', '27.0.0') {
    if (-not (Test-WorkerNodeVersion $allowed)) { throw "Rejected supported Node.js $allowed." }
}
foreach ($denied in '22.18.9', '23.1.0', '25.5.0', '26.0.0-rc.1', '') {
    if (Test-WorkerNodeVersion $denied) { throw "Accepted unsupported Node.js $denied." }
}

if ($deploymentScript.IndexOf('[OperatingSystem]::IsWindows()', [StringComparison]::Ordinal) -ge 0) {
    throw 'The Cloudflare deployment script uses an API unavailable in Windows PowerShell 5.1.'
}

$platformDetection = '$isWindowsPlatform = [Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT'
if ($deploymentScript.IndexOf($platformDetection, [StringComparison]::Ordinal) -lt 0) {
    throw 'The Cloudflare deployment script must use a Windows PowerShell 5.1-compatible platform check.'
}

if ($deploymentScript.IndexOf('Add-Type -AssemblyName System.Security', [StringComparison]::Ordinal) -lt 0) {
    throw 'The Cloudflare deployment script must load the Windows DPAPI assembly explicitly.'
}

if ([regex]::IsMatch(
        $deploymentScript,
        '(?m)^\s*& \$npx wrangler whoami\s*$',
        [Text.RegularExpressions.RegexOptions]::CultureInvariant)) {
    throw 'The Cloudflare deployment script must never print raw Wrangler account details.'
}

foreach ($requiredRedactedWhoamiFragment in @(
        '$whoamiLines = @(& $npx wrangler whoami --json 2>$null)',
        '$whoamiJson.Length -gt 65536',
        '$whoamiJson | ConvertFrom-Json -ErrorAction Stop',
        "`$authType -notin @('OAuth Token', 'API Token', 'Global API Key')",
        '$accounts.Count -lt 1 -or $accounts.Count -gt 32',
        "Write-Host 'PASS Cloudflare authentication verified without logging account identifiers.'")) {
    if ($deploymentScript.IndexOf($requiredRedactedWhoamiFragment, [StringComparison]::Ordinal) -lt 0) {
        throw "The Cloudflare deployment script is missing redacted whoami validation: $requiredRedactedWhoamiFragment"
    }
}

foreach ($forbiddenWhoamiLogFragment in @(
        'Write-Host $whoami',
        'Write-Output $whoami',
        'throw $whoami',
        'throw $_.Exception')) {
    if ($deploymentScript.IndexOf($forbiddenWhoamiLogFragment, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
        throw "The Cloudflare deployment script could expose account metadata: $forbiddenWhoamiLogFragment"
    }
}

foreach ($requiredAccountPinFragment in @(
        '[switch] $PinCurrentAccount',
        "`$accountPinPath = Join-Path `$privateRoot 'cloudflare-account.sha256'",
        '$PinCurrentAccount -and ($SetCreationKey -or $GenerateCreationKey -or $CopyCreationKey -or $Deploy)',
        '$accounts.Count -ne 1',
        "'cloudflare-account.pending-{0}.sha256'",
        'Set-Content -LiteralPath $pendingAccountPinPath -Value $currentAccountPin -Encoding ascii -NoNewline',
        '[IO.File]::Move($pendingAccountPinPath, $accountPinPath)',
        '$expectedAccountPin -notmatch ''\A[0-9a-f]{64}\z''',
        '$env:CLOUDFLARE_ACCOUNT_ID = $matchedAccountId',
        '$env:CLOUDFLARE_ACCOUNT_ID = $previousCloudflareAccountId',
        "Write-Host 'PASS pinned Cloudflare account verified without logging account identifiers.'")) {
    if ($deploymentScript.IndexOf($requiredAccountPinFragment, [StringComparison]::Ordinal) -lt 0) {
        throw "The Cloudflare deployment script is missing account-pin protection: $requiredAccountPinFragment"
    }
}

foreach ($forbiddenRawAccountPinFragment in @(
        'cloudflare-account.id',
        'Set-Content -LiteralPath $accountPinPath -Value $accountId',
        'Write-Host $accountId',
        'Write-Output $accountId')) {
    if ($deploymentScript.IndexOf($forbiddenRawAccountPinFragment, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
        throw "The Cloudflare deployment script could persist or log a raw account ID: $forbiddenRawAccountPinFragment"
    }
}

$pinCheckIndex = $deploymentScript.IndexOf('if ($SetCreationKey -or $GenerateCreationKey -or $Deploy) {', [StringComparison]::Ordinal)
$firstMutationIndex = $deploymentScript.IndexOf('if ($SetCreationKey) {', [StringComparison]::Ordinal)
if ($pinCheckIndex -lt 0 -or $firstMutationIndex -le $pinCheckIndex) {
    throw 'The account pin must be verified before every Cloudflare mutation block.'
}

if ($deployedSignalingTest.IndexOf('Add-Type -AssemblyName System.Security', [StringComparison]::Ordinal) -lt 0) {
    throw 'The deployed signaling test must load the Windows DPAPI assembly explicitly.'
}

$cachedProcessHandleCount = [regex]::Matches(
    $deployedSignalingTest,
    '\$null = \$(?:host|client)Process\.Handle',
    [Text.RegularExpressions.RegexOptions]::CultureInvariant).Count
if ($cachedProcessHandleCount -ne 2) {
    throw "The deployed signaling test must cache both redirected process handles before waiting; found $cachedProcessHandleCount."
}

if ($deploymentScript.IndexOf('[Security.Cryptography.CryptographicOperations]', [StringComparison]::Ordinal) -ge 0) {
    throw 'The Cloudflare deployment script uses CryptographicOperations, which is unavailable in Windows PowerShell 5.1.'
}

$windowsGuardCount = [regex]::Matches(
    $deploymentScript,
    'if \(-not \$isWindowsPlatform\) \{',
    [Text.RegularExpressions.RegexOptions]::CultureInvariant).Count
if ($windowsGuardCount -ne 2) {
    throw "Expected exactly two Windows DPAPI guards, found $windowsGuardCount."
}

$generateStart = $deploymentScript.IndexOf('if ($GenerateCreationKey) {', [StringComparison]::Ordinal)
$deployStart = $deploymentScript.IndexOf('if ($Deploy) {', $generateStart, [StringComparison]::Ordinal)
if ($generateStart -lt 0 -or $deployStart -le $generateStart) {
    throw 'Unable to locate the generated-key deployment block.'
}
$generateBlock = $deploymentScript.Substring($generateStart, $deployStart - $generateStart)
$protectIndex = $generateBlock.IndexOf('[Security.Cryptography.ProtectedData]::Protect(', [StringComparison]::Ordinal)
$persistIndex = $generateBlock.IndexOf('Set-Content -LiteralPath $pendingProtectedKeyPath', [StringComparison]::Ordinal)
$roundTripIndex = $generateBlock.IndexOf('[Security.Cryptography.ProtectedData]::Unprotect(', [StringComparison]::Ordinal)
$secretAttemptIndex = $generateBlock.IndexOf('$remoteSecretAttempted = $true', [StringComparison]::Ordinal)
$secretUploadIndex = $generateBlock.IndexOf('$keyPlain | & $npx wrangler secret put FPVCT_SIGNALING_CREATION_KEY', [StringComparison]::Ordinal)
$backupIndex = $generateBlock.IndexOf('[IO.File]::Move($protectedKeyPath, $previousProtectedKeyPath)', [StringComparison]::Ordinal)
$moveIndex = $generateBlock.IndexOf('[IO.File]::Move($pendingProtectedKeyPath, $protectedKeyPath)', [StringComparison]::Ordinal)

if ($protectIndex -lt 0 -or
        $persistIndex -le $protectIndex -or
        $roundTripIndex -le $persistIndex -or
        $secretAttemptIndex -le $roundTripIndex -or
        $secretUploadIndex -le $secretAttemptIndex -or
        $backupIndex -le $secretUploadIndex -or
        $moveIndex -le $backupIndex) {
    throw 'Generated organizer keys must be DPAPI-protected, persisted, verified, uploaded, then committed in that order.'
}

if ($generateBlock.IndexOf('organizer-key.previous-', [StringComparison]::Ordinal) -lt 0) {
    throw 'Replacing an active organizer key must preserve the previous DPAPI-protected value.'
}

if ($generateBlock.IndexOf('$remoteSecretAttempted = $false', [StringComparison]::Ordinal) -lt 0 -or
        $generateBlock.IndexOf('$remoteSecretUploaded = $true', [StringComparison]::Ordinal) -lt 0 -or
        $generateBlock.IndexOf('-not $remoteSecretAttempted', [StringComparison]::Ordinal) -lt 0 -or
        $generateBlock.IndexOf('$remoteSecretAttempted -and -not $remoteSecretUploaded', [StringComparison]::Ordinal) -lt 0 -or
        $generateBlock.IndexOf('$remoteSecretUploaded -and -not $protectedKeyCommitted', [StringComparison]::Ordinal) -lt 0) {
    throw 'The deployment script must preserve a recoverable pending DPAPI file after every ambiguous remote upload attempt.'
}

if ($aggregate.IndexOf('tests\CloudflareDeploymentScriptPolicy.Tests.ps1', [StringComparison]::Ordinal) -lt 0) {
    throw 'tools/test.ps1 must execute the Cloudflare deployment script policy test.'
}

$legacyPowerShell = Get-Command 'powershell.exe' -ErrorAction Stop
$compatibilityProbe = @'
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$isWindowsPlatform = [Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT
if (-not $isWindowsPlatform) {
    throw 'Windows platform detection returned false.'
}
Add-Type -AssemblyName System.Security
[byte[]]$plainBytes = 0..31
[byte[]]$protectedBytes = $null
[byte[]]$roundTripBytes = $null
try {
    $protectedBytes = [Security.Cryptography.ProtectedData]::Protect(
        $plainBytes,
        $null,
        [Security.Cryptography.DataProtectionScope]::CurrentUser)
    $roundTripBytes = [Security.Cryptography.ProtectedData]::Unprotect(
        $protectedBytes,
        $null,
        [Security.Cryptography.DataProtectionScope]::CurrentUser)
    if ($roundTripBytes.Length -ne $plainBytes.Length) {
        throw 'DPAPI round-trip length mismatch.'
    }
    for ($index = 0; $index -lt $plainBytes.Length; $index++) {
        if ($plainBytes[$index] -ne $roundTripBytes[$index]) {
            throw 'DPAPI round-trip content mismatch.'
        }
    }
}
finally {
    [Array]::Clear($plainBytes, 0, $plainBytes.Length)
    if ($null -ne $protectedBytes) {
        [Array]::Clear($protectedBytes, 0, $protectedBytes.Length)
    }
    if ($null -ne $roundTripBytes) {
        [Array]::Clear($roundTripBytes, 0, $roundTripBytes.Length)
    }
}
Write-Output $PSVersionTable.PSVersion.Major
'@
$encodedProbe = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($compatibilityProbe))
$probeOutput = @(& $legacyPowerShell.Source -NoProfile -NonInteractive -EncodedCommand $encodedProbe 2>&1)
if ($LASTEXITCODE -ne 0) {
    throw "Windows PowerShell compatibility probe failed: $($probeOutput -join [Environment]::NewLine)"
}
if (($probeOutput | Select-Object -Last 1).ToString().Trim() -ne '5') {
    throw "Expected the compatibility probe to run under Windows PowerShell 5.x, got: $($probeOutput -join ' ')"
}

$artifactTestRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\tests'))
$fileMoveProbeRoot = [IO.Path]::GetFullPath((Join-Path $artifactTestRoot ('cloudflare-key-commit-' + [Guid]::NewGuid().ToString('N'))))
if (-not $fileMoveProbeRoot.StartsWith($artifactTestRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Refusing to run the key-commit probe outside the repository test artifact root.'
}
$moveSource = Join-Path $fileMoveProbeRoot 'move-source'
$moveDestination = Join-Path $fileMoveProbeRoot 'move-destination'
try {
    [void][IO.Directory]::CreateDirectory($fileMoveProbeRoot)
    [IO.File]::WriteAllText($moveSource, 'new')
    [IO.File]::Move($moveSource, $moveDestination)
    if ([IO.File]::ReadAllText($moveDestination) -ne 'new') {
        throw 'Recoverable key commit probe failed.'
    }
}
finally {
    foreach ($probePath in @($moveSource, $moveDestination)) {
        if ([IO.File]::Exists($probePath)) {
            [IO.File]::Delete($probePath)
        }
    }
    if ([IO.Directory]::Exists($fileMoveProbeRoot)) {
        [IO.Directory]::Delete($fileMoveProbeRoot, $false)
    }
}

# Exercise only the two pure validators. The normal test suite never contacts the live service.
$probePath = Join-Path $projectRoot 'tools/assert-signaling-ready.ps1'
$source = Get-Content -LiteralPath $probePath -Raw
$tree = [Management.Automation.Language.Parser]::ParseFile($probePath, [ref]$null, [ref]$null)
foreach ($name in 'Test-SignalingOrigin', 'Assert-SignalingResponse') {
    $definition = $tree.Find({
        param($element)
        $element -is [Management.Automation.Language.FunctionDefinitionAst] -and $element.Name -ceq $name
    }, $false)
    if ($null -eq $definition) { throw "Missing signaling validator $name." }
    . ([scriptblock]::Create($definition.Extent.Text))
}
$origin = 'https://signal.example.workers.dev'
foreach ($valid in $origin, "$origin/") {
    if (-not (Test-SignalingOrigin $valid)) { throw 'Rejected a valid Worker origin.' }
}
foreach ($invalid in @(
    '', 'http://signal.example.workers.dev', 'https://example.workers.dev',
    $origin.Replace('.example.', '..'), $origin.Replace('signal', '-signal'),
    $origin.Replace('signal', 'name@signal'), "$origin.invalid",
    "$origin`n", "$origin`:443", "$origin/?query", "$origin/#fragment", "$origin/path"
)) {
    if (Test-SignalingOrigin $invalid) { throw 'Accepted an invalid Worker origin.' }
}

function Test-ProbeFixture([string] $Probe, [string] $Body, [int] $Status = 200, [string] $Type = 'application/json') {
    $response = [Net.Http.HttpResponseMessage]::new($Status)
    try {
        $response.Content = [Net.Http.StringContent]::new($Body, [Text.Encoding]::UTF8, $Type)
        try { Assert-SignalingResponse $Probe $response }
        catch { return $false }
        return $true
    }
    finally { $response.Dispose() }
}
$health = '{"status":"ok","protocolVersion":1,"carriesGameTraffic":false,"requiresEndToEndPeerAuthentication":true}'
$ready = '{"status":"ready","protocolVersion":1,"activeRooms":7,"storageReady":true,"securityReady":true}'
if (-not (Test-ProbeFixture 'healthz' $health) -or -not (Test-ProbeFixture 'readyz' $ready) -or
    -not (Test-ProbeFixture 'readyz' $ready.Replace(':7,', ':0,'))) {
    throw 'Valid Worker protocol 1 fixtures must pass with and without active rooms.'
}
foreach ($probe in 'healthz', 'readyz') {
    $body = if ($probe -eq 'healthz') { $health } else { $ready }
    if ((Test-ProbeFixture $probe $body 302) -or (Test-ProbeFixture $probe $body 503) -or
        (Test-ProbeFixture $probe $body 200 'text/html')) {
        throw "The $probe check accepted an invalid HTTP response."
    }
    foreach ($invalid in @(
        '{}', '{', (' ' * 4096 + $body), $body.Replace(':1,', ':2,'), $body.Replace(':1,', ':"1",'),
        $body.Replace(':1,', ':1,"protocolVersion":1,'), $body.Replace('true', '"true"'),
        $body.Replace('true', 'false'), $body.Replace('status', 'unknown')
    )) {
        if (Test-ProbeFixture $probe $invalid) { throw "The $probe check accepted an invalid JSON response." }
    }
}
if ((Test-ProbeFixture 'healthz' $health.Replace('false', 'true')) -or
    (Test-ProbeFixture 'readyz' $ready.Replace('"ready"', '"not-ready"')) -or
    (Test-ProbeFixture 'readyz' $ready.Replace('"storageReady":true', '"storageReady":false')) -or
    (Test-ProbeFixture 'readyz' $ready.Replace('"securityReady":true', '"securityReady":false'))) {
    throw 'The Worker checks accepted an unhealthy or unready service.'
}
foreach ($invalidCount in '-1', '1.5', '"1"', '1024', '1025') {
    if (Test-ProbeFixture 'readyz' $ready.Replace(':7,', ":$invalidCount,")) {
        throw 'A public ZIP requires a valid room count below capacity.'
    }
}
foreach ($required in @(
    '$handler.AllowAutoRedirect = $false', '$handler.UseCookies = $false',
    '$client.Timeout = [TimeSpan]::FromSeconds(8)', '$client.MaxResponseContentBufferSize = 4096',
    "foreach (`$probe in 'healthz', 'readyz')", '$client.GetAsync($uri, [Net.Http.HttpCompletionOption]::ResponseContentRead)'
)) {
    if (-not $source.Contains($required)) { throw "Worker readiness check missing: $required" }
}
$release = Get-Content -LiteralPath (Join-Path $projectRoot '.github/workflows/release-draft.yml') -Raw
$build = [regex]::Match($release, '(?ms)^  build:\r?\n.*?(?=^  attest:)').Value
$probeIndex = $build.IndexOf('run: ./tools/assert-signaling-ready.ps1', [StringComparison]::Ordinal)
if ($probeIndex -lt 0 -or $probeIndex -ge $build.IndexOf('./tools/package-app.ps1', [StringComparison]::Ordinal) -or
    -not $build.Contains('PUBLIC_SIGNALING_ENDPOINT: ${{ vars.PUBLIC_SIGNALING_ENDPOINT }}') -or
    -not $build.Contains('signalingEndpoint = $env:PUBLIC_SIGNALING_ENDPOINT')) {
    throw 'The release must check the configured signaling origin before packaging.'
}
Write-Host 'PASS Cloudflare deployment policy and offline Worker health and readiness validation.'
$global:LASTEXITCODE = 0
