[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSDefaultParameterValues['Get-Content:Encoding'] = 'utf8'

$root = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$appRoot = Join-Path $root 'src\FPVChaseAndTag.App'
$mainWindowXaml = Get-Content -LiteralPath (Join-Path $appRoot 'MainWindow.xaml') -Raw
$participantListXaml = Get-Content -LiteralPath (Join-Path $appRoot 'Views\ParticipantListView.xaml') -Raw
$participantListCode = Get-Content -LiteralPath (Join-Path $appRoot 'Views\ParticipantListView.xaml.cs') -Raw
$participantViewModel = Get-Content -LiteralPath (Join-Path $appRoot 'ViewModels\ParticipantViewModel.cs') -Raw
$dronePreviewXaml = Get-Content -LiteralPath (Join-Path $appRoot 'DronePreviewWindow.xaml') -Raw
$dronePreviewCode = Get-Content -LiteralPath (Join-Path $appRoot 'DronePreviewWindow.xaml.cs') -Raw
$latencyIndicatorXaml = Get-Content -LiteralPath (Join-Path $appRoot 'Views\LatencyIndicatorView.xaml') -Raw
$matchSettingsXaml = Get-Content -LiteralPath (Join-Path $appRoot 'Views\MatchSettingsView.xaml') -Raw
$mainXaml = @($mainWindowXaml, $participantListXaml, $latencyIndicatorXaml, $matchSettingsXaml) -join "`n"
$copyButtonXaml = [regex]::Match(
    $mainWindowXaml,
    '<Button x:Name="CopyInvitationButton"(?s:.*?)</Button>').Value
$pasteButtonXaml = [regex]::Match(
    $mainWindowXaml,
    '<Button x:Name="PasteInvitationButton"(?s:.*?)</Button>').Value
$overlayXaml = Get-Content -LiteralPath (Join-Path $appRoot 'OverlayHudWindow.xaml') -Raw
$themeXaml = Get-Content -LiteralPath (Join-Path $appRoot 'Resources\Theme.xaml') -Raw
$iconsXaml = Get-Content -LiteralPath (Join-Path $appRoot 'Resources\Icons.xaml') -Raw
$randomDiceSvg = Get-Content -LiteralPath (Join-Path $appRoot 'Assets\Random1Dice.svg') -Raw
$english = Get-Content -LiteralPath (Join-Path $appRoot 'Resources\Strings.en.xaml') -Raw
$overlayCode = Get-Content -LiteralPath (Join-Path $appRoot 'OverlayHudWindow.xaml.cs') -Raw
$startingBeam = Get-Content -LiteralPath (Join-Path $appRoot 'Controls\StartingBeam.cs') -Raw
$overlayViewModel = Get-Content -LiteralPath (Join-Path $appRoot 'ViewModels\OverlayHudViewModel.cs') -Raw
$overlayLayout = Get-Content -LiteralPath (Join-Path $appRoot 'Services\OverlayLayoutStore.cs') -Raw
$overlayService = Get-Content -LiteralPath (Join-Path $appRoot 'Services\OverlayService.cs') -Raw
$victoryCelebrationControl = Get-Content -LiteralPath (Join-Path $appRoot 'Controls\VictoryCelebrationLayer.cs') -Raw
$victoryCelebrationModel = Get-Content -LiteralPath (Join-Path $appRoot 'Gameplay\VictoryCelebrationModel.cs') -Raw
$evaderWingSvg = Get-Content -LiteralPath (Join-Path $appRoot 'Assets\Hud\evader-wing.svg') -Raw
$hunterTargetSvg = Get-Content -LiteralPath (Join-Path $appRoot 'Assets\Hud\hunter-target.svg') -Raw
$victoryTrophyAsset = Get-Item -LiteralPath (Join-Path $appRoot 'Assets\Hud\victory-trophy-laurels.png')
$defeatSkullAsset = Get-Item -LiteralPath (Join-Path $appRoot 'Assets\Hud\defeat-skull.png')
$defeatSkullHash = (Get-FileHash -LiteralPath $defeatSkullAsset.FullName -Algorithm SHA256).Hash
$appManifest = Get-Content -LiteralPath (Join-Path $appRoot 'app.manifest') -Raw
$previewRenderer = Get-Content -LiteralPath (Join-Path $appRoot 'Services\UiPreviewRenderer.cs') -Raw
$previewTool = Get-Content -LiteralPath (Join-Path $root 'tools\render-ui-previews.ps1') -Raw
$packageAppScript = Get-Content -LiteralPath (Join-Path $root 'tools\package-app.ps1') -Raw
$solution = Get-Content -LiteralPath (Join-Path $root 'FPVChaseAndTag.slnx') -Raw
$uiPreviewApp = Get-Content -LiteralPath (Join-Path $root 'tests\FPVChaseAndTag.UiPreview\App.xaml.cs') -Raw
$displayCatalogRenderer = Get-Content -LiteralPath (Join-Path $root 'tests\FPVChaseAndTag.UiPreview\UiPreviewRenderer.DisplayCatalog.cs') -Raw
$displayReportTool = Get-Content -LiteralPath (Join-Path $root 'tools\create-ui-display-report.ps1') -Raw
$latencyVariantsXaml = Get-Content -LiteralPath (Join-Path $root 'tests\FPVChaseAndTag.UiPreview\LatencyVariantsPreviewWindow.xaml') -Raw
$latencyVariantsCode = Get-Content -LiteralPath (Join-Path $root 'tests\FPVChaseAndTag.UiPreview\LatencyVariantsPreviewWindow.xaml.cs') -Raw
$telemetryXaml = Get-Content -LiteralPath (Join-Path $appRoot 'TelemetryWindow.xaml') -Raw
$telemetryConsentXaml = Get-Content -LiteralPath (Join-Path $appRoot 'TelemetryConsentWindow.xaml') -Raw
$telemetryConsentCode = Get-Content -LiteralPath (Join-Path $appRoot 'TelemetryConsentWindow.xaml.cs') -Raw
$interactionRenderer = Get-Content -LiteralPath (Join-Path $root 'tests\FPVChaseAndTag.UiPreview\UiPreviewRenderer.Interactions.cs') -Raw
$telemetryCode = Get-Content -LiteralPath (Join-Path $appRoot 'TelemetryWindow.xaml.cs') -Raw
$telemetryFailurePresenter = Get-Content -LiteralPath (Join-Path $appRoot 'Infrastructure\TelemetrySetupFailurePresenter.cs') -Raw
$settingsXaml = Get-Content -LiteralPath (Join-Path $appRoot 'SettingsWindow.xaml') -Raw
$settingsCode = Get-Content -LiteralPath (Join-Path $appRoot 'SettingsWindow.xaml.cs') -Raw
$hudEditorXaml = Get-Content -LiteralPath (Join-Path $appRoot 'HudEditorWindow.xaml') -Raw
$hudEditorCode = Get-Content -LiteralPath (Join-Path $appRoot 'HudEditorWindow.xaml.cs') -Raw
$hudEditorViewModel = Get-Content -LiteralPath (Join-Path $appRoot 'ViewModels\HudEditorViewModel.cs') -Raw
$overlayEditPreview = Get-Content -LiteralPath (Join-Path $appRoot 'ViewModels\OverlayEditPreviewViewModel.cs') -Raw
$hudEditorCoordinator = Get-Content -LiteralPath (Join-Path $appRoot 'Services\HudEditorCoordinator.cs') -Raw
$hudEditorPlacement = Get-Content -LiteralPath (Join-Path $appRoot 'Services\HudEditorWindowPlacementService.cs') -Raw
$helpXaml = Get-Content -LiteralPath (Join-Path $appRoot 'HelpWindow.xaml') -Raw
$appearanceService = Get-Content -LiteralPath (Join-Path $appRoot 'Services\AppearanceService.cs') -Raw
$overlayDisplayService = Get-Content -LiteralPath (Join-Path $appRoot 'Services\OverlayDisplayService.cs') -Raw
$trayIconService = Get-Content -LiteralPath (Join-Path $appRoot 'Services\TrayIconService.cs') -Raw
$runReportArchive = Get-Content -LiteralPath (Join-Path $appRoot 'Services\RunReportArchiveService.cs') -Raw
$mainViewModelShell = Get-Content -LiteralPath (Join-Path $appRoot 'ViewModels\MainViewModel.cs') -Raw
$mainViewModelPartials = @(Get-ChildItem -LiteralPath (Join-Path $appRoot 'ViewModels') -Filter 'MainViewModel.*.cs' -File |
    Sort-Object Name)
$mainViewModel = @(
    $mainViewModelShell
    $mainViewModelPartials | ForEach-Object { Get-Content -LiteralPath $_.FullName -Raw }
) -join "`n"
$appCode = Get-Content -LiteralPath (Join-Path $appRoot 'App.xaml.cs') -Raw
$publicServiceConfiguration = Get-Content -LiteralPath (Join-Path $appRoot 'Services\PublicServiceConfiguration.cs') -Raw
$steamDisplayNameProvider = Get-Content -LiteralPath (Join-Path $appRoot 'Services\SteamDisplayNameProvider.cs') -Raw
$avatarImageService = Get-Content -LiteralPath (Join-Path $appRoot 'Services\AvatarImageService.cs') -Raw
$localDroneProfileSource = Get-Content -LiteralPath (Join-Path $appRoot 'Services\LocalDroneProfileSource.cs') -Raw
$droneImageExtractor = Get-Content -LiteralPath (Join-Path $appRoot 'Services\DroneThumbnailExtractor.cs') -Raw
$mainCode = Get-Content -LiteralPath (Join-Path $appRoot 'MainWindow.xaml.cs') -Raw
$previewProject = Get-Content -LiteralPath (Join-Path $root 'tests\FPVChaseAndTag.UiPreview\FPVChaseAndTag.UiPreview.csproj') -Raw
$networkTestingProject = Get-Content -LiteralPath (Join-Path $root 'tests\FPVChaseAndTag.Networking.Testing\FPVChaseAndTag.Networking.Testing.csproj') -Raw
$telemetryTestingProject = Get-Content -LiteralPath (Join-Path $root 'tests\FPVChaseAndTag.Telemetry.Testing\FPVChaseAndTag.Telemetry.Testing.csproj') -Raw
$diagnosticExport = Get-Content -LiteralPath (Join-Path $appRoot 'Services\DiagnosticTraceExportService.cs') -Raw
$diagnosticTemporaryStorage = Get-Content -LiteralPath (Join-Path $appRoot 'Services\DiagnosticTemporaryStorage.cs') -Raw
$diagnosticTrace = Get-Content -LiteralPath (Join-Path $root 'src\FPVChaseAndTag.Integration\PrivateMatchDiagnosticTrace.cs') -Raw
$diagnosticJournal = Get-Content -LiteralPath (Join-Path $root 'src\FPVChaseAndTag.Integration\PrivateMatchDiagnosticJournal.cs') -Raw
$localSettings = Get-Content -LiteralPath (Join-Path $appRoot 'Services\LocalSettings.cs') -Raw
$applicationUpdateService = Get-Content -LiteralPath (Join-Path $appRoot 'Services\ApplicationUpdateService.cs') -Raw
$updaterProject = Get-Content -LiteralPath (Join-Path $root 'src\FPVChaseAndTag.Updater\FPVChaseAndTag.Updater.csproj') -Raw
$updaterProgram = Get-Content -LiteralPath (Join-Path $root 'src\FPVChaseAndTag.Updater\Program.cs') -Raw
$updaterProtocol = Get-Content -LiteralPath (Join-Path $root 'src\FPVChaseAndTag.Updates\PortableUpdaterProtocol.cs') -Raw
$exceptionBoundary = Get-Content -LiteralPath (Join-Path $appRoot 'Infrastructure\AppExceptionBoundary.cs') -Raw
$authenticodeVerifier = Get-Content -LiteralPath (Join-Path $root 'src\FPVChaseAndTag.Updates\InstallerAuthenticodeVerifier.cs') -Raw
$applicationUpdateXaml = Get-Content -LiteralPath (Join-Path $appRoot 'ApplicationUpdateWindow.xaml') -Raw
$applicationUpdateCode = Get-Content -LiteralPath (Join-Path $appRoot 'ApplicationUpdateWindow.xaml.cs') -Raw
$applicationUpdateResultXaml = Get-Content -LiteralPath (Join-Path $appRoot 'ApplicationUpdateResultWindow.xaml') -Raw
$applicationUpdateResultCode = Get-Content -LiteralPath (Join-Path $appRoot 'ApplicationUpdateResultWindow.xaml.cs') -Raw
$informationMarkPath = Join-Path $appRoot 'Assets\UpdateStatus\info-mark-gentleface.svg'
$informationMarkSvg = Get-Content -LiteralPath $informationMarkPath -Raw
$informationMarkHash = (Get-FileHash -LiteralPath $informationMarkPath -Algorithm SHA256).Hash
$thirdPartyNotices = Get-Content -LiteralPath (Join-Path $root 'THIRD_PARTY_NOTICES.md') -Raw
$assetProvenance = Get-Content -LiteralPath (Join-Path $root 'docs\legal\asset-provenance.md') -Raw
$gentlefaceLicense = Get-Content -LiteralPath (Join-Path $root 'third_party\GENTLEFACE-LICENSE.txt') -Raw
$pendingApplicationUpdateStore = Get-Content -LiteralPath (Join-Path $appRoot 'Services\PendingApplicationUpdateStore.cs') -Raw
$telemetryInstallationManager = Get-Content -LiteralPath (Join-Path $root 'src\FPVChaseAndTag.Installation\TelemetryInstallationManager.cs') -Raw
$roleAudioService = Get-Content -LiteralPath (Join-Path $appRoot 'Services\RoleAudioService.cs') -Raw
$roleAudioFiles = @(Get-ChildItem -LiteralPath (Join-Path $appRoot 'Assets\Audio') -Filter '*.wav' -File)
$resultAudioFiles = @(Get-ChildItem -LiteralPath (Join-Path $appRoot 'Assets\Audio\Results') -Filter '*.wav' -File)
$audioPageXaml = [regex]::Match($settingsXaml, 'x:Name="AudioPage"(?s:.*?)x:Name="TelemetryPage"').Value
$designSystem = Get-Content -LiteralPath (Join-Path $root 'docs\ui-design-system.md') -Raw
$appProject = Get-Content -LiteralPath (Join-Path $appRoot 'FPVChaseAndTag.App.csproj') -Raw
$localizationService = Get-Content -LiteralPath (Join-Path $appRoot 'Services\LocalizationService.cs') -Raw
$appCSharp = (Get-ChildItem -LiteralPath $appRoot -Filter '*.cs' -Recurse |
    ForEach-Object { Get-Content -LiteralPath $_.FullName -Raw }) -join "`n"
$comboBoxItemStyle = [regex]::Match($themeXaml, '<Style TargetType="ComboBoxItem">(?s:.*?)</Style>').Value
$invitationInputStyle = [regex]::Match($themeXaml, '<Style x:Key="InvitationInputTextBoxStyle"(?s:.*?)</Style>').Value
$fieldLabelStyle = [regex]::Match($themeXaml, '<Style x:Key="FieldLabelStyle"(?s:.*?)</Style>').Value
$unitTextStyle = [regex]::Match($themeXaml, '<Style x:Key="UnitTextStyle"(?s:.*?)</Style>').Value
$hostNumericStyle = [regex]::Match($themeXaml, '<Style x:Key="HostNumericTextBoxStyle"(?s:.*?)</Style>').Value
$numericSurfaceStyle = [regex]::Match($themeXaml, '<Style x:Key="NumericStepperSurfaceStyle"(?s:.*?)</Style>').Value
$hostStepStyle = [regex]::Match($themeXaml, '<Style x:Key="HostStepButtonStyle"(?s:.*?)</Style>').Value
$closeCaptionStyle = [regex]::Match($themeXaml, '<Style x:Key="CloseCaptionButtonStyle"(?s:.*?)</Style>').Value
$leaderboardWidgetXaml = [regex]::Match($overlayXaml, 'x:Name="LeaderboardWidget"(?s:.*?)x:Name="PersonalTimerWidget"').Value
$personalTimerXaml = [regex]::Match($overlayXaml, 'x:Name="PersonalTimerWidget"(?s:.*?)x:Name="LocalRoleWidget"').Value
$localRoleWidgetXaml = [regex]::Match($overlayXaml, 'x:Name="LocalRoleWidget"(?s:.*?)x:Name="PlayersWidget"').Value
$finalResultXaml = [regex]::Match($overlayXaml, 'x:Name="FinalResultBody"(?s:.*?)x:Name="FinalResultSelectionOutline"').Value
$overlayAccentBorderThickness = [regex]::Match($themeXaml, '<Thickness x:Key="OverlayAccentBorderThickness">([^<]+)</Thickness>').Groups[1].Value.Trim()
$overlayAccentStrokeThickness = [regex]::Match($themeXaml, '<sys:Double x:Key="OverlayAccentStrokeThickness">([^<]+)</sys:Double>').Groups[1].Value.Trim()

function Assert-True {
    param([bool] $Condition, [string] $Message)
    if (-not $Condition) {
        throw $Message
    }
}

function Get-ResourceKeys {
    param([string] $Content)
    return [regex]::Matches($Content, 'x:Key="([^"]+)"') |
        ForEach-Object { $_.Groups[1].Value } |
        Sort-Object -Unique
}

$englishKeys = @(Get-ResourceKeys $english)
Assert-True ($englishKeys.Count -ge 30) 'The English UI resource set is unexpectedly incomplete.'
$languageFiles = @(Get-ChildItem -LiteralPath (Join-Path $appRoot 'Resources') -Filter 'Strings.*.xaml')
Assert-True ($languageFiles.Count -eq 1 -and $languageFiles[0].Name -eq 'Strings.en.xaml' -and
             $mainXaml -notmatch 'LanguageCombo|Assets/Flags/' -and
             $mainCode -notmatch 'LanguageChanged|LanguageComboPreviewMouseWheel' -and
             $localSettings -notmatch '\bLanguage\b') 'The initial release must ship only the canonical English resource set and no language selector.'

Assert-True ($mainXaml -match 'Width="760" Height="780"' -and
             $mainXaml -match 'MinWidth="760" MinHeight="780" MaxWidth="760" MaxHeight="780"') 'The desktop app should use the compact fixed 760x780 frame.'
Assert-True ($mainWindowXaml -match '<views:ParticipantListView(?: x:Name="ParticipantList")? />' -and
             $mainWindowXaml -match '<views:MatchSettingsView />' -and
             $mainWindowXaml -notmatch '<ItemsControl ItemsSource="\{Binding Participants\}"' -and
             $mainWindowXaml -notmatch 'SelectedIndex="\{Binding SelectedChaserIndex' -and
             $participantListXaml -match '<ItemsControl ItemsSource="\{Binding Participants\}"' -and
             $matchSettingsXaml -match 'SelectedIndex="\{Binding SelectedChaserIndex') 'Large lobby sections must remain isolated in reusable XAML components without duplicating their content in the window shell.'
Assert-True ($mainWindowXaml -notmatch 'ApplicationVersionBadgeText|Installed version' -and
             $mainCode -notmatch 'ApplicationVersionBadgeText|Installed application version') 'The temporary release-verification badge must not remain in the normal main header.'
Assert-True (($mainViewModelPartials.Name -contains 'MainViewModel.Diagnostics.cs') -and
             ($mainViewModelPartials.Name -contains 'MainViewModel.GameControl.cs') -and
             ($mainViewModelPartials.Name -contains 'MainViewModel.Overlay.cs') -and
             $mainViewModelShell -notmatch 'private async Task ExportDiagnosticsAsync' -and
             $mainViewModelShell -notmatch 'private async Task RestartUncrashedAsync' -and
             $mainViewModelShell -notmatch 'private void ToggleOverlay\(') 'The lobby view model must keep diagnostics, game-process control and overlay presentation in responsibility-specific partials.'
Assert-True ($mainXaml -match 'MinWidth="760".*MaxWidth="760"') 'The desktop app width must remain fixed.'
Assert-True ($mainXaml -match 'ResizeMode="NoResize"') 'The selected lobby shell must not resize.'
Assert-True ($appearanceService -match 'WrapContentInViewport' -and
             $appearanceService -match 'HorizontalScrollBarVisibility = ScrollBarVisibility\.Auto' -and
             $appearanceService -match 'VerticalScrollBarVisibility = ScrollBarVisibility\.Auto' -and
             $appearanceService -match 'CalculateViewport' -and
             $appearanceService -notmatch 'Math\.Max\(0\.5d') 'Fixed windows must expose a bounded scroll viewport instead of shrinking the entire interface to fifty percent.'
Assert-True ($mainXaml -notmatch 'WindowState="Maximized"') 'The desktop app must not default to full screen.'
Assert-True ($mainXaml -notmatch 'MaximizeWindow|RestoreWindow|&#xE922;') 'The fixed lobby must not expose a maximize control.'
Assert-True ($mainXaml -match '(Background|Fill)="\{StaticResource WindowBrush\}"') 'The desktop content needs an explicit dark background.'
Assert-True (($mainXaml + $themeXaml) -notmatch 'LinearGradientBrush|RadialGradientBrush') 'The restrained UI must not use gradients.'
Assert-True ($mainXaml -match 'SlidingSegmentStyle' -and $mainXaml -match 'SessionModeIndicator' -and
             $mainXaml -match 'SessionModeChecked') 'Create and Join must use the animated fully rounded selector.'
Assert-True ($participantListXaml -notmatch 'ToggleReadyCommand' -and
             $participantListXaml -match 'ReadyStatusText' -and
             $mainWindowXaml -match 'Content="\{Binding PrimaryActionText\}" Command="\{Binding PrimaryActionCommand\}"') 'Every player row must expose informational readiness while the footer owns the local action.'
Assert-True ($mainXaml -notmatch 'Text="\{DynamicResource PlayerColumn\}"' -and
             $mainXaml -notmatch 'Text="\{Binding PlayerStatusColumnText\}"') 'The player list must not waste space on column headers.'
Assert-True ($mainXaml -match 'LocalLabelText' -and
             $mainXaml -match '<ImageBrush ImageSource="\{Binding AvatarSource\}"' -and
             $mainXaml -match 'ScaleX="1\.08"' -and
             ([regex]::Matches($mainXaml, '<Grid Width="36" Height="36" HorizontalAlignment="Center" VerticalAlignment="Center">')).Count -ge 2 -and
             $mainXaml -match '<Ellipse Width="36" Height="36" HorizontalAlignment="Center" VerticalAlignment="Center">' -and
             $mainXaml -match '<Viewbox Width="18" Height="12"(?s:.*?)HorizontalAlignment="Center" VerticalAlignment="Top"' -and
             $mainXaml -match 'VerticalAlignment="Top"(?s:.*?)Margin="0,-3,0,0"' -and
             $mainXaml -match 'M 1,2\.5 L 5,5\.2 L 10,0\.8 L 15,5\.2 L 19,2\.5' -and
             $mainXaml -match 'Panel\.ZIndex="3" ClipToBounds="False"' -and
             $mainXaml -match 'Binding IsHost.*Value="True"(?s:.*?)StrokeThickness" Value="2\.5"' -and
             $mainXaml -match '<Grid Grid\.Row="1" Grid\.Column="0" Width="44" Height="44" HorizontalAlignment="Left"' -and
             ([regex]::Matches($mainXaml, '<Grid Height="64" Margin="28,0,28,0">')).Count -ge 2 -and
             $mainXaml -match 'Grid\.ColumnSpan="4"') 'Player rows must use a true circular avatar crop, a thicker host ring with a centered unclipped twelve-o-clock crown, equal row spacing, aligned names and compact separators.'
Assert-True ($participantListXaml -notmatch '<ColumnDefinition Width="80" />' -and
             $participantListXaml -match '<ColumnDefinition Width="44" />' -and
             $participantListXaml -match '<local:LatencyIndicatorView Grid\.Row="1" Grid\.Column="4"' -and
             ([regex]::Matches($latencyIndicatorXaml, 'Tag="\{Binding LatencyBar[1-3]Active\}"')).Count -eq 3 -and
             ([regex]::Matches($latencyIndicatorXaml, '<ColumnDefinition Width="2" />')).Count -eq 2 -and
             $latencyIndicatorXaml -match 'Width="42" Height="40"' -and
             $latencyIndicatorXaml -match '<StackPanel VerticalAlignment="Center">' -and
             $latencyIndicatorXaml -match '<TranslateTransform Y="3" />' -and
             $latencyIndicatorXaml -match 'Text="\{Binding LatencyDisplayText\}"(?s:.*?)Margin="0,3,0,0"' -and
             $latencyIndicatorXaml -match 'AutomationProperties\.Name="\{Binding LatencyAccessibilityText\}"' -and
             $latencyIndicatorXaml -match 'Text="\{Binding LatencyDisplayText\}"' -and
             $themeXaml -match 'x:Key="LatencyExcellentColor">#00CF65<' -and
             $themeXaml -match 'x:Key="LatencyCriticalColor">#C53145<' -and
             $english -match 'x:Key="LatencyAccessibilityFormat">Ping to host: \{0\} milliseconds, \{1\}\.<' -and
             $english -match 'x:Key="LatencyHostAccessibilityFormat">Average ping to connected players: \{0\} milliseconds, \{1\}\.<') 'The lobby must place an evenly spaced three-bar latency indicator after status with its small value below.'
Assert-True ($participantListXaml -match 'Image Source="\{Binding DroneImageSource\}"' -and
             $participantListXaml -match 'Source="/FPVChaseAndTag;component/Assets/AppMarkWhite\.png"\s+Stretch="Uniform" Margin="7" Opacity="0\.62"' -and
             $participantListXaml -match 'Text="\{Binding DroneDisplayText\}"' -and
             $participantListXaml -match 'Text="\{Binding DroneDisplayText\}" FontSize="16"(?s:.*?)Foreground="\{StaticResource TextBrush\}"' -and
             $participantListXaml -notmatch 'Tag radius|&#xE7C4;' -and
             $mainViewModel -match 'SetLocalDroneProfile' -and
             $mainViewModel -match 'progress\.DroneProfile' -and
             $mainViewModel -match 'ApplyReceivedDroneProfile' -and
             $mainViewModel -match 'ResetLocalDroneProfileSource' -and
             $english -match 'x:Key="DroneProfileWaiting">Waiting for drone<') 'Participant rows must present current local and received drone identities or the neutral waiting state.'
$createRoomMethod = [regex]::Match(
    $mainViewModelShell,
    '(?ms)^    private async Task CreateSessionCoreAsync\(.*?(?=^    private async Task JoinSessionAsync\()').Value
$joinRoomMethod = [regex]::Match(
    $mainViewModelShell,
    '(?ms)^    private async Task JoinSessionAsync\(.*?(?=^    private async Task ObserveSessionAsync\()').Value
Assert-True ($mainCode -match 'ensureNetworkRuntime: \(\) => NetworkRuntimeWindow\.EnsureAvailable\(this\)' -and
             $createRoomMethod -match '(?s)if \(!_ensureNetworkRuntime\(\)\)\s*\{\s*return;\s*\}.*?await StopSessionAsync\(\).*?PrivateMatchGroupHostCoordinator\.CreateAsync' -and
             $joinRoomMethod -match '(?s)if \(_enableNetwork && !_ensureNetworkRuntime\(\)\)\s*\{\s*return;\s*\}.*?_invitationAttempts\.TryRegister\(invitation\)') 'Missing runtime must not consume a code, tear down a room or start a connection.'
$initializeRoomControlMethod = [regex]::Match(
    $mainViewModel,
    '(?ms)^    private PrivateMatchSessionControl InitializeSessionControl\(\).*?(?=^    private void PublishLocalDroneProfile\()').Value
Assert-True ($createRoomMethod -match 'var sessionControl = InitializeSessionControl\(\);(?s:.*?)_groupHostSession\.RunAsync\((?s:.*?)\bsessionControl,' -and
             $joinRoomMethod -match 'var sessionControl = InitializeSessionControl\(\);(?s:.*?)PrivateMatchGroupClientSession\.RunAsync\((?s:.*?)\bsessionControl,' -and
             $joinRoomMethod -match 'PrivateMatchClientSession\.RunAsync\((?s:.*?)control: sessionControl,' -and
             $initializeRoomControlMethod -match 'new PrivateMatchSessionControl(?s:.*?)PublishLocalDroneProfile\(\);') 'New host and join rooms must publish the existing selection to their fresh control before starting transport.'
Assert-True ($participantListXaml -match 'IsEnabled="\{Binding HasPreviewImage\}"' -and
             $participantListXaml -match 'AutomationProperties\.AutomationId="DronePreviewButton"' -and
             $participantListXaml -match 'AutomationProperties\.Name="\{Binding DroneDisplayText\}"' -and
             $participantListXaml -match 'Click="OpenDronePreview"' -and
             $participantListCode -match 'new DronePreviewWindow\(participant\)' -and
             $participantListCode -match 'Owner = Window\.GetWindow\(this\)' -and
             $participantListCode -match '_dronePreviewWindow\.SetParticipant' -and
             $participantListCode -match '_dronePreviewWindow\.Activate\(\)' -and
             $participantViewModel -match 'public ImageSource\? PreviewImageSource => _dronePreviewImageSource \?\? DroneImageSource' -and
             $participantViewModel -match 'public bool HasPreviewImage => PreviewImageSource is not null' -and
             $participantViewModel -match 'DroneThumbnailCache\.TryDecodeLocalPreview' -and
             $dronePreviewXaml -match 'Width="184" Height="184"' -and
             $dronePreviewXaml -match 'Width="192" Height="192" Padding="3"' -and
             $dronePreviewXaml -match 'Margin="32,36,32,20"' -and
             $dronePreviewXaml -match 'Source="\{Binding PreviewImageSource\}"' -and
             $dronePreviewXaml -match 'RenderOptions\.BitmapScalingMode="HighQuality"' -and
             $dronePreviewXaml -match 'Stretch="Uniform"' -and
             $dronePreviewXaml -match 'ShowInTaskbar="False"' -and
             $dronePreviewXaml -match 'Style="\{StaticResource CloseCaptionButtonStyle\}"' -and
             $dronePreviewCode -match 'AppearanceService\.Register\(this, DesignWidth, DesignHeight, Close\)' -and
             $dronePreviewCode -match 'PropertyChanged \+= ParticipantPropertyChanged' -and
             $dronePreviewCode -match '!_participant\.HasPreviewImage(?s:.*?)Close\(\)' -and
             $english -match 'x:Key="DronePreviewTitle">Drone preview<' -and
             $english -match 'x:Key="DronePreviewOpenHelp">Open a larger drone image\.<') 'A keyboard-accessible thumbnail button must reuse one owned non-modal high-quality drone preview with standard close and Escape behavior.'
Assert-True ($mainXaml -match 'Text="\?"' -and
             $mainXaml -match 'Text="\{DynamicResource WaitingForPlayer\}"' -and
             $mainXaml -match 'Text="\{Binding WaitingDots\}"' -and
             ([regex]::Matches($mainXaml, 'FontStyle="Italic"')).Count -ge 3 -and
             ([regex]::Matches($mainXaml, ('Text="' + [char]0x2014 + '"'))).Count -ge 1 -and
             $mainXaml -match 'AlternationCount="8"' -and
             $participantListXaml -match 'Binding AnimationsEnabled' -and
             ([regex]::Matches($participantListXaml, 'Fill="\{StaticResource LatencyUnknownBrush\}"')).Count -ge 3) 'A missing friend must keep a circular question-mark slot, restrained waiting text and a reduced-motion-aware three-bar latency skeleton without trailing separators.'
Assert-True ($mainXaml -match 'Text="\{Binding DisplayName\}"(?s:.*?)Foreground="\{StaticResource TextBrush\}"' -and
             $mainXaml -notmatch 'Binding="\{Binding IsHost\}" Value="True"(?s:.*?)Foreground.*AccentBrush' -and
             $mainXaml -match 'Width="88" TextAlignment="Center"') 'Names must keep their original alignment and participant status must remain compact.'
Assert-True ($participantListXaml -match '<Setter Property="Foreground" Value="\{StaticResource TextBrush\}" />' -and
             $participantListXaml -match 'DataTrigger Binding="\{Binding IsReady\}" Value="True"(?s:.*?)SuccessBrush' -and
             $mainViewModel -match 'LocalParticipant\.IsReady \? "Ready" : "NotReady"' -and
             ($english + $mainViewModel) -notmatch 'CancelReady') 'Readiness must be non-interactive white Not ready or green Ready text in player rows.'
Assert-True ($mainViewModel -match 'HasActiveReadyGroup =>(?s:.*?)Participants\.Count >= 2(?s:.*?)_diagnostics is \{ Connected: true \}(?s:.*?)_sessionTask is \{ IsCompleted: false \}' -and
             $mainViewModel -match 'CanToggleReady =>(?s:.*?)HasActiveReadyGroup' -and
             $themeXaml -match '<Trigger Property="IsEnabled" Value="False">(?s:.*?)Opacity" Value="0\.4"') 'Ready must stay disabled and visibly gray without a live multi-participant group.'
Assert-True ($mainViewModel -match 'RefreshChaserOptions' -and
             $mainViewModel -match 'PrivateMatchOptions\.RandomHunterId' -and
             $mainViewModel -match 'Participants(?s:.*?)Select\(participant => new ChaserOptionViewModel' -and
             $mainViewModel -match 'BuildChaserOptions' -and
             $mainXaml -match 'Source="\{StaticResource RandomDiceIcon\}"' -and
             $iconsXaml -match 'x:Key="RandomDiceIcon"' -and
             $iconsXaml -match 'M47\.895,88\.097' -and
             $randomDiceSvg -match 'viewBox="0 0 256 256"' -and
             $mainXaml -match 'x:Name="PlayerOption"(?s:.*?)HorizontalAlignment="Left"' -and
             $mainXaml -match 'Binding="\{Binding IsRandom\}" Value="True"') 'The chaser selector must use the licensed white Random 1dice vector, left-align player names, place Random last and offer every participant.'
Assert-True ($mainXaml -match 'CaptionHeight="32"' -and $mainCode -match 'DragMove\(\)' -and
             $mainXaml -match 'MouseLeftButtonDown="TitleBarMouseLeftButtonDown"') 'The compact integrated header must provide native and explicit drag regions.'
Assert-True ($appearanceService -match 'KeyboardNavigation\.SetTabNavigation\(window, KeyboardNavigationMode\.None\)' -and
             $appearanceService -match 'e\.Key == Key\.System && e\.SystemKey == Key\.Space' -and
             $appearanceService -match 'SystemCommands\.ShowSystemMenu' -and
             $appearanceService -match 'e\.Key != Key\.Escape' -and
             $appearanceService -notmatch 'Key\.F4' -and
             $themeXaml -match 'x:Key="ControlFocusVisualStyle"(?s:.*?)<ControlTemplate\s*/>' -and
             $themeXaml -notmatch 'ControlFocusVisualStyle(?s:.*?)(StrokeDashArray|Stroke="\{DynamicResource FocusBrush\}")') 'Tab traversal and focus outlines must stay disabled while Escape, Alt+Space and the native Alt+F4 path remain keyboard-operable.'
Assert-True (([regex]::Matches(($mainXaml + $settingsXaml + $telemetryXaml + $helpXaml + $applicationUpdateXaml), 'AutomationProperties\.Name=')).Count -ge 10 -and
             $mainXaml -match 'AutomationProperties\.Name="\{DynamicResource Minimize\}"' -and
             $mainXaml -match 'AutomationProperties\.Name="\{DynamicResource ApplicationSettings\}"' -and
             $mainXaml -match 'TextTrimming="CharacterEllipsis"(?s:.*?)ToolTip="\{Binding DisplayName\}"' -and
             ($mainXaml + $settingsXaml + $telemetryXaml + $applicationUpdateXaml) -match 'AutomationProperties\.LiveSetting="Polite"') 'Icon-only actions, long participant names and changing status text must expose useful UI Automation information.'
Assert-True ($closeCaptionStyle -match 'Margin="0,1,1,0"' -and
             $closeCaptionStyle -match 'CornerRadius="0,9,0,0"' -and
             $closeCaptionStyle -match 'SnapsToDevicePixels="False"' -and
             $closeCaptionStyle -notmatch '<Setter Property="(Width|Height)"') 'The close-button hover surface must stay inside the rounded window frame without shrinking its edge hit target.'
Assert-True ($mainXaml -notmatch 'LayoutInspector' -and
             $mainCode -notmatch 'MainWindowPreviewKeyDown|SetLayoutInspectorForPreview|ModifierKeys\.Control \| ModifierKeys\.Shift') 'The primary application must not expose the development layout inspector.'
Assert-True ($mainXaml -match '<RowDefinition Height="262" />' -and
             $mainXaml -match '<RowDefinition Height="158" />' -and
             $mainXaml -match 'VerticalScrollBarVisibility="Auto"' -and
             ([regex]::Matches($mainXaml, 'Height="64" Margin="28,0,28,0"')).Count -ge 2) 'The fixed player viewport must reserve aligned rows, use symmetric insets and scroll when full.'
Assert-True ($mainXaml -match 'SelectedChaserIndex') 'The host must be able to select the initial chaser.'
Assert-True ($mainXaml -match 'Width="88" TextAlignment="Center" HorizontalAlignment="Center" VerticalAlignment="Center"') 'Player states must use a stable compact centered status column.'
Assert-True ($mainXaml -match 'ShowPlayerRoles' -and $mainXaml -match 'Text="\{Binding RoleText\}"' -and
             $mainViewModel -match 'ShouldShowPlayerRoles') 'Active and finished matches must replace Ready status with authoritative roles.'
Assert-True ($mainXaml -match 'ToolTip="\{DynamicResource CooldownHelp\}"' -and
             $mainXaml -match 'Text="\{DynamicResource Seconds\}"' -and
             $english -match 'x:Key="Cooldown">Re-tag delay<') 'The re-tag delay must use a compact inline unit in English.'
Assert-True ($mainXaml -match 'PasteInvitationCommand' -and $mainXaml -match 'InvitationSurfaceStyle' -and
             $themeXaml -match 'IsInvitationInputInvalid' -and $themeXaml -match 'DangerSurfaceBrush') 'Join must provide one-click paste and a neutral-empty/error-invalid field.'
Assert-True ($mainXaml -match 'Style="\{StaticResource InvitationInputTextBoxStyle\}"' -and
             $invitationInputStyle -match 'Background" Value="Transparent"' -and
             $invitationInputStyle -match 'FocusVisualStyle" Value="\{x:Null\}"' -and
             $invitationInputStyle -match 'PART_ContentHost' -and
             $invitationInputStyle -notmatch 'TextBoxSurface|SelectedSurfaceBrush|RadiusX|RadiusY') 'The join invitation editor must expose only text and the caret so focus cannot add a blue rounded surface over neutral or invalid state colors.'
Assert-True ($mainXaml -match 'Style="\{StaticResource InlineSectionLabelStyle\}"(?s:.*?)InvitationSurfaceStyle' -and
             $mainXaml -match 'ColumnDefinition Width="Auto"' -and
             $mainXaml -match 'EmbeddedPasteButtonStyle' -and
             $themeXaml -match '<CornerRadius x:Key="LeadingActionCornerRadius">12,0,0,12</CornerRadius>' -and
             $themeXaml -match 'CornerRadius="\{StaticResource LeadingActionCornerRadius\}"' -and
             $themeXaml -notmatch 'PasteBorder(?s:.*?)Margin="\{StaticResource LeadingActionInset\}"' -and
             $themeXaml -notmatch 'InvitationOutlineStyle' -and
             $themeXaml -match 'InvitationSurfaceStyle(?s:.*?)Fill" Value="\{StaticResource SurfaceRaisedBrush\}"(?s:.*?)RadiusX" Value="12"' -and
             ([regex]::Matches($mainXaml, 'Style="\{StaticResource InvitationSurfaceStyle\}"')).Count -eq 2 -and
             $mainXaml -match 'RefreshSessionCommand' -and
             ([regex]::Matches($mainXaml, 'Style="\{StaticResource QuietButtonStyle\}"')).Count -ge 2) 'Invitation rows must reserve dynamic localized label width and expose flush neutral Paste, Join, Copy and room-refresh actions.'
Assert-True ($mainWindowXaml -match 'IsCopyConfirmed' -and
             $mainWindowXaml -match 'IsPasteConfirmed' -and
             ([regex]::Matches($mainWindowXaml, 'Text="&#xE73E;"')).Count -ge 2 -and
             $copyButtonXaml -match 'Style="\{StaticResource QuietButtonStyle\}"' -and
             $copyButtonXaml -match 'x:Name="CopyConfirmationIcon"' -and
             $copyButtonXaml -notmatch 'SuccessBrush|OnAccentBrush|<Path|Storyboard|Animation' -and
             $pasteButtonXaml -match 'Style="\{StaticResource EmbeddedPasteButtonStyle\}"' -and
             $pasteButtonXaml -match 'x:Name="PasteActionIcon"' -and
             $pasteButtonXaml -match 'x:Name="PasteConfirmationIcon"' -and
             $pasteButtonXaml -notmatch 'SuccessBrush|OnAccentBrush|<Path|Storyboard|Animation' -and
             $mainWindowXaml -match 'IsJoinConnectionPending' -and
             ([regex]::Matches($mainWindowXaml, '<Ellipse Width="7" Height="7"')).Count -eq 3 -and
             $mainWindowXaml -match 'Binding AnimationsEnabled' -and
             ([regex]::Matches($mainWindowXaml, '<RemoveStoryboard BeginStoryboardName="JoinDot')).Count -eq 3 -and
             $participantListXaml -match '<RemoveStoryboard BeginStoryboardName="WaitingLatencyPulse"' -and
             $settingsCode -match '_mainViewModel\.RefreshAnimationPreference\(\)' -and
             $mainViewModel -match 'ClipboardFeedbackDuration = TimeSpan\.FromSeconds\(1\)' -and
             $mainViewModel -match 'IsJoinConnectionPending => IsJoinMode') 'Copy and Paste must show only a one-second neutral check, while Join exposes a real connection-bound three-dot state whose clocks stop and react immediately to reduced motion.'
Assert-True ($mainWindowXaml -notmatch 'Text="\{Binding MatchGuidanceText\}"' -and
             $mainWindowXaml -match 'Text="\{Binding ConnectionSummary\}"' -and
             $mainWindowXaml -match 'MaxWidth="296"(?s:.*?)Text="\{Binding ConnectionSummary\}"(?s:.*?)TextWrapping="NoWrap"' -and
             $mainWindowXaml -match 'ToolTip="\{Binding ConnectionDetails\}" ToolTipService\.ShowOnDisabled="True"') 'The footer must keep connection state to one compact line and move technical detail out of the visible layout.'
Assert-True ($mainWindowXaml -notmatch 'ItemsSource="\{Binding GroupInvitationSlots\}"|SelectedInvitationSlotIndex' -and
             $mainWindowXaml -match 'Grid\.Column="1" Text="\{Binding InvitationCode\}"') 'Create mode must show one directly copyable invitation without an unexplained slot selector.'
Assert-True ($matchSettingsXaml -notmatch 'AdvancedRulesToggle|AdvancedRulesPopup|Session &amp; Easy Hunter' -and
             $settingsXaml -match 'x:Name="GameRulesNav"' -and
             $settingsXaml -match 'x:Name="GameRulesPage"' -and
             $settingsXaml -match 'SelectedItem="\{Binding SelectedGameMode' -and
             $settingsXaml -match 'SelectedItem="\{Binding MaximumPlayers' -and
             $settingsXaml -match 'IsChecked="\{Binding EasyHunterEnabled' -and
             $settingsXaml -match 'Text="\{Binding EasyHunterMaximumRadius' -and
             $settingsXaml -match 'Text="\{Binding EasyHunterRampSeconds' -and
             $settingsXaml -match 'IsChecked="\{Binding ScoreGapEasyHunterEnabled' -and
             $settingsXaml -match 'Text="\{Binding ScoreGapEasyHunterMaximumRadius' -and
             $settingsXaml -match 'Text="\{Binding ScoreGapEasyHunterFullAssistSeconds' -and
             $english -match 'Easy Hunter — time in role' -and
             $english -match 'Easy Hunter — score gap') 'Session format and both independent Easy Hunter controls must live only on their dedicated Settings page.'
Assert-True ($themeXaml -match '<CornerRadius x:Key="ButtonCornerRadius">12</CornerRadius>' -and
             $themeXaml -match '<CornerRadius x:Key="ControlCornerRadius">12</CornerRadius>' -and
             $themeXaml -match 'ButtonSurface(?s:.*?)Fill="\{TemplateBinding Background\}"' -and
             $themeXaml -match 'ButtonSurface(?s:.*?)RadiusX="12" RadiusY="12"' -and
             $themeXaml -notmatch 'ButtonOutline' -and
             $themeXaml -match 'ReadyToggleButtonStyle.*BasedOn="\{StaticResource BaseButtonStyle\}"' -and
             $themeXaml -match 'SquareIconButtonStyle.*BasedOn="\{StaticResource QuietButtonStyle\}"' -and
             $themeXaml -match 'SecondaryActionButtonStyle.*BasedOn="\{StaticResource QuietButtonStyle\}"') 'Standalone actions must share the reusable 12-pixel button template.'
Assert-True ($mainXaml -match 'Grid\.Row="2" Margin="0,14,0,24"' -and
             $mainXaml -match 'Grid\.Row="4" Margin="0,24,0,24"' -and
             $mainXaml -match 'Grid\.Row="6" Margin="0,24,0,24"' -and
             $mainXaml -match 'Grid\.Row="8" Margin="0,24,0,0"') 'Every horizontal section divider must keep the same 24-pixel element-to-divider rhythm above and below.'
Assert-True ($themeXaml -match 'BaseButtonStyle(?s:.*?)BorderThickness" Value="0"' -and
             $themeXaml -match 'ReadyToggleButtonStyle(?s:.*?)BorderThickness" Value="0"' -and
             $themeXaml -match 'ButtonSurface(?s:.*?)Fill="\{TemplateBinding Background\}"' -and
             $mainXaml -match 'UseLayoutRounding="True"' -and
             $themeXaml -match 'NumericStepperSurfaceStyle(?s:.*?)RadiusX" Value="12"' -and
             $themeXaml -notmatch 'ControlOutlineInset|LeadingActionInset|NumericStepperOutlineStyle|NumericStepperHorizontalOutlineStyle|ComboTopOutline|ComboBottomOutline' -and
             $mainXaml -notmatch 'InvitationOutlineStyle|NumericStepperOutlineStyle|NumericStepperHorizontalOutlineStyle') 'Interactive controls must use single filled borderless surfaces so monitor DPI cannot create asymmetric outline pixels.'
Assert-True ($mainXaml -match 'x:Name="SessionModeSurface" Grid\.ColumnSpan="2">' -and
             $mainXaml -match '<Rectangle x:Name="SessionModeIndicator"[^>]*Fill="\{StaticResource AccentBrush\}"[^>]*>' -and
             $mainXaml -notmatch 'Grid\.ColumnSpan="2" Fill="\{StaticResource BorderBrush\}"' -and
             $mainXaml -notmatch '<Rectangle x:Name="SessionModeIndicator"[^>]*Stroke=' -and
             $mainXaml -notmatch '<Rectangle x:Name="SessionModeIndicator"[^>]*Margin="-1"' -and
             $mainCode -match 'SessionModeSurface\.ActualWidth / 2d\);' -and
             $mainCode -notmatch 'SessionModeTabs\.Actual(Width|Height).*\+ [12]d') 'The selected Create/Join surface must fill the segmented control without an extra outline or negative clipping.'
Assert-True ($themeXaml -match 'x:Key="ActionSurfaceColor"' -and
             $themeXaml -match 'x:Key="FocusColor"' -and
             $themeXaml -match 'x:Key="Space40"' -and
             $themeXaml -match 'x:Key="SectionTitleFontSize"' -and
             $themeXaml -match 'x:Key="ControlFocusVisualStyle"' -and
             $themeXaml -match 'HostStepButtonStyle(?s:.*?)CornerRadius="\{StaticResource InnerCornerRadius\}"' -and
             $themeXaml -match 'EmbeddedPasteButtonStyle(?s:.*?)ActionSurfaceBrush' -and
             $designSystem -match 'Semantic palette') 'The shared palette, spacing, typography, focus and hover rules must be tokenized and documented in English.'
Assert-True ($themeXaml -match 'ContentTemplate(?s:.*?)TextWrapping="Wrap".*MaxWidth="336"') 'Long explanatory tooltips must wrap instead of clipping.'
Assert-True ($mainXaml -match 'Icon="Assets/AppMarkWhite\.ico"' -and
             $mainXaml -match 'Source="Assets/AppMarkWhite\.png"') 'The shell must use the tightly framed white application mark.'
Assert-True ($mainXaml -match '<Grid Grid\.Row="1" Margin="0,4,0,0" IsEnabled="\{Binding SettingsEditable\}"' -and
             $mainXaml -notmatch 'IsHitTestVisible="\{Binding SettingsEditable\}"|Focusable="\{Binding SettingsEditable\}"' -and
             $hostStepStyle -match '<Trigger Property="IsEnabled" Value="False">(?s:.*?)Opacity" Value="0\.48"' -and
             $hostStepStyle -notmatch 'Visibility" Value="(Hidden|Collapsed)"' -and
             $numericSurfaceStyle -match '<Trigger Property="IsEnabled" Value="False">(?s:.*?)Opacity" Value="0\.48"' -and
             $fieldLabelStyle -match '<Trigger Property="IsEnabled" Value="False">(?s:.*?)Opacity" Value="0\.48"' -and
             $unitTextStyle -match '<Trigger Property="IsEnabled" Value="False">(?s:.*?)Opacity" Value="0\.48"' -and
             $hostNumericStyle -notmatch 'Opacity" Value=' -and
             $themeXaml -notmatch 'HostStepperPanelStyle' -and
             $themeXaml -match 'NumericStepperSurfaceStyle' -and
             $mainXaml -match ('Content="' + [char]0x2212 + '"') -and $mainXaml -match 'Content="\+"' -and
             $mainXaml -match 'Text="\{DynamicResource Meters\}"' -and
             $mainXaml -match 'Text="\{DynamicResource Minutes\}"' -and
             ([regex]::Matches($mainXaml, 'Width="\{Binding ActualWidth, ElementName=(Distance|Cooldown|Duration)Measure\}"')).Count -eq 3 -and
             ([regex]::Matches($mainXaml, 'Orientation="Horizontal" HorizontalAlignment="Center" VerticalAlignment="Center"')).Count -ge 3 -and
             ([regex]::Matches($mainXaml, 'Style="\{StaticResource FieldLabelStyle\}"\s+Margin="0,0,0,7"')).Count -ge 4) 'Guests must see the complete but consistently grayed settings grid, including plus/minus controls and dynamically centered value-plus-unit groups.'
Assert-True ($mainXaml -match 'RestartUncrashedCommand' -and $mainXaml -match 'UncrashedActionText' -and
             $mainXaml -match 'ColumnDefinition Width="52"' -and $mainXaml -match 'ColumnDefinition Width="10"' -and
             $mainXaml -match 'BasedOn="\{StaticResource SquareIconButtonStyle\}"' -and
             $mainXaml -match 'BasedOn="\{StaticResource SecondaryActionButtonStyle\}"' -and
             $mainXaml -notmatch 'SplitGame(Left|Right)ButtonStyle' -and
             $mainViewModel -match 'CloseMainWindow\(\)' -and $mainViewModel -notmatch '\.Kill\(') 'Game controls must split Restart and Stop in the same footprint while requesting only a clean close.'
Assert-True ($mainXaml -match 'PrimaryActionCommand' -and $mainXaml -notmatch 'ToggleDemoCommand') 'The primary action must control the real match rather than a demo.'
Assert-True ($mainViewModel -match 'PrivateMatchGroupHostCoordinator\.CreateAsync' -and
             $mainViewModel -match 'PrivateMatchGroupClientSession\.RunAsync' -and
             $mainViewModel -match 'PrivateMatchClientSession\.RunAsync' -and
             $mainViewModel -match 'UncrashedTelemetryProvider') 'The graphical lobby must use the real private-match runtime and telemetry provider.'
Assert-True (([regex]::Matches($mainViewModel, 'KeepConnectionOpenAfterMatch = true')).Count -ge 3 -and
             $mainViewModel -match 'InvitationExpiresAtUtc' -and
             $mainViewModel -match 'InvitationExpiryTimerTick' -and
             $mainViewModel -match 'ClearConnectionDiagnostics\(\)' -and
             $english -match 'x:Key="ConnectionLost"') 'Desktop lobby sessions must stay connected after a match, expose invitation expiry and clear stale connection diagnostics in English.'
Assert-True ($mainViewModel -match '(?s)SettingsEditable\s*=>\s*CanEditMatchSettings\(IsCreateMode, IsHost' -and
             $mainViewModel -match 'IsInvitationInputInvalid => IsInvitationInputInvalidForMode\((?s:.*?)IsJoinMode' -and
             $mainViewModel -match 'OnPropertyChanged\(nameof\(IsInvitationInputInvalid\)\)') 'Join mode must lock match settings and invitation errors must never leak into Create mode.'
Assert-True ($settingsXaml -match 'DetailedDiagnosticsToggle' -and
             $settingsXaml -match 'ExportDiagnosticsCommand' -and
             $mainViewModel -match 'new UncrashedTelemetryProvider\(diagnostics: diagnosticTrace\)' -and
             $mainViewModel -match 'diagnostics: diagnosticTrace' -and
             $localSettings -match 'RecordDetailedDiagnostics = false') 'Detailed traces must be explicit, persisted opt-in and shared by telemetry plus both session paths.'
Assert-True ($mainViewModel -match 'Capacity = 8_192' -and
             $mainViewModel -match 'MaximumSerializedBytes = 64 \* 1024 \* 1024' -and
             $mainViewModel -match 'ApplicationVersion = ApplicationUpdateService\.CurrentApplicationVersion' -and
             $mainViewModel -match 'JournalDirectory = journalDirectory \?\? s_diagnosticJournalRoot' -and
             $mainViewModel -match 'MaximumJournalBytes = DiagnosticTraceExportService\.MaximumProductTraceBytes' -and
             $mainViewModel -match '_activeDiagnosticTrace' -and
             $mainViewModel -match '_completedDiagnosticTraces' -and
             $mainViewModel -match 'ExportEntryCount' -and
             $mainViewModel -match 'ExportDroppedEntries' -and
             $diagnosticExport -match 'MaximumProductTraceBytes = 192L \* 1024 \* 1024' -and
             $diagnosticExport -match 'MaximumBundledSessions = 4') 'The App trace must use bounded disk journals, bounded memory, a version and separate active/completed sessions.'
Assert-True ($overlayXaml -match 'Text="\{Binding TotalText\}"' -and
             $overlayXaml -match 'Text="\{Binding PersonalTime\}"' -and
             $overlayViewModel -match 'player\.RoundEscape' -and
             $overlayViewModel -match 'player\.SeriesTotalEscape' -and
             $overlayViewModel -match 'state\.MatchRemaining \?\? TimeSpan\.Zero' -and
             $overlayViewModel -match ': player\.TotalEscape' -and
             $overlayViewModel -notmatch 'Max\(player => player\.BestEscape\)') 'The live and final overlay must display and rank official cumulative escape time.'
Assert-True ($mainViewModel -match 'MaximumCompletedDiagnosticSessions' -and
             $mainViewModel -match 'var traceItems = _completedDiagnosticTraces' -and
             $mainViewModel -match 'traceItems\.Add\(new\(active, _activeDiagnosticWasHost\)\)' -and
             $mainViewModel -match 'var traces = traceItems\.Select\(item => item\.Trace\)\.ToArray\(\)' -and
             $mainViewModel -match 'TrimCompletedDiagnosticTraces\(MaximumCompletedDiagnosticSessions\)' -and
             $mainViewModel -match 'TrimCompletedDiagnosticTraces\(DiagnosticTraceExportService\.MaximumBundledSessions - 1\)') 'Four completed sessions, or three completed sessions plus the active retained connection, must remain exportable together.'
Assert-True ($diagnosticExport -match 'SaveFileDialog' -and
             $diagnosticExport -match 'IReadOnlyList<PrivateMatchDiagnosticTrace> traces' -and
             $diagnosticExport -match 'traces\[0\]\.WriteJson' -and
             $diagnosticExport -match 'WriteStartArray\("sessions"\)' -and
             $diagnosticExport -match 'json\.gz' -and
             $diagnosticExport -notmatch 'Console\.Write|System\.Diagnostics\.(Trace|Debug)') 'Diagnostic output must use an explicit Save dialog without logging personal paths.'
Assert-True ($diagnosticJournal -match 'SHA256\.HashData\(stream\)' -and
             $diagnosticJournal -match 'segment\.EntryCount' -and
             $diagnosticJournal -match 'HasSafeAncestors' -and
             $diagnosticTrace -match 'AcquireExportLease' -and
             $diagnosticExport -match 'WriteToPathWithLeasesAsync' -and
             $diagnosticExport -match 'cancellationToken\.ThrowIfCancellationRequested' -and
             $diagnosticTemporaryStorage -match 'PurgeAbandonedProcessRoots' -and
             $diagnosticTemporaryStorage -notmatch 'recursive: true') 'Temporary diagnostics must authenticate sealed segments, count whole-segment loss, defer deletion during export, support cooperative cancellation and purge only strictly owned abandoned trees.'
Assert-True ($english -match 'exact XYZ coordinates') 'The diagnostic consent must disclose exact trajectory and timeline data.'
foreach ($key in 'DiagnosticPrivacyNote', 'HelpPrivacyBody') {
    Assert-True ($english -match "x:Key=`"$key`">[^<]*off by default[^<]*temporary local files[^<]*Export saves a separate copy") 'Help and diagnostics must distinguish opt-in temporary journals from exported copies.'
}
foreach ($key in 'HelpCreateBody', 'TelemetryLocalBody') {
    Assert-True ($english -match "x:Key=`"$key`">[^<]*direct connection[^<]*IP address") 'Help and onboarding must disclose address visibility to a direct peer.'
}
Assert-True ($mainViewModel -match 'SteamDisplayNameProvider\.GetProfile' -and
             $steamDisplayNameProvider -match 'loginusers\.vdf' -and
             $steamDisplayNameProvider -notmatch 'Console\.|Trace\.|Debug\.') 'The local Steam display name must be discovered without logging account data.'
Assert-True ($steamDisplayNameProvider -match 'avatarcache' -and
             $avatarImageService -match 'MaximumSourceBytes' -and
             $avatarImageService -match 'AvatarPayload\.MaximumDecodedBytes' -and
             $mainViewModel -match 'hostAvatarBase64: _sharedAvatarBase64' -and
             $mainViewModel -match 'avatarBase64: _sharedAvatarBase64' -and
             $mainViewModel -match 'SelectPresentedAvatar' -and
             $overlayXaml -match 'AvatarSource') 'Steam avatars must remain visible locally while only bounded opt-in payloads reach authenticated peers and overlays.'
Assert-True ($mainViewModel -match 'PublicServiceConfiguration\.TryGetSignalingEndpoint' -and
             $mainViewModel -notmatch 'TryGetCreationKey|OrganizerCredential' -and
             $mainViewModel -match '(?s)PrivateMatchGroupHostCoordinator\.CreateAsync\(\s*signalingEndpoint,\s*_sharedDisplayName' -and
             $mainViewModel -match 'hostAvatarBase64:\s*_sharedAvatarBase64') 'Every public package must be able to create a room without an organizer credential while respecting profile-sharing consent.'
Assert-True ($localSettings -match 'LastSessionMode = "join"' -and
             $localSettings -match 'RememberLastSessionMode = true' -and
             $mainViewModel -match 'HasReusableHostSession' -and
             $mainViewModel -match '_activeSessionIsHost && \(IsBusy \|\|' -and
             $mainViewModel -match 'RefreshSessionCommand' -and
             $mainViewModel -match 'HostRoomCreationTrigger\.ExplicitRenewal' -and
             $mainViewModel -match 'ShouldCreateHostRoom\(trigger\)' -and
             $mainViewModel -match 'SetStatus\("InvitationExpired"\)' -and
             $mainViewModel -notmatch 'TryAutomaticallyRefreshHostSessionAsync') 'Create/Join must remember the last page, preserve a live host room across tab switches and require explicit creation or renewal after expiry.'
Assert-True (-not (Test-Path -LiteralPath (Join-Path $appRoot 'Services\OrganizerCredentialProvider.cs') -PathType Leaf)) 'The public app must not contain a local organizer-credential dependency.'
Assert-True ($publicServiceConfiguration -notmatch 'https://[^\s\"]+\.workers\.dev' -and
             $publicServiceConfiguration -match 'FPVCT_SIGNALING_ENDPOINT' -and
             $publicServiceConfiguration -match 'EndsWith\("\.workers\.dev"' -and
             $publicServiceConfiguration -match 'MaximumConfigurationBytes') 'The public signaling origin must be external configuration, bounded and restricted to clean Cloudflare origins.'
Assert-True ($appProject -match '(?s)ItemGroup Condition=.*Configuration.*Debug.*config/PublicServices\.local\.json' -and
             $appProject -match 'Link="PublicServices\.json"' -and
             $appProject -match 'CopyToOutputDirectory="PreserveNewest"') 'Local Debug builds must copy the existing non-secret public-service configuration without changing Release packaging.'
Assert-True ($previewRenderer -match 'join-window\.png' -and
             $previewRenderer -match 'join-window-dpi-150\.png' -and
             $previewRenderer -match 'RenderElement\(\(FrameworkElement\)mainWindow\.Content, joinDpi150Path, 144d\)' -and
             $previewRenderer -match 'SelectJoinCommand\.Execute' -and
             $previewRenderer -match 'JoinSessionCommand\.Execute') 'The Join state must be rendered through its real commands.'
Assert-True ($mainXaml -match 'x:Name="InvitationInputBox"' -and
             $previewRenderer -match 'join-invalid-focused\.png' -and
             $previewRenderer -match 'create-after-invalid-join\.png' -and
             $previewRenderer -match 'InvitationInput = "aa"' -and
             $previewRenderer -match 'SetInvitationInputValidationForPreview\(true\)' -and
             $previewRenderer -match 'SelectCreateCommand\.Execute') 'Visual QA must prove neutral focus and that Join validation does not leak into Create.'
Assert-True ($previewRenderer -match 'ready-window\.png' -and $previewRenderer -match 'PrimaryActionCommand\.Execute') 'The personal Ready state must be rendered through the real footer command.'
Assert-True ($uiPreviewApp -match '--render-latency-variants' -and
             $latencyVariantsXaml -match 'SIMULATION / DEMO' -and
             $latencyVariantsXaml -match 'Rendering only — no network traffic' -and
             $latencyVariantsCode -match 'Create\("Excellent — very low", "under 30 ms", 10\)' -and
             $latencyVariantsCode -match 'Create\("Excellent — low", "under 30 ms", 20\)' -and
             $latencyVariantsCode -match 'Create\("Good", "30–79 ms", 50\)' -and
             $latencyVariantsCode -match 'Create\("Fair", "80–149 ms", 100\)' -and
             $latencyVariantsCode -match 'Create\("Poor", "150–249 ms", 200\)' -and
             $latencyVariantsCode -match 'Create\("Critical", "250 ms and above", 500\)') 'The test-only renderer must expose a visibly labelled no-network latency variant sheet.'
Assert-True ($uiPreviewApp -match '--render-display-catalog' -and
             $displayCatalogRenderer -match 'foreach \(var count in new\[\] \{ 2, 3, 4, 6, 8 \}\)' -and
             $displayCatalogRenderer -match 'direction-bar-08-players-clustered\.png' -and
             $displayCatalogRenderer -match 'TryProjectAuthenticatedDirect' -and
             $displayCatalogRenderer -match 'localCatalogSessionEpoch = 10_001' -and
             $displayCatalogRenderer -match 'remoteCatalogSessionEpochBase = 20_001' -and
             $displayCatalogRenderer -match 'ending-victory-08-players-rematch-ready\.png' -and
             $displayCatalogRenderer -match 'telemetry-live-07-remote-drones-bottom\.png' -and
             $displayCatalogRenderer -match 'ApplicationUpdateWindow' -and
             $displayReportTool -match 'SIMULATION / DEMO  ·  TEST-ONLY VISUAL EVIDENCE' -and
             $displayReportTool -match 'manifest\.json' -and
             $displayReportTool -match 'not real-game, multiplayer, Internet, relay, installer or published-update validation') 'The isolated visual catalog must cover maximum multiplayer density, remain permanently labelled, and state its truth limits.'
Assert-True ($participantListXaml -match 'x:Name="ParticipantsScrollViewer"' -and
             $mainWindowXaml -match 'x:Name="ParticipantList"' -and
             $mainCode -match 'ScrollParticipantsToBottomForPreview' -and
             $telemetryCode -match 'SetLiveDataForPreview' -and
             $applicationUpdateCode -match 'SetDownloadingForPreview') 'The preview harness must expose deterministic top/bottom and maximum-data states without adding a production command-line switch.'
Assert-True ($previewRenderer -match 'connection-failed-window\.png' -and
             $previewRenderer -match 'SetConnectionFailureForPreview\("room-expired"\)') 'A safe actionable connection-failure summary must have deterministic visual coverage.'
Assert-True ($previewRenderer -notmatch 'visual-demo-ready\.png|visualDemo: true') 'Visual QA must not render the removed interactive demo.'
Assert-True ($appCode -notmatch '--render-previews|--validate-organizer-room|UiPreviewRenderer' -and
             $appProject -match '<Compile Remove="Services/UiPreviewRenderer\.cs"' -and
             $previewProject -match 'AssemblyName>FPVChaseAndTag\.UiPreview<' -and
             $previewProject -match 'UiPreviewRenderer\.cs' -and
             $networkTestingProject -match 'SIMULATION / DEMO' -and
             $networkTestingProject -match 'Networking/Testing' -and
             $telemetryTestingProject -match 'SIMULATION / DEMO' -and
             $telemetryTestingProject -match 'SimulatedTelemetryProvider\.cs') 'Developer previews and simulation fixtures must compile only in test assemblies outside the primary application.'
Assert-True ($previewRenderer -match 'waiting-window\.png' -and
             $previewRenderer -match 'SetWaitingForFriendForPreview\(\)') 'The one-player placeholder and three-row viewport must have deterministic visual evidence.'
Assert-True ($previewRenderer -match 'game-running-window\.png' -and
             $previewRenderer -match 'SetUncrashedRunningForPreview\(true\)') 'The split Restart / Stop Uncrashed state must have deterministic visual evidence.'
Assert-True ($previewRenderer -notmatch 'main-window-fr\.png|SetLanguage\(') 'Visual QA must not retain localized preview branches.'
Assert-True ($previewRenderer -match 'telemetry-setup\.png' -and $previewRenderer -match 'telemetry-settings\.png') 'Telemetry setup and settings states must have deterministic visual previews.'
Assert-True (([regex]::Matches($previewRenderer, 'previewMode: true')).Count -ge 2 -and
             $telemetryCode -match 'private readonly bool _previewMode;' -and
             $telemetryCode -match 'if \(_previewMode\)\s*\{\s*ApplyPreviewState\(\);' -and
             $telemetryCode -match 'ApplyInstallationStatus\(new TelemetryInstallationStatus\(' -and
             $telemetryCode -match 'GameIsRunning: false' -and
             $telemetryCode -match 'AppearanceService\.ApplyPreviewScale\(this, 780, 720, 100\)' -and
             $telemetryCode -match 'else\s*\{\s*if \(!requiredSetup\)\s*\{\s*_telemetryTimer\.Start\(\);' -and
             $telemetryCode -match 'Loaded \+= WindowLoaded;') 'Telemetry previews must use a fixed local state without starting the live status refresh or telemetry timer.'
Assert-True ($previewRenderer -match 'application-settings\.png' -and
             $previewRenderer -match 'application-settings-interface\.png' -and
             $previewRenderer -match 'application-settings-game-rules\.png' -and
             $previewRenderer -match 'application-settings-scale-150\.png' -and
             $previewRenderer -match 'application-settings-audio\.png' -and
             $previewRenderer -match 'application-settings-audio-volumes\.png' -and
             $previewRenderer -match 'application-settings-telemetry\.png' -and
             $previewRenderer -match 'application-settings-diagnostics\.png' -and
             $previewRenderer -match 'help\.png') 'Settings, Interface and Help must have deterministic visual previews.'
Assert-True ($previewRenderer -match 'drone-profile-window\.png' -and
             $previewRenderer -match 'drone-profile-invalid-name-window\.png' -and
             $previewRenderer -match 'drone-profile-numeric-name-window\.png' -and
             $previewRenderer -match 'drone-profile-preview-open\.png' -and
             $previewRenderer -match 'drone-profile-preview-open-dpi-150\.png' -and
             $previewRenderer -match 'DroneDisplayName: "\*"' -and
             $previewRenderer -match 'punctuation-only drone identity reached the player-list presentation' -and
             $previewRenderer -match 'DroneDisplayName = "1"' -and
             $previewRenderer -match 'observed numeric drone profile is not visible' -and
             $previewRenderer -match 'numeric drone profile did not expose a clickable preview' -and
             $previewRenderer -match 'numeric drone preview title did not retain' -and
             $previewRenderer -match 'Air 65 II Champion' -and
             $previewRenderer -match 'recovered Air 65 II Champion profile is not visible' -and
             $previewRenderer -match 'connection-closed-finished-window\.png' -and
             $previewRenderer -match 'DroneThumbnailExtractor\.TryNormalizeJpeg\(\s*FPVChaseAndTag\.Tests\.Fixtures\.SavedDroneThumbnailFixture\.Create\(\)' -and
             $previewRenderer -match 'CreateCroppedDronePreview\(alternateColor: true\)' -and
             $previewRenderer -match 'DroneCardThumbnailFixture\.ExtractAndClear' -and
             $previewRenderer -match 'ApplyDronePreview\(thumbnail\.PreviewPngBytes, thumbnail\.PreviewSha256\)' -and
             $previewRenderer -match 'previewButton\.RaiseEvent' -and
             $previewRenderer -match 'OwnedWindows\.OfType<DronePreviewWindow>' -and
             $previewRenderer -match 'open drone preview did not follow its participant identity' -and
             $previewRenderer -match 'Clearing a session-only drone profile did not close its preview' -and
             $previewRenderer -match 'Key\.Escape' -and
             $previewRenderer -match 'caption close button did not close' -and
             $previewRenderer -match 'ClearGroupSessionPresentation\(\)' -and
             $previewRenderer -match 'group-participant-disconnected') 'Automatic drone cropping, click enlargement and terminal group disconnects must have deterministic WPF previews.'
Assert-True ($previewRenderer -match 'previewMode: true' -and
             $settingsCode -match 'private readonly bool _previewMode' -and
             $settingsCode -match 'CanSavePreferences => !_previewMode && _mainViewModel\.PersistsSettings' -and
             $settingsCode -match 'CanSavePreferences \? LocalSettings\.Load\(\) : new LocalSettings\(\)' -and
             $settingsCode -match 'LocalSettings SaveAudioPreferences\(\)\s*\{\s*if \(!CanSavePreferences\)\s*\{\s*return new LocalSettings\(\);' -and
             $mainViewModel -match '_persistSettings \? OverlayLayoutStore\.Load\(\) : OverlayLayout\.Default' -and
             $settingsCode -match 'internal void ClearRunReportsForPreview\(\)' -and
             $settingsCode -match 'RunReportList\.ItemsSource = null' -and
             $settingsCode -match 'RunReportList\.ItemsSource = Array\.Empty<RunReportEntry>\(\)' -and
             $settingsCode -match 'ExportRunButton\.IsEnabled = false') 'Settings previews must not depend on mutable user preferences, overlay layouts, report filenames, timestamps or sizes.'
Assert-True ($previewRenderer -match 'main-window-dpi-150\.png' -and
             $previewRenderer -match 'waiting-window-dpi-125\.png' -and
             $previewRenderer -match 'waiting-window-dpi-150\.png' -and
             $previewRenderer -match 'waiting-window-dpi-175\.png' -and
             $previewRenderer -match 'waiting-window-dpi-200\.png' -and
             $previewRenderer -match 'waiting-window-dpi-250\.png' -and
             $previewRenderer -match 'waiting-window-dpi-300\.png' -and
             $previewRenderer -match 'waiting-window-dpi-400\.png' -and
             $previewRenderer -match '\("waiting-window-dpi-400\.png", 384d\)' -and
              $previewRenderer -match 'waiting-design-surface-dpi-400\.png' -and
              $previewRenderer -match 'waitingViewport\.Content is not FrameworkElement waitingDesign' -and
              $previewRenderer -match 'RenderElement\(\(FrameworkElement\)waitingWindow\.Content, waitingPath\)' -and
              $previewRenderer -match 'waitingDesign\.LayoutTransform = Transform\.Identity' -and
              $previewRenderer -match 'RenderElement\(waitingDesign, waitingDesignPath\)' -and
             $previewRenderer -match 'RenderMainDesignAtDpi\(mainWindow, 144d,(?s:.*?)RenderElement\(design, mainDpi150Path, 144d\)' -and
             $previewRenderer -match 'VisualTreeHelper\.SetRootDpi\(root, new DpiScale\(dpi / 96d, dpi / 96d\)\)(?s:.*?)root\.Measure\(size\)(?s:.*?)root\.Arrange\((?s:.*?)render\(root\)' -and
             $previewRenderer -match 'GetDpi\(window\.SettingsButtonForPreview\)\.PixelsPerInchX != dpi') 'Visual QA must render a Windows DPI matrix from 100 through 400 percent and lay out the Settings badge at the requested raster DPI.'
Assert-True ($previewRenderer -match 'displayNameOverride: ParticipantViewModel\.SlotName\(0\)') 'Visual QA must never persist the real local Steam persona.'
$previewToolFiles = @([regex]::Matches($previewTool, "(?m)^\s*'([^']+\.png)'\s*$") | ForEach-Object { $_.Groups[1].Value })
Assert-True ($previewTool -match 'Start-Process' -and
             $previewTool -match '(?m)^\s*-PassThru\s*$' -and
             $previewTool -match '\$process\.WaitForExit\(60000\)' -and
             $previewTool -match 'Stop-Process -Id \$process\.Id -Force' -and
             $previewTool -match '60-second process timeout' -and
             $previewTool -match '\$process\.ExitCode -ne 0' -and
             $previewTool -match 'existing evidence will not be overwritten' -and
             $previewTool -match '\$missingFiles\.Count -ne 0' -and
             $previewTool -match '\$unexpectedFiles\.Count -ne 0' -and
              $previewToolFiles.Count -eq 109 -and
              @($previewToolFiles | Sort-Object -Unique).Count -eq 109 -and
             $previewToolFiles -contains 'main-window-infection.png' -and
             $previewToolFiles -contains 'drone-profile-window.png' -and
              $previewToolFiles -contains 'drone-profile-invalid-name-window.png' -and
               $previewToolFiles -contains 'drone-profile-numeric-name-window.png' -and
              $previewToolFiles -contains 'drone-profile-preview-open.png' -and
              $previewToolFiles -contains 'drone-profile-preview-open-dpi-150.png' -and
             $previewToolFiles -contains 'connection-closed-finished-window.png' -and
             $previewToolFiles -contains 'application-settings-game-rules-time.png' -and
             $previewToolFiles -contains 'application-settings-game-rules-score-gap.png' -and
             $previewToolFiles -contains 'application-settings-game-rules-both-top.png' -and
             $previewToolFiles -contains 'application-settings-game-rules-both-bottom.png' -and
             $previewToolFiles -contains 'main-window-update-available-dpi-150.png' -and
             $previewToolFiles -contains 'settings-update-notification-dpi-150.png' -and
             $previewToolFiles -contains 'settings-update-available-menu-dpi-150.png' -and
             $previewToolFiles -contains 'overlay-hud-countdown.png' -and
             $previewToolFiles -contains 'overlay-hud-victory-ready.png' -and
             $previewToolFiles -contains 'overlay-hud-victory-progress.png' -and
             $previewToolFiles -contains 'overlay-hud-edit-hidden-selected.png' -and
             $previewToolFiles -contains 'overlay-hud-edit-guides.png' -and
             $previewToolFiles -contains 'hud-editor-game.png' -and
             $previewToolFiles -contains 'hud-editor-game-content.png' -and
             $previewToolFiles -contains 'hud-editor-game-dpi-150.png' -and
             $previewToolFiles -contains 'hud-editor-result.png' -and
             $previewToolFiles -contains 'hud-editor-transitions.png' -and
             $previewToolFiles -contains 'hud-editor-overlap.png' -and
             $previewToolFiles -contains 'hud-editor-save-error.png' -and
             $previewToolFiles -contains 'hud-editor-reset.png' -and
             $previewToolFiles -contains 'overlay-infection-hunter.png' -and
             $previewToolFiles -contains 'overlay-infection-evader.png' -and
             $previewToolFiles -contains 'overlay-infection-captured.png' -and
             $previewToolFiles -contains 'overlay-infection-intermission-0.png' -and
             $previewToolFiles -contains 'overlay-infection-intermission-progress.png' -and
             $previewToolFiles -contains 'overlay-infection-intermission-preparing.png' -and
             $previewToolFiles -contains 'overlay-infection-final-victory.png' -and
             $previewToolFiles -contains 'overlay-infection-final-defeat.png' -and
             $previewToolFiles -contains 'overlay-infection-final-draw.png' -and
             $previewToolFiles -contains 'overlay-infection-players-2.png' -and
             $previewToolFiles -contains 'overlay-infection-players-3.png' -and
             $previewToolFiles -contains 'overlay-infection-players-8.png' -and
             $previewToolFiles -contains 'overlay-infection-intermission-dpi-400.png' -and
             $previewToolFiles -contains 'application-settings-game-rules-infection.png' -and
             $previewToolFiles -contains 'application-settings-general-infection.png' -and
             $previewToolFiles -contains 'application-settings-updates.png' -and
             $previewToolFiles -contains 'application-update-completed.png' -and
             $previewToolFiles -contains 'application-update-relaunch-failed.png' -and
             $previewToolFiles -contains 'application-update-failed.png' -and
             $previewToolFiles -contains 'overlay-hud-victory-ambient.png' -and
             $previewToolFiles -notcontains 'visual-demo-ready.png' -and
               $previewToolFiles -notcontains 'layout-inspector.png') 'The separate preview tool must bound and wait for the GUI process, reject overwrite and validate the exact one-hundred-two-file evidence set without product demo or layout-inspector output.'
Assert-True ($mainXaml -match 'ShowTelemetry' -and $telemetryXaml -match 'TelemetryAuthorizeInstall') 'Settings and first-run setup must expose telemetry management.'
Assert-True ($telemetryXaml -match 'TelemetryDownloadNotice(?s:.*?)TelemetryAuthorizeInstall' -and
             $telemetryConsentXaml -match 'TelemetryDownloadNotice(?s:.*?)TelemetryConfirmScope' -and
             $telemetryConsentXaml -match 'IsDefault="True" IsCancel="True"(?s:.*?)Click="Decline"' -and
             $telemetryConsentXaml -match 'Style="\{StaticResource CloseCaptionButtonStyle\}"(?s:.*?)Click="Decline"' -and
             $telemetryConsentCode -match 'repair \? "TelemetryAuthorizeRepair" : "TelemetryAuthorizeInstall"' -and
             $telemetryConsentCode -match 'Decline\(object sender, RoutedEventArgs e\) => DialogResult = false' -and
             $telemetryCode -match 'status\.State != _displayedState' -and
             $telemetryCode -match 'if \(ConfirmPackageChange\(repair: false\)\)\s*\{\s*_ = await RunOperationAsync\(\(progress, token\) => _manager\.InstallAsync' -and
             ([regex]::Matches($telemetryCode, 'if \(!ConfirmPackageChange\(repair: true\)\)\s*\{\s*return;\s*\}\s*_ = await RunOperationAsync\(\(progress, token\) => _manager\.RepairAsync')).Count -eq 2 -and
             $telemetryCode -match 'Owner = this \}\.ShowDialog\(\) == true' -and
             $english -match 'TelemetryDownloadNotice">[^<]+UE4SS 3\.0\.1 from GitHub if needed \(about 5\.3 MiB\)[^<]+before changing game files' -and
             $english -match 'TelemetryProgress_downloading">[^<]+UE4SS 3\.0\.1 from GitHub' -and
             $telemetryInstallationManager -match '"downloading"\)\);\s*await StageUe4ssArchiveAsync' -and
             $english -match 'TelemetryErrorDownload">[^<]+connection to GitHub and try again' -and
             $telemetryFailurePresenter -match 'ue4ss-download-failed(?s:.*?)TelemetryErrorDownload", null') 'Initial install and both repair routes must disclose the optional verified download, wait for explicit consent and present safe retry guidance.'
Assert-True ($uiPreviewApp -match '--render-interaction-previews' -and
             $appCode -notmatch '--render-interaction-previews' -and
             $interactionRenderer -match 'SIMULATION / DEMO' -and
             $interactionRenderer -match 'VerifyConsentDialog\(setup, repair, allow, directory\)' -and
             $interactionRenderer -match 'RenderMainDesignAtDpi\(main, dpi,(?s:.*?)if \(dpi == 144\)(?s:.*?)CaptureButtonStates\(gear, design' -and
             $interactionRenderer -match 'choices\.ActualWidth < combo\.ActualWidth' -and
             $interactionRenderer -match 'RenderPopupContext\(content, main.SettingsPopupContentForPreview' -and
             $interactionRenderer -match 'text\.Width - label\.ActualWidth' -and
             $previewRenderer -match 'VerifyCaptionPlacement\(setupWindow\)' -and
             $previewRenderer -match 'VerifyCaptionPlacement\(settingsWindow\)' -and
             $previewRenderer -match 'VerifyCaptionPlacement\(helpWindow\)' -and
             $themeXaml -match 'PART_Popup(?s:.*?)MinWidth="\{Binding ActualWidth, RelativeSource=\{RelativeSource TemplatedParent\}\}"' -and
             $settingsCode -match '_previewMode\s*\? new TelemetryInstallationStatus\(TelemetryInstallationState\.NotInstalled') 'Only the isolated harness may render the consent, error, popup and pointer-state matrix. The standard matrix must check the top-right caption bounds.'
Assert-True ($telemetryXaml -match 'TelemetryRepair' -and $telemetryXaml -match 'TelemetryUninstall' -and $telemetryXaml -match 'OperationProgress') 'Repair, removal and progress controls are missing.'
Assert-True ($telemetryXaml -match 'x:Name="QuitButton"' -and
             $telemetryCode -match 'RequestCancellation' -and
             $telemetryCode -match 'TelemetryOperationCancelling' -and
             $telemetryCode -match 'GetStatusAsync') 'Telemetry setup must remain responsive and cancellable during verification or installation.'
Assert-True ($mainCode -match 'GetStableStartupStatusAsync' -and
             $telemetryCode -match 'GetStableStartupStatusAsync' -and
             $telemetryCode -match 'if \(_requiredSetup\)' -and
             $telemetryCode -match 'status\.State == TelemetryInstallationState\.Ready' -and
             $telemetryCode -match 'Dispatcher\.BeginInvoke' -and
             $telemetryInstallationManager -match 'maximumAttempts: 3' -and
             $telemetryInstallationManager -match 'manifest-read-failed' -and
             $telemetryInstallationManager -match 'managed-file-drift') 'Startup must retry only transient telemetry-manifest reads and close a stale required-setup window once verified content is ready.'
$authorizeTelemetryMethod = [regex]::Match(
    $telemetryCode,
    'private async Task AuthorizeAndInstallAsync\(\)(?s:.*?)private void UpdateTelemetry').Value
Assert-True ($authorizeTelemetryMethod -match 'GetStableStartupStatusAsync' -and
             $authorizeTelemetryMethod -match 'status\.State == TelemetryInstallationState\.Ready(?s:.*?)Close\(\);(?s:.*?)return;' -and
             $authorizeTelemetryMethod -match 'status\.State != TelemetryInstallationState\.NotInstalled' -and
             $authorizeTelemetryMethod -match 'ApplyInstallationStatus\(status\)' -and
             $authorizeTelemetryMethod -match '_manager\.InstallAsync' -and
             $authorizeTelemetryMethod -notmatch 'RepairAsync|UpdateAsync') 'A stale first-install prompt must close when ready or refresh without broadening install consent into update or repair.'
Assert-True ($telemetryInstallationManager -match 'ResolveSetupActionForIntent' -and
             $telemetryInstallationManager -match 'telemetry-setup-state-changed' -and
             $telemetryInstallationManager -match 'public Task UpdateAsync' -and
             $telemetryInstallationManager -match 'public Task RepairAsync' -and
             $telemetryCode -match '_manager\.UpdateAsync' -and
             $telemetryCode -match '_manager\.RepairAsync' -and
             $telemetryCode -notmatch 'RepairOrUpdateAsync') 'Install, update and repair must retain distinct consent scopes after status is re-read under the operation lock.'
Assert-True ($telemetryCode -match 'UncrashedTelemetryFileReader\.TryReadLatest' -and $telemetryXaml -match 'PositionXText' -and $telemetryXaml -match 'SpeedText') 'The telemetry diagnostics panel must read and display real protocol data.'
Assert-True ($telemetryFailurePresenter -match 'telemetry-setup-operation-failed:' -and
             $telemetryFailurePresenter -match 'managed-installation-drift' -and
             $telemetryFailurePresenter -match 'setup-state-changed' -and
             $telemetryFailurePresenter -match 'setup-script-failed' -and
             $telemetryFailurePresenter -notmatch 'diagnostic\.\.' -and
             $telemetryCode -match 'TelemetryErrorTechnicalDetails' -and
             $english -match 'x:Key="TelemetryErrorTechnicalDetails"' -and
             $english -match 'x:Key="TelemetryErrorManifestDrift"' -and
             $english -match 'x:Key="TelemetryErrorStateChanged"') 'Telemetry failures must expose only stable actionable codes and never raw PowerShell source excerpts.'
Assert-True ($telemetryCode -match 'needsExistingInstallationAction' -and
             $telemetryCode -match 'TelemetryInstallationState\.NeedsRepair' -and
             $telemetryCode -match 'OnboardingButtons\.Visibility' -and
             $telemetryCode -match 'Grid\.SetColumnSpan\(UpdateButton, repairRequired \? 3 : 1\)' -and
             $english -match 'Choose Repair / reinstall or Uninstall') 'A required setup with an existing drifted installation must show explicit repair and uninstall management instead of the first-install approval action.'
Assert-True ($telemetryXaml -match 'x:Name="OrientationText"' -and
             $telemetryCode -match 'TelemetryState\.OrientationValid' -and
             $telemetryCode -match 'frame\.RotationDegrees\.X' -and
             $telemetryCode -match 'frame\.RotationDegrees\.Y' -and
             $telemetryCode -match 'frame\.RotationDegrees\.Z') 'Telemetry v2 orientation must expose pitch, yaw and roll only when its validity flag is present.'
Assert-True ($telemetryXaml -match 'x:Name="DroneImage"' -and
             $telemetryXaml -match 'x:Name="DroneNameText"' -and
             $telemetryXaml -match 'x:Name="DroneProfileStatusText"' -and
             $telemetryXaml -notmatch 'CaptureDroneThumbnail|Capture image' -and
             $telemetryCode -notmatch 'CaptureDroneThumbnail|CaptureUserInitiatedAsync' -and
             $mainCode -notmatch 'ApplyCapturedDroneProfile|CaptureDroneThumbnail' -and
             $localDroneProfileSource -match 'UncrashedSelectedDroneReader' -and
             $mainViewModel -match 'TryNormalizeJpeg' -and
             $mainViewModel -notmatch 'CaptureMissingDroneThumbnailAsync|MainWindowHandle|PrintWindow' -and
             $localDroneProfileSource -notmatch 'MainWindowHandle|PrintWindow|CaptureVisibleGameCardAsync' -and
             $droneImageExtractor -notmatch 'DllImport|LibraryImport|PrintWindow' -and
             -not (Test-Path -LiteralPath (Join-Path $appRoot 'Services\DroneThumbnailCaptureService.cs')) -and
             $mainViewModel -match 'DroneProfileGeneration' -and
             $english -match 'x:Key="TelemetryDroneAutomatic"' -and
             $english -notmatch 'TelemetryDroneCaptureInstructions|TelemetryDroneCaptureButton') 'Drone thumbnails must use saved game images or a cached image without invoking the game window.'
Assert-True ($telemetryXaml -match 'x:Name="RemoteActorCountText"' -and
             $telemetryXaml -match 'x:Name="RemoteActorList"' -and
             $telemetryCode -match 'TelemetryActorSet\.MaximumActors' -and
             $telemetryCode -match 'Token \{0:X8\}' -and
             $english -match 'Local process tokens; not lobby identities' -and
             $english -match 'No native names or addresses are exposed') 'Other-drone diagnostics must stay bounded and clearly separate process-local tokens from lobby identities.'
Assert-True ($telemetryXaml -match 'x:Name="TelemetryDataScrollViewer"' -and
             $telemetryXaml -match 'CanContentScroll="False" PanningMode="VerticalOnly"' -and
             $telemetryXaml -match 'Source="Assets/AppMarkWhite\.png" Stretch="Uniform" Margin="11" Opacity="0\.62"' -and
             $telemetryXaml -match 'ColumnDefinition Width="1\.55\*"') 'Telemetry live data must use a compact metric grid, a visible drone fallback and pixel-scrolling content.'
Assert-True ($telemetryXaml -match 'Width="780" Height="720"' -and $telemetryXaml -match 'CaptionHeight="32"' -and
             $telemetryXaml -match 'HorizontalAlignment="Right" VerticalAlignment="Top" Click="CloseWindow"\s+Panel\.ZIndex="1"' -and
             $english -match 'TelemetryPermissionBody">[^<]+private solo sessions, never in public or multiplayer sessions' -and
             $english -match 'HelpGameBody">[^<]+private solo session' -and
             $telemetryXaml -match 'MouseLeftButtonDown="TitleBarMouseLeftButtonDown"' -and
             $telemetryCode -match 'PilotNameText\.Text' -and
             $telemetryCode -match 'SteamDisplayNameProvider\.TryGetDisplayName') 'Telemetry must use a compact draggable shell and show the local Steam display name.'

Assert-True ($overlayXaml -match 'AllowsTransparency="True"') 'The overlay must stay transparent.'
Assert-True ($overlayXaml -match 'Topmost="True"') 'The overlay must stay above the game.'
Assert-True ($overlayXaml -match 'ShowActivated="False"') 'The overlay must not steal focus.'
Assert-True ($overlayCode -match 'TransparentStyle' -and $overlayCode -match 'updated \|= TransparentStyle') 'The locked overlay must be click-through.'
Assert-True ($overlayCode -match 'WidgetMouseMove' -and $overlayCode -match 'Canvas\.SetLeft') 'Overlay edit mode must support widget repositioning.'
Assert-True ($overlayXaml -match 'LeaderboardWidget' -and $overlayXaml -match 'PersonalTimerWidget' -and
             $overlayXaml -match 'LocalRoleWidget' -and $overlayXaml -match 'PlayersWidget' -and
             $overlayXaml -match 'FinalResultWidget' -and $overlayXaml -match 'DirectionWidget' -and
             $overlayXaml -match 'StartCountdownWidget' -and
             ([regex]::Matches($overlayXaml, '<Grid x:Name="\w+Widget" Tag=')).Count -eq 7 -and
             $overlayXaml -notmatch 'ToastWidget|ConnectionWidget') 'The overlay must expose exactly the seven registered HUD widgets.'
Assert-True ($overlayXaml -match 'x:Name="PersonalTimerBody"(?s:.*?)Width="240" Height="64"' -and
             $overlayXaml -match 'x:Name="LocalRoleBody" Height="64" MinWidth="168"' -and
             $overlayXaml -match 'x:Name="DirectionBar" Width="420" Height="64"' -and
             $overlayLayout -match 'OverlayDirectionOptions\(bool ShowDistance = false\)' -and
             $overlayXaml -match 'x:Name="DirectionTrack"(?s:.*?)Property="Height" Value="48"(?s:.*?)Text="\{Binding DistanceText\}" FontSize="15"(?s:.*?)ShowDirectionDistance(?s:.*?)</ItemsControl>(?s:.*?)x:Name="HeadingDot" Canvas.Left="206.7" Canvas.Top="20.7"' -and
             $overlayXaml -match 'Text="\{Binding StandbyText\}" Foreground="\{(?:StaticResource TextBrush|DynamicResource FlightPrimary)\}"' -and
             $overlayCode -match 'CalculateHudPosition' -and $overlayCode -match 'IsFactoryAnchor') 'HUD geometry must retain the 420-DIP strip, readable distance and explicit standby contrast.'
$playersWidgetXaml = [regex]::Match($overlayXaml, 'x:Name="PlayersWidget"(?s:.*?)x:Name="FinalResultWidget"').Value
$namedRoster = [regex]::Match($playersWidgetXaml, '<DataTemplate>(?s:.*?)</DataTemplate>').Value
Assert-True ($namedRoster.Contains('ImageSource="{Binding AvatarSource}"') -and
             $namedRoster.Contains('Binding="{Binding HasAvatar}" Value="True"') -and
             $namedRoster.Contains('BasedOn="{StaticResource RoleGlyph}"') -and
             $namedRoster.Contains('Text="{Binding DisplayName}"')) 'Named rows must show portraits when available and role symbols otherwise.'
Assert-True ($overlayXaml.Contains('Style="{StaticResource RoleGlyph}" Fill="{DynamicResource FlightBase}"') -and
             $overlayXaml.Contains('Text="{Binding ClusterText}" Foreground="{DynamicResource FlightBase}"')) 'Single and grouped contacts must use the contrasting system color.'
Assert-True ($startingBeam.Contains('!LocalSettings.Load().ReduceMotion') -and
             $startingBeam.Contains('!IsHighContrast && SystemParameters.ClientAreaAnimation') -and
             $startingBeam.Contains('frame?.WithoutMotion()')) 'The start must retain distinct signals when motion is disabled by Windows or the player.'
Assert-True ($playersWidgetXaml -match '<ImageBrush ImageSource="\{Binding AvatarSource\}"' -and
             $playersWidgetXaml -notmatch ('Text="' + [char]0x2022 + '"') -and
             $playersWidgetXaml -match 'RoleAccent' -and $playersWidgetXaml -notmatch 'Crown') 'The compact player list must use circular role-colored avatars without crown or placeholder rows.'
Assert-True ($playersWidgetXaml -match '<Setter Property="Width" Value="60"' -and
             $playersWidgetXaml -match '<Grid Height="44" Width="40"' -and
             $playersWidgetXaml -match '<Grid Width="36" Height="36" HorizontalAlignment="Center" VerticalAlignment="Center">' -and
             $playersWidgetXaml -match 'Property="Padding" Value="10,8"') 'Avatar-only cards must reserve a padded 40-DIP slot around each centered 36-DIP avatar so its right-hand outline is never clipped.'
Assert-True ($leaderboardWidgetXaml -match 'FlightHeader' -and $playersWidgetXaml -match 'FlightHeader' -and
             $leaderboardWidgetXaml -match 'Height="40"' -and $playersWidgetXaml -match 'Height="40"' -and
             $leaderboardWidgetXaml -notmatch 'Alternation|FlightLocal' -and $playersWidgetXaml -notmatch 'Alternation|FlightLocal' -and
             $playersWidgetXaml -match 'RoleTextStyle' -and $playersWidgetXaml -match 'RoleGlyph' -and
             $overlayViewModel -match 'orderedPlayers = ordered\.Select' -and
             $overlayCode -match 'FlightBase.+Color\.FromRgb\(7, 11, 17\)' -and
             $overlayCode -match 'FlightField.+Color\.FromRgb\(28, 41, 58\)') 'Both flight lists must follow one score order on uniform 40-DIP dark rows under matching headers.'
Assert-True ($evaderWingSvg -match 'viewBox="0 0 256 256"' -and
             $evaderWingSvg -match 'fill="#6BDFFE"' -and
             $evaderWingSvg -match 'M 241\.33846 15\.03378' -and
             $hunterTargetSvg -match 'viewBox="0 0 256 256"' -and
             $hunterTargetSvg -match 'fill="#FE574E"' -and
             $hunterTargetSvg -match 'M 120 14 A 8 8 0 0 1 136 14' -and
             $iconsXaml -match 'x:Key="EvaderWingGeometry"' -and
             $iconsXaml -match 'M241\.33846,15\.03378' -and
             $iconsXaml -match 'x:Key="HunterTargetGeometry"' -and
             $iconsXaml -match 'M120,14 A8,8 0 0 1 136,14' -and
             $localRoleWidgetXaml -match 'Style="\{StaticResource RoleGlyph\}"' -and
             $overlayXaml -match 'RoleGlyph(?s:.*?)EvaderWingGeometry(?s:.*?)FlightEvader(?s:.*?)IsHunter(?s:.*?)HunterTargetGeometry(?s:.*?)FlightHunter' -and
             $overlayCode -match 'FlightEvader.+Color\.FromRgb\(8, 127, 245\)' -and
             $overlayCode -match 'FlightHunter.+Color\.FromRgb\(255, 82, 99\)') 'The HUD must use the supplied wing and reticle with the semantic role colors.'
Assert-True ($themeXaml -match '<Color x:Key="AccentColor">#087FF5</Color>' -and
             $themeXaml -match '<Color x:Key="EvaderColor">#087FF5</Color>' -and
             $overlayViewModel -match 'RoleAccent\s*=>\s*IsHunter\s*\?\s*"#FF5263"\s*:\s*"#087FF5"') 'Evader accents must use the same #087FF5 product blue as the rest of FPV Chase & Tag.'
$flightNameStyle = [regex]::Match($overlayXaml, '(?s)<Style x:Key="FlightName".*?</Style>').Value
$flightRow = [regex]::Match($overlayXaml, '(?s)<Style x:Key="FlightRowText".*?</Style>').Value
Assert-True ($flightRow.Contains('Property="FontWeight" Value="SemiBold"') -and
             $flightRow.Contains('Property="FontSize" Value="16"') -and
             $flightNameStyle.Contains('BasedOn="{StaticResource FlightRowText}"') -and
             $overlayXaml -notmatch 'PilotNamePresenter' -and
             $overlayXaml -match 'x:Key="FlightRank".+BasedOn="\{StaticResource FlightRowText\}"' -and
             $overlayXaml -match 'x:Key="RoleTextStyle".+BasedOn="\{StaticResource FlightRowText\}"' -and
             $leaderboardWidgetXaml.Contains('Text="{Binding TotalText}" Style="{StaticResource FlightRowText}"') -and
             $flightNameStyle -notmatch 'IsLocal|ExtraBold' -and
             $leaderboardWidgetXaml.Contains('Style="{StaticResource FlightName}"') -and
             $playersWidgetXaml.Contains('Style="{StaticResource FlightName}"')) 'Use one semibold name style in both flight lists.'
Assert-True ($overlayAccentBorderThickness -eq '2' -and
             $overlayAccentStrokeThickness -eq $overlayAccentBorderThickness -and
             $leaderboardWidgetXaml -match 'Margin="8,4".+BorderThickness="\{StaticResource OverlayAccentBorderThickness\}"' -and
             $localRoleWidgetXaml -notmatch 'BorderBrush="\{Binding RoleAccent\}"' -and
             $localRoleWidgetXaml -match 'HudYourRole(?s:.*?)HudCaptured(?s:.*?)HudPaused' -and
             $playersWidgetXaml -match 'StrokeThickness="\{StaticResource OverlayAccentStrokeThickness\}"' -and
             $finalResultXaml -match 'Ellipse Fill="\{DynamicResource FlightAvatar\}"' -and
             $finalResultXaml -match 'ImageBrush ImageSource="\{Binding AvatarSource\}"') 'The local inset and compact avatar use 2-DIP outlines. Role and result panels retain unframed symbols.'
Assert-True ($personalTimerXaml -match 'FlightDigits' -and $overlayXaml -match 'x:Key="FlightDigits">Bahnschrift, Segoe UI' -and
             $personalTimerXaml -match 'FontWeight="ExtraBold"' -and
             $personalTimerXaml -match 'Typography\.NumeralAlignment="Tabular"' -and
             $personalTimerXaml -notmatch 'Cascadia') 'The HUD timer must use the dedicated bold square display family with tabular numerals instead of Cascadia Mono.'
Assert-True ($personalTimerXaml -match 'Property="Text" Value="\{Binding RoundText\}"' -and
             $overlayViewModel -match 'InfectionRoundIndicatorFormat' -and
             $overlayViewModel -match 'state\.MatchRemaining \?\? TimeSpan\.Zero' -and
             $overlayViewModel -match 'player\.RoundEscape') 'Infection live HUD must show the authoritative descending round clock, round index and current-round scores.'
Assert-True ($overlayXaml -match 'ResultTitle' -and
             $overlayViewModel -match 'CreateResultSummary' -and
             $victoryTrophyAsset.Length -gt 100000 -and
             $defeatSkullAsset.Length -eq 637804 -and
             $defeatSkullHash -eq '686C5C8DEDB982A8A16EE8073A949044055DBD94FEED18E413DAA96E4C96D115' -and
             $appProject -match '<Resource Include="Assets/Hud/victory-trophy-laurels\.png"' -and
             $appProject -match '<Resource Include="Assets/Hud/defeat-skull\.png"' -and
             $finalResultXaml -match 'victory-trophy-laurels\.png' -and
             $finalResultXaml -match 'defeat-skull\.png' -and
             $finalResultXaml -notmatch 'SkullGeometry' -and
             ([regex]::Matches($finalResultXaml, 'RenderOptions\.BitmapScalingMode="HighQuality"')).Count -ge 2) 'The deterministic result widget must use the exact supplied high-quality trophy and defeat-skull raster assets without the old vector skull.'
Assert-True ($finalResultXaml -notmatch 'ResultSubtitle|TotalEscapeRanking' -and
             $overlayViewModel -notmatch 'ResultSubtitle|TotalEscapeRanking') 'Final results must not display or retain the cumulative-escape subtitle.'
Assert-True ($overlayViewModel -match 'OverlayMatchOutcome\.Victory\s*=>\s*"MatchVictoryTitle"' -and
             $overlayViewModel -match 'OverlayMatchOutcome\.Defeat\s*=>\s*"MatchDefeatTitle"' -and
             $english -match '<sys:String x:Key="MatchVictoryTitle">[^<]*!</sys:String>' -and
             $english -match '<sys:String x:Key="MatchDefeatTitle">[^<]*!</sys:String>') 'English victory and defeat titles must retain their exclamation mark.'
$defeatHaloIndex = $finalResultXaml.IndexOf('x:Name="DefeatHalo"', [System.StringComparison]::Ordinal)
$defeatSkullIndex = $finalResultXaml.IndexOf('defeat-skull.png', [System.StringComparison]::Ordinal)
Assert-True ($defeatHaloIndex -ge 0 -and
             $defeatSkullIndex -gt $defeatHaloIndex) 'The defeat halo must be a named layer rendered behind the supplied skull image.'
Assert-True ($overlayCode -match 'var isResultsVisible\s*=\s*ViewModel\?\.IsResultsVisible\s*==\s*true\s*;' -and
             $overlayCode -match 'definition\.Scene\s*==\s*_editorScene' -and
             $overlayCode -match 'settings\.IsVisible\s*\|\|\s*definition\.Id\s*==\s*_selectedWidgetId' -and
             $overlayCode -match 'ShouldShowWidget\(definition\.Id, settings\.IsVisible, false, isResultsVisible\)') 'ApplyWidgetVisibility must keep editor scenes explicit while delegating live/result exclusivity to the tested widget-visibility policy.'
Assert-True ($finalResultXaml -match 'BorderThickness="0"' -and
             $finalResultXaml -notmatch 'BorderBrush="\{Binding ResultAccent\}"' -and
             $finalResultXaml -match 'CornerRadius="18" ClipToBounds="True"') 'Victory and defeat results must retain rounded clipping without a yellow or red outer outline.'
Assert-True ($finalResultXaml -notmatch 'WinnerCrownGeometry' -and
             $finalResultXaml -notmatch 'Text="\{Binding TimeText\}"(?s:.*?)WinnerCrown') 'The final ranking must not place a decorative crown beside the winner timer.'
Assert-True ($finalResultXaml -match 'ReadyStatusText' -and
             $finalResultXaml -match 'RematchReadyCommand' -and
             $finalResultXaml -match 'BackToLobbyCommand' -and
             $finalResultXaml -match 'DynamicResource MatchDetails' -and
             $finalResultXaml -match 'ToolTipService.ShowOnDisabled="True"' -and
             $finalResultXaml -match 'Value="\{Binding AutoReturnProgress, Mode=OneWay\}"') 'Victory, defeat and draw results must expose ready state, disabled match details, ready-for-rematch and the timed Back to lobby action.'
Assert-True ($finalResultXaml -match 'Visibility="\{Binding IsIntermediateRound' -and
             $finalResultXaml -match 'Text="\{Binding ResultRoundText\}"' -and
             $finalResultXaml -match 'Text="\{Binding ContinueText\}"' -and
             $finalResultXaml -match 'IsHitTestVisible="False"' -and
             $overlayViewModel -match 'CreateIntermediateResultRows' -and
             $overlayViewModel -match 'InfectionPreparingNextRound' -and
             $overlayViewModel -match 'IsResultsVisible && !IsIntermediateRound' -and
             $english -match 'x:Key="InfectionRoundComplete">Round complete<' -and
             $english -match 'x:Key="InfectionPreparingNextRound">Preparing next round') 'Infection intermissions must use a neutral cumulative ranking and an authoritative non-clickable Continue fill without exposing final-result actions.'
Assert-True ($settingsXaml -match 'SettingsInfectionRotations' -and
             $settingsXaml -match 'SelectedItem="\{Binding InfectionRotationCount' -and
             $mainViewModel -match 'ShouldShowDirectionTarget' -and
             $mainViewModel -match 'targetRole != localRole') 'Infection settings and direction targets must expose bounded rotations and opposite-role-only guidance.'
Assert-True ($themeXaml -match '<Color x:Key="AutoReturnProgressColor">#555A65</Color>' -and
             $themeXaml -match '<SolidColorBrush x:Key="AutoReturnProgressBrush" Color="\{DynamicResource AutoReturnProgressColor\}"' -and
             $finalResultXaml -match 'x:Name="BackToLobbySurface" ClipToBounds="True"' -and
             $finalResultXaml -match 'SizeChanged="BackToLobbySurfaceSizeChanged"' -and
             $finalResultXaml -match 'Value="\{Binding AutoReturnProgress, Mode=OneWay\}" Maximum="1" BorderThickness="0"' -and
             $finalResultXaml -match 'x:Name="PART_Indicator" Background="\{StaticResource AutoReturnProgressBrush\}"' -and
             $overlayCode -match 'new RectangleGeometry\((?s:.*?)surface\.ActualWidth(?s:.*?)12,(?s:.*?)12\)') 'The automatic-return fill must use semantic gray and a runtime-sized rounded clip that cannot draw a square inside the Back to lobby button.'
Assert-True ($overlayXaml -match 'controls:StartingBeam x:Name="MatchStartCountdown" Width="264" Height="168"' -and
             $overlayXaml -match 'Text="\{Binding CountdownText\}"' -and
             $overlayViewModel -match 'MatchStartGo' -and
             $overlayViewModel -match 'StopwatchClock\.Instance') 'The start overlay must render a monotonic three-two-one-go countdown.'
Assert-True ($overlayCode -match 'NonClientHitTestMessage' -and
             $overlayCode -match 'HitTestTransparent' -and
             $overlayCode -match 'GetWidgetCanvasBounds\(\)' -and
             $overlayCode -match 'MouseActivateNoActivate') 'The non-activating overlay must accept input only inside visible editable or result regions and remain click-through elsewhere.'
Assert-True ($finalResultXaml -match 'Text="\{Binding DisplayName\}"(?s:.*?LineHeight="18")(?s:.*?)VerticalAlignment="Center"' -and
             $finalResultXaml -match 'Grid.Column="1"(?s:.*?)FontStyle="Normal" FontWeight="SemiBold"(?s:.*?)LineHeight="18"(?s:.*?)VerticalAlignment="Center"(?s:.*?)DynamicResource You') 'The upright local (You) label must share the display-name baseline and vertical alignment.'
Assert-True ($finalResultXaml -match 'controls:VictoryCelebrationLayer' -and
             $finalResultXaml -match 'IsActive="\{Binding IsVictory\}"' -and
             $finalResultXaml -match 'IsAnimationEnabled="\{Binding AnimateVictory\}"' -and
             $finalResultXaml -match 'IsHitTestVisible="False"' -and
             $finalResultXaml.IndexOf('controls:VictoryCelebrationLayer', [System.StringComparison]::Ordinal) -lt $finalResultXaml.IndexOf('<StackPanel Margin="24,19,24,22"', [System.StringComparison]::Ordinal)) 'Victory effects must be non-interactive and rendered behind all trophy, title, ranking and score content.'
Assert-True ($victoryCelebrationControl -match 'Stopwatch' -and
             $victoryCelebrationControl -match 'CompositionTarget\.Rendering \+= CompositionTargetRendering' -and
             $victoryCelebrationControl -match 'CompositionTarget\.Rendering -= CompositionTargetRendering' -and
             $victoryCelebrationControl -match 'Unloaded \+= \(_, _\) => DetachRendering\(\)' -and
             $victoryCelebrationControl -match 'IsHitTestVisible = false' -and
             $victoryCelebrationControl -match 'PushClip\(new RectangleGeometry' -and
             $victoryCelebrationControl -match '18d,\s*18d' -and
             $victoryCelebrationControl -match 'PreviewElapsedSeconds') 'The native celebration layer must use a monotonic clock, detach its render callback, ignore input, clip effects to rounded bounds and support deterministic previews.'
Assert-True ($victoryCelebrationModel -match 'ParticleCapacity = 290' -and
             $victoryCelebrationModel -match 'SampleMedal' -and
             $victoryCelebrationControl -match 'DrawLaurels' -and
             $victoryCelebrationControl -match 'DrawScatter' -and
             $finalResultXaml -match 'TrophySource=' -and
             $victoryCelebrationModel -match 'BurstDurationSeconds = 2d' -and
             $victoryCelebrationModel -match 'RainDurationSeconds = 8d' -and
             $victoryCelebrationModel -match 'VictoryParticleLayer\.Far' -and
             $victoryCelebrationModel -match 'VictoryParticleLayer\.Main' -and
             $victoryCelebrationModel -match 'VictoryParticleLayer\.Near' -and
             $victoryCelebrationModel -match 'VictoryParticleLayer\.Sparkle' -and
             $victoryCelebrationModel -match 'reduceMotion') 'The bounded celebration model must stage a two-second burst, an eight-second rain and reduced-motion far/main/near/sparkle layers.'
Assert-True ($overlayXaml -match 'RankText' -and $overlayXaml -match 'DisplayName' -and
             $overlayXaml -match 'TotalText' -and $overlayXaml -match 'GapText' -and
             $overlayViewModel -match 'previousTotal is not null' -and
             $overlayViewModel -match 'GapReference == OverlayGapReference\.Previous' -and
             ([regex]::Matches($overlayViewModel, 'FormatRank\(rank\)')).Count -ge 2 -and
             $overlayViewModel -match 'rank switch(?s:.*?)1 => "1st"(?s:.*?)2 => "2nd"(?s:.*?)_ => "3rd"') 'Leaderboard and final results must expose rank, name, cumulative total and English podium ordinals.'
Assert-True ($overlayLayout -match 'CurrentSchemaVersion = 3' -and $overlayLayout -match 'OverlayWidgetRegistry' -and
             $overlayLayout -match 'MigrateVersionOne' -and $overlayLayout -match 'MaximumLayoutBytes' -and
             $overlayLayout -match 'AtomicFile\.WriteAllText\(path, json, MaximumLayoutBytes\)') 'The versioned widget registry must clamp hostile layouts, migrate v1 and save atomically.'
Assert-True ($overlayCode -match 'WidgetMouseMove' -and $overlayCode -match 'Canvas\.SetLeft' -and
             $overlayCode -match 'SafeMargin = 12d' -and $overlayCode -match 'SnapAxis' -and
             $overlayCode -match 'ModifierKeys\.Alt' -and $overlayCode -match 'BeginEditSession' -and
             $overlayCode -match 'elements\.Host\.SizeChanged \+= WidgetHostSizeChanged' -and
             $overlayCode -match 'private void WidgetHostSizeChanged' -and
             $overlayXaml -match 'x:Name="VerticalSnapGuide"' -and
             $overlayXaml -notmatch 'LeaderboardTools|PersonalTimerTools|LocalRoleTools|PlayersTools|FinalResultTools|ContextMenu') 'Overlay editing must use safe contained whole-card dragging with optional snapping and no floating toolbars.'
Assert-True ($english -match 'OverlayLayoutMode">Overlay layout' -and
             $english -match 'HudPreviewDataNotice">Fictional sample data is shown on the HUD canvas\.' -and
             ([regex]::Matches($english, 'x:Key="Hud(?:Leaderboard|PersonalTimer|LocalRole|Players|Direction|FinalResult|StartCountdown)Description"')).Count -eq 7 -and
             $hudEditorXaml -match 'Text="\{DynamicResource HudPreviewDataNotice\}"' -and
             $hudEditorXaml -match 'Text="\{Binding SelectedElementDescription\}"' -and
             $hudEditorViewModel -match 'SelectedElementDescription' -and
             $overlayCode -match 'elements\.Body\.DataContext = _editPreview' -and
             $overlayCode -match 'elements\.Body\.ClearValue\(DataContextProperty\)' -and
             $overlayCode -match 'elements\.Body\.IsHitTestVisible = !_isEditMode' -and
             $overlayXaml -notmatch 'Skeleton' -and
             -not (Test-Path -LiteralPath (Join-Path $appRoot 'Controls\OverlayEditSkeletonFactory.cs')) -and
             ([regex]::Matches($overlayEditPreview, 'new PilotDefinition\("preview-')).Count -eq 8 -and
             $overlayEditPreview -match 'ParticipantViewModel\.SlotName\(index\)' -and
             $overlayEditPreview -match 'CreateAvatar' -and
             $overlayEditPreview -match 'OverlayTimerMode\.TotalWithAttempt' -and
             $overlayEditPreview -match 'OverlayGapReference\.Previous' -and
             $overlayEditPreview -notmatch 'PrivateMatchStateSnapshot|TelemetryPacket|FPVChaseAndTag\.Networking|CommandLine|Environment\.GetCommandLineArgs' -and
             $overlayViewModel -notmatch 'ParticipantViewModel\.SlotName|preview-local') 'HUD editing must show representative fictional values through the real widget bodies while keeping them isolated from match state and runtime data.'
Assert-True ($overlayCode -match 'SetWindowPos' -and $overlayCode -match 'Uncrashed-Win64-Shipping' -and
             $appProject -match '<ApplicationHighDpiMode>PerMonitorV2</ApplicationHighDpiMode>') 'The overlay must target the game client area with per-monitor high-DPI awareness.'
Assert-True ($appCode -notmatch '--visual-demo|--visual-qa' -and
             $mainXaml -notmatch 'DemoBadge|IsVisualDemo' -and
             $mainViewModel -notmatch 'VisualDemo|AutomatedVisualDemoSession|DemoSessionState' -and
             -not (Test-Path -LiteralPath (Join-Path $appRoot 'Gameplay\AutomatedVisualDemoSession.cs')) -and
             -not (Test-Path -LiteralPath (Join-Path $appRoot 'Gameplay\DemoSessionState.cs'))) 'The shipped application must not contain an interactive simulation/demo mode.'

Assert-True ($mainXaml -match 'Click="ShowSettings"' -and
             $settingsXaml -match 'GeneralNav' -and $settingsXaml -match 'InterfaceNav' -and
             $settingsXaml -match 'AudioNav' -and $settingsXaml -match 'TelemetryNav' -and
             $settingsXaml -match 'UpdatesNav' -and
             $settingsXaml -match 'DiagnosticsNav' -and
             $settingsXaml -notmatch 'AccessibilityNav|ConnectionNav') 'The application Settings window must expose exactly the requested sidebar categories.'
Assert-True ($hudEditorXaml -match 'Title="\{DynamicResource HudEditorTitle\}"' -and
             $hudEditorXaml -match 'Width="360" Height="720" MinWidth="320" MinHeight="600"' -and
             $hudEditorXaml -match 'ShowInTaskbar="True" Topmost="True"' -and
             ([regex]::Matches($hudEditorXaml, 'x:Name="HudEditorOuterFrame"')).Count -eq 1 -and
             $hudEditorXaml -match 'x:Name="HudEditorOuterFrame" Grid\.RowSpan="4" Fill="Transparent"(?s:.*?)Stroke="\{StaticResource BorderBrush\}" StrokeThickness="1"(?s:.*?)RadiusX="10" RadiusY="10" Margin="0\.5" Panel\.ZIndex="20"(?s:.*?)IsHitTestVisible="False" SnapsToDevicePixels="False"' -and
             $hudEditorXaml -match '<Border Grid\.Row="0" BorderBrush="\{StaticResource BorderBrush\}" BorderThickness="0"(?s:.*?)Background="\{StaticResource WindowBrush\}"' -and
             $hudEditorXaml -match '<Border x:Name="HudEditorFooter" Grid\.Row="3" Background="\{StaticResource WindowBrush\}"(?s:.*?)BorderThickness="0"' -and
             $hudEditorXaml -match 'x:Name="HudEditorFooterActions"(?s:.*?)<ColumnDefinition Width="36" /><ColumnDefinition Width="6" /><ColumnDefinition Width="36" />(?s:.*?)<ColumnDefinition Width="8" />(?s:.*?)<ColumnDefinition Width="\*" /><ColumnDefinition Width="6" />(?s:.*?)<ColumnDefinition Width="\*" /><ColumnDefinition Width="6" /><ColumnDefinition Width="\*" />' -and
             $hudEditorXaml -match 'Click="CancelEditing"(?s:.*?)Style="\{StaticResource HudCompactButtonStyle\}" HorizontalAlignment="Stretch"' -and
             $hudEditorXaml -match 'Click="ApplyEditing"(?s:.*?)Style="\{StaticResource HudCompactButtonStyle\}" HorizontalAlignment="Stretch"' -and
             $hudEditorXaml -match 'Click="DoneEditing"(?s:.*?)Style="\{StaticResource HudPrimaryCompactButtonStyle\}" HorizontalAlignment="Stretch"' -and
             $hudEditorXaml -notmatch 'BorderThickness="1,1,1,0"|BorderThickness="1,1,1,1"' -and
             $hudEditorXaml -notmatch 'BorderThickness="0,1,0,0"' -and
             $hudEditorXaml -notmatch 'Margin="0,-1,-1,0"' -and
             $hudEditorXaml -match 'x:Name="DisplayExpander"' -and
             $hudEditorXaml -match 'x:Name="ContentExpander"' -and
             $hudEditorXaml -match 'x:Name="ResetExpander"' -and
             $hudEditorXaml -notmatch '<ComboBox' -and
             ([regex]::Matches($hudEditorXaml, 'Style="\{StaticResource HudSegmentedListStyle\}"')).Count -eq 4 -and
             $hudEditorCode -match 'FindVisualParent<ListBox>' -and
             $hudEditorCode -match 'FindVisualParent<ListBoxItem>' -and
             $hudEditorCode -match 'ModifierKeys\.Control(?s:.*?)Key\.Enter' -and
             $hudEditorCode -match 'NudgeSelectedWidget' -and
             $hudEditorViewModel -match 'OverlayLayoutStore\.TrySave' -and
             $hudEditorViewModel -match 'HudEditorDraftLayoutChanged' -and
             ($hudEditorViewModel -match 'override string ToString\(\)\s*=>\s*Label' -or
              $hudEditorXaml -match 'TextSearch\.TextPath="Label"') -and
             $hudEditorCoordinator -match 'WindowState\.Minimized' -and
             $hudEditorPlacement -match 'HudEditorPlacement' -and
             $hudEditorPlacement -match 'CalculateEffectiveApplicationScale' -and
             $hudEditorXaml -match 'x:Key="HudElementSelectButtonStyle"(?s:.*?)IsKeyboardFocused' -and
             $themeXaml -match 'x:Name="SliderFocusSurface"(?s:.*?)IsKeyboardFocused' -and
             $hudEditorViewModel -match '_mainViewModel\.SetHudEditorScene\(scene\)(?s:.*?)SelectHudEditorWidget\(_selectedElement\?\.Id\)' -and
             $mainViewModel -match '_hudEditorSessionActive(?s:.*?)_hudEditorHideRequested = true' -and
             $mainViewModel -match 'shouldShowOverlayForState(?s:.*?)_hudEditorHideRequested = false' -and
             $mainViewModel -match 'shouldShowOverlayForState(?s:.*?)_hudEditorShowRequested = true' -and
             $mainViewModel -match '_hudEditorOverlayWasVisible \|\| _hudEditorShowRequested' -and
             $overlayService -match 'if \(!_externalEditSessionActive\)(?s:.*?)_window\.SetEditMode' -and
             $mainViewModel -match 'ToggleOverlayCommand = new RelayCommand\(ToggleOverlay, \(\) => !_hudEditorSessionActive\)' -and
             $mainViewModel -match 'BeginHudEditorSession' -and $mainViewModel -match 'EndHudEditorSession') 'The detached HUD Editor must remain single-instance, transactional, previewable, keyboard-operable and unable to hide its temporary editing canvas.'
Assert-True ($mainWindowXaml -match 'x:Name="SettingsGearRotation"' -and
             $themeXaml -match '<FontFamily x:Key="SymbolFontFamily">Segoe Fluent Icons, Segoe MDL2 Assets</FontFamily>' -and
             $mainWindowXaml -match 'x:Name="SettingsGearGlyph"(?s:.*?)FontFamily="\{StaticResource SymbolFontFamily\}"' -and
             $participantListXaml -match 'Text="&#xE77B;" FontFamily="\{StaticResource SymbolFontFamily\}"' -and
             ($themeXaml + $mainWindowXaml + $participantListXaml + $overlayXaml) -notmatch '"Segoe Fluent Icons"' -and
             $mainWindowXaml -match 'TranslateTransform X="0" Y="0\.75"' -and
             $mainWindowXaml -match 'Grid\.RowSpan="2"(?s:.*?)Margin="0,0,-6,13"(?s:.*?)<Grid Width="53" Height="53" ClipToBounds="False">(?s:.*?)x:Name="SettingsButton"(?s:.*?)HorizontalAlignment="Left" VerticalAlignment="Bottom"(?s:.*?)x:Name="UpdateNotificationDot" Width="13" Height="13"(?s:.*?)HorizontalAlignment="Left" VerticalAlignment="Top" Margin="36,4,0,0"' -and
             $mainWindowXaml -match 'AllowsTransparency="True" StaysOpen="True"' -and
             $mainWindowXaml -notmatch '<Border Height="1" Background="\{StaticResource BorderBrush\}" Margin="2,4,2,10"' -and
             $mainWindowXaml -match 'Click="ShowSettings" Margin="0,0,0,8"' -and
             $mainWindowXaml -match 'Click="ShowTelemetry" Margin="0,0,0,8"' -and
             $mainWindowXaml -match 'x:Name="UpdateMenuSeparator"(?s:.*?)Margin="2,12,2,12" Visibility="Collapsed"' -and
             $mainWindowXaml -match 'x:Name="UpdateMenuButton"(?s:.*?)Style="\{StaticResource PrimaryButtonStyle\}"(?s:.*?)Foreground="\{StaticResource OnAccentBrush\}"(?s:.*?)Visibility="Collapsed"' -and
             $mainWindowXaml -match 'Content="\{Binding HudVisibilityButtonText\}"(?s:.*?)Command="\{Binding ToggleOverlayCommand\}"' -and
             $mainWindowXaml -match 'Content="\{DynamicResource EditHud\}"(?s:.*?)Click="ShowHudEditor"' -and
             $settingsXaml -match 'Content="\{Binding HudVisibilityButtonText\}"(?s:.*?)Command="\{Binding ToggleOverlayCommand\}"' -and
             $settingsXaml -match 'Content="\{DynamicResource EditHud\}"(?s:.*?)Click="OpenHudEditor"' -and
             $settingsXaml -notmatch 'LeaderboardWidgetToggle|PersonalTimerWidgetToggle|LocalRoleWidgetToggle|PlayersWidgetToggle|FinalResultWidgetToggle' -and
             $mainCode -match 'SetAvailableUpdate\(release\)' -and
             $mainCode -match 'ApplicationUpdateState\.UpToDate(?s:.*?)SetAvailableUpdate\(null\)' -and
             $mainCode -match 'SettingsGearOpenAngle = 120d' -and
             $mainCode -match 'SettingsGearAnimationDuration = TimeSpan\.FromMilliseconds\(240\)' -and
             $mainCode -match 'DismissSettingsPopupForPointer\(SettingsButton\.IsMouseOver\)' -and
             $mainCode -match 'private void ToggleSettings\(object sender, RoutedEventArgs e\) => SettingsPopup\.IsOpen = true' -and
             $previewRenderer -match 'DismissSettingsPopupForPointer\(settingsButtonPressed: true\)' -and
             $previewRenderer -match 'DismissSettingsPopupForPointer\(settingsButtonPressed: false\)' -and
             $previewRenderer -match 'RenderElementRegion\((?s:.*?)padding: 10d,(?s:.*?)dpi: 144d\)' -and
             $mainCode -match 'AppearanceService\.AnimationsEnabled' -and
             $mainCode -notmatch 'SettingsGearGlyph\.BeginAnimation') 'The centered six-tooth settings gear must rotate by exactly two teeth without an opacity pulse, expose HUD visibility and editor actions plus one top-right update badge, keep one symmetric separator before Update, and close its popup on either a second Settings press or an outside press.'
Assert-True ($mainWindowXaml -match '<RowDefinition Height="91" />' -and
             $mainWindowXaml -match 'x:Name="LayoutRoot" Margin="40,0,40,36"' -and
             $mainWindowXaml -match 'x:Name="FooterSection" Grid\.Row="8" Margin="0,24,0,0"') 'The compact header and footer must keep matching top/bottom breathing room while preserving the shared 24-pixel divider rhythm.'
Assert-True ($settingsXaml -notmatch 'SystemLanguageToggle' -and $settingsXaml -match 'MinimizeTrayToggle' -and
             $settingsXaml -match 'RememberModeToggle' -and $settingsXaml -notmatch 'ThemeCombo' -and
             $settingsXaml -match 'RematchAutoReturnSeconds' -and
             $settingsXaml -match 'ScaleCombo' -and $settingsXaml -match 'OverlayDisplayCombo' -and
             $settingsXaml -match 'ReduceMotionToggle' -and
             $settingsXaml -match 'EvaderSoundCombo' -and $settingsXaml -match 'HunterSoundCombo' -and
             $settingsXaml -match 'VictorySoundCombo' -and $settingsXaml -match 'DefeatSoundCombo' -and
             $settingsXaml -match 'SoundSyncToggle' -and
             $settingsXaml -match 'MasterVolumeSlider' -and
             $settingsXaml -match 'EvaderSoundVolumeSlider' -and
             $settingsXaml -match 'HunterSoundVolumeSlider' -and
             $settingsXaml -match 'VictorySoundVolumeSlider' -and
             $settingsXaml -match 'DefeatSoundVolumeSlider' -and
             $settingsXaml -notmatch 'SettingsAudioComingSoon') 'Settings must provide functional general, interface and role-audio preferences.'
Assert-True ($audioPageXaml -match 'SettingsRoleChangeSounds\}" Style="\{StaticResource AudioSectionTitleStyle\}"' -and
             $audioPageXaml -match 'SoundSyncToggle"(?s:.*?)Content="&#xE895;"' -and
             $audioPageXaml -match 'VerticalScrollBarVisibility="Auto"' -and
             $audioPageXaml -match 'SettingsResultSounds' -and
             $audioPageXaml -match 'SettingsVolumeControls' -and
             $audioPageXaml -notmatch '<Border Style="\{StaticResource SettingsCardStyle\}"[^>]*>\s*<StackPanel>\s*<TextBlock Text="\{DynamicResource SettingsRoleChangeSounds\}"') 'Audio must keep role/result selectors on one visual level and scroll independent volume controls safely.'
Assert-True ($roleAudioFiles.Count -eq 26 -and
             @($roleAudioFiles | Where-Object { $_.Length -le 44 -or $_.Length -gt 1MB }).Count -eq 0 -and
             @($roleAudioFiles | Where-Object { $_.Name -notmatch '^[0-9]{3}_[a-z]+_(evader|hunter)\.wav$' }).Count -eq 0) 'The thirteen bounded Evader/Hunter WAV pairs are incomplete or unsafe.'
Assert-True ($resultAudioFiles.Count -eq 2 -and
             @($resultAudioFiles | Where-Object { $_.Length -le 44 -or $_.Length -gt 1MB }).Count -eq 0 -and
             @($resultAudioFiles | Where-Object { $_.Name -notin @('result-win.wav', 'result-loss.wav') }).Count -eq 0 -and
             (Get-FileHash -LiteralPath (Join-Path $appRoot 'Assets\Audio\Results\result-win.wav') -Algorithm SHA256).Hash -eq 'DACFD76B209EA141FCBA1C1643C30CFD291015D45C919F11DD8993D423A37CE5' -and
             (Get-FileHash -LiteralPath (Join-Path $appRoot 'Assets\Audio\Results\result-loss.wav') -Algorithm SHA256).Hash -eq '8C90EFD41D5DDCA841B75C037D3A31FE5025D6CC46FFBBEF2BD8580B535A63C1') 'The bounded victory/defeat PCM WAV assets are missing or changed unexpectedly.'
Assert-True ($appCode -match 'roleAudio: new RoleAudioService\(\)' -and
             $mainCode -match 'roleAudio: roleAudio' -and $mainViewModel -match 'roleAudio: null' -and
             $roleAudioService -match 'Application\.Current is not App' -and
             ($mainCode + $mainViewModel + $previewRenderer + $uiPreviewApp + $interactionRenderer + $displayCatalogRenderer) -notmatch 'new\s+(?:RoleAudioService|MediaPlayer)\s*\(') 'Only normal desktop startup may enable media playback. Automated checks and previews must stay silent.'
Assert-True ($roleAudioService -match 'MediaPlayer' -and $roleAudioService -match 'RoleTransitionSoundPolicy' -and
             $roleAudioService -match 'GameEventKind\.Capture' -and $roleAudioService -match 'lastEvent\.StateVersion <= lastPlayedStateVersion' -and
             $roleAudioService -match 'MatchResultSoundPolicy' -and $roleAudioService -match 'state\.Phase != MatchPhase\.Finished' -and
             $roleAudioService -match 'winners\.Length != 1' -and $roleAudioService -match 'CalculateVolume' -and
             $mainViewModel -match 'RoleTransitionSoundPolicy\.TrySelect' -and $mainViewModel -match '_roleAudio\?\.Play' -and
             $mainViewModel -match 'MatchResultSoundPolicy\.TrySelect' -and $mainViewModel -match '_roleAudio\?\.PlayResult' -and
             $settingsCode -match 'AudioSelectionChanged' -and $settingsCode -match 'PreviewEvaderSound' -and
             $settingsCode -match 'PreviewHunterSound' -and $settingsCode -match 'PreviewVictorySound' -and
             $settingsCode -match 'PreviewDefeatSound' -and $localSettings -match 'MasterVolumePercent' -and
             $localSettings -match 'EvaderRoleSoundVolumePercent' -and $localSettings -match 'VictorySoundVolumePercent' -and
             $appProject -match 'Assets/Audio/\*\.wav' -and $appProject -match 'Assets/Audio/Results/\*\.wav') 'Role and result audio must be persistent, previewable, independently volume-controlled, and triggered exactly once by authoritative transitions.'
Assert-True ($appearanceService -match 'InterfaceScalePercent' -and $appearanceService -match 'CalculateViewport' -and
             $appearanceService -match 'ApplyPreviewScale' -and
             $settingsCode -match 'AppearanceService\.ApplyPreviewScale\(this, 920, 680, scale\)' -and
             $settingsCode -match 'ShowActivated = false' -and
             $settingsCode -match 'IsHitTestVisible = false' -and
              $appearanceService -match 'SystemParameters\.HighContrast' -and
              $appearanceService -match 'SystemEvents\.DisplaySettingsChanged' -and
              $appearanceService -match 'window\.DpiChanged' -and
              $themeXaml -match 'DynamicResource WindowColor' -and
              $themeXaml -match 'x:Key="OnAccentBrush"' -and
              $trayIconService -match 'NotifyIcon') 'Application scale, Windows high contrast, per-monitor DPI, display hot-plug and system-tray behavior must be centralized.'
Assert-True ($overlayDisplayService -match 'Screen\.AllScreens' -and $overlayDisplayService -match 'DeviceName' -and
             $overlayCode -match 'OverlayDisplayService\.TryGetSelectedBounds' -and
             $overlayCode -match 'SystemEvents\.DisplaySettingsChanged' -and
             $overlayCode -match 'DpiChanged \+= OverlayDpiChanged' -and
             $overlayCode -match 'ScheduleTargetRefresh' -and
             $themeXaml -match 'x:Key="OverlayEditBackgroundBrush"' -and
             $localSettings -match 'OverlayDisplayId') 'Settings must provide a bounded display choice and the overlay must reposition after display hot-plug or DPI changes.'
Assert-True ($settingsXaml -match 'RunReportList' -and $settingsXaml -match 'ExportRunButton' -and
             $runReportArchive -match 'Maximum.*2_000_000|2_000_000' -and $runReportArchive -match 'SafeArchiveStore' -and
             $mainViewModel -match 'SaveRunReports') 'Run reports must remain bounded local files that can be listed and exported individually.'
Assert-True ($exceptionBoundary -match 'DispatcherUnhandledException' -and
             $exceptionBoundary -match 'application is not App' -and
             $exceptionBoundary -match 'UnobservedTaskException' -and
             $exceptionBoundary -match 'CurrentDomainUnhandledException' -and
             $exceptionBoundary -notmatch 'exception\.(Message|StackTrace|ToString)' -and
             $appCode -match 'AppExceptionBoundary\.Initialize' -and
             $appCSharp -notmatch 'async\s+void') 'WPF, task and async-event failures must pass through the redacted application exception boundary.'
Assert-True ($mainCode -notmatch 'ShowDialog\(\)' -and $mainCode -match '_settingsWindow\.Show\(\)' -and
             $mainCode -match '_telemetryWindow\.Show\(\)' -and $mainCode -match '_helpWindow\.Show\(\)' -and
             $helpXaml -match 'WindowStyle="None"' -and $helpXaml -match 'ShowInTaskbar="True"') 'Settings, Telemetry and Help must be independent non-modal windows with the shared custom shell.'
Assert-True ($settingsXaml -match 'CheckForUpdatesToggle' -and
             $settingsXaml -match 'CheckForUpdatesButton' -and
             $localSettings -match 'CheckForApplicationUpdates = true' -and
             $mainCode -match 'CheckForApplicationUpdatesAsync\(manual: false\)' -and
             $mainCode -match '_viewModel\.IsMatchActive' -and
             $mainCode -match '_applicationUpdateWindow\.Show\(\)' -and
             $applicationUpdateService -match 'startup-check-throttled' -and
             $applicationUpdateService -match 'DownloadAndLaunchAsync' -and
             $applicationUpdateService -match 'TryGetUpdateSignerSha256' -and
             $applicationUpdateService -match 'ValidateInstallerForLaunch' -and
             $applicationUpdateService -match 'InstallerAuthenticodeVerifier\.IsTrusted' -and
             $publicServiceConfiguration -match 'GetCustomAttributes<AssemblyMetadataAttribute>' -and
             $publicServiceConfiguration -match 'FPVCTUpdateSignerSha256' -and
             $publicServiceConfiguration -notmatch 'GetEnvironmentVariable\("FPVCT_UPDATE_SIGNER_SHA256"\)' -and
             $appProject -match 'AssemblyMetadata Include="FPVCTUpdateSignerSha256"' -and
             $authenticodeVerifier -match 'WinVerifyTrust' -and
             $authenticodeVerifier -match 'CryptographicOperations\.FixedTimeEquals' -and
             $applicationUpdateXaml -match 'ApplicationUpdateAvailable' -and
             $applicationUpdateXaml -match 'ApplicationUpdateWhatChanged' -and
             $applicationUpdateXaml -match 'ApplicationUpdateCurrentStatus' -and
             $applicationUpdateXaml -match 'VerticalScrollBarVisibility="Auto"' -and
             $applicationUpdateXaml -match 'Style="\{StaticResource CloseCaptionButtonStyle\}"' -and
             $applicationUpdateXaml -notmatch 'AppMarkWhite\.png|ApplicationUpdateSafetyNote|OpenReleaseButton|ApplicationUpdateWhatsNew' -and
             $applicationUpdateCode -match 'ApplyReleaseNotes' -and
             $applicationUpdateCode -match 'DismissedApplicationUpdateVersion') 'Application updates must be optional, throttled, non-modal, blocked during matches and presented as flat bounded structured release notes.'
Assert-True ($iconsXaml -match 'x:Key="UpdateSuccessCheckGeometry">M0,14 L12,26 L37,0</Geometry>' -and
             $iconsXaml -match 'x:Key="UpdateFailureCrossGeometry">M0,0 L25,25 M25,0 L0,25</Geometry>' -and
             $applicationUpdateResultXaml -match 'x:Name="SuccessIcon"(?s:.*?)StrokeThickness="9"' -and
             $applicationUpdateResultXaml -match 'x:Name="FailureIcon"(?s:.*?)StrokeThickness="11"' -and
             $appProject -match 'Assets/UpdateStatus/info-mark-gentleface\.svg' -and
             $appProject -notmatch 'Assets/UpdateStatus/\*|DefaultDroneThumbnail') 'The check and cross must be project-drawn strokes. The only embedded update SVG is the audited information mark.'
Assert-True ($appCode -match 'ApplicationUpdateResultWindow' -and
             $appCode -notmatch 'ShowPortableUpdateResult' -and
             $applicationUpdateResultXaml -match 'WindowStyle="None"' -and
             $applicationUpdateResultXaml -match 'Width="368" Height="176"' -and
             $applicationUpdateResultXaml -match '<RowDefinition Height="Auto" MinHeight="80" />' -and
             $applicationUpdateResultXaml -match '<RowDefinition Height="12" />' -and
             $applicationUpdateResultXaml -match 'x:Name="ResultIconSurface" Width="64" Height="64" CornerRadius="32"' -and
             $applicationUpdateResultXaml -match 'x:Name="SuccessIcon" Data="\{StaticResource UpdateSuccessCheckGeometry\}"(?s:.*?)Width="46" Height="35"' -and
             $applicationUpdateResultXaml -match 'x:Name="InformationIcon" Data="\{StaticResource UpdateInformationMarkGeometry\}"(?s:.*?)Width="8" Height="38"' -and
             $applicationUpdateResultXaml -match 'x:Name="FailureIcon" Data="\{StaticResource UpdateFailureCrossGeometry\}"' -and
             $applicationUpdateResultXaml -match 'HorizontalAlignment="Right" VerticalAlignment="Top" Click="CloseWindow"(?s:.*?)Panel\.ZIndex="1"' -and
             $applicationUpdateResultXaml -match 'Content="\{DynamicResource Close\}"(?s:.*?)HorizontalAlignment="Right"' -and
             $applicationUpdateResultXaml -notmatch 'AppMarkWhite\.png|ApplicationUpdateInstalledVersion|ApplicationUpdateWhatsNew|DetailsPanel|Segoe Fluent Icons|InformationIconRing|UpdateInformationGlyphGeometry' -and
             $applicationUpdateResultCode -match 'MaximumTextWidth = 440d' -and
             $applicationUpdateResultCode -match 'MeasureWindowSize\(\)' -and
             $applicationUpdateResultCode -match 'ResultTextColumn\.Width = new GridLength\(textWidth\)' -and
             $applicationUpdateResultCode -match 'Math\.Ceiling\(ResultTextStack\.DesiredSize\.Height\)' -and
             $applicationUpdateResultCode -match 'Math\.Ceiling\(textWidth / 2d\) \* 2d' -and
             $applicationUpdateResultCode -notmatch 'CompletedWidth|RelaunchFailedWidth|FailedWidth|ResolveWindowSize' -and
             $applicationUpdateResultCode -notmatch 'ShowReleaseDetails|ApplicationUpdateFallbackRelease|ApplicationUpdateTechnicalCode|ApplicationUpdateStatusDetails' -and
             $applicationUpdateXaml -match 'ApplicationUpdateWhatChanged' -and
             $applicationUpdateXaml -notmatch 'ApplicationUpdateWhatsNew|OpenReleaseButton|Release page' -and
             $applicationUpdateCode -match 'PendingApplicationUpdateStore\.Save' -and
             $pendingApplicationUpdateStore -match 'AtomicFile\.WriteAllBytes' -and
             $pendingApplicationUpdateStore -match 'TryConsume') 'Portable-update success must use a tightly packed branded completion shell with one larger success icon, one message, a caption-aligned top-right close glyph and a bottom-right Close action; release details remain visible only before installation.'
Assert-True ($informationMarkHash -eq '57F1515EFD2BC7AD4C9111847E5E4BD115E37CE294A2E6E341EE8BAAC1DD6D65' -and
             $informationMarkSvg -match 'Gentleface "info" \(line-round\), version 0\.3\.0, MIT' -and
             $informationMarkSvg -match 'outer circular paths were removed' -and
             $informationMarkSvg -notmatch 'M2\.904 2\.904' -and
             -not (Test-Path -LiteralPath (Join-Path $appRoot 'Assets\UpdateStatus\information-icon-uxwing.svg')) -and
             $iconsXaml -match 'UpdateInformationMarkGeometry' -and
             $iconsXaml -notmatch 'UpdateInformationGlyphGeometry' -and
             $thirdPartyNotices -match 'Gentleface `info`' -and
             $thirdPartyNotices -match '57F1515EFD2BC7AD4C9111847E5E4BD115E37CE294A2E6E341EE8BAAC1DD6D65' -and
             $assetProvenance -match 'Gentleface 0\.3\.0 info mark' -and
             $gentlefaceLicense -match '^MIT License' -and
             $gentlefaceLicense -match 'Permission is hereby granted' -and
             $appProject -match 'GENTLEFACE-LICENSE\.txt' -and
             $packageAppScript -match "'UE4SS-LICENSE\.txt', 'GENTLEFACE-LICENSE\.txt'") 'The update information state must use the audited bare Gentleface mark with no internal ring and preserve its MIT license plus provenance in source and packages.'
Assert-True ($applicationUpdateXaml -match 'x:Name="CancelButton"' -and
             $applicationUpdateXaml -match 'Click="CancelDownload"' -and
             $applicationUpdateCode -match 'RequestCancellation\(closeAfter: true\)' -and
             $applicationUpdateCode -match '_cancelRequestedByUser' -and
             $applicationUpdateCode -match '_dismissVersionOnClose = true' -and
             $applicationUpdateCode -match 'if \(_dismissVersionOnClose && !_installerStarted\)' -and
             $applicationUpdateXaml -match 'Click="DeferUpdate"' -and
             $applicationUpdateCode -notmatch 'if \(!_installerStarted\)\s*\{\s*var settings = LocalSettings\.Load') 'An update download must be cancellable, and cancellation, failure or a window-close action must not silently dismiss that version.'
Assert-True ($updaterProject -match '<OutputType>Exe</OutputType>' -and
             $updaterProject -match '<AssemblyName>FPVChaseAndTag\.Updater</AssemblyName>' -and
             $updaterProject -match 'FPVChaseAndTag\.Updates\.csproj' -and
             $updaterProject -notmatch '<UseWPF>true</UseWPF>' -and
             $solution -match 'src/FPVChaseAndTag\.Updater/FPVChaseAndTag\.Updater\.csproj' -and
             $packageAppScript -match "'-p:IncludeNativeLibrariesForSelfExtract=true'" -and
             $packageAppScript -match "'FPVChaseAndTag\.Updater\.exe'" -and
             $applicationUpdateService -match 'FPVChaseAndTag\.Updater\.exe' -and
             $applicationUpdateService -match 'RedirectStandardOutput\s*=\s*true' -and
             $applicationUpdateService -match 'PortableUpdaterProtocol\.ReadyMessage' -and
             $updaterProgram -match 'PortableUpdaterProtocol\.ReadyMessage' -and
             $updaterProtocol -match 'ReadyMessage\s*=\s*"FPVCT_UPDATER_READY_V1"' -and
             $applicationUpdateService -notmatch 'File\.Copy\(sourceExecutable') 'Portable updates must launch the dedicated non-WPF single-file helper and require its readiness handshake before shutdown.'
Assert-True ($updaterProgram -match '(?s)WriteRelaunchResult\(.+?PortableUpdateResultState\.Installed,.+?relaunchSucceeded: true\);\s*var updatedApplicationStarted = TryRelaunch\(.+?\);\s*if \(!updatedApplicationStarted\)' -and
             $updaterProgram -match '(?s)WriteRelaunchResult\(.+?PortableUpdateResultState\.InstallFailed,.+?relaunchSucceeded: true\);\s*var relaunched = TryRelaunch\(.+?\);\s*if \(!relaunched\)' -and
             $updaterProgram -notmatch '(?s)if \(!updatedApplicationStarted\).+?\}\s*WriteRelaunchResult\(' -and
             $updaterProgram -notmatch '(?s)if \(!relaunched\).+?\}\s*WriteRelaunchResult\(') 'The portable updater must publish one consumable terminal journal before relaunch and only rewrite it when Process.Start fails.'

Write-Host 'PASS canonical English resource set'
Write-Host 'PASS compact fixed non-fullscreen selected lobby layout and draggable caption'
Write-Host 'PASS functional segmented session, personal readiness and chaser controls'
Write-Host 'PASS command-driven Create, Join and personal Ready preview states'
Write-Host 'PASS separate deterministic one-hundred-two-file UI preview runner'
Write-Host 'PASS graphical lobby real-runtime wiring and public room creation'
Write-Host 'PASS explicit bounded diagnostic capture and manual identity-redacted sensitive export'
Write-Host 'PASS restrained no-gradient visual system'
Write-Host 'PASS role/result audio catalogues, selectors, previews and master plus four bounded channels'
Write-Host 'PASS transparent click-through editable overlay'
Write-Host 'PASS per-monitor overlay placement, compact role list and end-of-match results'
Write-Host 'PASS gated telemetry setup, package management and truthful live diagnostics'
Write-Host 'PASS private local Steam display-name discovery and two-state Ready control'
Write-Host 'PASS opt-in-safe GitHub release checks and non-modal application update prompt'
