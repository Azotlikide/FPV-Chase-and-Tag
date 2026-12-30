[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$toolRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\tools\InnoSetup-6.7.4'))
$installerPath = Join-Path $toolRoot 'innosetup-6.7.4.exe'
$isccPath = Join-Path $toolRoot 'ISCC.exe'
$source = [Uri] 'https://github.com/jrsoftware/issrc/releases/download/is-6_7_4/innosetup-6.7.4.exe'
$expectedSha256 = 'A549929319F9120716677C685535CA4671E4B937B5FDC87E2585F32D8EB30E8C'
[long] $expectedBytes = 10604576

if (-not $toolRoot.StartsWith($projectRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Pinned Inno Setup must remain below repository artifacts/tools.'
}

New-Item -ItemType Directory -Path $toolRoot -Force | Out-Null
if (-not (Test-Path -LiteralPath $installerPath -PathType Leaf)) {
    $temporary = Join-Path $toolRoot ('innosetup-6.7.4.partial-' + [Guid]::NewGuid().ToString('N'))
    $handler = [Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect = $true
    $handler.MaxAutomaticRedirections = 5
    $client = [Net.Http.HttpClient]::new($handler)
    $client.Timeout = [TimeSpan]::FromMinutes(5)
    $response = $null
    $input = $null
    $output = $null
    try {
        $response = $client.GetAsync($source, [Net.Http.HttpCompletionOption]::ResponseHeadersRead).GetAwaiter().GetResult()
        $response.EnsureSuccessStatusCode()
        $finalUri = $response.RequestMessage.RequestUri
        if ($null -eq $finalUri -or
            $finalUri.Scheme -ne 'https' -or
            $finalUri.IdnHost.ToLowerInvariant() -notin @('github.com', 'objects.githubusercontent.com', 'release-assets.githubusercontent.com')) {
            throw 'Pinned Inno Setup redirected outside approved HTTPS GitHub asset hosts.'
        }
        if ($response.Content.Headers.ContentLength -ne $expectedBytes) {
            throw 'Pinned Inno Setup response length does not match the reviewed release asset.'
        }

        $input = $response.Content.ReadAsStream()
        $output = [IO.File]::Open($temporary, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        $buffer = [byte[]]::new(81920)
        [long] $total = 0
        while (($read = $input.Read($buffer, 0, $buffer.Length)) -gt 0) {
            $total += $read
            if ($total -gt $expectedBytes) {
                throw 'Pinned Inno Setup exceeded its exact reviewed size.'
            }
            $output.Write($buffer, 0, $read)
        }
        $output.Dispose()
        $output = $null
        if ($total -ne $expectedBytes) {
            throw 'Pinned Inno Setup download was truncated.'
        }
        if ((Get-FileHash -LiteralPath $temporary -Algorithm SHA256).Hash -ne $expectedSha256) {
            throw 'Pinned Inno Setup failed its reviewed SHA-256 check.'
        }
        $signature = Get-AuthenticodeSignature -LiteralPath $temporary
        if ($signature.Status -ne [Management.Automation.SignatureStatus]::Valid -or
            $null -eq $signature.SignerCertificate -or
            $signature.SignerCertificate.Subject -notmatch '(?:^|,\s*)CN=Pyrsys B\.V\.(?:,|$)') {
            throw 'Pinned Inno Setup does not have the reviewed valid Pyrsys B.V. Authenticode identity.'
        }
        [IO.File]::Move($temporary, $installerPath)
    }
    finally {
        if ($null -ne $output) { $output.Dispose() }
        if ($null -ne $input) { $input.Dispose() }
        if ($null -ne $response) { $response.Dispose() }
        $client.Dispose()
        $handler.Dispose()
        if (Test-Path -LiteralPath $temporary -PathType Leaf) {
            Remove-Item -LiteralPath $temporary -Force
        }
    }
}

$installerInfo = Get-Item -LiteralPath $installerPath
if ($installerInfo.Length -ne $expectedBytes -or
    (Get-FileHash -LiteralPath $installerPath -Algorithm SHA256).Hash -ne $expectedSha256) {
    throw 'Cached Inno Setup does not match the reviewed release asset.'
}

if (-not (Test-Path -LiteralPath $isccPath -PathType Leaf)) {
    $process = Start-Process -FilePath $installerPath `
        -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/CURRENTUSER', "/DIR=$toolRoot") `
        -WindowStyle Hidden `
        -Wait `
        -PassThru
    if ($process.ExitCode -ne 0) {
        throw "Pinned Inno Setup installation failed with exit code $($process.ExitCode)."
    }
}

if (-not (Test-Path -LiteralPath $isccPath -PathType Leaf)) {
    throw 'Pinned Inno Setup installation did not produce ISCC.exe.'
}

Write-Host "PASS pinned Inno Setup 6.7.4 compiler: $isccPath"
