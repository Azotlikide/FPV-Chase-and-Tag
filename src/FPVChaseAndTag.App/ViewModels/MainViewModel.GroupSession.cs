using System.Collections.Specialized;
using System.ComponentModel;
using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;

namespace FPVChaseAndTag.App.ViewModels;

public sealed partial class MainViewModel
{
    private PrivateMatchGroupHostCoordinator? _groupHostSession;
    private Task<PrivateMatchGroupReport>? _groupSessionTask;
    private PrivateMatchGroupInvitationSlot[] _groupInvitationSlots = [];
    private readonly Dictionary<string, GroupTelemetryUpdateMessage> _groupPresentationTelemetry =
        new(StringComparer.Ordinal);
    private readonly HashSet<ParticipantViewModel> _observedParticipants = [];
    private readonly double[] _configuredCaptureRadii = new double[8];
    private string _currentLocalParticipantId = PrivateMatchOptions.HostParticipantId;
    private int _connectedParticipantCount = 1;
    private int _maximumPlayers = 2;
    private ChaseAndTagGameMode _selectedGameMode = ChaseAndTagGameMode.Classic;
    private int _infectionRotationCount = 1;
    private bool _easyHunterEnabled;
    private double _easyHunterMaximumRadius = 4d;
    private int _easyHunterRampSeconds = 30;
    private bool _scoreGapEasyHunterEnabled;
    private double _scoreGapEasyHunterMaximumRadius = 4d;
    private int _scoreGapEasyHunterFullAssistSeconds = 120;
    private int _selectedInvitationSlotIndex;
    private bool _groupRosterReady;

    public IReadOnlyList<int> MaximumPlayerOptions { get; } = [2, 3, 4, 5, 6, 7, 8];

    public IReadOnlyList<ChaseAndTagGameMode> GameModeOptions { get; } =
        [ChaseAndTagGameMode.Classic, ChaseAndTagGameMode.Infection];

    public IReadOnlyList<int> InfectionRotationOptions { get; } = [1, 2, 3];

    public bool IsInfectionMode => SelectedGameMode == ChaseAndTagGameMode.Infection;

    public string ChaserSettingLabel => LocalizationService.Get(IsInfectionMode ? "FirstChaser" : "Chaser");

    public string DurationSettingLabel => LocalizationService.Get(IsInfectionMode ? "RoundDuration" : "Duration");

    public string AutoReturnDescription => LocalizationService.Get(
        IsInfectionMode ? "SettingsInfectionRoundDelayDescription" : "SettingsRematchReturnDescription");

    public IReadOnlyList<PrivateMatchGroupInvitationSlot> GroupInvitationSlots => _groupInvitationSlots;

    private bool IsSelectedGroupInvitationVacant =>
        _groupInvitationSlots.Length > 0 &&
        _groupInvitationSlots[Math.Clamp(
            _selectedInvitationSlotIndex,
            0,
            _groupInvitationSlots.Length - 1)].State == PrivateMatchGroupInvitationSlotState.Vacant;

    public bool CanEditMaximumPlayers =>
        CanEditMaximumPlayerCount(SettingsEditable, _groupHostSession is not null);

    internal static bool CanEditMaximumPlayerCount(bool settingsEditable, bool roomCreated) =>
        settingsEditable && !roomCreated;

    public int SelectedInvitationSlotIndex
    {
        get => _selectedInvitationSlotIndex;
        set
        {
            var normalized = _groupInvitationSlots.Length == 0
                ? 0
                : Math.Clamp(value, 0, _groupInvitationSlots.Length - 1);
            if (SetProperty(ref _selectedInvitationSlotIndex, normalized))
            {
                ApplySelectedInvitationSlot();
            }
        }
    }

    public int MaximumPlayers
    {
        get => _maximumPlayers;
        set
        {
            var normalized = Math.Clamp(value, 2, 8);
            if (!SettingsEditable || _groupHostSession is not null ||
                !SetProperty(ref _maximumPlayers, normalized))
            {
                return;
            }
            _connectedParticipantCount = 1;
            PrepareConfiguredGroupParticipants();
            OnPropertyChanged(nameof(PlayerCountText));
            OnPropertyChanged(nameof(IsWaitingForSecondPlayer));
            OnPropertyChanged(nameof(ShowWaitingParticipantSkeleton));
            SaveSettings();
        }
    }

