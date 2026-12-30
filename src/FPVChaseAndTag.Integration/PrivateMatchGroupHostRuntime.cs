using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Telemetry;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.Integration;

/// <summary>
/// Deterministic host-authoritative rules bridge for a fixed two-to-eight
/// participant roster. Each remote participant owns an independent clock map,
/// replay guard and telemetry ingress; no monotonic timestamp is compared
/// directly across PCs.
/// </summary>
public sealed class PrivateMatchGroupHostRuntime
{
    public const long MaximumClockMappingAgeMicroseconds =
        PrivateMatchHostRuntime.MaximumClockMappingAgeMicroseconds;
    public const long MaximumFairRoundTripMicroseconds =
        PrivateMatchHostRuntime.MaximumFairRoundTripMicroseconds;
    public const long MaximumFairOffsetUncertaintyMicroseconds =
        PrivateMatchHostRuntime.MaximumFairOffsetUncertaintyMicroseconds;
    public const int MaximumFramesPerAdvance = SynchronizedTelemetryBuffer.CapacityPerParticipant * 8;

    private PrivateMatchGroupOptions _options;
    private readonly NetworkTimelineClock _clock = new();
    private readonly ChaseAndTagEngine _engine;
    private readonly SynchronizedTelemetryBuffer _buffer;
    private readonly Dictionary<string, ParticipantRuntime> _participants;
    private readonly IInitialHunterSelector _initialHunterSelector;
    private readonly IInfectionHunterOrderSelector _infectionHunterOrderSelector;
    private readonly PrivateMatchDiagnosticTrace? _diagnostics;
    private InfectionSeriesRuntime? _infectionSeries;
    private long _lastHostNowMicroseconds;
    private bool _startRequested;
    private long? _scheduledStartHostTimestampMicroseconds;
    private bool _unavailableSubmitted;
    private ulong _localSequence;
    private bool _hasLocalSourceSequence;
    private uint _lastLocalSourceSequence;
    private uint _lastLocalSessionEpoch;
    private IReadOnlyList<PlayerPositionUpdate>? _lastFrame;
    private bool _hasValidCommonFrame;
    private long _lastValidCommonFrameHostTimestampMicroseconds = -1;
    private bool _clockFairnessReady;

    public PrivateMatchGroupHostRuntime(
        PrivateMatchGroupOptions options,
        IReadOnlyDictionary<string, ClockSyncEstimator> remoteClockMappings,
        IInitialHunterSelector? initialHunterSelector = null,
        PrivateMatchDiagnosticTrace? diagnostics = null,
        IInfectionHunterOrderSelector? infectionHunterOrderSelector = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(remoteClockMappings);
        options.Validate();
        var remoteIds = options.RemoteParticipantIds;
        if (remoteClockMappings.Count != remoteIds.Count ||
            remoteIds.Any(id => !remoteClockMappings.ContainsKey(id)) ||
            remoteClockMappings.Keys.Any(id => !remoteIds.Contains(id, StringComparer.Ordinal)) ||
            remoteClockMappings.Values.Any(clock => clock is null))
        {
            throw new ArgumentException(
                "Every remote participant must have exactly one clock mapping.",
                nameof(remoteClockMappings));
        }

        _options = options;
        _initialHunterSelector = initialHunterSelector ?? new CryptographicInitialHunterSelector();
        _infectionHunterOrderSelector = infectionHunterOrderSelector ??
            new CryptographicInfectionHunterOrderSelector();
        _diagnostics = diagnostics;
        _participants = options.Participants.ToDictionary(
            participant => participant.ParticipantId,
            participant => string.Equals(
                participant.ParticipantId,
                options.HostParticipantId,
                StringComparison.Ordinal)
                ? new ParticipantRuntime(participant.ParticipantId, isHost: true)
                : new ParticipantRuntime(
                    participant.ParticipantId,
                    remoteClockMappings[participant.ParticipantId],
                    options.SessionId),
            StringComparer.Ordinal);
        _buffer = new SynchronizedTelemetryBuffer(
            options.Participants.Select(participant => new PlayerId(participant.ParticipantId)));
        _engine = new ChaseAndTagEngine(
            options.MatchId,
            new PlayerId(options.HostParticipantId),
            options.Rules,
            _clock,
            diagnostics,
            synchronizeRoleTransitions: false);
        foreach (var participant in options.Participants)
        {
            _engine.AddPlayer(new PlayerId(participant.ParticipantId), participant.DisplayName);
        }
    }

