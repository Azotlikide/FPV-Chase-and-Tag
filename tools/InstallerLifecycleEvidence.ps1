Set-StrictMode -Version Latest

function Start-InstallerLifecycleProcess {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string] $FilePath,
        [Parameter(Mandatory)][string[]] $Arguments
    )

    # ProcessStartInfo escapes each token separately, including /DIR and
    # /LOG values with spaces. Joining arguments breaks those values.
    $start = [Diagnostics.ProcessStartInfo]::new($FilePath)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    return [Diagnostics.Process]::Start($start)
}

function Test-InstallerSentinel {
    param([Parameter(Mandatory)][string] $Path)

    $info = [IO.FileInfo]::new($Path)
    return $info.Exists -and $info.Length -eq 22 -and
        -not ($info.Attributes -band [IO.FileAttributes]::ReparsePoint) -and
        [IO.File]::ReadAllText($Path) -ceq 'disposable CI sentinel'
}

function Read-BoundedInstallerLog {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string] $Path,
        [ValidateRange(1, 2097152)][int] $MaximumCharacters = 1048576,
        [ValidateRange(0, 30000)][int] $RetryMilliseconds = 5000,
        [ValidateRange(1, 1000)][int] $RetryDelayMilliseconds = 100
    )

    try {
        $present = Test-Path -LiteralPath $Path -PathType Leaf -ErrorAction Stop
    }
    catch {
        return [pscustomobject]@{
            Present = $true
            Available = $false
            Truncated = $false
            Text = ''
        }
    }
    if (-not $present) {
        return [pscustomobject]@{
            Present = $false
            Available = $true
            Truncated = $false
            Text = ''
        }
    }

    $stopwatch = [Diagnostics.Stopwatch]::StartNew()
    do {
        $stream = $null
        $reader = $null
        try {
            $share = [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete
            $stream = [IO.FileStream]::new($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, $share)
            $reader = [IO.StreamReader]::new($stream, [Text.Encoding]::UTF8, $true, 4096, $false)
            $builder = [Text.StringBuilder]::new()
            $buffer = [char[]]::new(8192)
            while ($builder.Length -lt $MaximumCharacters) {
                $requested = [Math]::Min($buffer.Length, $MaximumCharacters - $builder.Length)
                $read = $reader.Read($buffer, 0, $requested)
                if ($read -le 0) { break }
                $null = $builder.Append($buffer, 0, $read)
            }
            $truncated = $reader.Peek() -ge 0
            return [pscustomobject]@{
                Present = $true
                Available = $true
                Truncated = $truncated
                Text = $builder.ToString()
            }
        }
        catch [IO.IOException] {
            if ($stopwatch.ElapsedMilliseconds -ge $RetryMilliseconds) { break }
        }
        catch [UnauthorizedAccessException] {
            break
        }
        finally {
            if ($null -ne $reader) {
                $reader.Dispose()
            }
            elseif ($null -ne $stream) {
                $stream.Dispose()
            }
        }
        Start-Sleep -Milliseconds $RetryDelayMilliseconds
    }
    while ($stopwatch.ElapsedMilliseconds -lt $RetryMilliseconds)

    return [pscustomobject]@{
        Present = $true
        Available = $false
        Truncated = $false
        Text = ''
    }
}