    public ChaseAndTagGameMode SelectedGameMode
    {
        get => _selectedGameMode;
        set
        {
            var normalized = Enum.IsDefined(value) ? value : ChaseAndTagGameMode.Classic;
            if (SettingsEditable && SetProperty(ref _selectedGameMode, normalized))
            {
                OnPropertyChanged(nameof(IsInfectionMode));
                OnPropertyChanged(nameof(ChaserSettingLabel));
                OnPropertyChanged(nameof(DurationSettingLabel));
                OnPropertyChanged(nameof(AutoReturnDescription));
                ApplyHostConfiguration();
                SaveSettings();
            }
        }
    }

    public int InfectionRotationCount
    {
        get => _infectionRotationCount;
        set
        {
            if (SettingsEditable && SetProperty(ref _infectionRotationCount, Math.Clamp(value, 1, 3)))
            {
                ApplyHostConfiguration();
                SaveSettings();
            }
        }
    }

    public bool EasyHunterEnabled
    {
        get => _easyHunterEnabled;
        set
        {
            if (SettingsEditable && SetProperty(ref _easyHunterEnabled, value))
            {
                EnsureEasyHunterMaximumsCoverParticipants();
                ApplyHostConfiguration();
                SaveSettings();
            }
        }
    }

    public double EasyHunterMaximumRadius
    {
        get => _easyHunterMaximumRadius;
        set
        {
            var minimum = GetConfiguredCaptureRadii().DefaultIfEmpty((float)CaptureDistance).Max();
            var normalized = Math.Clamp(
                double.IsFinite(value) ? value : 4d,
                EasyHunterEnabled ? minimum : 0.1d,
                25d);
            if (SettingsEditable && SetProperty(ref _easyHunterMaximumRadius, normalized))
            {
                ApplyHostConfiguration();
                SaveSettings();
            }
        }
    }

    public int EasyHunterRampSeconds
    {
        get => _easyHunterRampSeconds;
        set
        {
            if (SettingsEditable && SetProperty(ref _easyHunterRampSeconds, Math.Clamp(value, 1, 3_600)))
            {
                ApplyHostConfiguration();
                SaveSettings();
            }
        }
    }

    public bool ScoreGapEasyHunterEnabled
    {
        get => _scoreGapEasyHunterEnabled;
        set
        {
            if (SettingsEditable && SetProperty(ref _scoreGapEasyHunterEnabled, value))
            {
                EnsureEasyHunterMaximumsCoverParticipants();
                ApplyHostConfiguration();
                SaveSettings();
            }
        }
    }

    public double ScoreGapEasyHunterMaximumRadius
    {
        get => _scoreGapEasyHunterMaximumRadius;
        set
        {
            var minimum = GetConfiguredCaptureRadii().DefaultIfEmpty((float)CaptureDistance).Max();
            var normalized = Math.Clamp(
                double.IsFinite(value) ? value : 4d,
                ScoreGapEasyHunterEnabled ? minimum : 0.1d,
                25d);
            if (SettingsEditable && SetProperty(ref _scoreGapEasyHunterMaximumRadius, normalized))
            {
                ApplyHostConfiguration();
                SaveSettings();
            }
        }
    }

    public int ScoreGapEasyHunterFullAssistSeconds
    {
        get => _scoreGapEasyHunterFullAssistSeconds;
        set
        {
            if (SettingsEditable && SetProperty(
                    ref _scoreGapEasyHunterFullAssistSeconds,
                    Math.Clamp(value, 1, 3_600)))
            {
                ApplyHostConfiguration();
                SaveSettings();
            }
        }
    }

    private bool HasActiveGroupSession => _groupSessionTask is { IsCompleted: false };

    private void InitializeGroupSessionSettings(LocalSettings settings)
    {
        _maximumPlayers = Math.Clamp(settings.MaximumPlayers, 2, 8);
        _selectedGameMode = string.Equals(settings.GameMode, "Infection", StringComparison.Ordinal)
            ? ChaseAndTagGameMode.Infection
            : ChaseAndTagGameMode.Classic;
        _infectionRotationCount = Math.Clamp(settings.InfectionRotationCount, 1, 3);
        _easyHunterEnabled = settings.EasyHunterEnabled;
        _easyHunterMaximumRadius = Math.Clamp(settings.EasyHunterMaximumRadiusMeters, 0.1d, 25d);
        _easyHunterRampSeconds = Math.Clamp(settings.EasyHunterRampSeconds, 1, 3_600);
        _scoreGapEasyHunterEnabled = settings.ScoreGapEasyHunterEnabled;
        _scoreGapEasyHunterMaximumRadius = Math.Clamp(
            settings.ScoreGapEasyHunterMaximumRadiusMeters,
            0.1d,
            25d);
        _scoreGapEasyHunterFullAssistSeconds = Math.Clamp(
            settings.ScoreGapEasyHunterFullAssistSeconds,
            1,
            3_600);
        for (var index = 0; index < _configuredCaptureRadii.Length; index++)
        {
            var persisted = settings.ParticipantCaptureRadiiMeters is { } radii && index < radii.Count
                ? radii[index]
                : _captureDistance;
            _configuredCaptureRadii[index] = Math.Clamp(
                double.IsFinite(persisted) ? persisted : _captureDistance,
                0.1d,
                25d);
        }
        Participants.CollectionChanged += ParticipantsCollectionChanged;
        ReconcileObservedParticipants();
        if (_enableNetwork && _activeSessionIsHost)
        {
            PrepareConfiguredGroupParticipants();
        }
    }

