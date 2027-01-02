[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $OutputDirectory,

    [string] $ExecutablePath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
if ([string]::IsNullOrWhiteSpace($ExecutablePath)) {
    $ExecutablePath = Join-Path $projectRoot 'tests\FPVChaseAndTag.UiPreview\bin\Release\net10.0-windows\win-x64\FPVChaseAndTag.UiPreview.exe'
}

$executable = [System.IO.Path]::GetFullPath($ExecutablePath)
if (-not (Test-Path -LiteralPath $executable -PathType Leaf)) {
    throw "Test-only preview executable is missing. Build the Release solution first: $executable"
}

$output = [System.IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) {
    if (@(Get-ChildItem -LiteralPath $output -Force).Count -ne 0) {
        throw "Preview output directory is not empty; existing evidence will not be overwritten: $output"
    }
}
else {
    New-Item -ItemType Directory -Path $output | Out-Null
}

$expectedFiles = @(
    'windows-components.png'
    'windows-components-150.png'
    'network-runtime-initial.png'
    'network-runtime-150.png'
    'network-runtime-opened.png'
    'network-runtime-missing.png'
    'network-runtime-fallback.png'
    'main-window.png'
    'main-window-infection.png'
    'main-window-dpi-150.png'
    'main-window-update-available-dpi-150.png'
    'settings-update-notification-dpi-150.png'
    'settings-update-available-menu-dpi-150.png'
    'join-window.png'
    'join-window-dpi-150.png'
    'join-invalid-focused.png'
    'create-after-invalid-join.png'
    'ready-window.png'
    'game-running-window.png'
    'waiting-window.png'
    'connection-failed-window.png'
    'drone-profile-invalid-name-window.png'
    'drone-profile-numeric-name-window.png'
    'drone-profile-window.png'
    'drone-profile-preview-open.png'
    'drone-profile-preview-open-dpi-150.png'
    'connection-closed-finished-window.png'
    'waiting-window-dpi-125.png'
    'waiting-window-dpi-150.png'
    'waiting-window-dpi-175.png'
    'waiting-window-dpi-200.png'
    'waiting-window-dpi-250.png'
    'waiting-window-dpi-300.png'
    'waiting-window-dpi-400.png'
    'waiting-design-surface.png'
    'waiting-design-surface-dpi-125.png'
    'waiting-design-surface-dpi-150.png'
    'waiting-design-surface-dpi-175.png'
    'waiting-design-surface-dpi-200.png'
    'waiting-design-surface-dpi-250.png'
    'waiting-design-surface-dpi-300.png'
    'waiting-design-surface-dpi-400.png'
    'numeric-maximum-window.png'
    'overlay.png'
    'overlay-hud-running.png'
    'overlay-hud-countdown.png'
    'overlay-hud-avatars-only.png'
    'overlay-hud-gap-previous.png'
    'overlay-hud-victory.png'
    'overlay-hud-victory-ready.png'
    'overlay-hud-victory-progress.png'
    'overlay-hud-victory-rain.png'
    'overlay-hud-victory-ambient.png'
    'overlay-hud-defeat.png'
    'overlay-hud-draw.png'
    'overlay-hud-edit-top-left.png'
    'overlay-hud-edit-bottom-right.png'
    'overlay-hud-edit-hidden-selected.png'
    'overlay-hud-edit-transitions.png'
    'overlay-hud-edit-overlap.png'
    'overlay-hud-edit-guides.png'
    'overlay-infection-hunter.png'
    'overlay-infection-evader.png'
    'overlay-infection-captured.png'
    'overlay-infection-intermission-0.png'
    'overlay-infection-intermission-progress.png'
    'overlay-infection-intermission-preparing.png'
    'overlay-infection-final-victory.png'
    'overlay-infection-final-defeat.png'
    'overlay-infection-final-draw.png'
    'overlay-infection-players-2.png'
    'overlay-infection-players-3.png'
    'overlay-infection-players-8.png'
    'overlay-infection-intermission-dpi-125.png'
    'overlay-infection-intermission-dpi-150.png'
    'overlay-infection-intermission-dpi-175.png'
    'overlay-infection-intermission-dpi-200.png'
    'overlay-infection-intermission-dpi-250.png'
    'overlay-infection-intermission-dpi-300.png'
    'overlay-infection-intermission-dpi-400.png'
    'telemetry-setup.png'
    'telemetry-settings.png'
    'hud-editor-game.png'
    'hud-editor-game-content.png'
    'hud-editor-game-dpi-150.png'
    'hud-editor-result.png'
    'hud-editor-transitions.png'
    'hud-editor-overlap.png'
    'hud-editor-save-error.png'
    'hud-editor-reset.png'
    'application-settings.png'
    'application-settings-general-infection.png'
    'application-settings-game-rules.png'
    'application-settings-game-rules-time.png'
    'application-settings-game-rules-score-gap.png'
    'application-settings-game-rules-both-top.png'
    'application-settings-game-rules-both-bottom.png'
    'application-settings-game-rules-infection.png'
    'application-settings-interface.png'
    'application-settings-scale-150.png'
    'application-settings-audio.png'
    'application-settings-audio-volumes.png'
    'application-settings-telemetry.png'
    'application-settings-updates.png'
    'application-settings-diagnostics.png'
    'application-update-completed.png'
    'application-update-relaunch-failed.png'
    'application-update-failed.png'
    'help.png'
)

$quotedOutput = '"' + $output + '"'
$process = Start-Process `
    -FilePath $executable `
    -ArgumentList @('--render-previews', $quotedOutput) `
    -WindowStyle Hidden `
    -PassThru

if (-not $process.WaitForExit(60000)) {
    Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
    $null = $process.WaitForExit(5000)
    throw 'UI_RENDER_TIMEOUT The UI preview renderer exceeded its 60-second process timeout.'
}
$process.WaitForExit()

if ($process.ExitCode -ne 0) {
    . (Join-Path $projectRoot 'tests\UiPreviewAssertions.ps1')
    $failure = Get-PreviewFailureCode -RenderDirectory $output
    Write-Host $failure
    throw $failure
}

$actualFiles = @(Get-ChildItem -LiteralPath $output -Filter '*.png' -File | Select-Object -ExpandProperty Name)
$missingFiles = @($expectedFiles | Where-Object { $_ -notin $actualFiles })
$unexpectedFiles = @($actualFiles | Where-Object { $_ -notin $expectedFiles })
$emptyFiles = @(
    $expectedFiles |
        ForEach-Object { Get-Item -LiteralPath (Join-Path $output $_) -ErrorAction SilentlyContinue } |
        Where-Object { $_.Length -eq 0 } |
        Select-Object -ExpandProperty Name
)

if ($missingFiles.Count -ne 0 -or $unexpectedFiles.Count -ne 0 -or $emptyFiles.Count -ne 0) {
    throw "UI preview set is incomplete. Missing: [$($missingFiles -join ', ')]. Unexpected: [$($unexpectedFiles -join ', ')]. Empty: [$($emptyFiles -join ', ')]."
}

$expectedFiles | ForEach-Object { Join-Path $output $_ }
