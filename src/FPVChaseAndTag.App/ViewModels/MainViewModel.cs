using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using FPVChaseAndTag.App.Gameplay;
using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Transport;
using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.App.ViewModels;

internal enum HostRoomCreationTrigger
{
    ExplicitCreate = 0,
    ExplicitRenewal,
    Startup,
    InvitationExpired,
    SessionEnded,
}

internal enum ClipboardFeedbackKind
{
    None = 0,
    Copied,
    Pasted,
}

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly bool _persistSettings;
    internal bool PersistsSettings => _persistSettings;
    private readonly bool _enableNetwork;
    private readonly Func<bool> _ensureNetworkRuntime;
    private bool _animationsEnabled;
    private string _localDisplayName = "Pilot";
    private string? _localAvatarBase64;
    private string _sharedDisplayName = "Pilot";
    private string? _sharedAvatarBase64;
    private readonly IMonotonicClock _clock;
    private readonly InvitationAttemptRegistry _invitationAttempts = new();
    private readonly ParticipantLatencyTracker _participantLatencyTracker;
    private readonly Dictionary<string, string?> _participantAvatars = new(StringComparer.Ordinal);
    private readonly DispatcherTimer? _waitingDotsTimer;
    private readonly DispatcherTimer? _invitationExpiryTimer;
    private DispatcherTimer? _clipboardFeedbackTimer;
    private CancellationTokenSource? _sessionCancellation;
    private PrivateMatchHostSession? _hostSession;
    private Task<PrivateMatchReport>? _sessionTask;
    private PrivateMatchSessionControl? _sessionControl;
    private PrivateMatchStateSnapshot? _matchState;
    private AssistedConnectionDiagnostics? _diagnostics;
    private int _sessionGeneration;
    private string _invitationInput = string.Empty;
    private string _invitationCode = "—";
    private string _statusKey = "ConnectionPreparing";
    private string? _failureCode;
    private bool _isCreateMode;
    private bool _activeSessionIsHost;
    private bool _isBusy;
    private bool _settingsLocked;
    private double _captureDistance = 1.5d;
    private double _cooldownSeconds = 2d;
    private int _durationMinutes = 5;
    private int _rematchAutoReturnSeconds = 10;
    private int _selectedChaserIndex;
    private string _selectedHunterId = PrivateMatchOptions.RandomHunterId;
    private bool _shareSteamProfileWithPeers;
    private bool _disablePrimaryActionForPreview;
    private bool _forceInvitationValidationForPreview;
    private ulong _lastCaptureVersion;
    private IReadOnlyList<ChaserOptionViewModel> _chaserOptions = [];
    private DateTimeOffset? _invitationExpiresAtUtc;
    private long _invitationExpirySetTimestamp;
    private TimeSpan _invitationRemainingWhenSet;
    private bool _isHandlingExpiredInvitation;
    private bool _hadConnectedPeerForSession;
    private int _waitingDotCount;
    private bool _rematchRoundPending;
    private bool? _pendingRematchReady;
    private ClipboardFeedbackKind _clipboardFeedback;
    private long _clipboardFeedbackStartedAt;
    private static readonly TimeSpan ClipboardFeedbackDuration = TimeSpan.FromSeconds(1);
    public MainViewModel(
        bool persistSettings = true,
        bool enableNetwork = true,
        IMonotonicClock? clock = null)
        : this(persistSettings, enableNetwork, clock, roleAudio: null)
    {
    }

    internal MainViewModel(
        bool persistSettings,
        bool enableNetwork,
        IMonotonicClock? clock,
        IRoleAudio? roleAudio,
        Func<bool>? ensureNetworkRuntime = null)
    {
        _roleAudio = roleAudio;
        _persistSettings = persistSettings;
        _enableNetwork = enableNetwork;
        _ensureNetworkRuntime = ensureNetworkRuntime ?? NetworkRuntime.IsPresent;
        _animationsEnabled = AppearanceService.AnimationsEnabled;
        _clock = clock ?? StopwatchClock.Instance;
        _participantLatencyTracker = new ParticipantLatencyTracker(_clock);
        _waitingDotCount = enableNetwork ? 1 : 3;
        var settings = persistSettings
            ? LocalSettings.Load()
            : new LocalSettings(LastSessionMode: "create");
        _shareSteamProfileWithPeers = enableNetwork && settings.ShareSteamProfileWithPeers;
        RefreshLocalIdentity();
        _isCreateMode = settings.RememberLastSessionMode &&
            string.Equals(settings.LastSessionMode, "create", StringComparison.Ordinal);
        _activeSessionIsHost = _isCreateMode;
        _captureDistance = settings.CaptureDistanceMeters;
        _cooldownSeconds = settings.CooldownSeconds;
        _durationMinutes = settings.DurationMinutes;
        _rematchAutoReturnSeconds = settings.RematchAutoReturnSeconds;
        _diagnosticCaptureEnabled = settings.RecordDetailedDiagnostics;
        // Match HUD visibility is a per-match action, not the last window state.
        // Always surface the HUD when a real match starts; the player can still
        // hide it immediately from Settings without disabling the next match.
        _showOverlayOnMatchStart = true;

        Participants = [];
        _currentLocalParticipantId = _activeSessionIsHost
            ? PrivateMatchOptions.HostParticipantId
            : PrivateMatchOptions.ClientParticipantId;
        ResetParticipants(isHost: _activeSessionIsHost);
        InitializeGroupSessionSettings(settings);
        CreateSessionCommand = new AsyncRelayCommand(CreateSessionAsync, () => CanCreateOrRenewInvitation);
        RefreshSessionCommand = new AsyncRelayCommand(
            RefreshCreateSessionAsync,
            () => CanCreateOrRenewInvitation);
        JoinSessionCommand = new AsyncRelayCommand(JoinSessionAsync, () => CanJoinSession);
        SelectCreateCommand = new AsyncRelayCommand(SelectCreateAsync);
        SelectJoinCommand = new AsyncRelayCommand(SelectJoinAsync);
        CopyInvitationCommand = new RelayCommand(CopyInvitation, () => CanCopyCurrentInvitation);
        PasteInvitationCommand = new RelayCommand(PasteInvitation);
        ToggleReadyCommand = new RelayCommand(ToggleLocalReady, () => CanToggleReady);
        PrimaryActionCommand = new RelayCommand(PrimaryAction, () => CanUsePrimaryAction);
        IncreaseDistanceCommand = new RelayCommand(() => CaptureDistance += 0.25d, () => SettingsEditable);
        DecreaseDistanceCommand = new RelayCommand(() => CaptureDistance -= 0.25d, () => SettingsEditable);
        IncreaseProtectionCommand = new RelayCommand(() => CooldownSeconds += 1d, () => SettingsEditable);
        DecreaseProtectionCommand = new RelayCommand(() => CooldownSeconds -= 1d, () => SettingsEditable);
        IncreaseDurationCommand = new RelayCommand(() => DurationMinutes += 1, () => SettingsEditable);
        DecreaseDurationCommand = new RelayCommand(() => DurationMinutes -= 1, () => SettingsEditable);
        ToggleOverlayCommand = new RelayCommand(ToggleOverlay, () => !_hudEditorSessionActive);
        ToggleOverlayEditCommand = new RelayCommand(ToggleOverlayEdit, () => IsOverlayVisible);
        LaunchUncrashedCommand = new RelayCommand(ToggleUncrashed);
        _restartUncrashedCommand = new AsyncRelayCommand(RestartUncrashedAsync, () => IsUncrashedRunning);
        RestartUncrashedCommand = _restartUncrashedCommand;
        _exportDiagnosticsCommand = new AsyncRelayCommand(ExportDiagnosticsAsync, () => CanExportDiagnostics);
        ExportDiagnosticsCommand = _exportDiagnosticsCommand;
        CancelDiagnosticExportCommand = new RelayCommand(
            _exportDiagnosticsCommand.Cancel,
            () => IsDiagnosticExporting);
        _overlay.EditModeCompleted += OverlayEditModeCompleted;
        _overlay.ViewModel.RematchReadyRequested += OverlayRematchReadyRequested;
        _overlay.ViewModel.BackToLobbyRequested += OverlayBackToLobbyRequested;

        if (enableNetwork)
        {
            RefreshUncrashedProcessState();
            _gameProcessTimer = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background,
                (_, _) => RefreshUncrashedProcessState(), Dispatcher.CurrentDispatcher);
            _gameProcessTimer.Start();
            _waitingDotsTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(450), DispatcherPriority.Background,
                (_, _) => AdvanceWaitingDots(), Dispatcher.CurrentDispatcher);
            _waitingDotsTimer.Start();
            _invitationExpiryTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background,
                InvitationExpiryTimerTick, Dispatcher.CurrentDispatcher);
            _invitationExpiryTimer.Start();
            StartDroneProfileMonitoring();
        }

        RefreshLocalization();
    }

    public ObservableCollection<ParticipantViewModel> Participants { get; }
    public ICommand CreateSessionCommand { get; }
    public ICommand RefreshSessionCommand { get; }
    public ICommand JoinSessionCommand { get; }
    public ICommand SelectCreateCommand { get; }
    public ICommand SelectJoinCommand { get; }
    public ICommand CopyInvitationCommand { get; }
    public ICommand PasteInvitationCommand { get; }
    public ICommand ToggleReadyCommand { get; }
    public ICommand PrimaryActionCommand { get; }
    public ICommand IncreaseDistanceCommand { get; }
    public ICommand DecreaseDistanceCommand { get; }
    public ICommand IncreaseProtectionCommand { get; }
    public ICommand DecreaseProtectionCommand { get; }
    public ICommand IncreaseDurationCommand { get; }
    public ICommand DecreaseDurationCommand { get; }
    public ICommand LaunchUncrashedCommand { get; }
    public ICommand RestartUncrashedCommand { get; }
    public ICommand ExportDiagnosticsCommand { get; }
    public ICommand CancelDiagnosticExportCommand { get; }

    public string InvitationInput
    {
        get => _invitationInput;
        set
        {
            if (SetProperty(ref _invitationInput, value))
            {
                OnPropertyChanged(nameof(IsInvitationInputInvalid));
                ((AsyncRelayCommand)JoinSessionCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public string InvitationCode
    {
        get => _invitationCode;
        private set
        {
            if (SetProperty(ref _invitationCode, value))
            {
                ((RelayCommand)CopyInvitationCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsCreateMode
    {
        get => _isCreateMode;
        private set
        {
            if (SetProperty(ref _isCreateMode, value))
            {
                OnPropertyChanged(nameof(IsJoinMode));
                OnPropertyChanged(nameof(IsJoinConnectionPending));
                OnPropertyChanged(nameof(MatchGuidanceText));
                OnPropertyChanged(nameof(IsInvitationInputInvalid));
                ((AsyncRelayCommand)CreateSessionCommand).RaiseCanExecuteChanged();
                ((AsyncRelayCommand)RefreshSessionCommand).RaiseCanExecuteChanged();
                ((AsyncRelayCommand)JoinSessionCommand).RaiseCanExecuteChanged();
                RefreshActions();
            }
        }
    }

    public bool IsJoinMode => !IsCreateMode;
    public bool IsHost => _activeSessionIsHost;
    public string PlayerCountText => $"{_connectedParticipantCount}/{MaximumPlayers}";
    public bool IsWaitingForSecondPlayer => _connectedParticipantCount < MaximumPlayers;
    public bool ShowWaitingParticipantSkeleton =>
        IsWaitingForSecondPlayer && Participants.Any(participant => participant.IsPlaceholder);
    public string WaitingDots => new('.', _waitingDotCount);
    public bool AnimationsEnabled => _animationsEnabled;

    public void RefreshAnimationPreference() =>
        RefreshAnimationPreference(AppearanceService.AnimationsEnabled);

    internal void RefreshAnimationPreference(bool enabled)
    {
        if (_animationsEnabled == enabled)
        {
            return;
        }

        _animationsEnabled = enabled;
        OnPropertyChanged(nameof(AnimationsEnabled));
    }

    public bool IsCopyConfirmed => _clipboardFeedback == ClipboardFeedbackKind.Copied;
    public bool IsPasteConfirmed => _clipboardFeedback == ClipboardFeedbackKind.Pasted;
    public bool IsJoinConnectionPending => IsJoinMode &&
        (IsBusy || HasActiveSession) && _diagnostics?.Connected != true;
    public bool IsInvitationInputInvalid => IsInvitationInputInvalidForMode(
        IsJoinMode,
        _enableNetwork || _forceInvitationValidationForPreview,
        InvitationInput);
    private bool HasActiveSession =>
        _sessionTask is { IsCompleted: false } || _groupSessionTask is { IsCompleted: false };
    private bool CanCreateOrRenewInvitation =>
        !IsBusy && !_isHandlingExpiredInvitation && IsCreateMode;
    private bool CanJoinSession => IsJoinMode && CanAttemptJoin(
        IsBusy,
        HasActiveSession,
        !_enableNetwork || IsInvitationTextValid(InvitationInput));
    public ParticipantViewModel LocalParticipant => Participants.First(participant => participant.IsLocal);
    public IReadOnlyList<ChaserOptionViewModel> ChaserOptions => _chaserOptions;
    public IReadOnlyList<int> RematchAutoReturnOptions { get; } = [5, 10, 15, 20, 25, 30];

    public int SelectedChaserIndex
    {
        get => _selectedChaserIndex;
        set
        {
            var maximum = Math.Max(0, _chaserOptions.Count - 1);
            var normalized = Math.Clamp(value, 0, maximum);
            if (SettingsEditable && SetProperty(ref _selectedChaserIndex, normalized))
            {
                _selectedHunterId = _chaserOptions.Count == 0
                    ? PrivateMatchOptions.RandomHunterId
                    : _chaserOptions[normalized].ParticipantId;
                ApplyHostConfiguration();
            }
        }
    }

    public bool SettingsEditable =>
        CanEditMatchSettings(IsCreateMode, IsHost, _settingsLocked, IsMatchActive);
    public string ReadyButtonText => LocalizationService.Get(LocalParticipant.IsReady ? "Ready" : "NotReady");
    public string PrimaryActionText => LocalizationService.Get(
        PrimaryActionResourceKey(_matchState?.Phase, IsHost, LocalParticipant.IsReady));
    public bool IsMatchActive => _matchState?.Phase is MatchPhase.Countdown or MatchPhase.Running or MatchPhase.Paused;
    public bool ShowPlayerRoles => ShouldShowPlayerRoles(_matchState?.Phase);
    public string PlayerStatusColumnText => LocalizationService.Get(ShowPlayerRoles ? "RoleLabel" : "StatusColumn");
    private bool HasActiveReadyGroup =>
        Participants.Count >= 2 &&
        ((_diagnostics is { Connected: true } &&
          (!_enableNetwork || _sessionTask is { IsCompleted: false })) ||
         (_groupRosterReady && (!_enableNetwork || _groupSessionTask is { IsCompleted: false })));
    public bool CanToggleReady => !IsBusy && _sessionControl is not null && HasActiveReadyGroup &&
        CanToggleReadyForPhase(_matchState?.Phase);
    public bool CanUsePrimaryAction => CanUseFooterPrimaryAction(
        IsHost,
        LocalParticipant.IsReady,
        CanToggleReady,
        IsBusy,
        _disablePrimaryActionForPreview,
        _enableNetwork,
        _matchState?.Phase,
        _matchState?.CanStart == true);
    public string MatchGuidanceText => LocalizationService.Get(MatchGuidanceResourceKey(
        IsUncrashedRunning,
        _diagnostics?.Connected == true,
        _connectedParticipantCount,
        _matchState?.Phase,
        _matchState?.CanStart == true,
        _matchState?.Players.Count >= 2 && _matchState.Players.All(player => player.IsReady)));
    public string StatusText => _failureCode is null
        ? LocalizationService.Get(_statusKey)
        : $"{LocalizedFailureSummary(_statusKey, _failureCode)} ({_failureCode})";

    public string ConnectionSummary
    {
        get
        {
            if (_diagnostics is not { } diagnostics || !diagnostics.Connected)
            {
                if (ShouldShowInvitationCountdown)
                {
                    var key = string.Equals(_statusKey, "InvitationRenewed", StringComparison.Ordinal)
                        ? "InvitationRenewedExpiresInFormat"
                        : "InvitationExpiresInFormat";
                    return FormatDiagnosticStatus(key, FormatInvitationCountdown(GetInvitationRemaining()));
                }
                return _failureCode is null
                    ? LocalizationService.Get(_statusKey)
                    : LocalizedFailureSummary(_statusKey, _failureCode);
            }
            var path = diagnostics.Path switch
            {
                ConnectionPath.DirectInternet => LocalizationService.Get("DirectInternet"),
                ConnectionPath.DirectLan => LocalizationService.Get("DirectLan"),
                ConnectionPath.DirectLocal => LocalizationService.Get("DirectLocal"),
                ConnectionPath.Relay => LocalizationService.Get("RelayConnection"),
                _ => LocalizationService.Get("ConnectionFailed"),
            };
            return LocalizationService.Get("ConnectionSummaryFormat")
                .Replace("{0}", path, StringComparison.Ordinal)
                .Replace("{1}", diagnostics.RoundTripMilliseconds.ToString(
                    System.Globalization.CultureInfo.CurrentCulture), StringComparison.Ordinal);
        }
    }

    public string ConnectionDetails => _diagnostics is { Connected: true } diagnostics
        ? LocalizationService.Get("ConnectionDetailsFormat")
            .Replace("{0}", diagnostics.RoundTripMilliseconds.ToString(
                System.Globalization.CultureInfo.CurrentCulture), StringComparison.Ordinal)
            .Replace("{1:F1}", Math.Clamp(100f - diagnostics.LocalQualityPercent, 0f, 100f).ToString(
                "F1", System.Globalization.CultureInfo.CurrentCulture), StringComparison.Ordinal)
            .Replace("{2:F1}", (diagnostics.MaximumJitterMicroseconds / 1000d).ToString(
                "F1", System.Globalization.CultureInfo.CurrentCulture), StringComparison.Ordinal)
        : StatusText;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                ((AsyncRelayCommand)CreateSessionCommand).RaiseCanExecuteChanged();
                ((AsyncRelayCommand)RefreshSessionCommand).RaiseCanExecuteChanged();
                ((AsyncRelayCommand)JoinSessionCommand).RaiseCanExecuteChanged();
                OnPropertyChanged(nameof(IsJoinConnectionPending));
                RefreshActions();
            }
        }
    }


    public bool ShareSteamProfileWithPeers
    {
        get => _shareSteamProfileWithPeers;
        set
        {
            var normalized = _enableNetwork && value;
            if (!SetProperty(ref _shareSteamProfileWithPeers, normalized))
            {
                return;
            }

            RefreshLocalIdentity();
            if (_hostSession is null && _sessionTask is not { IsCompleted: false })
            {
                ResetParticipants(isHost: _activeSessionIsHost);
            }
            SaveSettings();
        }
    }

    public double CaptureDistance
    {
        get => _captureDistance;
        set
        {
            if (SettingsEditable && SetProperty(ref _captureDistance, Math.Clamp(value, 0.25d, 25d)))
            {
                ApplyHostConfiguration();
            }
        }
    }

    public double CooldownSeconds
    {
        get => _cooldownSeconds;
        set
        {
            if (SettingsEditable && SetProperty(ref _cooldownSeconds, Math.Clamp(value, 0d, 30d)))
            {
                ApplyHostConfiguration();
            }
        }
    }

    public int DurationMinutes
    {
        get => _durationMinutes;
        set
        {
            if (SettingsEditable && SetProperty(ref _durationMinutes, Math.Clamp(value, 1, 60)))
            {
                ApplyHostConfiguration();
            }
        }
    }

    public int RematchAutoReturnSeconds
    {
        get => _rematchAutoReturnSeconds;
        set
        {
            if (SettingsEditable && SetProperty(ref _rematchAutoReturnSeconds, Math.Clamp(value, 5, 30)))
            {
                ApplyHostConfiguration();
                UpdateOverlay();
            }
        }
    }

    public Task InitializeAsync()
    {
        if (!_enableNetwork)
        {
            return Task.CompletedTask;
        }

        if (!IsCreateMode)
        {
            SetSessionRole(isHost: false);
            ResetParticipants(isHost: false);
            SetStatus("PasteInvitation");
            return Task.CompletedTask;
        }

        if (!PublicServiceConfiguration.TryGetSignalingEndpoint(out _))
        {
            IsCreateMode = false;
            SetSessionRole(isHost: false);
            InvitationCode = "—";
            ResetParticipants(isHost: false);
            SetStatus("PublicServiceConfigurationMissing");
            SaveSettings();
            return Task.CompletedTask;
        }

        PrepareHostRoomPrompt("CreateInvitation");
        return Task.CompletedTask;
    }

    private async Task SelectCreateAsync()
    {
        if (IsCreateMode && HasReusableHostSession)
        {
            return;
        }

        if (_sessionTask is not null || _hostSession is not null ||
            _groupSessionTask is not null || _groupHostSession is not null)
        {
            await StopSessionAsync();
        }

        if (!IsCreateMode)
        {
            IsCreateMode = true;
            SaveSettings();
        }

        await CreateSessionCoreAsync(
            HostRoomCreationTrigger.ExplicitCreate,
            "InvitationReady");
    }

    private async Task SelectJoinAsync()
    {
        if (IsJoinMode && !_activeSessionIsHost)
        {
            return;
        }

        if (_sessionTask is not null || _hostSession is not null ||
            _groupSessionTask is not null || _groupHostSession is not null)
        {
            await StopSessionAsync();
        }

        if (!IsJoinMode)
        {
            IsCreateMode = false;
            SaveSettings();
        }

        InvitationCode = "—";
        SetSessionRole(isHost: false);
        ResetParticipants(isHost: false);
        SetStatus("PasteInvitation");
    }

    private Task CreateSessionAsync() => CreateSessionCoreAsync(
        HostRoomCreationTrigger.ExplicitCreate,
        "InvitationReady");

    private async Task RefreshCreateSessionAsync()
    {
        if (!IsCreateMode)
        {
            IsCreateMode = true;
            SaveSettings();
        }

        var replacingExistingRoom = InvitationCode != "—" || HasReusableHostSession;
        await CreateSessionCoreAsync(
            replacingExistingRoom
                ? HostRoomCreationTrigger.ExplicitRenewal
                : HostRoomCreationTrigger.ExplicitCreate,
            replacingExistingRoom ? "InvitationRenewed" : "InvitationReady");
    }

    private async Task CreateSessionCoreAsync(
        HostRoomCreationTrigger trigger,
        string readyStatusKey)
    {
        if (!ShouldCreateHostRoom(trigger))
        {
            return;
        }

        if (!_enableNetwork)
        {
            InvitationCode = "7K4M-2Q9D";
            SetStatus(readyStatusKey);
            return;
        }

        if (!_ensureNetworkRuntime())
        {
            return;
        }

        InvitationCode = "—";
        SetStatus("CreatingSecureRoom");
        await StopSessionAsync();
        IsCreateMode = true;
        SetSessionRole(isHost: true);
        ResetParticipants(isHost: true);
        IsBusy = true;
        SetStatus("CreatingSecureRoom");
        if (!PublicServiceConfiguration.TryGetSignalingEndpoint(out var signalingEndpoint))
        {
            IsBusy = false;
            SetStatus("PublicServiceConfigurationMissing");
            return;
        }

        var generation = ++_sessionGeneration;
        _hadConnectedPeerForSession = false;
        _sessionCancellation = new CancellationTokenSource();
        var sessionControl = InitializeSessionControl();
        var diagnosticTrace = GetDiagnosticTraceForSession();
        var progress = CreateGroupSessionProgress(generation);
        try
        {
            _groupHostSession = await PrivateMatchGroupHostCoordinator.CreateAsync(
                signalingEndpoint,
                _sharedDisplayName,
                MaximumPlayers,
                BuildRules(),
                SelectedHunterId,
                AssistedTransportOptions.InternetDirectOnly,
                cancellationToken: _sessionCancellation.Token,
                hostAvatarBase64: _sharedAvatarBase64,
                diagnostics: diagnosticTrace);
            ApplyHostConfiguration();
            OnPropertyChanged(nameof(CanEditMaximumPlayers));
            SetGroupInvitationSlots(_groupHostSession.InvitationSlots);
            PrepareConfiguredGroupParticipants();
            IsBusy = false;
            SetStatus(readyStatusKey);
            _groupSessionTask = _groupHostSession.RunAsync(
                new UncrashedTelemetryProvider(diagnostics: diagnosticTrace),
                sessionControl,
                progress,
                _sessionCancellation.Token);
            _ = AppExceptionBoundary.RunAsync(
                () => ObserveGroupSessionAsync(generation, _groupSessionTask),
                AppExceptionOrigin.AsyncEvent);
        }
        catch (OperationCanceledException)
        {
            IsBusy = false;
        }
        catch (Exception exception)
        {
            IsBusy = false;
            ClearConnectionDiagnostics();
            ClearInvitationExpiry();
            SetFailure("ConnectionFailed", SafeFailure(exception));
            CompleteActiveDiagnosticTrace();
            await DisposeGroupHostAsync();
            await DisposeHostAsync();
            _sessionCancellation?.Dispose();
            _sessionCancellation = null;
            _sessionControl = null;
        }
    }

    private async Task JoinSessionAsync()
    {
        var invitation = InvitationInput;
        if (!CanAttemptJoin(
                IsBusy,
                HasActiveSession,
                !_enableNetwork || IsInvitationTextValid(invitation)))
        {
            SetStatus(HasActiveSession ? "ConnectionAlreadyActive" : "InvalidInvitation");
            return;
        }

        // Do not spend a single-use invitation on a missing local prerequisite.
        if (_enableNetwork && !_ensureNetworkRuntime())
        {
            return;
        }

        if (!_invitationAttempts.TryRegister(invitation))
        {
            InvitationInput = string.Empty;
            SetStatus("ConnectionFailureInvitationAttempted");
            return;
        }

        // A signaling invitation is single-attempt from the desktop app's
        // perspective. Once GNS has emitted a signal, retrying this text can
        // be rejected as a replay; require the host to create and share a new
        // invitation instead of silently reusing the consumed one.
        InvitationInput = string.Empty;
        if (!_enableNetwork)
        {
            SetStatus("ConnectingSecurePeer");
            return;
        }

        string joiningParticipantId;
        bool isGroupInvitation;
        try
        {
            using var parsedInvitation = PrivateMatchInvitationCode.Parse(invitation);
            joiningParticipantId = parsedInvitation.ParticipantId;
            isGroupInvitation = PrivateMatchGroupClientSession.IsGroupParticipantId(joiningParticipantId);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or
                                           InvalidOperationException or
                                           System.Security.Cryptography.CryptographicException)
        {
            SetStatus("InvalidInvitation");
            return;
        }

        await StopSessionAsync();
        IsCreateMode = false;
        SaveSettings();
        SetSessionRole(isHost: false);
        _currentLocalParticipantId = joiningParticipantId;
        ResetParticipants(isHost: false);
        IsBusy = true;
        SetStatus("ConnectingSecurePeer");
        var generation = ++_sessionGeneration;
        _hadConnectedPeerForSession = false;
        _sessionCancellation = new CancellationTokenSource();
        var sessionControl = InitializeSessionControl();
        var diagnosticTrace = GetDiagnosticTraceForSession();
        if (isGroupInvitation)
        {
            var groupProgress = CreateGroupSessionProgress(generation);
            _groupSessionTask = PrivateMatchGroupClientSession.RunAsync(
                invitation,
                _sharedDisplayName,
                new UncrashedTelemetryProvider(diagnostics: diagnosticTrace),
                sessionControl,
                progress: groupProgress,
                avatarBase64: _sharedAvatarBase64,
                cancellationToken: _sessionCancellation.Token,
                diagnostics: diagnosticTrace);
        }
        else
        {
            var progress = CreateSessionProgress(generation);
            _sessionTask = PrivateMatchClientSession.RunAsync(
                invitation,
                _sharedDisplayName,
                new UncrashedTelemetryProvider(diagnostics: diagnosticTrace),
                progress: progress,
                cancellationToken: _sessionCancellation.Token,
                control: sessionControl,
                diagnostics: diagnosticTrace,
                avatarBase64: _sharedAvatarBase64);
        }
        OnPropertyChanged(nameof(IsJoinConnectionPending));
        IsBusy = false;
        if (_groupSessionTask is { } groupTask)
        {
            _ = AppExceptionBoundary.RunAsync(
                () => ObserveGroupSessionAsync(generation, groupTask),
                AppExceptionOrigin.AsyncEvent);
        }
        else if (_sessionTask is { } task)
        {
            _ = AppExceptionBoundary.RunAsync(
                () => ObserveSessionAsync(generation, task),
                AppExceptionOrigin.AsyncEvent);
        }
    }

    private async Task ObserveSessionAsync(int generation, Task<PrivateMatchReport> task)
    {
        PrivateMatchReport report;
        try
        {
            report = await task;
        }
        catch (Exception exception)
        {
            if (generation == _sessionGeneration)
            {
                var wasConnected = _hadConnectedPeerForSession;
                ClearConnectionDiagnostics();
                InvalidateCompletedHostInvitation();
                SetFailure(wasConnected ? "ConnectionLost" : "ConnectionFailed", SafeFailure(exception));
                CompleteActiveDiagnosticTrace();
                await ReleaseCompletedSessionResourcesAsync(
                    generation,
                    task,
                    preserveCompletedPresentation: false);
                RefreshSessionCommandStates();
            }
            return;
        }

        RefreshDiagnosticStatus();

        if (generation != _sessionGeneration)
        {
            return;
        }
        var sessionWasConnected = _hadConnectedPeerForSession;
        ClearConnectionDiagnostics();
        InvalidateCompletedHostInvitation();
        CompleteActiveDiagnosticTrace();
        await ReleaseCompletedSessionResourcesAsync(
            generation,
            task,
            preserveCompletedPresentation: string.Equals(
                report.Outcome,
                "passed",
                StringComparison.Ordinal));
        RefreshSessionCommandStates();
        try
        {
            if (LocalSettings.Load().SaveRunReports)
            {
                _ = PrivateMatchReportStore.Save(report);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            SetStatus("ReportSaveFailed");
            return;
        }
        SetFailure(report.Outcome switch
        {
            "passed" => "MatchReportPassed",
            "cancelled" => "MatchStopped",
            _ when sessionWasConnected => "ConnectionLost",
            _ => "MatchReportFailed",
        }, report.FailureCode);
    }

    private CoalescingProgress<PrivateMatchProgress> CreateSessionProgress(int generation) =>
        new CoalescingProgress<PrivateMatchProgress>(
            item => HandleProgress(generation, item),
            CanCoalesceSessionProgress);

    internal static bool CanCoalesceSessionProgress(
        PrivateMatchProgress previous,
        PrivateMatchProgress current)
    {
        if (string.Equals(previous.Detail, "connection-diagnostics", StringComparison.Ordinal) &&
            string.Equals(current.Detail, "connection-diagnostics", StringComparison.Ordinal))
        {
            return true;
        }

        return string.Equals(previous.Detail, "authoritative-state", StringComparison.Ordinal) &&
            string.Equals(current.Detail, "authoritative-state", StringComparison.Ordinal) &&
            previous.State is { } previousState && current.State is { } currentState &&
            previousState.Phase == currentState.Phase &&
            string.Equals(
                previousState.LastEvent?.EventId,
                currentState.LastEvent?.EventId,
                StringComparison.Ordinal);
    }

    private void HandleProgress(int generation, PrivateMatchProgress progress)
    {
        if (generation != _sessionGeneration)
        {
            return;
        }
        if (progress.CancelStartPresentation)
        {
            _overlay.ViewModel.CancelStartPresentation();
        }
        else if (progress.StartPresentation is { } startPresentation)
        {
            _overlay.ViewModel.TryArmStartPresentation(startPresentation);
        }
        _diagnostics = progress.Diagnostics;
        ApplyParticipantLatency(progress.Diagnostics);
        _hadConnectedPeerForSession |= _diagnostics?.Connected == true || progress.State?.Players.Count >= 2;
        if (_diagnostics?.Connected == true)
        {
            ClearInvitationExpiry();
        }
        OnPropertyChanged(nameof(IsJoinConnectionPending));
        OnPropertyChanged(nameof(MatchGuidanceText));
        if (progress.Configuration is { } configuration)
        {
            ApplyAvatarConfiguration(configuration);
            if (!IsHost)
            {
                ApplyRemoteConfiguration(configuration);
            }
        }
        if (progress.State is { } state)
        {
            ApplyState(state);
        }
        if (progress.DroneProfile is { } droneProfile)
        {
            ApplyReceivedDroneProfile(droneProfile);
        }
        EnforceReadyGroupInvariant();
        SetStatus(progress.Detail switch
        {
            "creating-secure-room" => "CreatingSecureRoom",
            "invitation-ready" => "InvitationReady",
            "waiting-for-authenticated-peer" => "WaitingForFriend",
            "connecting-ice" => "ConnectingSecurePeer",
            "secure-peer-connected" => "SecurePeerConnected",
            "participant-joined" => "FriendJoined",
            "clock-synchronized" => "ClockSynchronized",
            "start-scheduled" => "StartingMatch",
            "real-match-running" => "RealMatchRunning",
            "authoritative-state" => StateStatusKey(progress.State),
            _ => _statusKey,
        });
        OnPropertyChanged(nameof(ConnectionSummary));
        OnPropertyChanged(nameof(ConnectionDetails));
        RefreshDiagnosticStatus();
    }

    private void ApplyState(
        PrivateMatchStateSnapshot state,
        bool preserveLiveGroupRoster = false)
    {
        var previousPhase = _matchState?.Phase;
        _matchState = state;
        _settingsLocked = ShouldLockSettingsForPhase(state.Phase) ||
            state.InfectionSeries?.Status == InfectionSeriesStatus.InProgress;
        var localId = _currentLocalParticipantId;
        if (!preserveLiveGroupRoster)
        {
            _connectedParticipantCount = state.Players.Count;
        }
        var localState = state.Players.FirstOrDefault(player => player.ParticipantId == localId);
        if (localState is not null)
        {
            var roleTransitionCuePlayed = false;
            if (RoleTransitionSoundPolicy.TrySelect(
                    _lastLocalRole,
                    localState.Role,
                    state.LastEvent,
                    _lastRoleSoundVersion,
                    out var roleSoundVersion))
            {
                _lastRoleSoundVersion = roleSoundVersion;
                _roleAudio?.Play(localState.Role, LoadAudioSettings());
                roleTransitionCuePlayed = true;
            }
            if (CaptureFeedbackSoundPolicy.TrySelect(
                    _lastLocalRole,
                    state.LastEvent,
                    _lastCaptureSoundVersion,
                    roleTransitionCuePlayed,
                    out var captureSoundVersion,
                    out var playHunterCue))
            {
                _lastCaptureSoundVersion = captureSoundVersion;
                if (playHunterCue)
                {
                    // A terminal Infection capture can leave the capturer's
                    // role unchanged. Reuse the configured Hunter cue so all
                    // peers still hear one, and only one, capture signal.
                    _roleAudio?.Play(PlayerRole.Hunter, LoadAudioSettings());
                }
            }
            _lastLocalRole = localState.Role;

            if (MatchResultSoundPolicy.TrySelect(previousPhase, state, localId, out var resultCue))
            {
                _roleAudio?.PlayResult(resultCue, LoadAudioSettings());
            }
        }
        var ordered = OrderPlayersForLobby(state.Players);
        var reconciled = new List<ParticipantViewModel>(ordered.Count);
        foreach (var player in ordered)
        {
            var displayName = SelectPresentedDisplayName(
                player.ParticipantId,
                localId,
                player.DisplayName,
                _localDisplayName);
            var existing = Participants.FirstOrDefault(item => item.ParticipantId == player.ParticipantId);
            if (existing is null)
            {
                existing = new ParticipantViewModel(
                    displayName,
                    player.ParticipantId == localId,
                    player.ParticipantId == PrivateMatchOptions.HostParticipantId,
                    player.IsReady,
                    player.ParticipantId,
                    _participantAvatars.GetValueOrDefault(player.ParticipantId),
                    captureRadiusMeters: Participants.FirstOrDefault(item => string.Equals(
                        item.ParticipantId,
                        player.ParticipantId,
                        StringComparison.Ordinal))?.CaptureRadiusMeters ?? CaptureDistance);
            }
            existing.Apply(displayName, player.IsReady, player.Role);
            existing.ApplyAvatar(_participantAvatars.GetValueOrDefault(player.ParticipantId));
            ApplyStoredDroneProfile(existing);
            reconciled.Add(existing);
        }

        if (!Participants.SequenceEqual(reconciled))
        {
            foreach (var removed in Participants.Except(reconciled))
            {
                _remoteDroneProfiles.Remove(removed.ParticipantId);
            }
            Participants.Clear();
            foreach (var participant in reconciled)
            {
                Participants.Add(participant);
            }
        }
        ApplyTrackedParticipantLatencies();
        RefreshChaserOptions();
        if (state.LastEvent is { Kind: GameEventKind.Capture } capture && capture.StateVersion > _lastCaptureVersion)
        {
            _lastCaptureVersion = capture.StateVersion;
        }
        UpdateOverlay();
        if (previousPhase == MatchPhase.Finished &&
            state.Phase is MatchPhase.Lobby or MatchPhase.Ready)
        {
            ResetGroupRoundPresentation();
            if (_pendingRematchReady is { } pendingReady)
            {
                ApplyLocalReadyIntent(pendingReady);
                _pendingRematchReady = null;
            }
        }
        if (!state.IsInfectionIntermission &&
            ShouldAutomaticallyPrepareRematch(
                IsHost,
                previousPhase,
                state.Phase,
                !preserveLiveGroupRoster || _groupRosterReady) &&
            _sessionControl is not null)
        {
            _rematchRoundPending = true;
            _sessionControl.RequestRematch();
        }
        if (ShouldAutomaticallyStartRematch(IsHost, _rematchRoundPending, state.Phase, state.CanStart) &&
            _sessionControl is not null)
        {
            _sessionControl.RequestStart();
            SetStatus("StartingMatch");
        }
        if (state.Phase is MatchPhase.Countdown or MatchPhase.Running)
        {
            _pendingRematchReady = null;
            _rematchRoundPending = false;
        }
        var enteredRealResult = IsActiveMatchPhase(previousPhase) && state.Phase == MatchPhase.Finished;
        var shouldShowOverlayForState = _showOverlayOnMatchStart &&
            (state.Phase is MatchPhase.Countdown or MatchPhase.Running || enteredRealResult);
        if (shouldShowOverlayForState && _hudEditorSessionActive)
        {
            _hudEditorHideRequested = false;
            _hudEditorShowRequested = true;
        }
        if (shouldShowOverlayForState && !IsOverlayVisible)
        {
            ToggleOverlay();
        }
        OnPropertyChanged(nameof(PlayerCountText));
        OnPropertyChanged(nameof(IsWaitingForSecondPlayer));
        OnPropertyChanged(nameof(ShowWaitingParticipantSkeleton));
        OnPropertyChanged(nameof(ReadyButtonText));
        OnPropertyChanged(nameof(IsMatchActive));
        OnPropertyChanged(nameof(ShowPlayerRoles));
        OnPropertyChanged(nameof(PlayerStatusColumnText));
        OnPropertyChanged(nameof(SettingsEditable));
        OnPropertyChanged(nameof(MatchGuidanceText));
        RefreshActions();
    }

    internal void ApplyParticipantLatency(AssistedConnectionDiagnostics? diagnostics)
    {
        foreach (var participantId in new[]
                 {
                     PrivateMatchOptions.HostParticipantId,
                     PrivateMatchOptions.ClientParticipantId,
                 })
        {
            ParticipantLatencyPresentation presentation;
            if (diagnostics is { Connected: true } connected)
            {
                if (!_participantLatencyTracker.TryObserve(
                        participantId,
                        connected.RoundTripMilliseconds,
                        out presentation))
                {
                    continue;
                }
            }
            else
            {
                presentation = _participantLatencyTracker.Reset(participantId);
            }

            var participant = Participants.FirstOrDefault(item => string.Equals(
                item.ParticipantId,
                participantId,
                StringComparison.Ordinal));
            participant?.ApplyLatency(presentation);
        }
    }

    internal void ApplyGroupParticipantLatency(
        string participantId,
        AssistedConnectionDiagnostics? diagnostics)
    {
        if (string.IsNullOrWhiteSpace(participantId) ||
            !Participants.Any(participant => string.Equals(
                participant.ParticipantId,
                participantId,
                StringComparison.Ordinal)))
        {
            return;
        }
        ParticipantLatencyPresentation presentation;
        if (diagnostics is { Connected: true } connected)
        {
            if (!_participantLatencyTracker.TryObserve(
                    participantId,
                    connected.RoundTripMilliseconds,
                    out presentation))
            {
                return;
            }
        }
        else
        {
            presentation = _participantLatencyTracker.Reset(participantId);
        }
        Participants.First(participant => string.Equals(
            participant.ParticipantId,
            participantId,
            StringComparison.Ordinal)).ApplyLatency(presentation);
    }

    private void ApplyTrackedParticipantLatencies()
    {
        foreach (var participant in Participants)
        {
            participant.ApplyLatency(_participantLatencyTracker.Current(participant.ParticipantId));
        }
    }

    private void ApplyRemoteConfiguration(MatchConfigurationMessage configuration)
    {
        _captureDistance = configuration.CaptureRadiusMeters;
        _cooldownSeconds = TimeSpan.FromMilliseconds(configuration.RecaptureProtectionMilliseconds).TotalSeconds;
        _durationMinutes = configuration.MatchDurationSeconds is { } seconds
            ? Math.Clamp((int)Math.Round(seconds / 60d, MidpointRounding.AwayFromZero), 1, 60)
            : 5;
        _rematchAutoReturnSeconds = configuration.RematchAutoReturnSeconds;
        _selectedHunterId = configuration.InitialHunterId;
        _selectedGameMode = configuration.GameMode;
        _infectionRotationCount = Math.Clamp(configuration.InfectionRotationCount, 1, 3);
        RefreshChaserOptions();
        OnPropertyChanged(nameof(CaptureDistance));
        OnPropertyChanged(nameof(CooldownSeconds));
        OnPropertyChanged(nameof(DurationMinutes));
        OnPropertyChanged(nameof(RematchAutoReturnSeconds));
        OnPropertyChanged(nameof(SelectedGameMode));
        OnPropertyChanged(nameof(InfectionRotationCount));
        OnPropertyChanged(nameof(IsInfectionMode));
        OnPropertyChanged(nameof(ChaserSettingLabel));
        OnPropertyChanged(nameof(DurationSettingLabel));
        OnPropertyChanged(nameof(AutoReturnDescription));
        OnPropertyChanged(nameof(SelectedChaserIndex));
        UpdateOverlay();
    }

    private void ApplyAvatarConfiguration(MatchConfigurationMessage configuration)
    {
        var localId = _currentLocalParticipantId;
        _participantAvatars[PrivateMatchOptions.HostParticipantId] = SelectPresentedAvatar(
            PrivateMatchOptions.HostParticipantId,
            localId,
            configuration.HostAvatarBase64,
            _localAvatarBase64);
        _participantAvatars[PrivateMatchOptions.ClientParticipantId] = SelectPresentedAvatar(
            PrivateMatchOptions.ClientParticipantId,
            localId,
            configuration.ClientAvatarBase64,
            _localAvatarBase64);
        foreach (var participant in Participants)
        {
            participant.ApplyAvatar(_participantAvatars.GetValueOrDefault(participant.ParticipantId));
        }
    }

    private void ToggleLocalReady()
    {
        var sessionControl = _sessionControl;
        if (!CanToggleReady || sessionControl is null)
        {
            return;
        }
        ApplyLocalReadyIntent(!sessionControl.IsReady);
    }

    private void ApplyLocalReadyIntent(bool isReady)
    {
        if (_sessionControl is null || (isReady && !HasActiveReadyGroup))
        {
            return;
        }
        _sessionControl.IsReady = isReady;
        LocalParticipant.IsReady = isReady;
        _overlay.ViewModel.SetLocalReadyIntent(isReady);
        OnPropertyChanged(nameof(ReadyButtonText));
        SetStatus(isReady ? "TelemetryReadyPending" : "NotReadyStatus");
        RefreshActions();
    }


    private void PrimaryAction()
    {
        if (CanToggleReadyForPhase(_matchState?.Phase) &&
            (!LocalParticipant.IsReady || !IsHost))
        {
            ToggleLocalReady();
            return;
        }
        if (_sessionControl is null || !IsHost)
        {
            return;
        }
        if (IsMatchActive)
        {
            _sessionControl.RequestFinish();
            SetStatus("StoppingMatch");
            return;
        }
        if (_matchState?.CanStart == true)
        {
            _sessionControl.RequestStart();
            SetStatus("StartingMatch");
        }
    }

    private void ApplyHostConfiguration()
    {
        if (_sessionControl is null || !IsHost || _settingsLocked)
        {
            return;
        }
        if (_groupHostSession is not null)
        {
            _ = _groupHostSession.TryUpdateLobbyConfiguration(
                BuildRules(),
                SelectedHunterId,
                RematchAutoReturnSeconds);
            return;
        }
        if (_hostSession is not null)
        {
            _sessionControl.ConfigureHost(BuildRules(), SelectedHunterId, RematchAutoReturnSeconds);
        }
    }

    internal ChaseAndTagRules BuildRules()
    {
        var captureRadii = BuildPlayerCaptureRadii();
        var maximumBaseRadius = Math.Max(
            CaptureDistance,
            captureRadii.Max(value => (double)value.CaptureRadiusMeters));
        var easyHunterMaximumRadius = Math.Max(EasyHunterMaximumRadius, maximumBaseRadius);
        var scoreGapEasyHunterMaximumRadius = Math.Max(
            ScoreGapEasyHunterMaximumRadius,
            maximumBaseRadius);
        var maximumRadius = maximumBaseRadius;
        if (EasyHunterEnabled)
        {
            maximumRadius = Math.Max(maximumRadius, easyHunterMaximumRadius);
        }
        if (ScoreGapEasyHunterEnabled)
        {
            maximumRadius = Math.Max(maximumRadius, scoreGapEasyHunterMaximumRadius);
        }
        var rules = new ChaseAndTagRules
        {
            GameMode = SelectedGameMode,
            InfectionRotationCount = InfectionRotationCount,
            CaptureRadiusMeters = (float)CaptureDistance,
            PlayerCaptureRadii = captureRadii,
            EasyHunterEnabled = EasyHunterEnabled,
            EasyHunterMaximumRadiusMeters = (float)easyHunterMaximumRadius,
            EasyHunterRampDuration = TimeSpan.FromSeconds(EasyHunterRampSeconds),
            ScoreGapEasyHunterEnabled = ScoreGapEasyHunterEnabled,
            ScoreGapEasyHunterMaximumRadiusMeters = (float)scoreGapEasyHunterMaximumRadius,
            ScoreGapEasyHunterFullAssistGap = TimeSpan.FromSeconds(
                ScoreGapEasyHunterFullAssistSeconds),
            RecaptureProtection = TimeSpan.FromSeconds(CooldownSeconds),
            RearmDistanceMeters = (float)Math.Max(maximumRadius + 1d, 2d),
            InitialCountdown = TimeSpan.FromSeconds(3),
            MatchDuration = TimeSpan.FromMinutes(DurationMinutes),
            MaximumPlayers = MaximumPlayers,
        };
        rules.Validate();
        return rules;
    }

    private string SelectedHunterId => _selectedHunterId;

    private bool CanCopyCurrentInvitation =>
        InvitationCode != "—" &&
        (_groupInvitationSlots.Length == 0 || IsSelectedGroupInvitationVacant);

    private void CopyInvitation()
    {
        if (!CanCopyCurrentInvitation)
        {
            return;
        }

        try
        {
            Clipboard.SetText(InvitationCode);
            ShowClipboardFeedback(ClipboardFeedbackKind.Copied);
            SetStatus("InvitationCopied");
        }
        catch (Exception exception) when (exception is System.Runtime.InteropServices.ExternalException or
                                           ThreadStateException)
        {
            SetStatus("ClipboardUnavailable");
        }
    }

    private void PasteInvitation()
    {
        try
        {
            if (!Clipboard.ContainsText())
            {
                return;
            }

            var text = Clipboard.GetText(TextDataFormat.Text);
            ApplyPastedInvitationText(text);
        }
        catch (Exception exception) when (exception is System.Runtime.InteropServices.ExternalException or
                                           ThreadStateException)
        {
            SetStatus("ClipboardUnavailable");
        }
    }

    internal void ApplyPastedInvitationText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        InvitationInput = text.Length <= 32_768 ? text : text[..32_768];
        ShowClipboardFeedback(ClipboardFeedbackKind.Pasted);
    }

    private void ShowClipboardFeedback(ClipboardFeedbackKind feedback)
    {
        _clipboardFeedback = feedback;
        _clipboardFeedbackStartedAt = _clock.GetTimestamp();
        OnPropertyChanged(nameof(IsCopyConfirmed));
        OnPropertyChanged(nameof(IsPasteConfirmed));

        _clipboardFeedbackTimer ??= new DispatcherTimer(
            TimeSpan.FromMilliseconds(100),
            DispatcherPriority.Background,
            (_, _) => RefreshClipboardFeedback(),
            Dispatcher.CurrentDispatcher);
        _clipboardFeedbackTimer.Stop();
        _clipboardFeedbackTimer.Start();
    }

    private void RefreshClipboardFeedback()
    {
        var elapsed = _clock.GetElapsedTime(_clipboardFeedbackStartedAt, _clock.GetTimestamp());
        if (ClipboardFeedbackIsActive(elapsed))
        {
            return;
        }

        _clipboardFeedbackTimer?.Stop();
        _clipboardFeedback = ClipboardFeedbackKind.None;
        OnPropertyChanged(nameof(IsCopyConfirmed));
        OnPropertyChanged(nameof(IsPasteConfirmed));
    }

    internal static bool ClipboardFeedbackIsActive(TimeSpan elapsed) =>
        elapsed >= TimeSpan.Zero && elapsed < ClipboardFeedbackDuration;

    internal static string MatchGuidanceResourceKey(
        bool isUncrashedRunning,
        bool peerConnected,
        int participantCount,
        MatchPhase? phase,
        bool canStart,
        bool allPlayersReady)
    {
        if (!isUncrashedRunning)
        {
            return "MatchGuidanceLaunchGame";
        }
        if (!peerConnected || participantCount < 2)
        {
            return "MatchGuidanceConnectPeer";
        }
        if (phase is MatchPhase.Countdown or MatchPhase.Running or MatchPhase.Paused or MatchPhase.Finished)
        {
            return phase switch
            {
                MatchPhase.Countdown => "MatchCountdown",
                MatchPhase.Running => "RealMatchRunning",
                MatchPhase.Paused => "MatchPaused",
                _ => "MatchFinished",
            };
        }
        if (canStart)
        {
            return "MatchGuidanceStart";
        }
        return allPlayersReady
            ? "MatchGuidanceLoadSameMap"
            : "MatchGuidanceReady";
    }

    internal static bool IsInvitationTextValid(string input)
    {
        if (string.IsNullOrEmpty(input) || input.Length > PrivateMatchInvitationCode.MaximumCodeCharacters ||
            !string.Equals(input, input.Trim(), StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            using var invitation = PrivateMatchInvitationCode.Parse(input);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or InvalidOperationException or
                                           System.Security.Cryptography.CryptographicException)
        {
            return false;
        }
    }

    internal static bool IsInvitationInputInvalidForMode(
        bool isJoinMode,
        bool networkEnabled,
        string input) =>
        isJoinMode && networkEnabled && input.Length > 0 && !IsInvitationTextValid(input);

    internal static bool CanEditMatchSettings(
        bool isCreateMode,
        bool isHost,
        bool settingsLocked,
        bool isMatchActive) =>
        isCreateMode && isHost && !settingsLocked && !isMatchActive;

    internal static string FormatInvitationCountdown(TimeSpan remaining)
    {
        var totalSeconds = Math.Max(0L, (long)Math.Ceiling(remaining.TotalSeconds));
        return $"{totalSeconds / 60}:{totalSeconds % 60:00}";
    }

    internal void SetInvitationInputValidationForPreview(bool enabled)
    {
        _forceInvitationValidationForPreview = enabled;
        OnPropertyChanged(nameof(IsInvitationInputInvalid));
    }


    private bool ShouldShowInvitationCountdown =>
        _invitationExpiresAtUtc is not null &&
        _activeSessionIsHost &&
        IsCreateMode &&
        (_hostSession is not null && _diagnostics?.Connected != true ||
         _groupHostSession is not null && IsSelectedGroupInvitationVacant) &&
        !_isHandlingExpiredInvitation;

    private void SetInvitationExpiry(DateTimeOffset expiresAtUtc)
    {
        _invitationExpiresAtUtc = expiresAtUtc;
        _invitationExpirySetTimestamp = _clock.GetTimestamp();
        _invitationRemainingWhenSet = expiresAtUtc - DateTimeOffset.UtcNow;
        if (_invitationRemainingWhenSet < TimeSpan.Zero)
        {
            _invitationRemainingWhenSet = TimeSpan.Zero;
        }
        OnPropertyChanged(nameof(ConnectionSummary));
        OnPropertyChanged(nameof(ConnectionDetails));
    }

    private TimeSpan GetInvitationRemaining()
    {
        if (_invitationExpiresAtUtc is null)
        {
            return TimeSpan.Zero;
        }

        var elapsed = _clock.GetElapsedTime(_invitationExpirySetTimestamp, _clock.GetTimestamp());
        var remaining = _invitationRemainingWhenSet - elapsed;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    private void ClearInvitationExpiry()
    {
        _invitationExpiresAtUtc = null;
        _invitationExpirySetTimestamp = 0;
        _invitationRemainingWhenSet = TimeSpan.Zero;
        OnPropertyChanged(nameof(ConnectionSummary));
        OnPropertyChanged(nameof(ConnectionDetails));
    }

    private void ClearConnectionDiagnostics()
    {
        _diagnostics = null;
        _overlay.ViewModel.CancelStartPresentation();
        EnforceReadyGroupInvariant();
        OnPropertyChanged(nameof(IsJoinConnectionPending));
        OnPropertyChanged(nameof(MatchGuidanceText));
        OnPropertyChanged(nameof(ConnectionSummary));
        OnPropertyChanged(nameof(ConnectionDetails));
    }

    private void EnforceReadyGroupInvariant()
    {
        if (HasActiveReadyGroup)
        {
            RefreshActions();
            return;
        }

        ClearLocalReadyIntent();
    }

    private void ClearLocalReadyIntent()
    {
        _pendingRematchReady = null;
        if (_sessionControl is not null)
        {
            _sessionControl.IsReady = false;
        }

        var localParticipant = Participants.FirstOrDefault(participant => participant.IsLocal);
        if (localParticipant is not null)
        {
            localParticipant.IsReady = false;
        }
        _overlay.ViewModel.SetLocalReadyIntent(false);
        OnPropertyChanged(nameof(ReadyButtonText));
        RefreshActions();
    }

    private void InvitationExpiryTimerTick(object? sender, EventArgs e) =>
        _ = AppExceptionBoundary.RunAsync(InvitationExpiryTimerTickAsync, AppExceptionOrigin.Timer);

    private async Task InvitationExpiryTimerTickAsync()
    {
        if (!ShouldShowInvitationCountdown)
        {
            return;
        }

        OnPropertyChanged(nameof(ConnectionSummary));
        OnPropertyChanged(nameof(ConnectionDetails));
        if (GetInvitationRemaining() > TimeSpan.Zero)
        {
            return;
        }

        _isHandlingExpiredInvitation = true;
        RefreshSessionCommandStates();
        InvitationCode = "—";
        ClearInvitationExpiry();
        SetStatus("InvitationExpired");
        try
        {
            await StopSessionAsync();
            IsCreateMode = true;
            SetSessionRole(isHost: true);
            ResetParticipants(isHost: true);
            SetStatus("InvitationExpired");
        }
        finally
        {
            _isHandlingExpiredInvitation = false;
            RefreshSessionCommandStates();
            OnPropertyChanged(nameof(ConnectionSummary));
            OnPropertyChanged(nameof(ConnectionDetails));
        }
    }

    private async Task StopSessionAsync()
    {
        _sessionGeneration++;
        _sessionCancellation?.Cancel();
        if (_sessionTask is not null)
        {
            try
            {
                await _sessionTask.WaitAsync(TimeSpan.FromSeconds(2));
            }
            catch (Exception exception) when (exception is OperationCanceledException or TimeoutException)
            {
            }
        }
        if (_groupSessionTask is not null)
        {
            try
            {
                await _groupSessionTask.WaitAsync(TimeSpan.FromSeconds(2));
            }
            catch (Exception exception) when (exception is OperationCanceledException or TimeoutException)
            {
            }
        }
        await DisposeGroupHostAsync();
        await DisposeHostAsync();
        _sessionCancellation?.Dispose();
        _sessionCancellation = null;
        _sessionTask = null;
        _groupSessionTask = null;
        ClearGroupSessionPresentation();
        OnPropertyChanged(nameof(IsJoinConnectionPending));
        ClearLocalReadyIntent();
        _sessionControl = null;
        _matchState = null;
        _overlay.ViewModel.ResetForNewSession();
        _lastLocalRole = null;
        _lastRoleSoundVersion = 0;
        _lastCaptureSoundVersion = 0;
        _roleAudio?.Stop();
        _hadConnectedPeerForSession = false;
        ClearConnectionDiagnostics();
        ClearInvitationExpiry();
        InvitationCode = "—";
        _settingsLocked = false;
        IsBusy = false;
        CompleteActiveDiagnosticTrace();
        RefreshSessionCommandStates();
    }

    private void PrepareHostRoomPrompt(string statusKey)
    {
        InvitationCode = "—";
        ClearInvitationExpiry();
        SetSessionRole(isHost: true);
        ResetParticipants(isHost: true);
        if (_enableNetwork)
        {
            PrepareConfiguredGroupParticipants();
        }
        SetStatus(statusKey);
        RefreshSessionCommandStates();
    }

    private void InvalidateCompletedHostInvitation()
    {
        if (_activeSessionIsHost)
        {
            InvitationCode = "—";
        }
        ClearInvitationExpiry();
    }

    private async Task ReleaseCompletedSessionResourcesAsync(
        int generation,
        Task<PrivateMatchReport> completedTask,
        bool preserveCompletedPresentation)
    {
        if (generation != _sessionGeneration || !ReferenceEquals(_sessionTask, completedTask))
        {
            return;
        }

        await DisposeHostAsync();
        ClearLocalReadyIntent();
        _sessionControl = null;
        _sessionCancellation?.Dispose();
        _sessionCancellation = null;
        _sessionTask = null;
        OnPropertyChanged(nameof(IsJoinConnectionPending));

        // A transport failure must not leave an authoritative result looking
        // reusable after its connection has ended. Preserve a Finished result
        // only when the runtime itself reports a normal match completion.
        if (!ShouldPreserveCompletedSessionPresentation(
                _matchState?.Phase,
                preserveCompletedPresentation))
        {
            _matchState = null;
            _settingsLocked = false;
            _lastLocalRole = null;
            _lastRoleSoundVersion = 0;
            _lastCaptureSoundVersion = 0;
            _roleAudio?.Stop();
            _overlay.ViewModel.ResetForNewSession();
            ResetParticipants(isHost: _activeSessionIsHost);
            OnPropertyChanged(nameof(IsMatchActive));
            OnPropertyChanged(nameof(ShowPlayerRoles));
            OnPropertyChanged(nameof(PlayerStatusColumnText));
            OnPropertyChanged(nameof(SettingsEditable));
            RefreshActions();
        }
    }

    private void RefreshSessionCommandStates()
    {
        ((AsyncRelayCommand)CreateSessionCommand).RaiseCanExecuteChanged();
        ((AsyncRelayCommand)RefreshSessionCommand).RaiseCanExecuteChanged();
        ((AsyncRelayCommand)JoinSessionCommand).RaiseCanExecuteChanged();
    }

    private bool HasReusableHostSession =>
        _activeSessionIsHost && (IsBusy ||
            (_hostSession is not null && _sessionTask is { IsCompleted: false }) ||
            (_groupHostSession is not null && _groupSessionTask is { IsCompleted: false }));

    private void SetSessionRole(bool isHost)
    {
        if (_activeSessionIsHost == isHost)
        {
            return;
        }

        _activeSessionIsHost = isHost;
        _currentLocalParticipantId = isHost
            ? PrivateMatchOptions.HostParticipantId
            : PrivateMatchOptions.ClientParticipantId;
        OnPropertyChanged(nameof(IsHost));
        OnPropertyChanged(nameof(SettingsEditable));
        OnPropertyChanged(nameof(PrimaryActionText));
        RefreshActions();
    }

    private async Task DisposeHostAsync()
    {
        if (_hostSession is null)
        {
            return;
        }
        try
        {
            await _hostSession.DisposeAsync();
        }
        catch (Exception exception) when (exception is InvalidOperationException or ObjectDisposedException)
        {
        }
        _hostSession = null;
    }

    private void ResetParticipants(bool isHost)
    {
        _rematchRoundPending = false;
        _pendingRematchReady = null;
        if (_sessionControl is not null)
        {
            _sessionControl.IsReady = false;
        }
        _overlay.ViewModel.SetLocalReadyIntent(false);
        _participantLatencyTracker.Clear();
        Participants.Clear();
        _participantAvatars.Clear();
        var localParticipantId = _currentLocalParticipantId;
        _connectedParticipantCount = 1;
        _participantAvatars[localParticipantId] = _localAvatarBase64;
        var localParticipant = new ParticipantViewModel(
            _localDisplayName,
            isLocal: true,
            isHost,
            isReady: false,
            localParticipantId,
            _localAvatarBase64);
        Participants.Add(localParticipant);
        ResetRemoteDroneProfiles();
        RefreshChaserOptions();
        OnPropertyChanged(nameof(PlayerCountText));
        OnPropertyChanged(nameof(IsWaitingForSecondPlayer));
        OnPropertyChanged(nameof(ShowWaitingParticipantSkeleton));
        OnPropertyChanged(nameof(ReadyButtonText));
        OnPropertyChanged(nameof(MatchGuidanceText));
    }

    private void RefreshLocalIdentity()
    {
        if (!_enableNetwork)
        {
            _localDisplayName = ParticipantViewModel.SlotName(0);
            _localAvatarBase64 = AvatarImageService.TryCreateBundledPreviewPayload();
            _sharedDisplayName = _localDisplayName;
            _sharedAvatarBase64 = _localAvatarBase64;
            return;
        }

        var profile = SteamDisplayNameProvider.GetProfile();
        _localDisplayName = profile.DisplayName;
        _localAvatarBase64 = AvatarImageService.TryCreateNetworkPayload(profile.AvatarPath);

        var sharedProfile = SelectSteamProfileForSharing(_shareSteamProfileWithPeers, profile);
        _sharedDisplayName = sharedProfile.DisplayName;
        _sharedAvatarBase64 = _shareSteamProfileWithPeers ? _localAvatarBase64 : null;
    }

    internal static SteamLocalProfile SelectSteamProfileForSharing(bool enabled, SteamLocalProfile discovered) =>
        enabled
            ? discovered
            : new SteamLocalProfile("Pilot", null);

    internal static string SelectPresentedDisplayName(
        string participantId,
        string localParticipantId,
        string sharedDisplayName,
        string localDisplayName) =>
        string.Equals(participantId, localParticipantId, StringComparison.Ordinal)
            ? localDisplayName
            : sharedDisplayName;

    internal static string? SelectPresentedAvatar(
        string participantId,
        string localParticipantId,
        string? sharedAvatarBase64,
        string? localAvatarBase64) =>
        string.Equals(participantId, localParticipantId, StringComparison.Ordinal)
            ? localAvatarBase64
            : sharedAvatarBase64;

    internal void SetConnectedSessionForPreview()
    {
        if (_enableNetwork)
        {
            return;
        }

        _isCreateMode = true;
        _activeSessionIsHost = true;
        InvitationCode = "7K4M-2Q9D";
        InitializeSessionControl();
        Participants.Clear();
        Participants.Add(new ParticipantViewModel(ParticipantViewModel.SlotName(0), true, true, false, PrivateMatchOptions.HostParticipantId, _localAvatarBase64));
        Participants.Add(new ParticipantViewModel(ParticipantViewModel.SlotName(1), false, false, true, PrivateMatchOptions.ClientParticipantId));
        _connectedParticipantCount = 2;
        RefreshChaserOptions();
        OnPropertyChanged(nameof(PlayerCountText));
        OnPropertyChanged(nameof(IsWaitingForSecondPlayer));
        OnPropertyChanged(nameof(ShowWaitingParticipantSkeleton));
        _diagnostics = new AssistedConnectionDiagnostics(
            true,
            ConnectionPath.DirectInternet,
            24,
            100,
            100,
            3_000,
            0,
            0,
            default);
        OnPropertyChanged(nameof(IsJoinConnectionPending));
        OnPropertyChanged(nameof(MatchGuidanceText));
        SetStatus("SecurePeerConnected");
        RefreshActions();
    }

    internal void SetParticipantRosterForPreview(
        IReadOnlyList<PrivateMatchPlayerSnapshot> players,
        int maximumPlayers,
        MatchPhase phase)
    {
        if (_enableNetwork || players.Count is < 2 or > 8)
        {
            return;
        }

        _isCreateMode = true;
        _activeSessionIsHost = true;
        _currentLocalParticipantId = PrivateMatchOptions.HostParticipantId;
        _maximumPlayers = Math.Clamp(Math.Max(maximumPlayers, players.Count), 2, 8);
        _showOverlayOnMatchStart = false;
        InvitationCode = "7K4M-2Q9D";
        _sessionControl ??= new PrivateMatchSessionControl
        {
            KeepConnectionOpenAfterMatch = true,
        };
        ApplyState(new PrivateMatchStateSnapshot(
            phase,
            players,
            phase == MatchPhase.Countdown ? TimeSpan.FromSeconds(3) : TimeSpan.Zero,
            TimeSpan.FromMinutes(5),
            phase == MatchPhase.Finished ? TimeSpan.Zero : TimeSpan.FromMinutes(3),
            phase == MatchPhase.Ready,
            null));
        OnPropertyChanged(nameof(MaximumPlayers));
        OnPropertyChanged(nameof(CanEditMaximumPlayers));
        SetStatus(StateStatusKey(_matchState));
    }

    internal void SetClipboardFeedbackForPreview(ClipboardFeedbackKind feedback)
    {
        if (_enableNetwork)
        {
            return;
        }

        _clipboardFeedback = feedback;
        OnPropertyChanged(nameof(IsCopyConfirmed));
        OnPropertyChanged(nameof(IsPasteConfirmed));
    }

    internal void SetUncrashedRunningForPreview(bool isRunning)
    {
        if (_enableNetwork)
        {
            return;
        }

        IsUncrashedRunning = isRunning;
    }

    internal void SetWaitingForFriendForPreview()
    {
        if (_enableNetwork)
        {
            return;
        }

        _sessionControl ??= new PrivateMatchSessionControl
        {
            KeepConnectionOpenAfterMatch = true,
        };

        for (var index = Participants.Count - 1; index >= 0; index--)
        {
            if (!Participants[index].IsLocal)
            {
                Participants.RemoveAt(index);
            }
        }

        RefreshChaserOptions();
        _connectedParticipantCount = 1;
        OnPropertyChanged(nameof(PlayerCountText));
        OnPropertyChanged(nameof(IsWaitingForSecondPlayer));
        OnPropertyChanged(nameof(ShowWaitingParticipantSkeleton));
        ClearConnectionDiagnostics();
        _disablePrimaryActionForPreview = true;
        OnPropertyChanged(nameof(MatchGuidanceText));
        SetStatus("NotReadyStatus");
    }

    internal void SetConnectionFailureForPreview(string failureCode, bool wasConnected = false)
    {
        if (_enableNetwork)
        {
            return;
        }

        _sessionControl = null;
        _matchState = null;
        _settingsLocked = false;
        _overlay.ViewModel.ResetForNewSession();
        ResetParticipants(isHost: _activeSessionIsHost);
        ProjectDisconnectedGroupRoster();
        ClearConnectionDiagnostics();
        ClearInvitationExpiry();
        SetFailure(wasConnected ? "ConnectionLost" : "ConnectionFailed", failureCode);
    }

    private static string StateStatusKey(PrivateMatchStateSnapshot? state) => state?.Phase switch
    {
        MatchPhase.Ready when state.CanStart => "ReadyToStart",
        MatchPhase.Ready => "TelemetryReadyPending",
        MatchPhase.Countdown => "MatchCountdown",
        MatchPhase.Running => "RealMatchRunning",
        MatchPhase.Paused => "MatchPaused",
        MatchPhase.Finished => "MatchFinished",
        _ => "WaitingForReady",
    };

    internal static bool ShouldShowPlayerRoles(MatchPhase? phase) =>
        phase is MatchPhase.Countdown or MatchPhase.Running or MatchPhase.Paused or MatchPhase.Finished;

    internal static bool ShouldLockSettingsForPhase(MatchPhase? phase) =>
        phase is MatchPhase.Countdown or MatchPhase.Running or MatchPhase.Paused or MatchPhase.Finished;

    internal static bool CanToggleReadyForPhase(MatchPhase? phase) =>
        phase is not (MatchPhase.Countdown or MatchPhase.Running or MatchPhase.Paused or MatchPhase.Finished);

    internal static bool ShouldAutomaticallyPrepareRematch(
        bool isHost,
        MatchPhase? previousPhase,
        MatchPhase currentPhase,
        bool hasCompleteRoster = true) =>
        isHost && hasCompleteRoster && IsActiveMatchPhase(previousPhase) && currentPhase == MatchPhase.Finished;

    internal static bool IsActiveMatchPhase(MatchPhase? phase) =>
        phase is MatchPhase.Countdown or MatchPhase.Running or MatchPhase.Paused;

    internal static bool ShouldPreserveCompletedSessionPresentation(
        MatchPhase? phase,
        bool completedNormally) =>
        completedNormally && phase == MatchPhase.Finished;

    internal static bool ShouldAutomaticallyStartRematch(
        bool isHost,
        bool rematchRoundPending,
        MatchPhase phase,
        bool canStart) =>
        isHost && rematchRoundPending && phase == MatchPhase.Ready && canStart;

    internal static string PrimaryActionResourceKey(
        MatchPhase? phase,
        bool isHost,
        bool isLocalReady) => phase switch
        {
            MatchPhase.Finished when isHost => "PreparingRematchAction",
            MatchPhase.Countdown or MatchPhase.Running or MatchPhase.Paused => "StopMatch",
            MatchPhase.Finished => "WaitingForHost",
            _ when !isLocalReady => "Ready",
            _ when !isHost => "NotReady",
            _ => "StartMatch",
        };

    internal static bool CanUseFooterPrimaryAction(
        bool isHost,
        bool isLocalReady,
        bool canToggleReady,
        bool isBusy,
        bool disabledForPreview,
        bool networkEnabled,
        MatchPhase? phase,
        bool canStart)
    {
        if (CanToggleReadyForPhase(phase) && (!isLocalReady || !isHost))
        {
            return canToggleReady;
        }

        return CanUsePrimaryMatchAction(
            isHost,
            isBusy,
            disabledForPreview,
            networkEnabled,
            phase,
            canStart);
    }

    internal static bool CanUsePrimaryMatchAction(
        bool isHost,
        bool isBusy,
        bool disabledForPreview,
        bool networkEnabled,
        MatchPhase? phase,
        bool canStart) =>
        isHost &&
        !isBusy &&
        !disabledForPreview &&
        (!networkEnabled ||
         phase is MatchPhase.Countdown or MatchPhase.Running or MatchPhase.Paused ||
         canStart);

    private static string SafeFailure(Exception exception) => exception.Message switch
    {
        "ice-direct-timeout-no-turn" => "ice-direct-timeout-no-turn",
        "ice-direct-failed-no-turn" => "ice-direct-failed-no-turn",
        "local-telemetry-timeout" => "local-telemetry-timeout",
        "clock-sync-timeout" => "clock-sync-timeout",
        "clock-sync-rejected" => "clock-sync-rejected",
        "room-unavailable" => "room-unavailable",
        "rate-limited" => "rate-limited",
        "signaling-request-rejected" => "signaling-request-rejected",
        "invalid-input" => "invalid-input",
        _ => "connection-failed",
    };

    internal static string FailureStatusKey(string statusKey, string failureCode) => failureCode switch
    {
        "ice-direct-timeout-no-turn" or "ice-direct-failed-no-turn" => "ConnectionFailureDirectNoTurn",
        "room-expired" => "ConnectionFailureInvitationExpired",
        "room-unavailable" or "target-unavailable" => "ConnectionFailureHostUnavailable",
        "local-telemetry-timeout" or "private-match-real-telemetry-required" or "real-telemetry-required" or
            "telemetry-provider-failed" =>
            "ConnectionFailureTelemetry",
        "clock-sync-timeout" or "clock-sync-rejected" => "ConnectionFailureClockSync",
        "signaling-closed" or "signaling-send-failed" or "signaling-receive-failed" or
            "signaling-request-rejected" or "signaling-invalid-message-type" or
            "signaling-invalid-envelope" or "signal-envelope-too-large" or
            "native-signal-rejected" or "target-backpressure" => "ConnectionFailureSignaling",
        "signal-replay" => "ConnectionFailureInvitationAttempted",
        "invalid-input" or "invalid-signal" or "unauthorized" or
            "target-not-authorized" or "configuration-rejected" or "state-rejected" or
            "accept-failed" or "host-identity-mismatch" or "peer-unauthenticated" or
            "transport-unencrypted" or "secure-join-rejected" or "secure-join-session-mismatch" or
            "secure-join-match-mismatch" or "secure-join-participant-mismatch" or "secure-join-conflict" =>
            "ConnectionFailureInvitationRejected",
        "peer-already-connected" => "ConnectionFailureRoomOccupied",
        "rate-limited" => "ConnectionFailureRateLimited",
        "connection-stale" or "connection-closed" or "host-disconnected" => "ConnectionFailureClosed",
        "cancelled" => statusKey,
        _ when string.Equals(statusKey, "ConnectionLost", StringComparison.Ordinal) => "ConnectionFailureClosed",
        _ => "ConnectionFailureGeneric",
    };

    private static string LocalizedFailureSummary(string statusKey, string failureCode) =>
        LocalizationService.Get(FailureStatusKey(statusKey, failureCode));

    private void SetStatus(string key)
    {
        _statusKey = key;
        _failureCode = null;
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(ConnectionSummary));
        OnPropertyChanged(nameof(ConnectionDetails));
    }

    private void SetFailure(string key, string? failureCode)
    {
        _statusKey = key;
        _failureCode = string.IsNullOrWhiteSpace(failureCode) ? null : failureCode;
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(ConnectionSummary));
        OnPropertyChanged(nameof(ConnectionDetails));
    }

    private void RefreshActions()
    {
        OnPropertyChanged(nameof(PrimaryActionText));
        OnPropertyChanged(nameof(CanUsePrimaryAction));
        OnPropertyChanged(nameof(CanToggleReady));
        OnPropertyChanged(nameof(SettingsEditable));
        OnPropertyChanged(nameof(CanEditMaximumPlayers));
        ((RelayCommand)PrimaryActionCommand).RaiseCanExecuteChanged();
        ((RelayCommand)ToggleReadyCommand).RaiseCanExecuteChanged();
        ((RelayCommand)IncreaseDistanceCommand).RaiseCanExecuteChanged();
        ((RelayCommand)DecreaseDistanceCommand).RaiseCanExecuteChanged();
        ((RelayCommand)IncreaseProtectionCommand).RaiseCanExecuteChanged();
        ((RelayCommand)DecreaseProtectionCommand).RaiseCanExecuteChanged();
        ((RelayCommand)IncreaseDurationCommand).RaiseCanExecuteChanged();
        ((RelayCommand)DecreaseDurationCommand).RaiseCanExecuteChanged();
    }

    private void RefreshLocalization()
    {
        foreach (var participant in Participants)
        {
            participant.RefreshLocalization();
        }
        RefreshChaserOptions();
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(ConnectionSummary));
        OnPropertyChanged(nameof(ConnectionDetails));
        OnPropertyChanged(nameof(OverlayButtonText));
        OnPropertyChanged(nameof(OverlayEditButtonText));
        OnPropertyChanged(nameof(ReadyButtonText));
        OnPropertyChanged(nameof(UncrashedActionText));
        OnPropertyChanged(nameof(UncrashedActionHelp));
        OnPropertyChanged(nameof(PrimaryActionText));
        OnPropertyChanged(nameof(PlayerStatusColumnText));
        OnPropertyChanged(nameof(MatchGuidanceText));
        OnPropertyChanged(nameof(DiagnosticStatusText));
        _overlay.ViewModel.RefreshLocalization();
        UpdateOverlay();
    }

    private void AdvanceWaitingDots()
    {
        var nextCount = IsWaitingForSecondPlayer
            ? (_waitingDotCount % 3) + 1
            : 1;
        if (_waitingDotCount == nextCount)
        {
            return;
        }

        _waitingDotCount = nextCount;
        OnPropertyChanged(nameof(WaitingDots));
    }

    private void RefreshChaserOptions()
    {
        _chaserOptions = BuildChaserOptions(
            Participants,
            LocalizationService.Get("RandomSelection"));
        var selectedIndex = _chaserOptions
            .Select((option, index) => (option, index))
            .FirstOrDefault(item => string.Equals(
                item.option.ParticipantId,
                _selectedHunterId,
                StringComparison.Ordinal))
            .index;
        _selectedChaserIndex = selectedIndex;
        OnPropertyChanged(nameof(ChaserOptions));
        OnPropertyChanged(nameof(SelectedChaserIndex));
    }

    internal static IReadOnlyList<PrivateMatchPlayerSnapshot> OrderPlayersForLobby(
        IReadOnlyList<PrivateMatchPlayerSnapshot> players) =>
        players
            .OrderByDescending(player => string.Equals(
                player.ParticipantId,
                PrivateMatchOptions.HostParticipantId,
                StringComparison.Ordinal))
            .ToArray();

    internal static bool ShouldCreateHostRoom(HostRoomCreationTrigger trigger) =>
        trigger is HostRoomCreationTrigger.ExplicitCreate or HostRoomCreationTrigger.ExplicitRenewal;

    internal static bool CanAttemptJoin(bool isBusy, bool sessionActive, bool invitationValid) =>
        !isBusy && !sessionActive && invitationValid;

    internal static IReadOnlyList<ChaserOptionViewModel> BuildChaserOptions(
        IEnumerable<ParticipantViewModel> participants,
        string randomDisplayName) =>
        [
            .. participants
                .Where(participant => !string.IsNullOrWhiteSpace(participant.ParticipantId))
                .Select(participant => new ChaserOptionViewModel(
                    participant.ParticipantId,
                    participant.DisplayName)),
            new ChaserOptionViewModel(
                PrivateMatchOptions.RandomHunterId,
                randomDisplayName,
                IsRandom: true),
        ];

    public void Dispose()
    {
        _overlay.EditModeCompleted -= OverlayEditModeCompleted;
        _overlay.ViewModel.RematchReadyRequested -= OverlayRematchReadyRequested;
        _overlay.ViewModel.BackToLobbyRequested -= OverlayBackToLobbyRequested;
        _gameProcessTimer?.Stop();
        _waitingDotsTimer?.Stop();
        _invitationExpiryTimer?.Stop();
        _droneProfileTimer?.Stop();
        _localDroneProfileSource = null;
        _clipboardFeedbackTimer?.Stop();
        _sessionCancellation?.Cancel();
        _restartUncrashedCommand.Cancel();
        _exportDiagnosticsCommand.Cancel();
        DisposeGroupSessionPresentation();
        DisposeDiagnosticTraces();
        SaveSettings();
        _roleAudio?.Dispose();
        _overlay.Dispose();
        _sessionCancellation?.Dispose();
        _invitationAttempts.Clear();
        GC.SuppressFinalize(this);
    }

    private void SaveSettings()
    {
        if (!_persistSettings)
        {
            return;
        }

        var current = LocalSettings.Load();
        LocalSettings.Save(current with
        {
            CaptureDistanceMeters = CaptureDistance,
            CooldownSeconds = CooldownSeconds,
            DurationMinutes = DurationMinutes,
            RematchAutoReturnSeconds = RematchAutoReturnSeconds,
            MaximumPlayers = MaximumPlayers,
            GameMode = SelectedGameMode.ToString(),
            InfectionRotationCount = InfectionRotationCount,
            EasyHunterEnabled = EasyHunterEnabled,
            EasyHunterMaximumRadiusMeters = EasyHunterMaximumRadius,
            EasyHunterRampSeconds = EasyHunterRampSeconds,
            ScoreGapEasyHunterEnabled = ScoreGapEasyHunterEnabled,
            ScoreGapEasyHunterMaximumRadiusMeters = ScoreGapEasyHunterMaximumRadius,
            ScoreGapEasyHunterFullAssistSeconds = ScoreGapEasyHunterFullAssistSeconds,
            ParticipantCaptureRadiiMeters = _configuredCaptureRadii.ToArray(),
            RecordDetailedDiagnostics = DiagnosticCaptureEnabled,
            ShareSteamProfileWithPeers = ShareSteamProfileWithPeers,
            LastSessionMode = current.RememberLastSessionMode
                ? IsCreateMode ? "create" : "join"
                : "join",
        });
    }
}
