#requires -Version 7.4
# Supply the reviewed HTTPS origin in PUBLIC_SIGNALING_ENDPOINT or pass -Endpoint.
[CmdletBinding()]
param([string] $Endpoint = $env:PUBLIC_SIGNALING_ENDPOINT)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Test-SignalingOrigin([string] $Value) {
    $label = '[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?'
    return $Value.Length -le 148 -and $Value -cmatch "\Ahttps://$label\.$label\.workers\.dev/?\z"
}

function Assert-SignalingResponse([string] $Probe, [Net.Http.HttpResponseMessage] $Response) {
    if ($Response.StatusCode -ne [Net.HttpStatusCode]::OK -or
        $Response.Content.Headers.ContentType.MediaType -ine 'application/json') {
        throw 'Expected HTTP 200 with a JSON body.'
    }
    $bytes = $Response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
    if ($bytes.Length -gt 4096) { throw 'Response body too large.' }
    $options = [Text.Json.JsonDocumentOptions]@{ MaxDepth = 4 }
    $document = [Text.Json.JsonDocument]::Parse([ReadOnlyMemory[byte]]::new($bytes), $options)
    try {
        $body = $document.RootElement
        $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($property in $body.EnumerateObject()) {
            if (-not $names.Add($property.Name)) { throw 'Duplicate response field.' }
        }
        if ($body.GetProperty('protocolVersion').GetInt32() -ne 1) { throw 'Unexpected protocol version.' }
        if ($Probe -ceq 'healthz') {
            if ($body.GetProperty('status').GetString() -cne 'ok' -or
                $body.GetProperty('carriesGameTraffic').GetBoolean() -or
                -not $body.GetProperty('requiresEndToEndPeerAuthentication').GetBoolean()) {
                throw 'Unexpected signaling transport.'
            }
        }
        elseif ($Probe -ceq 'readyz') {
            $activeRooms = $body.GetProperty('activeRooms').GetInt32()
            if ($body.GetProperty('status').GetString() -cne 'ready' -or
                -not $body.GetProperty('storageReady').GetBoolean() -or
                -not $body.GetProperty('securityReady').GetBoolean() -or
                $activeRooms -lt 0 -or $activeRooms -ge 1024) {
                throw 'Signaling is unavailable or at capacity.'
            }
        }
        else { throw 'Unknown signaling probe.' }
    }
    finally { $document.Dispose() }
}

if (-not (Test-SignalingOrigin $Endpoint)) {
    throw 'Expected an HTTPS Worker origin with a service and account label.'
}

$handler = [Net.Http.HttpClientHandler]::new()
$handler.AllowAutoRedirect = $false
$handler.UseCookies = $false
$handler.MaxResponseHeadersLength = 8
$client = [Net.Http.HttpClient]::new($handler)
try {
    $client.Timeout = [TimeSpan]::FromSeconds(8)
    $client.MaxResponseContentBufferSize = 4096
    foreach ($probe in 'healthz', 'readyz') {
        try {
            # Wait for the bounded body within the same deadline as the headers.
            $uri = $Endpoint.TrimEnd('/') + '/' + $probe
            $response = $client.GetAsync($uri, [Net.Http.HttpCompletionOption]::ResponseContentRead).GetAwaiter().GetResult()
            try { Assert-SignalingResponse $probe $response }
            finally { $response.Dispose() }
        }
        catch {
            # Network and JSON exceptions can include private configuration or remote content.
            throw "Signaling /$probe failed. Check HTTPS connectivity, capacity and the protocol 1 response."
        }
    }
}
finally { $client.Dispose() }
Write-Host 'PASS signaling health and readiness for protocol 1. No room created.'
