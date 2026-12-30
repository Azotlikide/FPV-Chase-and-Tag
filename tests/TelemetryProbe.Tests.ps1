#requires -Version 7.4
[CmdletBinding()]
param([string] $OutputDirectory = 'artifacts/tests/telemetry-probe')

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$bin = Join-Path $root 'src/FPVChaseAndTag.Telemetry.Probe/bin/Release/net10.0'
if ([Environment]::Version.Major -lt 10) {
    # PowerShell 7.4 and 7.5 normally run on a runtime older than the probe.
    $localDotnet = Join-Path $root '.dotnet/dotnet.exe'
    $dotnet = if (Test-Path -LiteralPath $localDotnet) { $localDotnet } else { 'dotnet' }
    & $dotnet exec --runtimeconfig (Join-Path $bin 'FPVChaseAndTag.Telemetry.Probe.runtimeconfig.json') `
        --depsfile (Join-Path $PSHOME 'pwsh.deps.json') (Join-Path $PSHOME 'pwsh.dll') `
        -NoProfile -NonInteractive -File $PSCommandPath -OutputDirectory $OutputDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Probe tests failed under the application runtime.' }
    return
}
$output = [IO.Path]::GetFullPath($OutputDirectory, $root)
if (-not $output.StartsWith((Join-Path $root 'artifacts') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Probe fixtures must remain under artifacts.'
}
$fixture = Join-Path $output ('private-probe-' + [guid]::NewGuid().ToString('N'))
$reports = Join-Path $fixture 'artifacts'
$source = Join-Path $fixture 'private-source'
$null = [IO.Directory]::CreateDirectory($reports)
$null = [IO.Directory]::CreateDirectory($source)
[IO.File]::WriteAllText((Join-Path $fixture 'FPVChaseAndTag.slnx'), '')
[IO.File]::WriteAllText((Join-Path $reports 'private-existing.json'), 'preserve')

# Load the Release entry point with a local resolver. Windows special folders
# can ignore changes to LOCALAPPDATA, so never resolve the real manifest here.
$context = [Runtime.Loader.AssemblyLoadContext]::new('TelemetryProbeTests', $true)
$seen = [Collections.Generic.List[string]]::new()
$resolve = [Func[string]]{
    $seen.Add('read')
    return (Join-Path $source 'private-input.bin')
}

function Assert-ProbeResult {
    param([string[]] $Arguments, [int] $ExpectedExit)
    $seen.Clear()
    $stdout = [Console]::Out
    $stderr = [Console]::Error
    $buffer = [IO.StringWriter]::new()
    try {
        [Console]::SetOut($buffer)
        [Console]::SetError($buffer)
        $result = $run.Invoke($Arguments, $fixture, $resolve).WaitAsync([TimeSpan]::FromSeconds(5)).GetAwaiter().GetResult()
    }
    finally {
        [Console]::SetOut($stdout)
        [Console]::SetError($stderr)
        $buffer.Dispose()
    }
    $message = $buffer.ToString()
    if ($result -ne $ExpectedExit -or $seen.Count -ne [int]($ExpectedExit -ne 1)) {
        throw 'Unexpected probe status or access to telemetry before option validation.'
    }
    if (-not $message.Trim() -or $message -match 'private-|[a-z]:[\\/]|\.json|\.bin|\.cs|\.slnx|Exception' -or $message.Contains($root)) {
        throw 'The probe omitted its status or disclosed sensitive console text.'
    }
}

try {
    foreach ($name in 'Core', 'Telemetry', 'Telemetry.Probe') {
        $path = Join-Path $bin "FPVChaseAndTag.$name.dll"
        $stream = [IO.File]::OpenRead($path)
        try { $assembly = $context.LoadFromStream($stream) }
        finally { $stream.Dispose() }
    }
    $method = $assembly.EntryPoint.DeclaringType.GetMethod('RunAsync', [Reflection.BindingFlags]'Static, NonPublic')
    $run = $method.CreateDelegate([Func[string[],string,Func[string],Threading.Tasks.Task[int]]])

    foreach ($value in 'NaN', 'Infinity', '-Infinity', '0', '-1', '1e-99', '600.001', '1,5') {
        Assert-ProbeResult @('--duration-seconds', $value) 1
    }
    Assert-ProbeResult @('--private-unknown') 1
    Assert-ProbeResult @('--output') 1
    Assert-ProbeResult @('--quiet', '--quiet') 1
    Assert-ProbeResult @('--duration-seconds', '1', '--duration-seconds', '2') 1
    Assert-ProbeResult @('--output', 'artifacts/first.json', '--output', 'artifacts/second.json') 1
    foreach ($destination in @(
        'private-config.json', 'artifacts/../private-config.json', 'artifacts-alt/private-output.json',
        'artifacts/private-script.cs', 'artifacts/private-existing.json', 'artifacts/private-existing.json:private-stream.json',
        'artifacts/private-trailing./report.json', (Join-Path $source 'private-output.json')
    )) {
        Assert-ProbeResult @('--output', $destination) 1
    }
    $junction = Join-Path $reports 'private-link'
    $null = New-Item -ItemType Junction -Path $junction -Target $source
    try { Assert-ProbeResult @('--output', 'artifacts/private-link/new/private-output.json') 1 }
    finally { [IO.Directory]::Delete($junction) }
    $target = Join-Path $source 'private-target.json'
    [IO.File]::WriteAllText($target, 'preserve')
    $hardLink = Join-Path $reports 'private-hard-link.json'
    $null = New-Item -ItemType HardLink -Path $hardLink -Target $target
    Assert-ProbeResult @('--output', $hardLink) 1
    if ([IO.File]::ReadAllText((Join-Path $reports 'private-existing.json')) -ne 'preserve' -or
        [IO.File]::ReadAllText($target) -ne 'preserve' -or
        [IO.Directory]::GetFileSystemEntries($reports).Count -ne 2 -or
        [IO.Directory]::GetFileSystemEntries($fixture).Count -ne 3 -or
        [IO.Directory]::GetFileSystemEntries($source).Count -ne 1) {
        throw 'Rejected options changed the fixture.'
    }

    $custom = Join-Path $reports 'nested space/privé/private-report.json'
    Assert-ProbeResult @('--duration-seconds', '0.025', '--output', $custom, '--quiet') 2
    Assert-ProbeResult @('--duration-seconds', '0.025') 2
    Assert-ProbeResult @('--duration-seconds', '0.025') 2
    $defaults = [IO.Directory]::GetFiles((Join-Path $reports 'test-results'), 'telemetry-probe-*.json')
    if ($defaults.Count -ne 2) { throw 'Repeated default runs must preserve both reports.' }
    foreach ($file in @($custom) + $defaults) {
        $raw = [IO.File]::ReadAllText($file)
        $report = $raw | ConvertFrom-Json
        if ($raw -match 'private-|[a-z]:[\\/]|\.bin' -or $report.schemaVersion -ne 1 -or
            $report.status -ne 'no-valid-telemetry' -or $report.sampleCount -ne 0 -or
            $report.ipc.readError -ne 'FileMissing' -or $report.requestedDurationSeconds -ne 0.025) {
            throw 'The missing-input report must retain its schema and omit private details.'
        }
    }
}
finally {
    $context.Unload()
}

Write-Host 'PASS SIMULATION / DEMO probe options, report isolation, redaction and repeated missing-input runs.'
$global:LASTEXITCODE = 0
