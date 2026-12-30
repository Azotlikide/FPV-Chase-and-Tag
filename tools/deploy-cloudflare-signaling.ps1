[CmdletBinding()]
param(
    [switch] $Authenticate,
    [switch] $PinCurrentAccount,
    [switch] $SetCreationKey,
    [switch] $GenerateCreationKey,
    [switch] $CopyCreationKey,
    [switch] $Deploy
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$workerRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'deploy\cloudflare-signaling'))
$artifactRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\deploy\cloudflare-signaling'))
$privateRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\private\cloudflare-signaling'))
$protectedKeyPath = Join-Path $privateRoot 'organizer-key.dpapi'
$accountPinPath = Join-Path $privateRoot 'cloudflare-account.sha256'
$npx = (Get-Command 'npx.cmd' -ErrorAction Stop).Source
$npm = (Get-Command 'npm.cmd' -ErrorAction Stop).Source
$previousWranglerLogPath = $env:WRANGLER_LOG_PATH
$previousXdgConfigHome = $env:XDG_CONFIG_HOME
$previousCloudflareAccountId = $env:CLOUDFLARE_ACCOUNT_ID
$wranglerLogRoot = [IO.Path]::GetFullPath((Join-Path $workerRoot '.wrangler\logs'))
$wranglerConfigRoot = [IO.Path]::GetFullPath((Join-Path $workerRoot '.wrangler\xdg'))
$isWindowsPlatform = [Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT

function Test-FixedTimeByteArrayEqual {
    param(
        [Parameter(Mandatory = $true)]
        [byte[]] $Left,

        [Parameter(Mandatory = $true)]
        [byte[]] $Right
    )

    $difference = $Left.Length -bxor $Right.Length
    $comparisonLength = [Math]::Max($Left.Length, $Right.Length)
    for ($index = 0; $index -lt $comparisonLength; $index++) {
        $leftByte = if ($index -lt $Left.Length) { $Left[$index] } else { 0 }
        $rightByte = if ($index -lt $Right.Length) { $Right[$index] } else { 0 }
        $difference = $difference -bor ($leftByte -bxor $rightByte)
    }

    return $difference -eq 0
}

function Get-Sha256Hex {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Value
    )

    [byte[]]$valueBytes = [Text.Encoding]::UTF8.GetBytes($Value)
    [byte[]]$hashBytes = $null
    $sha256 = [Security.Cryptography.SHA256]::Create()
    try {
        $hashBytes = $sha256.ComputeHash($valueBytes)
        return ([BitConverter]::ToString($hashBytes).Replace('-', '').ToLowerInvariant())
    }
    finally {
        $sha256.Dispose()
        [Array]::Clear($valueBytes, 0, $valueBytes.Length)
        if ($null -ne $hashBytes) {
            [Array]::Clear($hashBytes, 0, $hashBytes.Length)
        }
    }
}