function Get-RedactedInstallerLogEvidence {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][object[]] $Logs,
        [ValidateRange(8, 160)][int] $MaximumLinesPerLog = 160,
        [ValidateRange(0, 30000)][int] $RetryMilliseconds = 5000
    )

    $boundedLines = [Collections.Generic.List[string]]::new()
    $statusCodes = [Collections.Generic.List[string]]::new()
    $complete = $true
    foreach ($log in $Logs) {
        $label = [string] $log.Label
        $path = [string] $log.Path
        if ($label -notmatch '^[a-z][a-z-]{0,31}$' -or [string]::IsNullOrWhiteSpace($path)) {
            throw 'Installer log evidence contains an invalid descriptor.'
        }

        $boundedLines.Add("=== $($label.ToUpperInvariant()) ===")
        $result = Read-BoundedInstallerLog -Path $path -RetryMilliseconds $RetryMilliseconds
        if (-not $result.Present) {
            $boundedLines.Add('LOG_NOT_PRESENT')
            $statusCodes.Add("$label-not-present")
            $complete = $false
            continue
        }
        if (-not $result.Available) {
            $boundedLines.Add('LOG_UNAVAILABLE_AFTER_BOUNDED_RETRY')
            $statusCodes.Add("$label-unavailable")
            $complete = $false
            continue
        }

        $text = [regex]::Replace($result.Text, '(?i)(?:\\\\\?\\)?[A-Z]:[\\/][^\r\n\"]+', '<path>')
        $phaseLines = @($text -split "`r?`n")
        if ($phaseLines.Count -le $MaximumLinesPerLog) {
            foreach ($line in $phaseLines) { $boundedLines.Add($line) }
        }
        else {
            $headCount = [Math]::Floor(($MaximumLinesPerLog - 1) / 2)
            $tailCount = $MaximumLinesPerLog - $headCount - 1
            foreach ($line in $phaseLines | Select-Object -First $headCount) { $boundedLines.Add($line) }
            $boundedLines.Add('LOG_LINES_OMITTED')
            foreach ($line in $phaseLines | Select-Object -Last $tailCount) { $boundedLines.Add($line) }
        }
        if ($result.Truncated) {
            $boundedLines.Add('LOG_BYTES_TRUNCATED')
            $statusCodes.Add("$label-truncated")
            $complete = $false
        }
        else {
            $statusCodes.Add("$label-ok")
        }
    }

    return [pscustomobject]@{
        Complete = $complete
        Lines = [string[]] $boundedLines
        StatusCodes = [string[]] $statusCodes
    }
}

function Wait-InstallerPayloadRemoved {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string] $Path,
        [string] $PreservedFileName,
        [ValidateRange(0, 60000)][int] $TimeoutMilliseconds = 10000,
        [ValidateRange(1, 1000)][int] $PollMilliseconds = 100
    )

    $stopwatch = [Diagnostics.Stopwatch]::StartNew()
    $consecutiveEmptyObservations = 0
    while ($true) {
        try {
            if (-not (Test-Path -LiteralPath $Path -ErrorAction Stop)) {
                return $true
            }

            $item = Get-Item -LiteralPath $Path -Force -ErrorAction Stop
            if (-not $item.PSIsContainer -or
                ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                return $false
            }

            $enumerator = [IO.Directory]::EnumerateFileSystemEntries($item.FullName).GetEnumerator()
            try {
                $hasPayload = $enumerator.MoveNext()
                if ($hasPayload -and $PreservedFileName -and
                    [IO.Path]::GetFileName($enumerator.Current) -ceq $PreservedFileName) {
                    $hasPayload = $enumerator.MoveNext()
                }
            }
            finally {
                if ($enumerator -is [IDisposable]) {
                    $enumerator.Dispose()
                }
            }

            if ($hasPayload) {
                $consecutiveEmptyObservations = 0
            }
            else {
                $consecutiveEmptyObservations++
                if ($consecutiveEmptyObservations -ge 2) {
                    return $true
                }
            }
        }
        catch [IO.DirectoryNotFoundException] {
            return $true
        }
        catch [Management.Automation.ItemNotFoundException] {
            return $true
        }
        catch {
            $consecutiveEmptyObservations = 0
        }

        $remainingMilliseconds = $TimeoutMilliseconds - $stopwatch.ElapsedMilliseconds
        if ($remainingMilliseconds -le 0) {
            return $false
        }
        Start-Sleep -Milliseconds ([int] [Math]::Min($PollMilliseconds, $remainingMilliseconds))
    }
}

function Remove-InstallerDirectoryWithRetry {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string] $Path,
        [ValidateRange(0, 30000)][int] $RetryMilliseconds = 5000,
        [ValidateRange(1, 1000)][int] $RetryDelayMilliseconds = 100
    )

    $stopwatch = [Diagnostics.Stopwatch]::StartNew()
    do {
        try {
            if (-not (Test-Path -LiteralPath $Path -PathType Container -ErrorAction Stop)) { return $true }
            Remove-Item -LiteralPath $Path -Recurse -Force -ErrorAction Stop
            return -not (Test-Path -LiteralPath $Path -ErrorAction Stop)
        }
        catch {
            if ($stopwatch.ElapsedMilliseconds -ge $RetryMilliseconds) { break }
        }
        Start-Sleep -Milliseconds $RetryDelayMilliseconds
    }
    while ($stopwatch.ElapsedMilliseconds -lt $RetryMilliseconds)

    try {
        return -not (Test-Path -LiteralPath $Path -ErrorAction Stop)
    }
    catch {
        return $false
    }
}
