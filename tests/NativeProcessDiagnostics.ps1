Set-StrictMode -Version Latest

function Read-TestLog {
    param([string] $Path)

    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        return ''
    }

    $log = Get-Item -LiteralPath $Path
    if ($log.Length -gt 1MB) {
        throw 'A native-process test log exceeded the 1 MiB safety limit.'
    }

    return [IO.File]::ReadAllText($Path)
}

function Get-SafeFailureSummary {
    param([string] $Text)

    $safeLines = @(
        foreach ($line in ($Text -split "`r?`n")) {
            if ($line -cmatch '^FAIL code=[A-Za-z0-9][A-Za-z0-9._-]{0,127}$' -or
                $line -cmatch '^DETAIL=[A-Za-z0-9][A-Za-z0-9._-]{0,127}$') {
                $line
                continue
            }

            if ($line -cmatch '^TRANSPORT_STATE=[A-Za-z][A-Za-z0-9._-]{0,63}(?: [A-Z_]{2,32}=[A-Za-z0-9][A-Za-z0-9._-]{0,127}){0,8}$' -and
                $line -notmatch '\b\d{1,3}(?:\.\d{1,3}){3}\b') {
                $line
            }
        }
    )
    $safeLines = @($safeLines | Select-Object -First 8)
    if ($safeLines.Count -eq 0) {
        return 'none'
    }

    return $safeLines -join ' | '
}