if (-not $workerRoot.StartsWith($projectRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Refusing to deploy a Worker outside the repository.'
}
if ($SetCreationKey -and $GenerateCreationKey) {
    throw 'Choose either -SetCreationKey or -GenerateCreationKey, not both.'
}
if ($CopyCreationKey -and ($Authenticate -or $SetCreationKey -or $GenerateCreationKey -or $Deploy)) {
    throw '-CopyCreationKey must be used by itself.'
}
if ($PinCurrentAccount -and ($SetCreationKey -or $GenerateCreationKey -or $CopyCreationKey -or $Deploy)) {
    throw '-PinCurrentAccount can be combined only with -Authenticate.'
}
if (($CopyCreationKey -or $GenerateCreationKey) -and $isWindowsPlatform) {
    Add-Type -AssemblyName System.Security
}
if ($CopyCreationKey) {
    if (-not $isWindowsPlatform) {
        throw 'The stored organizer key uses Windows DPAPI.'
    }
    if (-not (Test-Path -LiteralPath $protectedKeyPath -PathType Leaf)) {
        throw 'No locally protected organizer key exists. Use -GenerateCreationKey during deployment.'
    }
    [byte[]]$protectedBytes = [Convert]::FromBase64String((Get-Content -LiteralPath $protectedKeyPath -Raw).Trim())
    [byte[]]$plainBytes = $null
    [byte[]]$clipboardExpectedBytes = $null
    [byte[]]$clipboardActualBytes = $null
    $clipboardValue = $null
    try {
        $plainBytes = [Security.Cryptography.ProtectedData]::Unprotect(
            $protectedBytes,
            $null,
            [Security.Cryptography.DataProtectionScope]::CurrentUser)
        $plain = [Convert]::ToBase64String($plainBytes)
        Set-Clipboard -Value $plain
        $clipboardValue = Get-Clipboard -Raw
        $clipboardExpectedBytes = [Text.Encoding]::UTF8.GetBytes($plain)
        $clipboardActualBytes = [Text.Encoding]::UTF8.GetBytes([string]$clipboardValue)
        if (-not (Test-FixedTimeByteArrayEqual -Left $clipboardExpectedBytes -Right $clipboardActualBytes)) {
            throw 'Windows clipboard verification failed. Run this command directly in your interactive PowerShell session.'
        }
        $plain = $null
        Write-Host 'Server secret copied to the Windows clipboard for an approved legacy test harness only. The public FPV Chase & Tag application never needs it. Clear the clipboard after the test.'
    }
    finally {
        $clipboardValue = $null
        if ($null -ne $clipboardExpectedBytes) {
            [Array]::Clear($clipboardExpectedBytes, 0, $clipboardExpectedBytes.Length)
        }
        if ($null -ne $clipboardActualBytes) {
            [Array]::Clear($clipboardActualBytes, 0, $clipboardActualBytes.Length)
        }
        if ($null -ne $plainBytes) {
            [Array]::Clear($plainBytes, 0, $plainBytes.Length)
        }
        [Array]::Clear($protectedBytes, 0, $protectedBytes.Length)
    }
    return
}

function Test-WorkerNodeVersion([string] $VersionText) {
    if ($VersionText -notmatch '^\d+\.\d+\.\d+$') { return $false }
    $version = [version]$VersionText
    return ($version.Major -eq 22 -and $version.Minor -ge 19) -or $version.Major -eq 24 -or $version.Major -ge 26
}

$nodeVersion = (& node --version).TrimStart('v')
if ($LASTEXITCODE -ne 0 -or -not (Test-WorkerNodeVersion $nodeVersion)) {
    throw 'Use Node.js 22.19 or newer on the 22.x line, 24.x, or 26 and above.'
}

Push-Location $workerRoot
try {
    New-Item -ItemType Directory -Path $wranglerLogRoot -Force | Out-Null
    New-Item -ItemType Directory -Path $wranglerConfigRoot -Force | Out-Null
    $env:WRANGLER_LOG_PATH = $wranglerLogRoot
    $env:XDG_CONFIG_HOME = $wranglerConfigRoot
    if (Test-Path -LiteralPath (Join-Path $workerRoot 'node_modules\wrangler\bin\wrangler.js') -PathType Leaf) {
        & $npm ls --depth=0
        if ($LASTEXITCODE -ne 0) {
            throw 'Installed Cloudflare dependencies do not match package-lock.json.'
        }
    }
    else {
        & $npm ci --ignore-scripts
        if ($LASTEXITCODE -ne 0) {
            throw "npm dependency installation failed with exit code $LASTEXITCODE."
        }
    }
    & $npm run check
    if ($LASTEXITCODE -ne 0) {
        throw "Cloudflare local validation failed with exit code $LASTEXITCODE."
    }

    if ($Authenticate) {
        Write-Host 'Complete Cloudflare sign-in in the browser.'
        & $npx wrangler login
        if ($LASTEXITCODE -ne 0) {
            throw "Cloudflare authentication failed with exit code $LASTEXITCODE."
        }
    }

    if ($Authenticate -or $PinCurrentAccount -or $SetCreationKey -or $GenerateCreationKey -or $Deploy) {
        $whoamiLines = @(& $npx wrangler whoami --json 2>$null)
        $whoamiExitCode = $LASTEXITCODE
        if ($whoamiExitCode -ne 0) {
            throw 'Cloudflare authentication is required.'
        }

        $whoamiJson = $whoamiLines -join [Environment]::NewLine
        if ([string]::IsNullOrWhiteSpace($whoamiJson) -or $whoamiJson.Length -gt 65536) {
            throw 'Cloudflare authentication status was invalid / Etat authentification Cloudflare invalide.'
        }

        try {
            $whoami = $whoamiJson | ConvertFrom-Json -ErrorAction Stop
        }
        catch {
            throw 'Cloudflare authentication status was invalid / Etat authentification Cloudflare invalide.'
        }
        finally {
            $whoamiJson = $null
            $whoamiLines = $null
        }

        $loggedInProperty = $whoami.PSObject.Properties['loggedIn']
        $authTypeProperty = $whoami.PSObject.Properties['authType']
        $accountsProperty = $whoami.PSObject.Properties['accounts']
        if ($null -eq $loggedInProperty -or $whoami.loggedIn -isnot [bool] -or -not $whoami.loggedIn -or
                $null -eq $authTypeProperty -or $null -eq $accountsProperty) {
            throw 'Cloudflare authentication status was invalid / Etat authentification Cloudflare invalide.'
        }

        $authType = [string]$whoami.authType
        if ($authType -notin @('OAuth Token', 'API Token', 'Global API Key')) {
            throw 'Cloudflare authentication status was invalid / Etat authentification Cloudflare invalide.'
        }

        $accounts = @($whoami.accounts)
        if ($accounts.Count -lt 1 -or $accounts.Count -gt 32) {
            throw 'Cloudflare authentication status was invalid / Etat authentification Cloudflare invalide.'
        }
        $accountIds = New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
        foreach ($account in $accounts) {
            $accountIdProperty = $account.PSObject.Properties['id']
            $accountId = if ($null -ne $accountIdProperty) { [string]$account.id } else { '' }
            if ($accountId -notmatch '\A[0-9a-fA-F]{32}\z' -or -not $accountIds.Add($accountId)) {
                throw 'Cloudflare authentication status was invalid / Etat authentification Cloudflare invalide.'
            }
        }

        if ($PinCurrentAccount) {
            if ($accounts.Count -ne 1) {
                throw 'Cloudflare account pinning requires exactly one available account.'
            }
            if (-not $privateRoot.StartsWith($projectRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
                throw 'Refusing to store the Cloudflare account pin outside the repository artifact root.'
            }

            $currentAccountPin = Get-Sha256Hex -Value ([string]$accounts[0].id).ToLowerInvariant()
            New-Item -ItemType Directory -Path $privateRoot -Force | Out-Null
            $pendingAccountPinPath = Join-Path $privateRoot (
                'cloudflare-account.pending-{0}.sha256' -f [Guid]::NewGuid().ToString('N'))
            Set-Content -LiteralPath $pendingAccountPinPath -Value $currentAccountPin -Encoding ascii -NoNewline
            $persistedAccountPin = (Get-Content -LiteralPath $pendingAccountPinPath -Raw).Trim()
            if (-not [StringComparer]::Ordinal.Equals($persistedAccountPin, $currentAccountPin)) {
                throw 'Cloudflare account pin persistence verification failed.'
            }

            if (Test-Path -LiteralPath $accountPinPath -PathType Leaf) {
                $existingAccountPin = (Get-Content -LiteralPath $accountPinPath -Raw).Trim()
                if ([StringComparer]::Ordinal.Equals($existingAccountPin, $currentAccountPin)) {
                    [IO.File]::Delete($pendingAccountPinPath)
                }
                else {
                    $previousAccountPinPath = Join-Path $privateRoot (
                        'cloudflare-account.previous-{0}-{1}.sha256' -f
                        [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ'),
                        [Guid]::NewGuid().ToString('N'))
                    [IO.File]::Move($accountPinPath, $previousAccountPinPath)
                    [IO.File]::Move($pendingAccountPinPath, $accountPinPath)
                }
            }
            else {
                [IO.File]::Move($pendingAccountPinPath, $accountPinPath)
            }
            $persistedAccountPin = $null
            $existingAccountPin = $null
            $currentAccountPin = $null
            Write-Host 'PASS Cloudflare account pin stored without logging account identifiers.'
        }

        if ($SetCreationKey -or $GenerateCreationKey -or $Deploy) {
            if (-not (Test-Path -LiteralPath $accountPinPath -PathType Leaf)) {
                throw 'Cloudflare account pin is missing or does not match. Run -PinCurrentAccount after verifying the intended account.'
            }
            $expectedAccountPin = (Get-Content -LiteralPath $accountPinPath -Raw).Trim()
            if ($expectedAccountPin -notmatch '\A[0-9a-f]{64}\z') {
                throw 'Cloudflare account pin is missing or does not match. Run -PinCurrentAccount after verifying the intended account.'
            }

            $matchedAccountId = $null
            foreach ($account in $accounts) {
                $candidatePin = Get-Sha256Hex -Value ([string]$account.id).ToLowerInvariant()
                if ([StringComparer]::Ordinal.Equals($candidatePin, $expectedAccountPin)) {
                    $matchedAccountId = [string]$account.id
                }
                $candidatePin = $null
            }
            $expectedAccountPin = $null
            if ([string]::IsNullOrWhiteSpace($matchedAccountId)) {
                throw 'Cloudflare account pin is missing or does not match. Run -PinCurrentAccount after verifying the intended account.'
            }
            $env:CLOUDFLARE_ACCOUNT_ID = $matchedAccountId
            $matchedAccountId = $null
            Write-Host 'PASS pinned Cloudflare account verified without logging account identifiers.'
        }

        $accountIds.Clear()
        $accounts = $null
        $authType = $null
        $whoami = $null
        Write-Host 'PASS Cloudflare authentication verified without logging account identifiers.'
    }

    if ($SetCreationKey) {
        $first = Read-Host 'Organizer key (32+ UTF-8 bytes)' -AsSecureString
        $second = Read-Host 'Confirm organizer key' -AsSecureString
        $firstPointer = [Runtime.InteropServices.Marshal]::SecureStringToGlobalAllocUnicode($first)
        $secondPointer = [Runtime.InteropServices.Marshal]::SecureStringToGlobalAllocUnicode($second)
        $firstPlain = $null
        $secondPlain = $null
        $firstBytes = $null
        $secondBytes = $null
        try {
            $firstPlain = [Runtime.InteropServices.Marshal]::PtrToStringUni($firstPointer)
            $secondPlain = [Runtime.InteropServices.Marshal]::PtrToStringUni($secondPointer)
            [byte[]]$firstBytes = [Text.Encoding]::UTF8.GetBytes($firstPlain)
            [byte[]]$secondBytes = [Text.Encoding]::UTF8.GetBytes($secondPlain)
            $difference = $firstBytes.Length -bxor $secondBytes.Length
            $comparisonLength = [Math]::Max($firstBytes.Length, $secondBytes.Length)
            for ($index = 0; $index -lt $comparisonLength; $index++) {
                $left = if ($index -lt $firstBytes.Length) { $firstBytes[$index] } else { 0 }
                $right = if ($index -lt $secondBytes.Length) { $secondBytes[$index] } else { 0 }
                $difference = $difference -bor ($left -bxor $right)
            }
            if ($difference -ne 0) {
                throw 'The organizer keys do not match.'
            }
            $byteCount = [Text.Encoding]::UTF8.GetByteCount($firstPlain)
            if ($byteCount -lt 32 -or $byteCount -gt 512) {
                throw 'The organizer key must contain 32 to 512 UTF-8 bytes.'
            }
            $firstPlain | & $npx wrangler secret put FPVCT_SIGNALING_CREATION_KEY
            if ($LASTEXITCODE -ne 0) {
                throw "Cloudflare secret upload failed with exit code $LASTEXITCODE."
            }
        }
        finally {
            if ($null -ne $firstBytes) {
                [Array]::Clear($firstBytes, 0, $firstBytes.Length)
            }
            if ($null -ne $secondBytes) {
                [Array]::Clear($secondBytes, 0, $secondBytes.Length)
            }
            $firstPlain = $null
            $secondPlain = $null
            [Runtime.InteropServices.Marshal]::ZeroFreeGlobalAllocUnicode($firstPointer)
            [Runtime.InteropServices.Marshal]::ZeroFreeGlobalAllocUnicode($secondPointer)
        }
    }

    if ($GenerateCreationKey) {
        if (-not $isWindowsPlatform) {
            throw 'Automatic protected-key generation currently requires Windows DPAPI.'
        }
        [byte[]]$keyBytes = New-Object byte[] 32
        $keyGenerator = [Security.Cryptography.RandomNumberGenerator]::Create()
        try {
            $keyGenerator.GetBytes($keyBytes)
        }
        finally {
            $keyGenerator.Dispose()
        }
        [byte[]]$protectedBytes = $null
        [byte[]]$persistedProtectedBytes = $null
        [byte[]]$roundTripBytes = $null
        $keyPlain = $null
        $pendingProtectedKeyPath = $null
        $remoteSecretAttempted = $false
        $remoteSecretUploaded = $false
        $protectedKeyCommitted = $false
        try {
            $protectedBytes = [Security.Cryptography.ProtectedData]::Protect(
                $keyBytes,
                $null,
                [Security.Cryptography.DataProtectionScope]::CurrentUser)
            if (-not $privateRoot.StartsWith($projectRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
                throw 'Refusing to store protected key material outside the repository artifact root.'
            }
            New-Item -ItemType Directory -Path $privateRoot -Force | Out-Null
            $pendingProtectedKeyPath = Join-Path $privateRoot ("organizer-key.pending-{0}.dpapi" -f [Guid]::NewGuid().ToString('N'))
            [Convert]::ToBase64String($protectedBytes) |
                Set-Content -LiteralPath $pendingProtectedKeyPath -Encoding ascii -NoNewline

            $persistedProtectedBytes = [Convert]::FromBase64String(
                (Get-Content -LiteralPath $pendingProtectedKeyPath -Raw).Trim())
            $roundTripBytes = [Security.Cryptography.ProtectedData]::Unprotect(
                $persistedProtectedBytes,
                $null,
                [Security.Cryptography.DataProtectionScope]::CurrentUser)
            if (-not (Test-FixedTimeByteArrayEqual -Left $keyBytes -Right $roundTripBytes)) {
                throw 'Windows DPAPI round-trip verification failed before Cloudflare secret upload.'
            }

            $keyPlain = [Convert]::ToBase64String($keyBytes)
            $remoteSecretAttempted = $true
            $keyPlain | & $npx wrangler secret put FPVCT_SIGNALING_CREATION_KEY
            if ($LASTEXITCODE -ne 0) {
                throw "Cloudflare secret upload failed with exit code $LASTEXITCODE."
            }
            $remoteSecretUploaded = $true

            if (Test-Path -LiteralPath $protectedKeyPath -PathType Leaf) {
                $previousProtectedKeyPath = Join-Path $privateRoot (
                    "organizer-key.previous-{0}-{1}.dpapi" -f
                    [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ'),
                    [Guid]::NewGuid().ToString('N'))
                [IO.File]::Move($protectedKeyPath, $previousProtectedKeyPath)
            }
            [IO.File]::Move($pendingProtectedKeyPath, $protectedKeyPath)
            $protectedKeyCommitted = $true
            Write-Host 'Generated server HMAC secret uploaded and stored locally with Windows DPAPI for recovery. The public application never needs a local copy.'
        }
        finally {
            $keyPlain = $null
            [Array]::Clear($keyBytes, 0, $keyBytes.Length)
            if ($null -ne $protectedBytes) {
                [Array]::Clear($protectedBytes, 0, $protectedBytes.Length)
            }
            if ($null -ne $persistedProtectedBytes) {
                [Array]::Clear($persistedProtectedBytes, 0, $persistedProtectedBytes.Length)
            }
            if ($null -ne $roundTripBytes) {
                [Array]::Clear($roundTripBytes, 0, $roundTripBytes.Length)
            }
            if ($null -ne $pendingProtectedKeyPath -and
                    (Test-Path -LiteralPath $pendingProtectedKeyPath -PathType Leaf) -and
                    -not $remoteSecretAttempted) {
                Remove-Item -LiteralPath $pendingProtectedKeyPath -Force
            }
            if ($remoteSecretAttempted -and -not $remoteSecretUploaded) {
                Write-Warning 'Cloudflare secret upload returned an ambiguous failure. Preserve the pending DPAPI credential and verify the remote secret before retrying.'
            }
            if ($remoteSecretUploaded -and -not $protectedKeyCommitted) {
                Write-Warning 'Cloudflare secret upload succeeded, but the protected local key was not committed. Preserve the pending DPAPI credential before retrying.'
            }
        }
    }

    if ($Deploy) {
        $secretJson = (& $npx wrangler secret list --format json 2>&1) -join [Environment]::NewLine
        if ($LASTEXITCODE -ne 0) {
            throw 'Unable to verify Cloudflare secrets before deployment.'
        }
        $secrets = $secretJson | ConvertFrom-Json
        if (@($secrets).name -notcontains 'FPVCT_SIGNALING_CREATION_KEY') {
            throw 'Set FPVCT_SIGNALING_CREATION_KEY first with -GenerateCreationKey or -SetCreationKey.'
        }

        $deployLines = @(& $npx wrangler deploy 2>&1)
        $deployExitCode = $LASTEXITCODE
        $deployText = $deployLines -join [Environment]::NewLine
        $deployLines | ForEach-Object { Write-Host $_ }
        if ($deployExitCode -ne 0) {
            throw "Cloudflare deployment failed with exit code $deployExitCode."
        }
        $endpointMatch = [Regex]::Match($deployText, 'https://[a-z0-9.-]+\.workers\.dev', [Text.RegularExpressions.RegexOptions]::IgnoreCase)
        if (-not $endpointMatch.Success) {
            throw 'Deployment succeeded but the workers.dev endpoint could not be identified.'
        }
        $endpoint = $endpointMatch.Value.TrimEnd('/')
        $health = $null
        $healthDeadline = [DateTime]::UtcNow.AddMinutes(3)
        do {
            try {
                $health = Invoke-RestMethod -Uri "$endpoint/healthz" -TimeoutSec 15
            }
            catch {
                if ([DateTime]::UtcNow -ge $healthDeadline) {
                    throw 'Deployment succeeded, but workers.dev TLS/health was not ready within three minutes. Retry -Deploy later; do not bypass TLS.'
                }
                Start-Sleep -Seconds 5
            }
        } while ($null -eq $health)
        if ($health.status -ne 'ok' -or $health.protocolVersion -ne 1 -or
            $health.carriesGameTraffic -ne $false -or $health.requiresEndToEndPeerAuthentication -ne $true) {
            throw 'The deployed health response is incompatible.'
        }

        if (-not $artifactRoot.StartsWith($projectRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Refusing to write deployment evidence outside the repository.'
        }
        New-Item -ItemType Directory -Path $artifactRoot -Force | Out-Null
        [ordered]@{
            schemaVersion = 1
            deployedAtUtc = [DateTime]::UtcNow.ToString('O')
            endpoint = $endpoint
            health = [ordered]@{
                status = $health.status
                protocolVersion = $health.protocolVersion
                carriesGameTraffic = $health.carriesGameTraffic
                requiresEndToEndPeerAuthentication = $health.requiresEndToEndPeerAuthentication
            }
        } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $artifactRoot 'deployment.local.json') -Encoding utf8

        Write-Host "ENDPOINT=$endpoint"
        Write-Host 'PASS workers.dev health check. This does not validate two-PC Internet P2P.'
    }

    if (-not $Authenticate -and -not $PinCurrentAccount -and -not $SetCreationKey -and -not $GenerateCreationKey -and -not $Deploy) {
        Write-Host 'PASS local Cloudflare validation only; no account or public service was changed.'
    }
}
finally {
    $env:WRANGLER_LOG_PATH = $previousWranglerLogPath
    $env:XDG_CONFIG_HOME = $previousXdgConfigHome
    $env:CLOUDFLARE_ACCOUNT_ID = $previousCloudflareAccountId
    Pop-Location
}
