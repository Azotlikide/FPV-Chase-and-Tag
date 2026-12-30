[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function New-Ue4ssFixtureHandler {
    $handler = [Net.Http.SocketsHttpHandler]::new()
    $handler.AllowAutoRedirect = $false
    $handler.UseCookies = $false
    $handler.ConnectTimeout = [TimeSpan]::FromSeconds(15)
    $handler.MaxResponseHeadersLength = 32
    return $handler
}

function Get-Ue4ssFixtureResponse {
    param([Net.Http.HttpClient] $Client, [Threading.CancellationToken] $Token)

    $source = [Uri] 'https://github.com/UE4SS-RE/RE-UE4SS/releases/download/v3.0.1/UE4SS_v3.0.1.zip'
    if ($source.Scheme -ne 'https' -or $source.IdnHost -cne 'github.com' -or -not $source.IsDefaultPort -or
        $source.UserInfo.Length -ne 0 -or $source.Query.Length -ne 0 -or $source.Fragment.Length -ne 0) {
        throw 'Invalid fixture origin.'
    }
    $headersOnly = [Net.Http.HttpCompletionOption]::ResponseHeadersRead
    $initial = $Client.GetAsync($source, $headersOnly, $Token).GetAwaiter().GetResult()
    if ($initial.StatusCode -eq [Net.HttpStatusCode]::OK) {
        return $initial
    }

    try {
        $location = $initial.Headers.Location
        $allowedHosts = @('objects.githubusercontent.com', 'release-assets.githubusercontent.com')
        if ([int]$initial.StatusCode -notin 302, 307 -or $null -eq $location -or
            -not $location.IsAbsoluteUri -or $location.Scheme -ne 'https' -or -not $location.IsDefaultPort -or
            $location.UserInfo.Length -ne 0 -or $location.Fragment.Length -ne 0 -or
            $location.IdnHost -cnotin $allowedHosts) {
            throw 'Unapproved fixture redirect.'
        }
    }
    finally {
        $initial.Dispose()
    }
    return $Client.GetAsync($location, $headersOnly, $Token).GetAwaiter().GetResult()
}

function Assert-Ue4ssFixture {
    param([string] $Path, [long] $ExpectedBytes, [Threading.CancellationToken] $Token)

    $file = [IO.FileInfo]::new($Path)
    if (-not $file.Exists -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $file.Length -ne $ExpectedBytes) {
        throw 'Expected a regular fixture of the pinned length.'
    }

    $stream = $file.OpenRead()
    try {
        $hash = [Security.Cryptography.SHA256]::HashDataAsync($stream, $Token).GetAwaiter().GetResult()
        if ([Convert]::ToHexString($hash) -cne '4B47D4BCEDDD2F561A4E395BFA00924CCFC945AF576A2D0C613E6537846C57EC') {
            throw 'Fixture digest mismatch.'
        }
    }
    finally {
        $stream.Dispose()
    }
}

function Invoke-Ue4ssFixtureFetch {
    param([string] $ProjectRoot, [Net.Http.HttpMessageHandler] $Handler)

    [long] $expectedBytes = 5523402
    $client = [Net.Http.HttpClient]::new($Handler)
    $deadline = [Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(90))
    $token = $deadline.Token
    $response = $null
    $created = $false
    try {
        $root = [IO.Path]::GetFullPath($ProjectRoot)
        $artifacts = Join-Path $root 'artifacts'
        $downloads = Join-Path $artifacts 'downloads'
        $destination = [IO.Path]::GetFullPath((Join-Path $downloads 'UE4SS_v3.0.1.zip'))
        if (-not $destination.StartsWith($root + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or
            -not $destination.StartsWith($downloads + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Invalid fixture destination.'
        }
        foreach ($path in @($artifacts, $downloads)) {
            $directory = [IO.DirectoryInfo]::new($path)
            if ($null -ne $directory.LinkTarget -or ($directory.Exists -and
                ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint))) {
                throw 'Invalid fixture directory.'
            }
            $directory.Create()
        }

        if ([IO.Path]::Exists($destination) -or $null -ne [IO.FileInfo]::new($destination).LinkTarget) {
            Assert-Ue4ssFixture $destination $expectedBytes $token
            return 'cached'
        }

        $response = Get-Ue4ssFixtureResponse $client $token
        $headers = $response.Content.Headers
        if ($response.StatusCode -ne [Net.HttpStatusCode]::OK -or $headers.ContentEncoding.Count -ne 0 -or
            ($null -ne $headers.ContentLength -and $headers.ContentLength -ne $expectedBytes)) {
            throw 'Unexpected fixture response.'
        }

        $temporary = $destination + '.partial-' + [Guid]::NewGuid().ToString('N')
        $sourceStream = $response.Content.ReadAsStreamAsync($token).GetAwaiter().GetResult()
        $outputStream = [IO.FileStream]::new($temporary, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write,
            [IO.FileShare]::None, 65536, [IO.FileOptions]::Asynchronous)
        $created = $true
        try {
            $buffer = [byte[]]::new(65536)
            $remaining = $expectedBytes
            while ($remaining -gt 0) {
                $limit = [int][Math]::Min([long]$buffer.Length, $remaining)
                $read = $sourceStream.ReadAsync($buffer, 0, $limit, $token).GetAwaiter().GetResult()
                if ($read -eq 0) { throw 'Truncated fixture.' }
                [void]$outputStream.WriteAsync($buffer, 0, $read, $token).GetAwaiter().GetResult()
                $remaining -= $read
            }
            if ($sourceStream.ReadAsync($buffer, 0, 1, $token).GetAwaiter().GetResult() -ne 0) {
                throw 'Oversized fixture.'
            }
        }
        finally {
            $outputStream.Dispose()
        }

        Assert-Ue4ssFixture $temporary $expectedBytes $token
        $token.ThrowIfCancellationRequested()
        [IO.File]::Move($temporary, $destination)
        $created = $false
        return 'fetched'
    }
    catch {
        throw 'UE4SS fixture retrieval or verification failed.'
    }
    finally {
        if ($created) {
            try { [IO.File]::Delete($temporary) }
            catch { Write-Warning 'Unable to remove the partial fixture.' }
        }
        if ($null -ne $response) { $response.Dispose() }
        $deadline.Dispose()
        $client.Dispose()
    }
}

if ($MyInvocation.InvocationName -ne '.') {
    try {
        $result = Invoke-Ue4ssFixtureFetch (Split-Path -Parent $PSScriptRoot) (New-Ue4ssFixtureHandler)
        Write-Host "PASS verified $result UE4SS v3.0.1 test fixture."
    }
    catch {
        [Console]::Error.WriteLine('UE4SS fixture retrieval or verification failed. Check the local cache before retrying.')
        exit 1
    }
}
