using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Threading;
using FPVChaseAndTag.App.Gameplay;
using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Integration;

namespace FPVChaseAndTag.App.ViewModels;

public sealed class OverlayViewModel : ObservableObject, IDisposable
{
    internal const double DirectionBarCanvasWidthDip = 400d;
    private readonly IMonotonicClock _clock;
    private readonly Func<string, string> _localize;
    private readonly DispatcherTimer? _uiTimer;
    private PlayerRole _localRole = PlayerRole.Evader;
    private string _personalTime = "00:00";
    private string _secondaryTime = string.Empty;
    private bool _isTimerRunning;
    private bool _hasLiveMatch;
    private bool _wasCaptured;
    private bool _isPaused;
    private bool _isEditMode;
    private bool _isResultsVisible;
    private bool _isVictory;
    private bool _isDefeat;
    private bool _isDraw;
    private bool _isIntermediateRound;
    private string _resultTitle = string.Empty;
    private string _roundText = string.Empty;
    private string _resultRoundText = string.Empty;
    private string _continueText = string.Empty;
    private OverlayLeaderboardOptions _leaderboardOptions = new();
    private OverlayTimerOptions _timerOptions = new();
    private OverlayPlayersOptions _playersOptions = new();
    private OverlayResultOptions _resultOptions = new();
    private PrivateMatchStateSnapshot? _lastState;
    private IReadOnlyList<ParticipantViewModel>? _lastParticipants;
    private string _localId = PrivateMatchOptions.HostParticipantId;
    private bool _suppressAnimations;
    private OverlayResultSummary? _cachedResult;
    private bool _isLocalReadyForRematch;
    private bool _isAutoReturnActive;
    private double _autoReturnProgress;
    private long _autoReturnStartedAt;
    private TimeSpan _autoReturnDuration = TimeSpan.FromSeconds(10);
    private bool _isCountdownVisible;
    private string _countdownText = string.Empty;
    private string _countdownAccent = "#F6C94C";
    private bool _countdownAnchorActive;
    private long _countdownAnchorTimestamp;
    private TimeSpan _countdownRemainingAtAnchor;
    private bool _goDisplayActive;
    private long _goDisplayStartedAt;
    private bool _scheduledStartActive;
    private long _scheduledCountdownStartTimestamp;
    private long _scheduledRunningStartTimestamp;
    private long _directionIndicatorsUpdatedAt;
    private long _intermissionAnchorTimestamp;
    private TimeSpan _intermissionRemainingAtAnchor;

    public OverlayViewModel()
        : this(StopwatchClock.Instance, enableTimer: true, LocalizationService.Get)
    {
    }

