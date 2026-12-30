[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$windowPath = Join-Path $root 'src/FPVChaseAndTag.NetworkTest/MainWindow.xaml'
[xml]$window = Get-Content -LiteralPath $windowPath -Raw
$ns = [Xml.XmlNamespaceManager]::new($window.NameTable)
$ns.AddNamespace('w', 'http://schemas.microsoft.com/winfx/2006/xaml/presentation')
$ns.AddNamespace('x', 'http://schemas.microsoft.com/winfx/2006/xaml')

$header = "/w:Window/w:DockPanel/w:Grid[@DockPanel.Dock='Top']"
$label = $window.SelectSingleNode("$header/w:Border/w:TextBlock[@x:Name='DemoLabel']", $ns)
if ($null -eq $label -or $label.GetAttribute('Text') -cne 'SIMULATION / DEMO' -or
    $null -ne $label.SelectSingleNode("ancestor-or-self::*[@Visibility and @Visibility!='Visible' or @Opacity and @Opacity!='1']") -or
    (Get-Content -LiteralPath "$windowPath.cs" -Raw) -match '\bDemoLabel\b') {
    throw 'Network Test must keep its SIMULATION / DEMO label visible above the scroller in every state.'
}

$status = $window.SelectSingleNode("/w:Window/w:DockPanel/w:ScrollViewer//w:TextBlock[@x:Name='StatusValue']", $ns)
if ($null -eq $status -or $status.GetAttribute('TextWrapping') -cne 'Wrap') {
    throw 'Network Test must wrap long connection results at the minimum window width.'
}

foreach ($relative in @('docs/network-test-guide.md', 'packaging/network-test/README-EN.txt')) {
    $text = Get-Content -LiteralPath (Join-Path $root $relative) -Raw
    if (-not $text.Contains('SIMULATION / DEMO')) {
        throw "Network Test is missing the synthetic traffic disclosure in $relative."
    }
}

Write-Host 'PASS SIMULATION / DEMO label, wrapped connection status and network harness documentation.'
$global:LASTEXITCODE = 0