    public MatchSnapshot Snapshot => _engine.GetSnapshot();

    public IReadOnlyList<GameEvent> Events => _engine.Events;

    internal GameEvent? LastEvent => Events is { Count: > 0 } events ? events[^1] : null;

    public PrivateMatchGroupOptions Configuration => _options;

    public bool AllParticipantsConnected => _participants.Values.All(participant => participant.Connected);

    public bool ClocksSynchronized => _participants.Values
        .Where(participant => !participant.IsHost)
        .All(participant => participant.Clock!.SampleCount >= 4);

    public bool ClockFairnessReady => _clockFairnessReady;

    public bool ReadyToStart => Snapshot.Phase == MatchPhase.Ready &&
        AllParticipantsConnected && ClocksSynchronized && ClockFairnessReady &&
        _hasValidCommonFrame &&
        _participants.Values.All(participant => participant.ReportedReady && participant.TelemetryReady);

    public bool AutomaticSeriesStartRequested => _infectionSeries?.AutomaticStartRequested == true;

    public bool IsInfectionSeriesIntermission => _infectionSeries?.IsBetweenRounds == true;

    public bool IsSeriesTerminal => _infectionSeries?.IsTerminal != false;

    public InfectionSeriesSnapshot? CurrentInfectionSeries => _infectionSeries?.GetSnapshot(
        _infectionSeries.IsBetweenRounds
            ? Math.Max(_clock.GetTimestamp(), _lastHostNowMicroseconds)
            : _clock.GetTimestamp());

    public bool UpdateConfiguration(
        ChaseAndTagRules rules,
        string initialHunterId,
        int? rematchAutoReturnSeconds = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var normalizedRules = rules with { MaximumPlayers = _options.Participants.Count };
        normalizedRules.Validate();
        normalizedRules.ValidateParticipantOverrides(
            _options.Participants.Select(participant => new PlayerId(participant.ParticipantId)));
        if (!string.Equals(initialHunterId, PrivateMatchOptions.RandomHunterId, StringComparison.Ordinal) &&
            !_participants.ContainsKey(initialHunterId))
        {
            throw new ArgumentException("The initial hunter is not in the configured room.", nameof(initialHunterId));
        }
        var normalizedAutoReturnSeconds = rematchAutoReturnSeconds ?? _options.RematchAutoReturnSeconds;
        if (normalizedAutoReturnSeconds is < 5 or > 30)
        {
            throw new ArgumentOutOfRangeException(nameof(rematchAutoReturnSeconds));
        }
        if (_infectionSeries is { IsTerminal: false } ||
            Snapshot.Phase is MatchPhase.Countdown or MatchPhase.Running or MatchPhase.Paused or MatchPhase.Finished)
        {
            return false;
        }

        var changed = _engine.UpdateRules(normalizedRules);
        changed |= !string.Equals(_options.InitialHunterId, initialHunterId, StringComparison.Ordinal);
        changed |= _options.RematchAutoReturnSeconds != normalizedAutoReturnSeconds;
        if (!changed)
        {
            return false;
        }

        _options = _options with
        {
            Rules = normalizedRules,
            InitialHunterId = initialHunterId,
            RematchAutoReturnSeconds = normalizedAutoReturnSeconds,
        };
        ResetRoundPreparation();
        UpdateReadyState();
        return true;
    }

    public void SetParticipantConnected(string participantId, bool connected)
    {
        var participant = GetParticipant(participantId);
        if (participant.IsHost)
        {
            if (!connected)
            {
                throw new InvalidOperationException("The host lifecycle is owned by the group session.");
            }
            return;
        }
        if (participant.Connected == connected)
        {
            return;
        }

        participant.Connected = connected;
        if (!connected)
        {
            var active = _engine.Phase is MatchPhase.Countdown or MatchPhase.Running or MatchPhase.Paused;
            participant.ResetAvailability();
            InvalidateCommonTelemetry();
            CancelPendingStart();
            if (_infectionSeries is { IsTerminal: false })
            {
                if (_engine.Phase != MatchPhase.Finished)
                {
                    _engine.Finish();
                }
                _infectionSeries.Abort();
                return;
            }
            if (active)
            {
                _engine.ParticipantAbandoned(new PlayerId(participantId));
            }
        }
        UpdateReadyState();
    }

