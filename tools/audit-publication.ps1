[CmdletBinding()]
param(
    [string] $RepositoryRoot,
    [ValidateSet('Candidate', 'Tracked', 'Staged')]
    [string] $Scope = 'Candidate',
    [switch] $Quiet
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Resolve-RepositoryRoot {
    param([string] $RequestedRoot)

    $candidate = if ([string]::IsNullOrWhiteSpace($RequestedRoot)) {
        Split-Path -Parent $PSScriptRoot
    }
    else {
        $RequestedRoot
    }

    $resolved = [IO.Path]::GetFullPath($candidate)
    if (-not (Test-Path -LiteralPath (Join-Path $resolved '.git'))) {
        throw 'Publication audit requires a Git repository.'
    }

    return $resolved.TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
}

function Invoke-GitRaw {
    param(
        [string] $Root,
        [string[]] $Arguments
    )

    $startInfo = [Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = 'git'
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $startInfo.StandardOutputEncoding = [Text.Encoding]::UTF8
    $startInfo.CreateNoWindow = $true
    $startInfo.ArgumentList.Add('-C')
    $startInfo.ArgumentList.Add($Root)
    foreach ($argument in $Arguments) {
        $startInfo.ArgumentList.Add($argument)
    }

    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $startInfo
    if (-not $process.Start()) {
        throw 'Unable to start Git for the publication audit.'
    }

    try {
        $outputTask = $process.StandardOutput.ReadToEndAsync()
        $errorTask = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit(30000)) {
            $process.Kill($true)
            throw 'Git timed out during publication audit.'
        }
        $null = $errorTask.GetAwaiter().GetResult()
        if ($process.ExitCode -ne 0) {
            throw 'Git failed during publication audit.'
        }
        return $outputTask.GetAwaiter().GetResult()
    }
    finally {
        $process.Dispose()
    }
}

function Get-CandidateFiles {
    param(
        [string] $Root,
        [string] $RequestedScope
    )

    $arguments = switch ($RequestedScope) {
        'Tracked' { @('ls-files', '--cached', '-z') }
        'Staged' { @('diff', '--cached', '--name-only', '--diff-filter=ACMRT', '-z') }
        default { @('ls-files', '--cached', '--others', '--exclude-standard', '-z') }
    }

    $raw = Invoke-GitRaw -Root $Root -Arguments $arguments
    return @($raw.Split([char]0, [StringSplitOptions]::RemoveEmptyEntries) |
        ForEach-Object { $_.Replace('\\', '/') } |
        Sort-Object -Unique)
}

function Test-PlaceholderValue {
    param([string] $Value)

    $normalized = $Value.Trim().Trim('"', "'", ',', ';')
    if ([string]::IsNullOrWhiteSpace($normalized)) {
        return $true
    }

    return $normalized -match '(?i)(?:replace|placeholder|example|change[-_]?me|your[-_]|dummy|not[-_]?set|test[-_]|^<[^>]+>$|^\$\{|^\$\(\{|^\{\{)'
}

function Test-KnownBinaryExtension {
    param([string] $Path)

    return [IO.Path]::GetExtension($Path).ToLowerInvariant() -in @(
        '.png', '.jpg', '.jpeg', '.gif', '.ico', '.bmp', '.webp',
        '.ttf', '.otf', '.wav', '.ogg', '.mp3', '.zip', '.gz', '.7z',
        '.dll', '.exe', '.pdb', '.so', '.dylib', '.lib', '.a'
    )
}

$root = Resolve-RepositoryRoot -RequestedRoot $RepositoryRoot
$files = @(Get-CandidateFiles -Root $root -RequestedScope $Scope)
$findings = [Collections.Generic.List[object]]::new()

function Add-Finding {
    param(
        [string] $Code,
        [string] $Path,
        [string] $Message,
        [int] $Line = 0
    )

    $findings.Add([PSCustomObject]@{
        Code = $Code
        Path = $Path
        Line = $Line
        Message = $Message
    })
}

$internalExactPaths = @(
    'CONTEXTE_COMPLET_DU_PROJET.md',
    'PROMPT_CODEX_UNCRASHED_FPV_CHASE_AND_TAG_FR.md',
    'PROMPT_CODEX_UNCRASHED_FPV_CHASE_AND_TAG_FR.txt',
    'design-qa.md',
    'design-qa-preview16.md',
    'docs/STATUS.md',
    'docs/test-results.md',
    'docs/diagnostic-traces.md',
    'docs/milestone-6-private-match-test.md'
)

$secretExtensions = @('.dpapi', '.pfx', '.p12', '.pem', '.key', '.snk', '.dmp', '.invite', '.private')
$invitationPattern = '(?i)FPVCT-(?:(?:[A-Z0-9_-]{8}-)?MATCH|NET)[0-9]+\.[A-Z0-9_-]{20,}|fpvchaseandtag://join\?(?:[^\s#&]*&)*(?:secret|clientcert)=[A-Z0-9_-]{20,}'
$forbiddenDirectories = @('artifacts', 'dist', 'bin', 'obj', 'node_modules', '.wrangler', 'TestResults')
$maxTextBytes = 4MB

foreach ($relativePath in $files) {
    $normalizedPath = $relativePath.TrimStart('/')
    if ($normalizedPath -match $invitationPattern) {
        Add-Finding -Code 'INVITATION_SECRET' -Path '[redacted]' -Message 'An invitation appears in a candidate file name.'
        continue
    }
    if ([string]::IsNullOrWhiteSpace($normalizedPath)) {
        continue
    }

    $fullPath = [IO.Path]::GetFullPath((Join-Path $root $normalizedPath))
    if (-not $fullPath.StartsWith($root + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        Add-Finding -Code 'PATH_ESCAPE' -Path $normalizedPath -Message 'The candidate path resolves outside the repository.'
        continue
    }

    if ($Scope -ne 'Staged' -and -not (Test-Path -LiteralPath $fullPath -PathType Leaf)) {
        continue
    }

    $segments = $normalizedPath -split '/'
    if ($internalExactPaths -contains $normalizedPath -or $normalizedPath.StartsWith('docs/permissions/', [StringComparison]::OrdinalIgnoreCase)) {
        Add-Finding -Code 'INTERNAL_FILE' -Path $normalizedPath -Message 'Internal project history must not be published.'
    }

    foreach ($segment in $segments) {
        if ($forbiddenDirectories -contains $segment) {
            Add-Finding -Code 'GENERATED_PATH' -Path $normalizedPath -Message "Generated or private directory '$segment' must not be published."
            break
        }
    }

    $fileName = [IO.Path]::GetFileName($normalizedPath)
    $extension = [IO.Path]::GetExtension($normalizedPath).ToLowerInvariant()
    $isPublicExample = $fileName -match '(?i)(?:^|\.)example(?:\.|$)'
    if (($fileName -match '^(?i:\.env(?:\..+)?|\.dev\.vars(?:\..+)?)$') -and -not $isPublicExample) {
        Add-Finding -Code 'LOCAL_ENV' -Path $normalizedPath -Message 'A local environment file is included in the publication candidate.'
    }
    if ($secretExtensions -contains $extension) {
        Add-Finding -Code 'SECRET_FILE' -Path $normalizedPath -Message 'A private key, credential or crash-dump file is included.'
    }
    if ($fileName -match '(?i)^OrganizerCredential\.dpapi$|^FPVChaseAndTag-(?:Diagnostics|host|client)-.+\.json(?:\.gz)?$') {
        Add-Finding -Code 'PRIVATE_EXPORT' -Path $normalizedPath -Message 'A credential or diagnostic export is included.'
    }

    if (Test-KnownBinaryExtension -Path $normalizedPath) {
        continue
    }

    try {
        if ($Scope -eq 'Staged') {
            $blob = (Invoke-GitRaw -Root $root -Arguments @('rev-parse', '--verify', ":0:$normalizedPath")).Trim()
            if ($blob -cnotmatch '^(?:[0-9a-f]{40}|[0-9a-f]{64})$') { throw 'Invalid staged blob.' }
            $size = [long](Invoke-GitRaw -Root $root -Arguments @('cat-file', '-s', $blob))
        }
        else {
            $size = (Get-Item -Force -LiteralPath $fullPath).Length
        }
        if ($size -gt $maxTextBytes) {
            Add-Finding -Code 'OVERSIZED_TEXT' -Path $normalizedPath -Message "Unreviewed text-like file exceeds the $maxTextBytes-byte audit limit."
            continue
        }
        $content = if ($Scope -eq 'Staged') {
            Invoke-GitRaw -Root $root -Arguments @('cat-file', 'blob', $blob)
        }
        else {
            [IO.File]::ReadAllText($fullPath)
        }
    }
    catch {
        Add-Finding -Code 'UNREADABLE_FILE' -Path $normalizedPath -Message 'The candidate could not be decoded for secret scanning.'
        continue
    }

    # Only the reviewed public build instructions may use this name.
    # Check the same content as the secret scan, including staged blobs.
    if ($fileName -ieq 'AGENTS.md') {
        $guideBytes = [Text.Encoding]::UTF8.GetBytes($content.Replace("`r`n", "`n"))
        $digest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($guideBytes))
        if ($normalizedPath -cne 'AGENTS.md' -or $digest -cne '4C883A0A04D5913566F398532EED4ABC4C9A1293DE5F18B72150662EFB68B98D') {
            Add-Finding -Code 'INTERNAL_FILE' -Path $normalizedPath -Message 'Only the reviewed public contributor guide may be published.'
        }
    }

    $checks = @(
        @{ Code = 'GITHUB_TOKEN'; Pattern = '(?i)\b(?:gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{40,})\b'; Message = 'A GitHub access token pattern was found.' },
        @{ Code = 'AWS_ACCESS_KEY'; Pattern = '\bAKIA[0-9A-Z]{16}\b'; Message = 'An AWS access-key pattern was found.' },
        @{ Code = 'PRIVATE_KEY'; Pattern = '(?i)-----BEGIN(?: RSA| EC| OPENSSH)? PRIVATE KEY-----'; Message = 'Private-key material was found.' }
    )

    foreach ($check in $checks) {
        foreach ($match in [regex]::Matches($content, $check.Pattern)) {
            $lineNumber = 1 + ($content.Substring(0, $match.Index) -split "`n").Count - 1
            Add-Finding -Code $check.Code -Path $normalizedPath -Line $lineNumber -Message $check.Message
        }
    }

    $invitation = [regex]::Match($content, $invitationPattern)
    if ($invitation.Success) {
        $lineNumber = 1 + [regex]::Count($content.Substring(0, $invitation.Index), '\n')
        Add-Finding -Code 'INVITATION_SECRET' -Path $normalizedPath -Line $lineNumber -Message 'A private invitation appears to be present.'
    }

    foreach ($match in [regex]::Matches($content, '(?i)\b[A-Z]:[\\/]+Users[\\/]+(?<user>[^\\/\s]+)')) {
        if ($match.Groups['user'].Value -notmatch '(?i)^(?:example|private|test|user|redacted)$') {
            $lineNumber = 1 + ($content.Substring(0, $match.Index) -split "`n").Count - 1
            Add-Finding -Code 'PERSONAL_PATH' -Path $normalizedPath -Line $lineNumber -Message 'A personal Windows user path was found.'
        }
    }

    foreach ($match in [regex]::Matches($content, '(?i)https://(?<host>[a-z0-9.-]+\.workers\.dev)(?:[/:?#]|\b)')) {
        $workerHost = $match.Groups['host'].Value
        if ($workerHost -notmatch '(?i)(?:example|placeholder|replace|your[-_.])') {
            $lineNumber = 1 + ($content.Substring(0, $match.Index) -split "`n").Count - 1
            Add-Finding -Code 'PERSONAL_WORKERS_ENDPOINT' -Path $normalizedPath -Line $lineNumber -Message 'A concrete workers.dev account endpoint is embedded in a public candidate.'
        }
    }

    foreach ($match in [regex]::Matches($content, '(?im)^\s*(?<name>CLOUDFLARE_API_TOKEN|CF_API_TOKEN|GITHUB_TOKEN|FPVCT_SIGNALING_CREATION_KEY)\s*=\s*(?<value>[^\r\n#]+)')) {
        if (-not (Test-PlaceholderValue -Value $match.Groups['value'].Value)) {
            $lineNumber = 1 + ($content.Substring(0, $match.Index) -split "`n").Count - 1
            Add-Finding -Code 'LITERAL_SECRET_ASSIGNMENT' -Path $normalizedPath -Line $lineNumber -Message "A literal value is assigned to $($match.Groups['name'].Value)."
        }
    }

    if ($isPublicExample) {
        foreach ($match in [regex]::Matches($content, '(?im)^\s*["'']?(?<name>[A-Z][A-Z0-9_]*(?:TOKEN|SECRET|PASSWORD|KEY|CREDENTIAL)[A-Z0-9_]*)["'']?\s*[:=]\s*(?<value>[^\r\n#,]+)')) {
            if (-not (Test-PlaceholderValue -Value $match.Groups['value'].Value)) {
                $lineNumber = 1 + ($content.Substring(0, $match.Index) -split "`n").Count - 1
                Add-Finding -Code 'NON_PLACEHOLDER_EXAMPLE' -Path $normalizedPath -Line $lineNumber -Message "Public example field $($match.Groups['name'].Value) does not look like a placeholder."
            }
        }
    }
}

if ($findings.Count -gt 0) {
    foreach ($finding in $findings | Sort-Object Path, Line, Code) {
        $location = if ($finding.Line -gt 0) { "$($finding.Path):$($finding.Line)" } else { $finding.Path }
        Write-Output "[$($finding.Code)] $location - $($finding.Message)"
    }
    throw "Publication audit failed with $($findings.Count) finding(s) across $($files.Count) candidate file(s)."
}

if (-not $Quiet) {
    Write-Host "Publication audit passed: $($files.Count) $($Scope.ToLowerInvariant()) file(s) checked; ignored local/private data was not scanned as a publication candidate."
}