    internal OverlayViewModel(
        IMonotonicClock clock,
        bool enableTimer,
        Func<string, string>? localize = null)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _localize = localize ?? LocalizationService.Get;
        RematchReadyCommand = new RelayCommand(
            RequestRematchReady,
            () => IsResultsVisible && !IsIntermediateRound);
        BackToLobbyCommand = new RelayCommand(
            RequestBackToLobby,
            () => IsResultsVisible && !IsIntermediateRound);
        if (enableTimer)
        {
            _uiTimer = new DispatcherTimer(
                TimeSpan.FromMilliseconds(50),
                DispatcherPriority.Background,
                (_, _) => AdvanceTimedStates(),
                Dispatcher.CurrentDispatcher);
        }
    }

    public event EventHandler<RematchReadyRequestedEventArgs>? RematchReadyRequested;

    public event EventHandler? BackToLobbyRequested;

    public ICommand RematchReadyCommand { get; }

    public ICommand BackToLobbyCommand { get; }

    public ObservableCollection<OverlayLeaderboardRowViewModel> Leaderboard { get; } = [];

    public ObservableCollection<OverlayPlayerViewModel> Players { get; } = [];

    public ObservableCollection<OverlayResultPlayerViewModel> Results { get; } = [];

    public ObservableCollection<OverlayDirectionIndicatorViewModel> DirectionIndicators { get; } = [];

    public bool HasDirectionIndicators => DirectionIndicators.Count > 0 && !IsResultsVisible;

    public PlayerRole LocalRole
    {
        get => _localRole;
        private set
        {
            if (SetProperty(ref _localRole, value))
            {
                OnPropertyChanged(nameof(RoleText));
                OnPropertyChanged(nameof(IsHunter));
                OnPropertyChanged(nameof(RoleAccent));
            }
        }
    }

    public string RoleText => LocalRole == PlayerRole.Hunter
        ? _localize("HunterRole")
        : _localize("RunnerRole");

    public bool IsHunter => LocalRole == PlayerRole.Hunter;

    public string RoleAccent => IsHunter ? "#FF5263" : "#087FF5";

    public string PersonalTime
    {
        get => _personalTime;
        private set => SetProperty(ref _personalTime, value);
    }

    public string SecondaryTime
    {
        get => _secondaryTime;
        private set => SetProperty(ref _secondaryTime, value);
    }

    public bool ShowSecondaryTime =>
        HasLiveMatch && _timerOptions.Mode == OverlayTimerMode.TotalWithAttempt &&
        _lastState?.GameMode != ChaseAndTagGameMode.Infection;

    public bool HasRoundIndicator => _lastState?.InfectionSeries is not null && !IsResultsVisible;

    public string RoundText
    {
        get => _roundText;
        private set => SetProperty(ref _roundText, value);
    }

    public bool HasLiveMatch
    {
        get => _hasLiveMatch;
        private set => SetProperty(ref _hasLiveMatch, value);
    }

    public bool WasCaptured
    {
        get => _wasCaptured;
        private set => SetProperty(ref _wasCaptured, value);
    }

    public bool IsPaused
    {
        get => _isPaused;
        private set => SetProperty(ref _isPaused, value);
    }

    public string StandbyText => _localize(_lastState is null ? "NotConnected" : "HudWaiting");

    public string TimerLabel => _localize(_timerOptions.Mode == OverlayTimerMode.CurrentAttempt
        ? "OverlayTimerAttempt" : "TotalEscapeTime");

    public string GapLabel => _localize(_leaderboardOptions.GapReference == OverlayGapReference.Previous
        ? "OverlayGapPrevious" : "OverlayGapLeader");

    public bool IsTimerRunning
    {
        get => _isTimerRunning;
        private set => SetProperty(ref _isTimerRunning, value);
    }

    public bool IsEditMode
    {
        get => _isEditMode;
        set => SetProperty(ref _isEditMode, value);
    }

    public bool ShowLeaderboardRank => _leaderboardOptions.ShowRank;

    public bool ShowLeaderboardName => _leaderboardOptions.ShowName;

    public bool ShowLeaderboardTotal => _leaderboardOptions.ShowTotal;

    public bool ShowLeaderboardGap => _leaderboardOptions.ShowGap;

    public bool ShowPlayerNames => _playersOptions.Mode == OverlayPlayerListMode.AvatarsAndNames;

    public bool ShowBestAttempts => _resultOptions.ShowBestAttempt;

    public bool ShowResultBestAttempts => ShowBestAttempts && !IsIntermediateRound;

    public bool ShowResultReadiness => !IsIntermediateRound;

    public bool IsResultsVisible
    {
        get => _isResultsVisible;
        private set
        {
            if (SetProperty(ref _isResultsVisible, value))
            {
                OnPropertyChanged(nameof(HasDirectionIndicators));
                OnPropertyChanged(nameof(HasRoundIndicator));
                ((RelayCommand)RematchReadyCommand).RaiseCanExecuteChanged();
                ((RelayCommand)BackToLobbyCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsLocalReadyForRematch
    {
        get => _isLocalReadyForRematch;
        private set
        {
            if (SetProperty(ref _isLocalReadyForRematch, value))
            {
                OnPropertyChanged(nameof(RematchButtonText));
                OnPropertyChanged(nameof(AnimateRematchIcon));
            }
        }
    }

    public string RematchButtonText => _localize(
        IsLocalReadyForRematch ? "ReadyForRematch" : "Rematch");

    public bool AnimateRematchIcon =>
        !IsLocalReadyForRematch && !_suppressAnimations && !LocalSettings.Load().ReduceMotion;

    public double AutoReturnProgress
    {
        get => _autoReturnProgress;
        private set => SetProperty(ref _autoReturnProgress, Math.Clamp(value, 0d, 1d));
    }

    public bool IsAutoReturnActive
    {
        get => _isAutoReturnActive;
        private set => SetProperty(ref _isAutoReturnActive, value);
    }

    public bool IsCountdownVisible
    {
        get => _isCountdownVisible;
        private set => SetProperty(ref _isCountdownVisible, value);
    }

    public string CountdownText
    {
        get => _countdownText;
        private set => SetProperty(ref _countdownText, value);
    }

    public string CountdownAccent
    {
        get => _countdownAccent;
        private set => SetProperty(ref _countdownAccent, value);
    }

    public bool IsVictory
    {
        get => _isVictory;
        private set
        {
            if (SetProperty(ref _isVictory, value))
            {
                OnPropertyChanged(nameof(AnimateVictory));
            }
        }
    }

    public bool AnimateVictory => IsVictory && !_suppressAnimations && !LocalSettings.Load().ReduceMotion;

    internal bool SuppressAnimations
    {
        get => _suppressAnimations;
        set
        {
            if (SetProperty(ref _suppressAnimations, value))
            {
                OnPropertyChanged(nameof(AnimateVictory));
                OnPropertyChanged(nameof(AnimateRematchIcon));
            }
        }
    }

    public bool IsDefeat
    {
        get => _isDefeat;
        private set => SetProperty(ref _isDefeat, value);
    }

    public bool IsDraw
    {
        get => _isDraw;
        private set => SetProperty(ref _isDraw, value);
    }

    public bool IsIntermediateRound
    {
        get => _isIntermediateRound;
        private set
        {
            if (SetProperty(ref _isIntermediateRound, value))
            {
                OnPropertyChanged(nameof(ShowFinalActions));
                OnPropertyChanged(nameof(ShowIntermediateAction));
                OnPropertyChanged(nameof(ShowResultBestAttempts));
                OnPropertyChanged(nameof(ShowResultReadiness));
                OnPropertyChanged(nameof(ResultAccent));
                ((RelayCommand)RematchReadyCommand).RaiseCanExecuteChanged();
                ((RelayCommand)BackToLobbyCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public bool ShowFinalActions => !IsIntermediateRound;

    public bool ShowIntermediateAction => IsIntermediateRound;

    public string ResultRoundText
    {
        get => _resultRoundText;
        private set => SetProperty(ref _resultRoundText, value);
    }

    public string ContinueText
    {
        get => _continueText;
        private set => SetProperty(ref _continueText, value);
    }

    public string ResultAccent => IsIntermediateRound
        ? "#A8AEBD"
        : IsVictory ? "#F6C94C" : IsDefeat ? "#FF5263" : "#A8AEBD";

    public string ResultTitle
    {
        get => _resultTitle;
        private set => SetProperty(ref _resultTitle, value);
    }

    internal void ApplyOptions(OverlayLayout layout)
    {
        _leaderboardOptions = layout.GetWidget(OverlayWidgetIds.Leaderboard).Leaderboard ?? new();
        _timerOptions = layout.GetWidget(OverlayWidgetIds.PersonalTimer).Timer ?? new();
        _playersOptions = layout.GetWidget(OverlayWidgetIds.Players).Players ?? new();
        _resultOptions = layout.GetWidget(OverlayWidgetIds.FinalResult).Result ?? new();
        OnPropertyChanged(nameof(TimerLabel));
        OnPropertyChanged(nameof(GapLabel));
        OnPropertyChanged(nameof(ShowLeaderboardRank));
        OnPropertyChanged(nameof(ShowLeaderboardName));
        OnPropertyChanged(nameof(ShowLeaderboardTotal));
        OnPropertyChanged(nameof(ShowLeaderboardGap));
        OnPropertyChanged(nameof(ShowPlayerNames));
        OnPropertyChanged(nameof(ShowSecondaryTime));
        OnPropertyChanged(nameof(ShowBestAttempts));
        OnPropertyChanged(nameof(ShowResultBestAttempts));
        RebuildProjection();
    }

    public void Apply(
        PrivateMatchStateSnapshot state,
        bool isHost,
        IReadOnlyList<ParticipantViewModel>? participants = null,
        int autoReturnSeconds = 10)
    {
        ArgumentNullException.ThrowIfNull(state);
        var previousPhase = _lastState?.Phase;
        _lastState = state;
        _lastParticipants = participants;
        _localId = participants?.FirstOrDefault(participant => participant.IsLocal)?.ParticipantId ??
            (isHost ? PrivateMatchOptions.HostParticipantId : PrivateMatchOptions.ClientParticipantId);
        _autoReturnDuration = TimeSpan.FromSeconds(Math.Clamp(autoReturnSeconds, 5, 30));
        if (state.InfectionSeries?.Status == InfectionSeriesStatus.Aborted)
        {
            ClearResultForNextMatch();
        }
        else if (state.IsInfectionIntermission)
        {
            CaptureOrUpdateIntermediateRound(state);
        }
        else if (ShouldCaptureResult(previousPhase, state.Phase))
        {
            CaptureResult(state);
        }
        else if (state.Phase is MatchPhase.Lobby or MatchPhase.Ready && _cachedResult is not null)
        {
            ApplyResultReadiness(state);
        }
        else if (state.Phase is MatchPhase.Countdown or MatchPhase.Running)
        {
            ClearResultForNextMatch();
        }
        UpdateCountdown(state, previousPhase);
        OnPropertyChanged(nameof(HasRoundIndicator));
        RebuildProjection();
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(RoleText));
        OnPropertyChanged(nameof(RematchButtonText));
        OnPropertyChanged(nameof(StandbyText));
        OnPropertyChanged(nameof(GapLabel));
        OnPropertyChanged(nameof(TimerLabel));
        if (_lastState is not null)
        {
            RebuildProjection();
        }
    }

    /// <summary>
    /// Arms the visual countdown on the process-local monotonic timeline that
    /// was projected by the session layer. The absolute deadlines keep UI
    /// dispatcher delay from restarting or stretching the countdown.
    /// </summary>
    internal bool TryArmStartPresentation(PrivateMatchStartPresentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        var now = _clock.GetTimestamp();
        if (presentation.CountdownStartStopwatchTimestamp < 0 ||
            presentation.RunningStartStopwatchTimestamp < presentation.CountdownStartStopwatchTimestamp ||
            _clock.GetElapsedTime(
                presentation.CountdownStartStopwatchTimestamp,
                presentation.RunningStartStopwatchTimestamp) > TimeSpan.FromMinutes(1))
        {
            CancelStartPresentation();
            return false;
        }

        _scheduledStartActive = true;
        _scheduledCountdownStartTimestamp = presentation.CountdownStartStopwatchTimestamp;
        _scheduledRunningStartTimestamp = presentation.RunningStartStopwatchTimestamp;
        _countdownAnchorActive = false;
        _goDisplayActive = false;
        UpdateScheduledStartPresentation(now);
        UpdateTimerState();
        return _scheduledStartActive;
    }

    internal void CancelStartPresentation()
    {
        _scheduledStartActive = false;
        _countdownAnchorActive = false;
        _goDisplayActive = false;
        CountdownText = string.Empty;
        IsCountdownVisible = false;
        UpdateTimerState();
    }

    internal static IReadOnlyList<OverlayLeaderboardRowViewModel> CreateLeaderboardRows(
        PrivateMatchStateSnapshot state,
        string localId,
        OverlayLeaderboardOptions options,
        IReadOnlyList<ParticipantViewModel>? participants = null) =>
        CreateLeaderboardRows(state, localId, options, participants, out _);

    private static List<OverlayLeaderboardRowViewModel> CreateLeaderboardRows(
        PrivateMatchStateSnapshot state,
        string localId,
        OverlayLeaderboardOptions options,
        IReadOnlyList<ParticipantViewModel>? participants,
        out PrivateMatchPlayerSnapshot[] ordered)
    {
        var infectionRound = state.GameMode == ChaseAndTagGameMode.Infection && state.InfectionSeries is not null;
        TimeSpan Score(PrivateMatchPlayerSnapshot player) => infectionRound
            ? player.RoundEscape
            : player.TotalEscape;
        ordered = state.Players
            .OrderByDescending(Score)
            .ThenBy(player => player.ParticipantId, StringComparer.Ordinal)
            .ToArray();
        var rows = new List<OverlayLeaderboardRowViewModel>(ordered.Length);
        var previousRank = 0;
        TimeSpan? previousTotal = null;
        for (var index = 0; index < ordered.Length; index++)
        {
            var player = ordered[index];
            var score = Score(player);
            var rank = previousTotal is not null && score == previousTotal
                ? previousRank
                : index + 1;
            previousRank = rank;
            previousTotal = score;
            var reference = options.GapReference == OverlayGapReference.Previous && index > 0
                ? Score(ordered[index - 1])
                : Score(ordered[0]);
            var onGrid = state.Phase == MatchPhase.Countdown;
            var gap = index == 0 || onGrid || score == Score(ordered[0])
                ? string.Empty
                : FormatGap(score - reference, options.ShowTenths);
            var isLocal = string.Equals(player.ParticipantId, localId, StringComparison.Ordinal);
            rows.Add(new OverlayLeaderboardRowViewModel(
                player.ParticipantId,
                onGrid ? "—" : FormatRank(rank),
                PresentedDisplayName(player, participants),
                FormatTime(score, options.ShowTenths),
                gap,
                isLocal,
                player.Role == PlayerRole.Hunter));
        }
        return rows;
    }

    internal static bool ShouldCaptureResult(MatchPhase? previousPhase, MatchPhase currentPhase) =>
        previousPhase is MatchPhase.Countdown or MatchPhase.Running or MatchPhase.Paused &&
        currentPhase == MatchPhase.Finished;

    internal static OverlayResultSummary? CreateResultSummary(
        PrivateMatchStateSnapshot state,
        string localId,
        IReadOnlyList<ParticipantViewModel>? participants = null)
    {
        if (state.Phase != MatchPhase.Finished || state.Players.Count == 0 ||
            state.InfectionSeries?.Status is InfectionSeriesStatus.InProgress or InfectionSeriesStatus.Aborted)
        {
            return null;
        }

        TimeSpan Score(PrivateMatchPlayerSnapshot player) => state.InfectionSeries is null
            ? player.TotalEscape
            : player.SeriesTotalEscape;
        var highestTotal = state.Players.Max(Score);
        var winners = state.Players
            .Where(player => Score(player) == highestTotal)
            .Select(player => player.ParticipantId)
            .ToHashSet(StringComparer.Ordinal);
        var outcome = winners.Count != 1
            ? OverlayMatchOutcome.Draw
            : winners.Contains(localId)
                ? OverlayMatchOutcome.Victory
                : OverlayMatchOutcome.Defeat;
        var ordered = state.Players
            .OrderByDescending(Score)
            .ThenBy(player => player.ParticipantId, StringComparer.Ordinal)
            .ToArray();
        var rows = new List<OverlayResultPlayerViewModel>(ordered.Length);
        var previousRank = 0;
        TimeSpan? previousTotal = null;
        for (var index = 0; index < ordered.Length; index++)
        {
            var player = ordered[index];
            var participant = FindParticipant(player.ParticipantId, participants);
            var score = Score(player);
            var rank = previousTotal is not null && score == previousTotal
                ? previousRank
                : index + 1;
            previousRank = rank;
            previousTotal = score;
            rows.Add(new OverlayResultPlayerViewModel(
                player.ParticipantId,
                FormatRank(rank),
                participant?.DisplayName ?? player.DisplayName,
                FormatTime(score, showTenths: false),
                FormatTime(player.BestEscape, showTenths: false),
                winners.Contains(player.ParticipantId),
                string.Equals(player.ParticipantId, localId, StringComparison.Ordinal),
                IsReady: false,
                participant?.AvatarSource));
        }
        return new OverlayResultSummary(outcome, rows);
    }

    internal static IReadOnlyList<OverlayResultPlayerViewModel> CreateIntermediateResultRows(
        PrivateMatchStateSnapshot state,
        string localId,
        IReadOnlyList<ParticipantViewModel>? participants = null)
    {
        if (!state.IsInfectionIntermission || state.Players.Count == 0)
        {
            return Array.Empty<OverlayResultPlayerViewModel>();
        }

        var ordered = state.Players
            .OrderByDescending(player => player.SeriesTotalEscape)
            .ThenBy(player => player.ParticipantId, StringComparer.Ordinal)
            .ToArray();
        var rows = new List<OverlayResultPlayerViewModel>(ordered.Length);
        var previousRank = 0;
        TimeSpan? previousTotal = null;
        for (var index = 0; index < ordered.Length; index++)
        {
            var player = ordered[index];
            var rank = previousTotal is not null && player.SeriesTotalEscape == previousTotal
                ? previousRank
                : index + 1;
            previousRank = rank;
            previousTotal = player.SeriesTotalEscape;
            var participant = FindParticipant(player.ParticipantId, participants);
            rows.Add(new OverlayResultPlayerViewModel(
                player.ParticipantId,
                FormatRank(rank),
                participant?.DisplayName ?? player.DisplayName,
                FormatTime(player.SeriesTotalEscape, showTenths: false),
                string.Empty,
                IsWinner: false,
                IsLocal: string.Equals(player.ParticipantId, localId, StringComparison.Ordinal),
                IsReady: false,
                participant?.AvatarSource));
        }
        return rows;
    }

    internal static string FormatGap(TimeSpan gap, bool showTenths)
    {
        if (gap == TimeSpan.Zero)
        {
            return FormatTime(TimeSpan.Zero, showTenths);
        }
        var sign = gap < TimeSpan.Zero ? "−" : "+";
        return sign + FormatTime(gap.Duration(), showTenths);
    }

    internal static string FormatRank(int rank)
    {
        var number = rank.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (rank is < 1 or > 3)
        {
            return number;
        }

        return rank switch
        {
            1 => "1st",
            2 => "2nd",
            _ => "3rd",
        };
    }

    internal static string FormatTime(TimeSpan value, bool showTenths)
    {
        var bounded = value < TimeSpan.Zero ? TimeSpan.Zero : value;
        var baseText = bounded.TotalHours >= 1d
            ? $"{(int)bounded.TotalHours:00}:{bounded.Minutes:00}:{bounded.Seconds:00}"
            : $"{(int)bounded.TotalMinutes:00}:{bounded.Seconds:00}";
        return showTenths ? $"{baseText}.{bounded.Milliseconds / 100}" : baseText;
    }

    private void RebuildProjection()
    {
        if (_lastState is null)
        {
            return;
        }

        var state = _lastState;
        var local = state.Players.FirstOrDefault(player =>
            string.Equals(player.ParticipantId, _localId, StringComparison.Ordinal));
        HasLiveMatch = local is not null &&
            state.Phase is MatchPhase.Countdown or MatchPhase.Running or MatchPhase.Paused &&
            state.InfectionSeries?.Status != InfectionSeriesStatus.Aborted;
        OnPropertyChanged(nameof(ShowSecondaryTime));
        if (!HasLiveMatch)
        {
            OnPropertyChanged(nameof(StandbyText));
        }
        IsPaused = state.Phase == MatchPhase.Paused;
        WasCaptured = HasLiveMatch && local?.Role == PlayerRole.Hunter &&
            state.InfectionSeries is { CurrentRound: > 0, HunterOrder.Count: > 0 } series &&
            series.HunterOrder[(series.CurrentRound - 1) % series.HunterOrder.Count] != _localId;
        if (local is null)
        {
            return;
        }

        LocalRole = local.Role;
        var isInfectionRound = state.GameMode == ChaseAndTagGameMode.Infection && state.InfectionSeries is not null;
        if (isInfectionRound)
        {
            PersonalTime = FormatTime(state.MatchRemaining ?? TimeSpan.Zero, _timerOptions.ShowTenths);
            SecondaryTime = string.Empty;
            IsTimerRunning = state.Phase == MatchPhase.Running;
            RoundText = string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                _localize("InfectionRoundIndicatorFormat"),
                state.InfectionSeries!.CurrentRound,
                state.InfectionSeries.TotalRounds);
        }
        else
        {
            var attempt = local.Role == PlayerRole.Evader ||
                state.Phase == MatchPhase.Finished && local.CurrentEscape > TimeSpan.Zero
                ? local.CurrentEscape
                : local.LastCompletedEscape;
            PersonalTime = FormatTime(
                _timerOptions.Mode == OverlayTimerMode.CurrentAttempt ? attempt : local.TotalEscape,
                _timerOptions.ShowTenths);
            SecondaryTime = _timerOptions.Mode == OverlayTimerMode.TotalWithAttempt
                ? FormatTime(attempt, _timerOptions.ShowTenths)
                : string.Empty;
            IsTimerRunning = state.Phase == MatchPhase.Running && local.Role == PlayerRole.Evader;
            RoundText = string.Empty;
        }

        // Share the exact score and tie order so both side panels identify the same pilot on each row.
        Replace(Leaderboard, CreateLeaderboardRows(state, _localId, _leaderboardOptions, _lastParticipants, out var ordered));
        var orderedPlayers = ordered.Select(player =>
            new OverlayPlayerViewModel
            {
                ParticipantId = player.ParticipantId,
                DisplayName = PresentedDisplayName(player, _lastParticipants),
                AvatarSource = FindParticipant(player.ParticipantId, _lastParticipants)?.AvatarSource,
                IsLocal = string.Equals(player.ParticipantId, _localId, StringComparison.Ordinal),
                Role = player.Role,
            });
        Replace(Players, orderedPlayers, static (old, next) =>
            old.ParticipantId == next.ParticipantId && old.Role == next.Role &&
            old.DisplayName == next.DisplayName && old.IsLocal == next.IsLocal &&
            ReferenceEquals(old.AvatarSource, next.AvatarSource));
        ApplyCachedResultPresentation();
    }

    internal void ResetForNewSession()
    {
        CancelStartPresentation();
        _lastState = null;
        HasLiveMatch = false;
        IsPaused = WasCaptured = IsTimerRunning = false;
        PersonalTime = "00:00";
        RoundText = SecondaryTime = string.Empty;
        OnPropertyChanged(nameof(StandbyText));
        OnPropertyChanged(nameof(ShowSecondaryTime));
        OnPropertyChanged(nameof(HasRoundIndicator));
        _lastParticipants = null;
        Leaderboard.Clear();
        Players.Clear();
        ClearDirectionIndicators();
        ClearResultForNextMatch();
    }

    internal void ApplyDirectionIndicators(
        IReadOnlyList<GroupDirectionIndicatorProjection> projections)
    {
        ArgumentNullException.ThrowIfNull(projections);
        var hadDirections = HasDirectionIndicators;
        Replace(DirectionIndicators, OverlayDirectionIndicatorViewModel.Arrange(projections));
        _directionIndicatorsUpdatedAt = _clock.GetTimestamp();
        if (hadDirections != HasDirectionIndicators)
        {
            OnPropertyChanged(nameof(HasDirectionIndicators));
        }
        UpdateTimerState();
    }

    internal static double CalculateDirectionIndicatorLeft(
        double relativeBearingDegrees,
        double diameterDip)
    {
        var diameter = Math.Clamp(diameterDip, 0d, DirectionBarCanvasWidthDip);
        var bearing = Math.Clamp(relativeBearingDegrees, -180d, 180d);
        var center = ((bearing + 180d) / 360d) * DirectionBarCanvasWidthDip;
        return Math.Clamp(
            center - (diameter / 2d),
            0d,
            DirectionBarCanvasWidthDip - diameter);
    }

    private void ClearDirectionIndicators()
    {
        if (DirectionIndicators.Count == 0)
        {
            return;
        }
        DirectionIndicators.Clear();
        OnPropertyChanged(nameof(HasDirectionIndicators));
    }

    private void CaptureResult(PrivateMatchStateSnapshot state)
    {
        var summary = CreateResultSummary(state, _localId, _lastParticipants);
        if (summary is null)
        {
            return;
        }

        IsIntermediateRound = false;
        ResultRoundText = string.Empty;
        ContinueText = string.Empty;
        _cachedResult = summary;
        IsLocalReadyForRematch = false;
        ApplyCachedResultPresentation();
        IsResultsVisible = true;
        StartAutoReturn();
    }

    private void CaptureOrUpdateIntermediateRound(PrivateMatchStateSnapshot state)
    {
        var series = state.InfectionSeries;
        if (series is null)
        {
            return;
        }

        _cachedResult = null;
        IsLocalReadyForRematch = false;
        IsIntermediateRound = true;
        IsVictory = IsDefeat = IsDraw = false;
        OnPropertyChanged(nameof(ResultAccent));
        ResultTitle = _localize("InfectionRoundComplete");
        ResultRoundText = string.Format(
            System.Globalization.CultureInfo.CurrentCulture,
            _localize("InfectionRoundProgressFormat"),
            series.CurrentRound,
            series.TotalRounds);
        Replace(Results, CreateIntermediateResultRows(state, _localId, _lastParticipants));

        _intermissionAnchorTimestamp = _clock.GetTimestamp();
        _intermissionRemainingAtAnchor = TimeSpan.FromTicks(series.IntermissionRemainingTicks);
        var preparing = series.PreparingNextRound || _intermissionRemainingAtAnchor <= TimeSpan.Zero;
        AutoReturnProgress = preparing
            ? 1d
            : 1d - (_intermissionRemainingAtAnchor.TotalSeconds / _autoReturnDuration.TotalSeconds);
        ContinueText = _localize(preparing
            ? "InfectionPreparingNextRound"
            : "InfectionContinue");
        IsAutoReturnActive = true;
        IsResultsVisible = true;
        UpdateTimerState();
    }

    private void ApplyResultReadiness(PrivateMatchStateSnapshot state)
    {
        if (_cachedResult is null)
        {
            return;
        }

        var readiness = state.Players.ToDictionary(
            player => player.ParticipantId,
            player => player.IsReady,
            StringComparer.Ordinal);
        _cachedResult = _cachedResult with
        {
            Players = _cachedResult.Players.Select(player => player with
            {
                IsReady = readiness.GetValueOrDefault(player.ParticipantId),
            }).ToArray(),
        };
        IsLocalReadyForRematch = readiness.GetValueOrDefault(_localId);
        ApplyCachedResultPresentation();
    }

    internal void SetLocalReadyIntent(bool isReady)
    {
        IsLocalReadyForRematch = isReady;
        if (_cachedResult is null)
        {
            return;
        }
        _cachedResult = _cachedResult with
        {
            Players = _cachedResult.Players.Select(player => player.IsLocal
                ? player with { IsReady = isReady }
                : player).ToArray(),
        };
        ApplyCachedResultPresentation();
    }

    private void ApplyCachedResultPresentation()
    {
        if (_cachedResult is not { } summary)
        {
            return;
        }

        IsVictory = summary.Outcome == OverlayMatchOutcome.Victory;
        IsDefeat = summary.Outcome == OverlayMatchOutcome.Defeat;
        IsDraw = summary.Outcome == OverlayMatchOutcome.Draw;
        OnPropertyChanged(nameof(ResultAccent));
        ResultTitle = _localize(summary.Outcome switch
        {
            OverlayMatchOutcome.Victory => "MatchVictoryTitle",
            OverlayMatchOutcome.Defeat => "MatchDefeatTitle",
            _ => "MatchDrawTitle",
        });
        Replace(Results, summary.Players);
    }

    private void ClearResultForNextMatch()
    {
        StopAutoReturn();
        _cachedResult = null;
        if (Results.Count > 0)
        {
            Results.Clear();
        }
        IsResultsVisible = false;
        IsIntermediateRound = false;
        IsLocalReadyForRematch = false;
        ResultTitle = string.Empty;
        ResultRoundText = string.Empty;
        ContinueText = string.Empty;
        IsVictory = IsDefeat = IsDraw = false;
        OnPropertyChanged(nameof(ResultAccent));
    }

    private static ParticipantViewModel? FindParticipant(
        string participantId,
        IReadOnlyList<ParticipantViewModel>? participants) =>
        participants?.FirstOrDefault(item => string.Equals(
            item.ParticipantId,
            participantId,
            StringComparison.Ordinal));

    private static string PresentedDisplayName(
        PrivateMatchPlayerSnapshot player,
        IReadOnlyList<ParticipantViewModel>? participants) =>
        FindParticipant(player.ParticipantId, participants)?.DisplayName ?? player.DisplayName;

    private void RequestRematchReady()
    {
        if (!IsResultsVisible || IsIntermediateRound)
        {
            return;
        }
        StopAutoReturn();
        var isReady = !IsLocalReadyForRematch;
        SetLocalReadyIntent(isReady);
        RematchReadyRequested?.Invoke(this, new RematchReadyRequestedEventArgs(isReady));
    }

    private void RequestBackToLobby()
    {
        if (!IsResultsVisible || IsIntermediateRound)
        {
            return;
        }
        StopAutoReturn();
        IsResultsVisible = false;
        BackToLobbyRequested?.Invoke(this, EventArgs.Empty);
    }

    private void StartAutoReturn()
    {
        _autoReturnStartedAt = _clock.GetTimestamp();
        AutoReturnProgress = 0d;
        IsAutoReturnActive = true;
        UpdateTimerState();
    }

    private void StopAutoReturn()
    {
        IsAutoReturnActive = false;
        AutoReturnProgress = 0d;
        UpdateTimerState();
    }

    internal string GoSignal => _localize("MatchStartGo");

    // Sample at compositor cadence from the same clock as the 50 ms semantic updates.
    // Rendering a frame never advances the match or changes the scheduled deadlines.
    internal StartingBeamFrame? SampleStartingBeam()
    {
        var now = _clock.GetTimestamp();
        if (_scheduledStartActive)
        {
            if (now < _scheduledCountdownStartTimestamp)
            {
                return null;
            }
            return now < _scheduledRunningStartTimestamp
                ? StartingBeamFrame.Countdown(_clock.GetElapsedTime(now, _scheduledRunningStartTimestamp))
                : StartingBeamFrame.Running(_clock.GetElapsedTime(_scheduledRunningStartTimestamp, now));
        }
        if (_countdownAnchorActive)
        {
            var age = _clock.GetElapsedTime(_countdownAnchorTimestamp, now);
            return StartingBeamFrame.Countdown(
                _countdownRemainingAtAnchor <= age ? TimeSpan.Zero : _countdownRemainingAtAnchor - age);
        }
        return _goDisplayActive
            ? StartingBeamFrame.Running(_clock.GetElapsedTime(_goDisplayStartedAt, now))
            : null;
    }

    private void UpdateCountdown(PrivateMatchStateSnapshot state, MatchPhase? previousPhase)
    {
        if (_scheduledStartActive)
        {
            UpdateScheduledStartPresentation(_clock.GetTimestamp());
            UpdateTimerState();
            return;
        }

        if (state.Phase == MatchPhase.Countdown)
        {
            _goDisplayActive = false;
            _countdownAnchorActive = true;
            _countdownAnchorTimestamp = _clock.GetTimestamp();
            _countdownRemainingAtAnchor = state.CountdownRemaining;
            CountdownText = FormatCountdownStep(_countdownRemainingAtAnchor);
            CountdownAccent = "#F6C94C";
            IsCountdownVisible = true;
        }
        else if (state.Phase == MatchPhase.Running && previousPhase == MatchPhase.Countdown)
        {
            _countdownAnchorActive = false;
            _goDisplayActive = true;
            _goDisplayStartedAt = _clock.GetTimestamp();
            CountdownText = GoSignal;
            CountdownAccent = "#00CF65";
            IsCountdownVisible = true;
        }
        else if (state.Phase != MatchPhase.Running || !_goDisplayActive)
        {
            _countdownAnchorActive = false;
            _goDisplayActive = false;
            CountdownText = string.Empty;
            IsCountdownVisible = false;
        }
        UpdateTimerState();
    }

    internal static string FormatCountdownStep(TimeSpan remaining)
    {
        var step = Math.Clamp((int)Math.Ceiling(remaining.TotalSeconds), 1, 3);
        return step.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    internal void AdvanceTimedStatesForTest() => AdvanceTimedStates();

    private void AdvanceTimedStates()
    {
        var now = _clock.GetTimestamp();
        if (_scheduledStartActive)
        {
            UpdateScheduledStartPresentation(now);
        }
        else if (_countdownAnchorActive)
        {
            var elapsed = _clock.GetElapsedTime(_countdownAnchorTimestamp, now);
            var remainingTicks = Math.Max(0, _countdownRemainingAtAnchor.Ticks - elapsed.Ticks);
            CountdownText = FormatCountdownStep(TimeSpan.FromTicks(remainingTicks));
        }
        if (IsAutoReturnActive)
        {
            if (IsIntermediateRound)
            {
                var elapsed = _clock.GetElapsedTime(_intermissionAnchorTimestamp, now);
                var remaining = _intermissionRemainingAtAnchor - elapsed;
                var progress = remaining <= TimeSpan.Zero
                    ? 1d
                    : 1d - (remaining.TotalSeconds / _autoReturnDuration.TotalSeconds);
                AutoReturnProgress = progress;
                if (progress >= 1d)
                {
                    ContinueText = _localize("InfectionPreparingNextRound");
                }
            }
            else
            {
                var elapsed = _clock.GetElapsedTime(_autoReturnStartedAt, now);
                var progress = _autoReturnDuration <= TimeSpan.Zero
                    ? 1d
                    : elapsed.TotalSeconds / _autoReturnDuration.TotalSeconds;
                AutoReturnProgress = progress;
                if (progress >= 1d)
                {
                    IsAutoReturnActive = false;
                    IsResultsVisible = false;
                    BackToLobbyRequested?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        if (_goDisplayActive &&
            _clock.GetElapsedTime(_goDisplayStartedAt, now) >= StartingBeamFrame.GoDuration)
        {
            _goDisplayActive = false;
            IsCountdownVisible = false;
            CountdownText = string.Empty;
        }
        if (DirectionIndicators.Count > 0 &&
            _clock.GetElapsedTime(_directionIndicatorsUpdatedAt, now) >=
                TimeSpan.FromMilliseconds(750))
        {
            ClearDirectionIndicators();
        }
        UpdateTimerState();
    }

    private void UpdateScheduledStartPresentation(long now)
    {
        if (!_scheduledStartActive)
        {
            return;
        }

        if (now < _scheduledCountdownStartTimestamp)
        {
            CountdownText = string.Empty;
            IsCountdownVisible = false;
            return;
        }

        if (now < _scheduledRunningStartTimestamp)
        {
            var remaining = _clock.GetElapsedTime(now, _scheduledRunningStartTimestamp);
            CountdownText = FormatCountdownStep(remaining);
            CountdownAccent = "#F6C94C";
            IsCountdownVisible = true;
            return;
        }

        var runningAge = _clock.GetElapsedTime(_scheduledRunningStartTimestamp, now);
        if (runningAge < StartingBeamFrame.GoDuration)
        {
            CountdownText = GoSignal;
            CountdownAccent = "#00CF65";
            IsCountdownVisible = true;
            return;
        }

        _scheduledStartActive = false;
        CountdownText = string.Empty;
        IsCountdownVisible = false;
    }

    private void UpdateTimerState()
    {
        if (_uiTimer is null)
        {
            return;
        }
        if (IsAutoReturnActive || _goDisplayActive || _countdownAnchorActive ||
            _scheduledStartActive || DirectionIndicators.Count > 0)
        {
            _uiTimer.Start();
        }
        else
        {
            _uiTimer.Stop();
        }
    }

    public void Dispose()
    {
        _uiTimer?.Stop();
        GC.SuppressFinalize(this);
    }

    private static void Replace<T>(
        ObservableCollection<T> target, IEnumerable<T> source, Func<T, T, bool>? equivalent = null)
    {
        // Identical snapshots must not destroy the WPF containers and their bindings.
        var index = 0;
        foreach (var item in source)
        {
            if (index == target.Count)
            {
                target.Add(item);
            }
            else if (!(equivalent?.Invoke(target[index], item) ?? EqualityComparer<T>.Default.Equals(target[index], item)))
            {
                target[index] = item;
            }
            index++;
        }
        while (target.Count > index)
        {
            target.RemoveAt(target.Count - 1);
        }
    }
}

public sealed class RematchReadyRequestedEventArgs(bool isReady) : EventArgs
{
    public bool IsReady { get; } = isReady;
}