    public void ReportHostReady(bool isReady)
    {
        var host = _participants[_options.HostParticipantId];
        host.ReportedReady = IsInfectionSeriesIntermission || isReady;
        if (!isReady && !IsInfectionSeriesIntermission)
        {
            CancelPendingStart();
        }
        UpdateReadyState();
    }

    public void ReportParticipantReady(ReadyUpdateMessage message, long? hostNowMicroseconds = null)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!string.Equals(message.SessionId, _options.SessionId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The ready update session is invalid.");
        }
        var participant = GetRemoteParticipant(message.ParticipantId);
        if (!participant.Connected)
        {
            throw new InvalidOperationException("The ready participant is not connected.");
        }

        participant.ReportedReady = IsInfectionSeriesIntermission || message.IsReady;
        participant.TelemetryAdvertised = message.TelemetryValid;
        participant.AdvertisedMapId = message.TelemetryValid ? message.MapId : null;
        participant.AdvertisedSessionEpoch = message.TelemetryValid ? message.SessionEpoch : 0;
        var advertisementMatches = message.TelemetryValid &&
            !string.IsNullOrWhiteSpace(message.MapId) && message.SessionEpoch > 0 &&
            participant.TelemetryReady &&
            string.Equals(message.MapId, participant.TelemetryMapId, StringComparison.Ordinal) &&
            message.SessionEpoch == participant.TelemetrySessionEpoch;
        if (!advertisementMatches)
        {
            InvalidateTelemetry(participant);
        }
        if ((!message.IsReady && !IsInfectionSeriesIntermission) || !participant.TelemetryReady)
        {
            CancelPendingStart();
        }
        if (!participant.TelemetryReady && hostNowMicroseconds is { } now)
        {
            SubmitUnavailableFrame(now);
        }
        UpdateReadyState();
    }

    public bool SubmitLocalTelemetry(TelemetrySample sample, long hostNowMicroseconds, out string error)
    {
        ArgumentNullException.ThrowIfNull(sample);
        if (sample.IsSimulation)
        {
            error = "real Uncrashed telemetry is required";
            return false;
        }

        var host = _participants[_options.HostParticipantId];
        var update = sample.ToRulesPosition(new PlayerId(_options.HostParticipantId));
        var sourceGap = _hasLocalSourceSequence &&
            (sample.SessionEpoch != _lastLocalSessionEpoch ||
             sample.Sequence <= _lastLocalSourceSequence ||
             _lastLocalSourceSequence != uint.MaxValue && sample.Sequence > _lastLocalSourceSequence + 1);
        if (sourceGap && update.Boundary == PositionBoundary.None)
        {
            update = update with { Boundary = PositionBoundary.Gap };
        }
        _hasLocalSourceSequence = true;
        _lastLocalSourceSequence = sample.Sequence;
        _lastLocalSessionEpoch = sample.SessionEpoch;
        var sequence = ++_localSequence;
        var accepted = _buffer.TryAdd(
            new TimestampedPlayerPosition(update, sequence, hostNowMicroseconds),
            out error);
        _diagnostics?.RecordNormalizedTelemetry(
            PrivateMatchDiagnosticDirection.Local,
            hostNowMicroseconds,
            sequence,
            update.PositionMeters,
            update.IsValid,
            update.Boundary,
            accepted,
            sample.SpawnGeneration);
        if (!accepted)
        {
            InvalidateTelemetry(host);
            return false;
        }

        ObserveAcceptedTelemetry(host, update);
        return true;
    }

    public bool SubmitRemoteTelemetry(
        TelemetryMessage message,
        long hostNowMicroseconds,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(message);
        var participant = GetRemoteParticipant(message.ParticipantId);
        if (!participant.Connected)
        {
            error = "telemetry participant is not connected";
            return false;
        }
        if (participant.Clock!.SampleCount < 4)
        {
            error = "clock synchronization is incomplete";
            return false;
        }
        if (!IsClockFair(participant, hostNowMicroseconds))
        {
            InvalidateTelemetry(participant);
            error = "clock synchronization is outside the fairness envelope";
            return false;
        }
        if (!participant.Ingress!.TryAccept(message, hostNowMicroseconds, out var accepted, out error))
        {
            return false;
        }
        if (!participant.TelemetryAdvertised ||
            !string.Equals(accepted.Update.MapId, participant.AdvertisedMapId, StringComparison.Ordinal) ||
            accepted.Update.SessionEpoch != participant.AdvertisedSessionEpoch)
        {
            _diagnostics?.RecordNormalizedTelemetry(
                PrivateMatchDiagnosticDirection.Received,
                accepted.HostTimestampMicroseconds,
                accepted.Sequence,
                accepted.Update.PositionMeters,
                accepted.Update.IsValid,
                accepted.Update.Boundary,
                accepted: false,
                accepted.TrajectoryGeneration);
            InvalidateTelemetry(participant);
            error = "telemetry availability is closed";
            return false;
        }
        var acceptedByBuffer = _buffer.TryAdd(
                new TimestampedPlayerPosition(
                    accepted.Update,
                    accepted.Sequence,
                    accepted.HostTimestampMicroseconds),
                out error);
        _diagnostics?.RecordNormalizedTelemetry(
            PrivateMatchDiagnosticDirection.Received,
            accepted.HostTimestampMicroseconds,
            accepted.Sequence,
            accepted.Update.PositionMeters,
            accepted.Update.IsValid,
            accepted.Update.Boundary,
            acceptedByBuffer,
            accepted.TrajectoryGeneration);
        if (!acceptedByBuffer)
        {
            InvalidateTelemetry(participant);
            return false;
        }

        ObserveAcceptedTelemetry(participant, accepted.Update);
        return true;
    }

    public void RequestStart() => _startRequested = true;

    public bool ScheduleStart(long countdownStartHostMicroseconds)
    {
        if (countdownStartHostMicroseconds <= _clock.GetTimestamp() || !ReadyToStart)
        {
            return false;
        }
        _startRequested = false;
        _scheduledStartHostTimestampMicroseconds = countdownStartHostMicroseconds;
        return true;
    }

    public SynchronizedFrameStatus Advance(long hostNowMicroseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(hostNowMicroseconds);
        _lastHostNowMicroseconds = Math.Max(_lastHostNowMicroseconds, hostNowMicroseconds);
        ObserveInfectionSeries(hostNowMicroseconds);
        TryPrepareNextInfectionRound(hostNowMicroseconds);

        if (!RefreshClockFairness(hostNowMicroseconds))
        {
            foreach (var participant in _participants.Values.Where(participant => !participant.IsHost))
            {
                InvalidateTelemetry(participant);
            }
            SubmitUnavailableFrame(hostNowMicroseconds);
            _diagnostics?.RecordSynchronizedFrame(
                hostNowMicroseconds,
                null,
                SynchronizedFrameStatus.FairnessGateClosed,
                null);
            return SynchronizedFrameStatus.FairnessGateClosed;
        }

        var processed = 0;
        while (processed < MaximumFramesPerAdvance && _engine.Phase != MatchPhase.Finished)
        {
            var status = _buffer.TryBuildFrame(hostNowMicroseconds, out var frame);
            if (status != SynchronizedFrameStatus.Ready)
            {
                if (processed > 0)
                {
                    return SynchronizedFrameStatus.Ready;
                }
                if (status == SynchronizedFrameStatus.Stale)
                {
                    foreach (var participant in _participants.Values)
                    {
                        InvalidateTelemetry(participant);
                    }
                    SubmitUnavailableFrame(hostNowMicroseconds);
                }
                else
                {
                    TryBeginScheduledStart(hostNowMicroseconds, _hasValidCommonFrame);
                }
                _diagnostics?.RecordSynchronizedFrame(hostNowMicroseconds, null, status, null);
                return status;
            }

            frame = ApplyParticipantTimingUncertainty(frame, hostNowMicroseconds);
            _diagnostics?.RecordSynchronizedFrame(
                hostNowMicroseconds,
                frame.HostTimestampMicroseconds,
                status,
                frame.Positions);
            ProcessReadyFrame(hostNowMicroseconds, frame);
            ObserveInfectionSeries(hostNowMicroseconds);
            processed++;
        }
        return SynchronizedFrameStatus.Ready;
    }

    public AuthoritativeState CreateAuthoritativeState()
    {
        var snapshot = _engine.GetSnapshot();
        ObserveInfectionSeries(_lastHostNowMicroseconds);
        var stateTimestamp = _infectionSeries?.IsBetweenRounds == true
            ? Math.Max(_clock.GetTimestamp(), _lastHostNowMicroseconds)
            : _clock.GetTimestamp();
        var state = AuthoritativeState.FromSnapshot(
            snapshot,
            LastEvent,
            stateTimestamp,
            _infectionSeries?.GetSnapshot(stateTimestamp));
        _diagnostics?.RecordAuthoritativeState(
            PrivateMatchDiagnosticDirection.Local,
            Math.Max(0, state.HostTimelineTimestampMicroseconds),
            state);
        return state;
    }

    public void Finish()
    {
        CancelPendingStart();
        if (_engine.Phase != MatchPhase.Finished)
        {
            _engine.Finish();
        }
        ObserveInfectionSeries(_lastHostNowMicroseconds);
    }

    /// <summary>
    /// Starts a new lobby without replacing authenticated peers, clock maps,
    /// telemetry ingress replay guards, or participant profiles owned by the
    /// coordinator. Every participant must advertise fresh readiness and a
    /// fresh common telemetry frame before the next synchronized start.
    /// </summary>
    public bool ResetForRematch()
    {
        if (_engine.Phase != MatchPhase.Finished || IsInfectionSeriesIntermission)
        {
            return false;
        }

        _engine.ResetForRematch();
        _infectionSeries = null;
        ResetRoundPreparation();
        return true;
    }

    private void ProcessReadyFrame(long hostNowMicroseconds, SynchronizedTelemetryFrame frame)
    {
        var currentFrameUsable = IsValidCommonFrame(frame.Positions);
        TryBeginScheduledStart(hostNowMicroseconds, currentFrameUsable);
        if (frame.HostTimestampMicroseconds > _clock.GetTimestamp())
        {
            var wasPaused = _engine.Phase == MatchPhase.Paused;
            _clock.AdvanceTo(frame.HostTimestampMicroseconds);
            UpdateReadyState();
            _engine.SubmitFrame(frame.Positions);
            _lastFrame = frame.Positions;
            _hasValidCommonFrame = currentFrameUsable;
            _lastValidCommonFrameHostTimestampMicroseconds = currentFrameUsable
                ? frame.HostTimestampMicroseconds
                : -1;
            _unavailableSubmitted = false;
            if (wasPaused && _engine.Phase == MatchPhase.Paused &&
                _engine.GetSnapshot().PauseReason != PauseReason.RoleTransition &&
                _hasValidCommonFrame &&
                _participants.Values.All(participant => participant.TelemetryReady) &&
                ClockFairnessReady)
            {
                _engine.Resume();
            }
        }
        else if (!currentFrameUsable && _engine.Phase == MatchPhase.Paused)
        {
            _engine.ObservePausedDiscontinuity(frame.Positions);
            InvalidateCommonTelemetry();
        }

        if (_scheduledStartHostTimestampMicroseconds is not null && !ReadyToStart)
        {
            _scheduledStartHostTimestampMicroseconds = null;
        }
        if (_startRequested && _engine.Phase == MatchPhase.Ready && _hasValidCommonFrame)
        {
            StartCurrentRound();
            _startRequested = false;
            _scheduledStartHostTimestampMicroseconds = null;
        }
    }

    private SynchronizedTelemetryFrame ApplyParticipantTimingUncertainty(
        SynchronizedTelemetryFrame frame,
        long hostNowMicroseconds)
    {
        return frame with
        {
            Positions = frame.Positions
                .Select(position =>
                {
                    var participant = _participants[position.PlayerId.Value];
                    var clockUncertainty = participant.IsHost
                        ? 0
                        : participant.Clock!.OffsetUncertaintyAtHostTime(hostNowMicroseconds);
                    return position with
                    {
                        TimingUncertaintyMicroseconds = Math.Max(
                            position.TimingUncertaintyMicroseconds,
                            clockUncertainty),
                    };
                })
                .ToArray(),
        };
    }

    private void ObserveAcceptedTelemetry(ParticipantRuntime participant, PlayerPositionUpdate update)
    {
        var metadataChanged = participant.TelemetryReady &&
            (!string.Equals(update.MapId, participant.TelemetryMapId, StringComparison.Ordinal) ||
             update.SessionEpoch != participant.TelemetrySessionEpoch);
        participant.TelemetryReady = IsUsable(update);
        if (!participant.TelemetryReady || metadataChanged)
        {
            InvalidateCommonTelemetry();
            CancelPendingStart();
        }
        if (participant.TelemetryReady)
        {
            participant.TelemetryMapId = update.MapId;
            participant.TelemetrySessionEpoch = update.SessionEpoch;
        }
    }

    private void UpdateReadyState()
    {
        if (_engine.Phase is not (MatchPhase.Lobby or MatchPhase.Ready))
        {
            return;
        }
        var snapshot = _engine.GetSnapshot();
        foreach (var player in snapshot.Players)
        {
            var participant = _participants[player.PlayerId.Value];
            var intendedReady = participant.Connected && participant.ReportedReady;
            if (player.IsReady != intendedReady)
            {
                _engine.SetReady(player.PlayerId, intendedReady);
            }
        }
    }

    private bool RefreshClockFairness(long hostNowMicroseconds)
    {
        _clockFairnessReady = ClocksSynchronized && _participants.Values
            .Where(participant => !participant.IsHost)
            .All(participant => IsClockFair(participant, hostNowMicroseconds));
        return _clockFairnessReady;
    }

    private static bool IsClockFair(ParticipantRuntime participant, long hostNowMicroseconds) =>
        participant.Clock!.SampleCount >= 4 &&
        participant.Clock.LatestRoundTripMicroseconds < MaximumFairRoundTripMicroseconds &&
        participant.Clock.OffsetUncertaintyAtHostTime(hostNowMicroseconds) <=
            MaximumFairOffsetUncertaintyMicroseconds &&
        participant.Clock.IsFreshAtHostTime(hostNowMicroseconds, MaximumClockMappingAgeMicroseconds);

    private void TryBeginScheduledStart(long hostNowMicroseconds, bool currentFrameUsable)
    {
        if (_scheduledStartHostTimestampMicroseconds is not { } scheduled || hostNowMicroseconds < scheduled)
        {
            return;
        }
        if (!ReadyToStart || !currentFrameUsable || !_hasValidCommonFrame ||
            _engine.Phase != MatchPhase.Ready)
        {
            CancelPendingStart();
            return;
        }
        if (_clock.GetTimestamp() >= scheduled)
        {
            CancelPendingStart();
            throw new InvalidOperationException("The scheduled start timeline was reached out of order.");
        }
        _clock.AdvanceTo(scheduled);
        StartCurrentRound();
        _scheduledStartHostTimestampMicroseconds = null;
        _startRequested = false;
    }

    private void SubmitUnavailableFrame(long hostNowMicroseconds)
    {
        if (_unavailableSubmitted || _lastFrame is null ||
            _engine.Phase is not (MatchPhase.Countdown or MatchPhase.Running))
        {
            return;
        }
        var current = _clock.GetTimestamp();
        var pauseAt = hostNowMicroseconds > current
            ? hostNowMicroseconds
            : current == long.MaxValue ? current : current + 1;
        if (pauseAt == current)
        {
            _engine.Pause();
        }
        else
        {
            _clock.AdvanceTo(pauseAt);
            _engine.SubmitFrame(_lastFrame.Select(update => update with { IsValid = false }));
        }
        _unavailableSubmitted = true;
    }

    private string ResolveInitialHunterId()
    {
        if (_options.Rules.GameMode == ChaseAndTagGameMode.Infection)
        {
            _infectionSeries ??= new InfectionSeriesRuntime(
                _options.Rules,
                _options.Participants.Select(participant => participant.ParticipantId).ToArray(),
                _options.InitialHunterId,
                _options.RematchAutoReturnSeconds,
                _infectionHunterOrderSelector);
            return _infectionSeries.CurrentInitialHunter.Value;
        }

        if (!string.Equals(_options.InitialHunterId, PrivateMatchOptions.RandomHunterId, StringComparison.Ordinal))
        {
            return _options.InitialHunterId;
        }
        var ids = _options.Participants.Select(participant => participant.ParticipantId).ToArray();
        var selected = _initialHunterSelector.SelectInitialHunter(ids);
        if (!ids.Contains(selected, StringComparer.Ordinal))
        {
            throw new InvalidOperationException("The random hunter selector returned an invalid participant.");
        }
        return selected;
    }

    private ParticipantRuntime GetParticipant(string participantId)
    {
        if (!_participants.TryGetValue(participantId, out var participant))
        {
            throw new InvalidOperationException("The participant identity is invalid.");
        }
        return participant;
    }

    private ParticipantRuntime GetRemoteParticipant(string participantId)
    {
        var participant = GetParticipant(participantId);
        if (participant.IsHost)
        {
            throw new InvalidOperationException("The remote participant identity is invalid.");
        }
        return participant;
    }

    private void InvalidateTelemetry(ParticipantRuntime participant)
    {
        participant.TelemetryReady = false;
        InvalidateCommonTelemetry();
        CancelPendingStart();
    }

    private void InvalidateCommonTelemetry()
    {
        _hasValidCommonFrame = false;
        _lastValidCommonFrameHostTimestampMicroseconds = -1;
    }

    private void CancelPendingStart()
    {
        _startRequested = false;
        _scheduledStartHostTimestampMicroseconds = null;
    }

    private void ResetRoundPreparation()
    {
        _buffer.ResetForRematch();
        foreach (var participant in _participants.Values)
        {
            participant.ResetAvailability();
        }
        _startRequested = false;
        _scheduledStartHostTimestampMicroseconds = null;
        _unavailableSubmitted = false;
        _lastFrame = null;
        _hasValidCommonFrame = false;
        _lastValidCommonFrameHostTimestampMicroseconds = -1;
        _clockFairnessReady = false;
    }

    private void StartCurrentRound()
    {
        var initialHunter = new PlayerId(ResolveInitialHunterId());
        if (_infectionSeries?.AutomaticStartRequested == true)
        {
            initialHunter = _infectionSeries.BeginNextRound();
        }
        _engine.Start(initialHunter);
    }

    private void ObserveInfectionSeries(long hostNowMicroseconds)
    {
        if (_infectionSeries is null || hostNowMicroseconds < 0)
        {
            return;
        }
        _infectionSeries.Observe(_engine.GetSnapshot(), hostNowMicroseconds);
    }

    private void TryPrepareNextInfectionRound(long hostNowMicroseconds)
    {
        if (_infectionSeries?.ShouldPrepareNextRound(hostNowMicroseconds) != true)
        {
            return;
        }

        _infectionSeries.MarkPreparingNextRound();
        _engine.ResetForRematch();
        _buffer.ResetForRematch();
        foreach (var participant in _participants.Values)
        {
            participant.ResetTelemetryAvailability();
        }
        _startRequested = false;
        _scheduledStartHostTimestampMicroseconds = null;
        _unavailableSubmitted = false;
        _lastFrame = null;
        _hasValidCommonFrame = false;
        _lastValidCommonFrameHostTimestampMicroseconds = -1;
        _clockFairnessReady = false;
        UpdateReadyState();
    }

    private static bool IsUsable(PlayerPositionUpdate update) =>
        update.IsValid && update.HasFinitePosition && update.Boundary == PositionBoundary.None &&
        !string.IsNullOrWhiteSpace(update.MapId);

    private static bool IsValidCommonFrame(IReadOnlyList<PlayerPositionUpdate> frame) =>
        frame.All(IsUsable) &&
        frame.Select(update => update.MapId).Distinct(StringComparer.Ordinal).Count() == 1;

    private sealed class ParticipantRuntime
    {
        public ParticipantRuntime(string participantId, bool isHost)
        {
            ParticipantId = participantId;
            IsHost = isHost;
            Connected = isHost;
        }

        public ParticipantRuntime(
            string participantId,
            ClockSyncEstimator clock,
            string sessionId) : this(participantId, isHost: false)
        {
            Clock = clock;
            Ingress = new TelemetryIngress(sessionId, participantId, clock);
        }

        public string ParticipantId { get; }

        public bool IsHost { get; }

        public ClockSyncEstimator? Clock { get; }

        public TelemetryIngress? Ingress { get; }

        public bool Connected { get; set; }

        public bool ReportedReady { get; set; }

        public bool TelemetryReady { get; set; }

        public string? TelemetryMapId { get; set; }

        public uint TelemetrySessionEpoch { get; set; }

        public bool TelemetryAdvertised { get; set; }

        public string? AdvertisedMapId { get; set; }

        public uint AdvertisedSessionEpoch { get; set; }

        public void ResetAvailability()
        {
            ReportedReady = false;
            TelemetryReady = false;
            TelemetryMapId = null;
            TelemetrySessionEpoch = 0;
            TelemetryAdvertised = false;
            AdvertisedMapId = null;
            AdvertisedSessionEpoch = 0;
        }

        public void ResetTelemetryAvailability()
        {
            TelemetryReady = false;
            TelemetryMapId = null;
            TelemetrySessionEpoch = 0;
            TelemetryAdvertised = false;
            AdvertisedMapId = null;
            AdvertisedSessionEpoch = 0;
        }
    }
}