    private void ParticipantsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        ReconcileObservedParticipants();
        OnPropertyChanged(nameof(ShowWaitingParticipantSkeleton));
    }

    private void ReconcileObservedParticipants()
    {
        var current = Participants.ToHashSet();
        foreach (var participant in _observedParticipants.Where(item => !current.Contains(item)).ToArray())
        {
            participant.PropertyChanged -= ParticipantPropertyChanged;
            _observedParticipants.Remove(participant);
        }
        foreach (var participant in current.Where(item => !_observedParticipants.Contains(item)))
        {
            participant.PropertyChanged += ParticipantPropertyChanged;
            _observedParticipants.Add(participant);
        }
    }

    private void ParticipantPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!string.Equals(e.PropertyName, nameof(ParticipantViewModel.CaptureRadiusMeters), StringComparison.Ordinal) ||
            sender is not ParticipantViewModel participant || !SettingsEditable)
        {
            return;
        }
        if (TryGetGroupParticipantIndex(participant.ParticipantId, out var index))
        {
            _configuredCaptureRadii[index] = participant.CaptureRadiusMeters;
        }
        EnsureEasyHunterMaximumsCoverParticipants();
        ApplyHostConfiguration();
        SaveSettings();
    }

    private void EnsureEasyHunterMaximumsCoverParticipants()
    {
        if (!EasyHunterEnabled && !ScoreGapEasyHunterEnabled)
        {
            return;
        }
        var minimum = GetConfiguredCaptureRadii().DefaultIfEmpty((float)CaptureDistance).Max();
        if (EasyHunterEnabled && _easyHunterMaximumRadius < minimum)
        {
            _easyHunterMaximumRadius = minimum;
            OnPropertyChanged(nameof(EasyHunterMaximumRadius));
        }
        if (ScoreGapEasyHunterEnabled && _scoreGapEasyHunterMaximumRadius < minimum)
        {
            _scoreGapEasyHunterMaximumRadius = minimum;
            OnPropertyChanged(nameof(ScoreGapEasyHunterMaximumRadius));
        }
    }

    private IEnumerable<float> GetConfiguredCaptureRadii()
    {
        for (var index = 0; index < MaximumPlayers; index++)
        {
            var participantId = GroupParticipantId(index);
            yield return (float)(Participants.FirstOrDefault(participant => string.Equals(
                    participant.ParticipantId,
                    participantId,
                    StringComparison.Ordinal))?.CaptureRadiusMeters ?? _configuredCaptureRadii[index]);
        }
    }

    private PlayerCaptureRadius[] BuildPlayerCaptureRadii() =>
        Enumerable.Range(0, MaximumPlayers)
            .Select(index =>
            {
                var participantId = GroupParticipantId(index);
                var radius = Participants.FirstOrDefault(participant => string.Equals(
                    participant.ParticipantId,
                    participantId,
                    StringComparison.Ordinal))?.CaptureRadiusMeters ?? _configuredCaptureRadii[index];
                return new PlayerCaptureRadius(new PlayerId(participantId), (float)radius);
            })
            .ToArray();

    private void PrepareConfiguredGroupParticipants()
    {
        if (!_activeSessionIsHost || _matchState is not null)
        {
            return;
        }
        var currentRadii = Participants
            .Where(participant => !string.IsNullOrWhiteSpace(participant.ParticipantId))
            .ToDictionary(
                participant => participant.ParticipantId,
                participant => participant.CaptureRadiusMeters,
                StringComparer.Ordinal);
        Participants.Clear();
        for (var index = 0; index < MaximumPlayers; index++)
        {
            var participantId = GroupParticipantId(index);
            var isLocal = index == 0;
            Participants.Add(new ParticipantViewModel(
                isLocal ? _localDisplayName : ParticipantViewModel.SlotName(index),
                isLocal,
                isHost: isLocal,
                isReady: false,
                participantId,
                isLocal ? _localAvatarBase64 : null,
                captureRadiusMeters: currentRadii.GetValueOrDefault(
                    participantId,
                    _configuredCaptureRadii[index]),
                isPlaceholder: !isLocal));
        }
        RefreshChaserOptions();
        OnPropertyChanged(nameof(PlayerCountText));
        OnPropertyChanged(nameof(IsWaitingForSecondPlayer));
        OnPropertyChanged(nameof(ShowWaitingParticipantSkeleton));
    }

    private static string GroupParticipantId(int zeroBasedIndex) => zeroBasedIndex == 0
        ? PrivateMatchOptions.HostParticipantId
        : $"CLIENT-{zeroBasedIndex}";

    private static bool TryGetGroupParticipantIndex(string participantId, out int index)
    {
        if (string.Equals(participantId, PrivateMatchOptions.HostParticipantId, StringComparison.Ordinal))
        {
            index = 0;
            return true;
        }
        if (PrivateMatchGroupClientSession.IsGroupParticipantId(participantId) &&
            int.TryParse(
                participantId.AsSpan("CLIENT-".Length),
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,
                out index))
        {
            return true;
        }
        index = -1;
        return false;
    }

    internal void SetGroupInvitationSlots(IReadOnlyList<PrivateMatchGroupInvitationSlot> slots)
    {
        var previousParticipantId = _groupInvitationSlots.Length == 0
            ? null
            : _groupInvitationSlots[Math.Clamp(
                _selectedInvitationSlotIndex,
                0,
                _groupInvitationSlots.Length - 1)].ParticipantId;
        _groupInvitationSlots = slots.ToArray();
        var previousIndex = previousParticipantId is null
            ? -1
            : Array.FindIndex(_groupInvitationSlots, slot =>
                string.Equals(slot.ParticipantId, previousParticipantId, StringComparison.Ordinal) &&
                slot.State == PrivateMatchGroupInvitationSlotState.Vacant);
        var firstVacant = Array.FindIndex(_groupInvitationSlots, slot =>
            slot.State == PrivateMatchGroupInvitationSlotState.Vacant);
        _selectedInvitationSlotIndex = previousIndex >= 0
            ? previousIndex
            : firstVacant >= 0 ? firstVacant : 0;
        OnPropertyChanged(nameof(GroupInvitationSlots));
        OnPropertyChanged(nameof(SelectedInvitationSlotIndex));
        ApplySelectedInvitationSlot();
        ((RelayCommand)CopyInvitationCommand).RaiseCanExecuteChanged();
    }

    private void ApplySelectedInvitationSlot()
    {
        if (_groupInvitationSlots.Length == 0)
        {
            InvitationCode = "—";
            ClearInvitationExpiry();
            return;
        }
        var slot = _groupInvitationSlots[Math.Clamp(
            _selectedInvitationSlotIndex,
            0,
            _groupInvitationSlots.Length - 1)];
        if (slot.State != PrivateMatchGroupInvitationSlotState.Vacant)
        {
            InvitationCode = "—";
            ClearInvitationExpiry();
            return;
        }
        InvitationCode = slot.InvitationCode;
        SetInvitationExpiry(slot.ExpiresAtUtc);
    }

    internal void ClearGroupSessionPresentation()
    {
        _groupRosterReady = false;
        _connectedParticipantCount = 1;
        _groupPresentationTelemetry.Clear();
        _overlay.ViewModel.ApplyDirectionIndicators([]);
        ProjectDisconnectedGroupRoster();
        SetGroupInvitationSlots([]);
        OnPropertyChanged(nameof(PlayerCountText));
        OnPropertyChanged(nameof(IsWaitingForSecondPlayer));
        OnPropertyChanged(nameof(ShowWaitingParticipantSkeleton));
        OnPropertyChanged(nameof(ReadyButtonText));
        OnPropertyChanged(nameof(SettingsEditable));
        OnPropertyChanged(nameof(MatchGuidanceText));
        OnPropertyChanged(nameof(ConnectionSummary));
        OnPropertyChanged(nameof(ConnectionDetails));
        RefreshActions();
    }

    private void ProjectDisconnectedGroupRoster()
    {
        var local = Participants.FirstOrDefault(participant => participant.IsLocal);
        if (local is null)
        {
            return;
        }

        var expectedRemoteIds = Participants
            .Where(participant => !participant.IsLocal)
            .Select(participant => participant.ParticipantId)
            .Concat(_matchState?.Players
                .Where(player => !string.Equals(
                    player.ParticipantId,
                    _currentLocalParticipantId,
                    StringComparison.Ordinal))
                .Select(player => player.ParticipantId) ?? [])
            .Where(participantId => !string.IsNullOrWhiteSpace(participantId))
            .Distinct(StringComparer.Ordinal)
            .Take(Math.Max(1, MaximumPlayers - 1))
            .ToList();
        for (var index = 0; expectedRemoteIds.Count < MaximumPlayers - 1 && index < MaximumPlayers; index++)
        {
            var participantId = GroupParticipantId(index);
            if (!string.Equals(participantId, local.ParticipantId, StringComparison.Ordinal) &&
                !expectedRemoteIds.Contains(participantId, StringComparer.Ordinal))
            {
                expectedRemoteIds.Add(participantId);
            }
        }

        _participantLatencyTracker.Clear();
        local.Apply(local.DisplayName, ready: false, role: null);
        local.ApplyLatency(ParticipantLatencyPresentation.Unknown);
        Participants.Clear();
        Participants.Add(local);
        for (var index = 0; index < expectedRemoteIds.Count; index++)
        {
            var participantId = expectedRemoteIds[index];
            Participants.Add(new ParticipantViewModel(
                ParticipantViewModel.SlotName(TryGetGroupParticipantIndex(participantId, out var slot) && slot < MaximumPlayers
                    ? slot
                    : index + 1),
                isLocal: false,
                isHost: string.Equals(
                    participantId,
                    PrivateMatchOptions.HostParticipantId,
                    StringComparison.Ordinal),
                isReady: false,
                participantId,
                isPlaceholder: true));
        }
        foreach (var participantId in _participantAvatars.Keys
                     .Where(participantId => !string.Equals(
                         participantId,
                         local.ParticipantId,
                         StringComparison.Ordinal))
                     .ToArray())
        {
            _participantAvatars.Remove(participantId);
        }
        ResetRemoteDroneProfiles();
        RefreshChaserOptions();
    }

    private void ResetGroupRoundPresentation()
    {
        _groupPresentationTelemetry.Clear();
        _overlay.ViewModel.ApplyDirectionIndicators([]);
    }

    /// <summary>
    /// Consumes only group telemetry that the coordinator/client runtime has
    /// already accepted from its authenticated direct GNS channel. This cache
    /// is presentation-only and is never consulted by authoritative rules.
    /// </summary>
    private void ObserveGroupDirectionTelemetry(GroupTelemetryUpdateMessage telemetry)
    {
        if (_groupPresentationTelemetry.Count >= 8 &&
            !_groupPresentationTelemetry.ContainsKey(telemetry.ParticipantId))
        {
            return;
        }
        _groupPresentationTelemetry[telemetry.ParticipantId] = telemetry;
        RefreshGroupDirectionIndicators();
    }

    private void RefreshGroupDirectionIndicators()
    {
        if (_matchState is not { } state)
        {
            _overlay.ViewModel.ApplyDirectionIndicators([]);
            return;
        }
        _overlay.ViewModel.ApplyDirectionIndicators(BuildGroupDirectionIndicators(
            state,
            _currentLocalParticipantId,
            _groupPresentationTelemetry));
    }

    internal static IReadOnlyList<GroupDirectionIndicatorProjection> BuildGroupDirectionIndicators(
        PrivateMatchStateSnapshot state,
        string localParticipantId,
        IReadOnlyDictionary<string, GroupTelemetryUpdateMessage> telemetry)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(localParticipantId);
        ArgumentNullException.ThrowIfNull(telemetry);
        if (state.Phase is not (MatchPhase.Countdown or MatchPhase.Running or MatchPhase.Paused) ||
            !telemetry.TryGetValue(localParticipantId, out var local))
        {
            return [];
        }
        var currentHostTimestamp = telemetry.Values
            .Max(value => value.HostTimestampMicroseconds);
        var localState = state.Players.FirstOrDefault(player => string.Equals(
            player.ParticipantId,
            localParticipantId,
            StringComparison.Ordinal));
        var projections = new List<GroupDirectionIndicatorProjection>(Math.Max(0, state.Players.Count - 1));
        foreach (var player in state.Players)
        {
            if (string.Equals(player.ParticipantId, localParticipantId, StringComparison.Ordinal) ||
                !ShouldShowDirectionTarget(state.GameMode, localState?.Role, player.Role) ||
                !telemetry.TryGetValue(player.ParticipantId, out var remote))
            {
                continue;
            }
            if (GroupDirectionIndicatorProjector.TryProjectAuthenticatedDirect(
                    local,
                    remote,
                    player.Role,
                    currentHostTimestamp,
                    out var projection))
            {
                projections.Add(projection);
            }
        }
        return projections;
    }

    internal static bool ShouldShowDirectionTarget(
        ChaseAndTagGameMode gameMode,
        PlayerRole? localRole,
        PlayerRole targetRole) =>
        gameMode != ChaseAndTagGameMode.Infection || localRole is null || targetRole != localRole;

    private CoalescingProgress<PrivateMatchGroupProgress> CreateGroupSessionProgress(int generation) =>
        new(item => HandleGroupProgress(generation, item), CanCoalesceGroupSessionProgress);

    internal static bool CanCoalesceGroupSessionProgress(
        PrivateMatchGroupProgress previous,
        PrivateMatchGroupProgress current) =>
        string.Equals(previous.Detail, "remote-telemetry-updated", StringComparison.Ordinal) &&
        string.Equals(current.Detail, "remote-telemetry-updated", StringComparison.Ordinal) &&
        string.Equals(
            previous.RemoteTelemetry?.ParticipantId,
            current.RemoteTelemetry?.ParticipantId,
            StringComparison.Ordinal) ||
        string.Equals(previous.Detail, "group-state-updated", StringComparison.Ordinal) &&
        string.Equals(current.Detail, "group-state-updated", StringComparison.Ordinal) &&
        previous.State?.Phase == current.State?.Phase &&
        string.Equals(
            previous.State?.LastEvent?.EventId,
            current.State?.LastEvent?.EventId,
            StringComparison.Ordinal) ||
        string.Equals(previous.Detail, "group-latency-updated", StringComparison.Ordinal) &&
        string.Equals(current.Detail, "group-latency-updated", StringComparison.Ordinal) ||
        string.Equals(previous.Detail, "connection-diagnostics", StringComparison.Ordinal) &&
        string.Equals(current.Detail, "connection-diagnostics", StringComparison.Ordinal) &&
        string.Equals(
            previous.SourceParticipantId,
            current.SourceParticipantId,
            StringComparison.Ordinal);

    internal void HandleGroupProgress(int generation, PrivateMatchGroupProgress progress)
    {
        if (generation != _sessionGeneration)
        {
            return;
        }
        if (progress.Diagnostics is { } diagnostics)
        {
            _diagnostics = diagnostics;
            if (progress.SourceParticipantId is { } sourceParticipantId)
            {
                ApplyGroupParticipantLatency(sourceParticipantId, diagnostics);
            }
        }
        if (progress.ConnectedPlayers is { } connectedPlayers)
        {
            _connectedParticipantCount = NormalizeGroupConnectedPlayers(
                connectedPlayers,
                MaximumPlayers);
            _groupRosterReady = _connectedParticipantCount == MaximumPlayers;
        }
        if (progress.InvitationSlots is { } slots)
        {
            SetGroupInvitationSlots(slots);
        }
        if (progress.Configuration is { } configuration)
        {
            ApplyGroupConfiguration(configuration);
        }
        if (progress.State is { } state)
        {
            // State.Players is the immutable match roster, not a live
            // connection count. Preserve the coordinator's authenticated
            // count so a disconnected peer cannot remain as a ready ghost.
            ApplyState(
                state with
                {
                    CanStart = CanStartWithAuthenticatedGroupRoster(
                        state.CanStart,
                        IsHost,
                        _groupRosterReady),
                },
                preserveLiveGroupRoster: IsHost);
        }
        if (progress.DroneProfile is { } droneProfile)
        {
            ApplyReceivedDroneProfile(droneProfile);
        }
        if (progress.RemoteTelemetry is { } remoteTelemetry)
        {
            ObserveGroupDirectionTelemetry(remoteTelemetry);
        }
        if (progress.Latency is { } latency)
        {
            ApplyGroupLatencyUpdate(latency);
        }

        _hadConnectedPeerForSession |= _groupRosterReady || progress.Diagnostics?.Connected == true;
        if (_groupRosterReady)
        {
            ClearInvitationExpiry();
        }
        EnforceReadyGroupInvariant();
        SetStatus(progress.Detail switch
        {
            "group-invitations-ready" => "InvitationReady",
            "connecting-group-host" => "ConnectingSecurePeer",
            "secure-group-host-connected" => "SecurePeerConnected",
            "group-configuration-accepted" or "group-roster-ready" => "FriendJoined",
            "group-start-scheduled" => "StartingMatch",
            "group-state-updated" => StateStatusKey(progress.State),
            _ => _statusKey,
        });
        OnPropertyChanged(nameof(PlayerCountText));
        OnPropertyChanged(nameof(IsWaitingForSecondPlayer));
        OnPropertyChanged(nameof(ShowWaitingParticipantSkeleton));
        OnPropertyChanged(nameof(SettingsEditable));
        OnPropertyChanged(nameof(IsJoinConnectionPending));
        OnPropertyChanged(nameof(MatchGuidanceText));
        OnPropertyChanged(nameof(ConnectionSummary));
        OnPropertyChanged(nameof(ConnectionDetails));
        RefreshActions();
        RefreshDiagnosticStatus();
    }

    internal static int NormalizeGroupConnectedPlayers(int connectedPlayers, int maximumPlayers) =>
        Math.Clamp(connectedPlayers, 1, Math.Clamp(maximumPlayers, 2, 8));

    internal static bool CanStartWithAuthenticatedGroupRoster(
        bool authoritativeCanStart,
        bool isHost,
        bool rosterComplete) =>
        authoritativeCanStart && (!isHost || rosterComplete);

    internal void ApplyGroupLatencyUpdate(GroupLatencyUpdateMessage update)
    {
        foreach (var sample in update.Participants)
        {
            var participant = Participants.FirstOrDefault(value => string.Equals(
                value.ParticipantId,
                sample.ParticipantId,
                StringComparison.Ordinal));
            if (participant is null)
            {
                continue;
            }

            ParticipantLatencyPresentation presentation;
            if (sample.RoundTripToHostMilliseconds is { } roundTrip)
            {
                if (!_participantLatencyTracker.TryObserve(
                        sample.ParticipantId,
                        roundTrip,
                        out presentation))
                {
                    continue;
                }
            }
            else
            {
                presentation = _participantLatencyTracker.Reset(sample.ParticipantId);
            }
            participant.ApplyLatency(presentation);
        }
    }

    internal void ApplyGroupConfiguration(GroupMatchConfigurationMessage configuration)
    {
        _currentLocalParticipantId = configuration.RecipientParticipantId;
        _maximumPlayers = configuration.Participants.Count;
        _connectedParticipantCount = configuration.Participants.Count;
        _groupRosterReady = true;
        _captureDistance = configuration.CaptureRadiusMeters;
        _cooldownSeconds = TimeSpan.FromMilliseconds(
            configuration.RecaptureProtectionMilliseconds).TotalSeconds;
        _durationMinutes = configuration.MatchDurationSeconds is { } seconds
            ? Math.Clamp((int)Math.Round(seconds / 60d, MidpointRounding.AwayFromZero), 1, 60)
            : 5;
        _rematchAutoReturnSeconds = configuration.RematchAutoReturnSeconds;
        _selectedHunterId = configuration.InitialHunterId;
        _selectedGameMode = configuration.GameMode;
        _infectionRotationCount = Math.Clamp(configuration.InfectionRotationCount, 1, 3);
        _easyHunterEnabled = configuration.EasyHunterEnabled;
        _easyHunterMaximumRadius = configuration.EasyHunterMaximumRadiusMeters;
        _easyHunterRampSeconds = Math.Clamp(configuration.EasyHunterRampMilliseconds / 1_000, 1, 3_600);
        _scoreGapEasyHunterEnabled = configuration.ScoreGapEasyHunterEnabled;
        _scoreGapEasyHunterMaximumRadius = configuration.ScoreGapEasyHunterMaximumRadiusMeters;
        _scoreGapEasyHunterFullAssistSeconds = Math.Clamp(
            configuration.ScoreGapEasyHunterFullAssistGapMilliseconds / 1_000,
            1,
            3_600);
        var radii = (configuration.PlayerCaptureRadii ?? [])
            .ToDictionary(value => value.ParticipantId, value => (double)value.CaptureRadiusMeters, StringComparer.Ordinal);

        Participants.Clear();
        _participantAvatars.Clear();
        foreach (var participant in configuration.Participants)
        {
            var isLocal = string.Equals(
                participant.ParticipantId,
                configuration.RecipientParticipantId,
                StringComparison.Ordinal);
            var row = new ParticipantViewModel(
                SelectPresentedDisplayName(
                    participant.ParticipantId,
                    configuration.RecipientParticipantId,
                    participant.DisplayName,
                    _localDisplayName),
                isLocal,
                string.Equals(participant.ParticipantId, configuration.HostParticipantId, StringComparison.Ordinal),
                isReady: false,
                participant.ParticipantId,
                SelectPresentedAvatar(
                    participant.ParticipantId,
                    configuration.RecipientParticipantId,
                participant.AvatarBase64,
                _localAvatarBase64),
                captureRadiusMeters: radii.GetValueOrDefault(participant.ParticipantId, _captureDistance));
            ApplyStoredDroneProfile(row);
            Participants.Add(row);
            _participantAvatars[participant.ParticipantId] = SelectPresentedAvatar(
                participant.ParticipantId,
                configuration.RecipientParticipantId,
                participant.AvatarBase64,
                _localAvatarBase64);
        }
        ApplyTrackedParticipantLatencies();
        RefreshChaserOptions();
        NotifyGroupSettingPropertiesChanged();
    }

    private void NotifyGroupSettingPropertiesChanged()
    {
        OnPropertyChanged(nameof(MaximumPlayers));
        OnPropertyChanged(nameof(SelectedGameMode));
        OnPropertyChanged(nameof(InfectionRotationCount));
        OnPropertyChanged(nameof(IsInfectionMode));
        OnPropertyChanged(nameof(ChaserSettingLabel));
        OnPropertyChanged(nameof(DurationSettingLabel));
        OnPropertyChanged(nameof(AutoReturnDescription));
        OnPropertyChanged(nameof(EasyHunterEnabled));
        OnPropertyChanged(nameof(EasyHunterMaximumRadius));
        OnPropertyChanged(nameof(EasyHunterRampSeconds));
        OnPropertyChanged(nameof(ScoreGapEasyHunterEnabled));
        OnPropertyChanged(nameof(ScoreGapEasyHunterMaximumRadius));
        OnPropertyChanged(nameof(ScoreGapEasyHunterFullAssistSeconds));
        OnPropertyChanged(nameof(CaptureDistance));
        OnPropertyChanged(nameof(CooldownSeconds));
        OnPropertyChanged(nameof(DurationMinutes));
        OnPropertyChanged(nameof(RematchAutoReturnSeconds));
        OnPropertyChanged(nameof(SelectedChaserIndex));
    }

    private async Task ObserveGroupSessionAsync(
        int generation,
        Task<PrivateMatchGroupReport> task)
    {
        PrivateMatchGroupReport report;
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
                await ReleaseCompletedGroupSessionResourcesAsync(
                    generation,
                    task,
                    preserveCompletedPresentation: false);
                RefreshSessionCommandStates();
            }
            return;
        }

        if (generation != _sessionGeneration)
        {
            return;
        }
        var sessionWasConnected = _hadConnectedPeerForSession;
        ClearConnectionDiagnostics();
        InvalidateCompletedHostInvitation();
        CompleteActiveDiagnosticTrace();
        await ReleaseCompletedGroupSessionResourcesAsync(
            generation,
            task,
            preserveCompletedPresentation: string.Equals(
                report.Outcome,
                "completed",
                StringComparison.Ordinal));
        RefreshSessionCommandStates();
        SetFailure(report.Outcome switch
        {
            "completed" => "MatchReportPassed",
            "cancelled" => "MatchStopped",
            _ when sessionWasConnected => "ConnectionLost",
            _ => "MatchReportFailed",
        }, report.FailureCode);
    }

    private async Task ReleaseCompletedGroupSessionResourcesAsync(
        int generation,
        Task<PrivateMatchGroupReport> completedTask,
        bool preserveCompletedPresentation)
    {
        if (generation != _sessionGeneration || !ReferenceEquals(_groupSessionTask, completedTask))
        {
            return;
        }
        await DisposeGroupHostAsync();
        ClearLocalReadyIntent();
        _sessionControl = null;
        _sessionCancellation?.Dispose();
        _sessionCancellation = null;
        _groupSessionTask = null;
        ClearGroupSessionPresentation();
        OnPropertyChanged(nameof(IsJoinConnectionPending));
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
            if (_activeSessionIsHost && _enableNetwork)
            {
                PrepareConfiguredGroupParticipants();
            }
            else
            {
                ProjectDisconnectedGroupRoster();
            }
        }
        RefreshActions();
    }

    private async Task DisposeGroupHostAsync()
    {
        if (_groupHostSession is null)
        {
            return;
        }
        try
        {
            await _groupHostSession.DisposeAsync();
        }
        catch (Exception exception) when (exception is InvalidOperationException or ObjectDisposedException)
        {
        }
        _groupHostSession = null;
        OnPropertyChanged(nameof(CanEditMaximumPlayers));
    }

    private void DisposeGroupSessionPresentation()
    {
        Participants.CollectionChanged -= ParticipantsCollectionChanged;
        foreach (var participant in _observedParticipants)
        {
            participant.PropertyChanged -= ParticipantPropertyChanged;
        }
        _observedParticipants.Clear();
    }
}
