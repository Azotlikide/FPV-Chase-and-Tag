using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Telemetry;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.Integration;

/// <summary>
/// Host-authoritative bridge between two real local telemetry feeds and the
/// deterministic rules engine. Transport I/O is intentionally kept outside so
/// the exact same runtime can be tested without claiming an in-game result.
/// </summary>
public sealed class PrivateMatchHostRuntime
{
    public const long MaximumClockMappingAgeMicroseconds = 30_000_000;
    public const long MaximumFairRoundTripMicroseconds = 250_000;
    public const long MaximumFairOffsetUncertaintyMicroseconds = 100_000;
    public const int MaximumFramesPerAdvance = SynchronizedTelemetryBuffer.CapacityPerParticipant * 2;
    private PrivateMatchOptions _options;
    private readonly NetworkTimelineClock _clock = new();
    private readonly ChaseAndTagEngine _engine;
    private readonly SynchronizedTelemetryBuffer _buffer;
    private readonly ClockSyncEstimator _clientClockSync;
    private readonly TelemetryIngress _clientIngress;
    private readonly PrivateMatchDiagnosticTrace? _diagnostics;
    private readonly IInitialHunterSelector _initialHunterSelector;
    private readonly IInfectionHunterOrderSelector _infectionHunterOrderSelector;
    private InfectionSeriesRuntime? _infectionSeries;
    private long _lastHostNowMicroseconds;
    private bool _hostReportedReady;
    private bool _hostTelemetryReady;
    private bool _clientReportedReady;
    private bool _clientTelemetryReady;
    private string? _hostTelemetryMapId;
    private uint _hostTelemetrySessionEpoch;
    private string? _clientTelemetryMapId;
    private uint _clientTelemetrySessionEpoch;
    private bool _clientTelemetryAdvertised;
    private string? _clientAdvertisedMapId;
    private uint _clientAdvertisedSessionEpoch;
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

    public PrivateMatchHostRuntime(
        PrivateMatchOptions options,
        ClockSyncEstimator clientClockSync,
        PrivateMatchDiagnosticTrace? diagnostics = null,
        IInitialHunterSelector? initialHunterSelector = null,
        IInfectionHunterOrderSelector? infectionHunterOrderSelector = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(clientClockSync);
        options.Validate();
        _options = options;
        _clientClockSync = clientClockSync;
        _diagnostics = diagnostics;
        _initialHunterSelector = initialHunterSelector ?? new CryptographicInitialHunterSelector();
        _infectionHunterOrderSelector = infectionHunterOrderSelector ??
            new CryptographicInfectionHunterOrderSelector();
        _clientIngress = new TelemetryIngress(options.SessionId, PrivateMatchOptions.ClientParticipantId, clientClockSync);
        _buffer = new SynchronizedTelemetryBuffer([
            new PlayerId(PrivateMatchOptions.HostParticipantId),
            new PlayerId(PrivateMatchOptions.ClientParticipantId),
        ]);
        _engine = new ChaseAndTagEngine(
            options.MatchId,
            new PlayerId(PrivateMatchOptions.HostParticipantId),
            options.Rules with { MaximumPlayers = 2 },
            _clock,
            diagnostics,
            // A confirmed capture mutates the authoritative state in the same
            // telemetry interval. The normal reliable StateUpdate ACK remains
            // responsible for delivery/recovery; it must never delay the role
            // change or freeze scoring for an artificial reveal window.
            synchronizeRoleTransitions: false);
        _engine.AddPlayer(new PlayerId(PrivateMatchOptions.HostParticipantId), options.HostDisplayName);
        _engine.AddPlayer(new PlayerId(PrivateMatchOptions.ClientParticipantId), options.ClientDisplayName);
    }

    public MatchSnapshot Snapshot => _engine.GetSnapshot();

    public IReadOnlyList<GameEvent> Events => _engine.Events;

    public int CaptureCount => _engine.CaptureEventCount;

    public int PauseCount => _engine.PauseEventCount;

    public int SpatialJumpCount => _engine.SpatialJumpInterruptionCount;

    public bool ClockSynchronized => _clientClockSync.SampleCount >= 4;

    public bool ClockFairnessReady => _clockFairnessReady;

    public bool IsRoleTransitionPending =>
        Snapshot.Phase == MatchPhase.Paused && Snapshot.PauseReason == PauseReason.RoleTransition;

    public bool RoleTransitionFairnessReady => IsRoleTransitionPending &&
        _hostTelemetryReady && _clientTelemetryReady && _hasValidCommonFrame && ClockFairnessReady;

    public bool ReadyToStart => Snapshot.Phase == MatchPhase.Ready && _hostReportedReady && _hostTelemetryReady &&
        _clientReportedReady && _clientTelemetryReady && ClockSynchronized &&
        ClockFairnessReady && _hasValidCommonFrame;

    public bool AutomaticSeriesStartRequested => _infectionSeries?.AutomaticStartRequested == true;

    public bool IsInfectionSeriesIntermission => _infectionSeries?.IsBetweenRounds == true;

    public bool IsSeriesTerminal => _infectionSeries?.IsTerminal != false;

    public InfectionSeriesSnapshot? CurrentInfectionSeries => _infectionSeries?.GetSnapshot(
        _infectionSeries.IsBetweenRounds
            ? Math.Max(_clock.GetTimestamp(), _lastHostNowMicroseconds)
            : _clock.GetTimestamp());

    public MatchConfigurationMessage Configuration => _options.ToConfiguration();

    public bool UpdateConfiguration(
        ChaseAndTagRules rules,
        string initialHunterId,
        int? rematchAutoReturnSeconds = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var normalizedRules = rules with { MaximumPlayers = 2 };
        normalizedRules.Validate();
        if (!PrivateMatchOptions.IsValidInitialHunterId(initialHunterId))
        {
            throw new ArgumentException("The initial hunter is invalid.", nameof(initialHunterId));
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
        if (_options.InitialHunterId != initialHunterId)
        {
            changed = true;
        }
        if (_options.RematchAutoReturnSeconds != normalizedAutoReturnSeconds)
        {
            changed = true;
        }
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
        return true;
    }

    public void ReportHostReady(bool isReady)
    {
        _hostReportedReady = IsInfectionSeriesIntermission || isReady;
        if (!isReady && !IsInfectionSeriesIntermission)
        {
            CancelPendingStart();
        }
        UpdateReadyState();
    }

    public void ReportClientReady(ReadyUpdateMessage message, long? hostNowMicroseconds = null)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!string.Equals(message.SessionId, _options.SessionId, StringComparison.Ordinal) ||
            !string.Equals(message.ParticipantId, PrivateMatchOptions.ClientParticipantId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The ready update identity is invalid.");
        }
        _clientReportedReady = IsInfectionSeriesIntermission || message.IsReady;
        _clientTelemetryAdvertised = message.TelemetryValid;
        _clientAdvertisedMapId = message.TelemetryValid ? message.MapId : null;
        _clientAdvertisedSessionEpoch = message.TelemetryValid ? message.SessionEpoch : 0;
        var advertisedTelemetryMatchesAccepted = message.TelemetryValid &&
            !string.IsNullOrWhiteSpace(message.MapId) && message.SessionEpoch > 0 &&
            _clientTelemetryReady &&
            string.Equals(message.MapId, _clientTelemetryMapId, StringComparison.Ordinal) &&
            message.SessionEpoch == _clientTelemetrySessionEpoch;
        if (!advertisedTelemetryMatchesAccepted)
        {
            // A positive availability notification can arrive before (or
            // without) its expiring telemetry packet. It is advisory only;
            // accepted telemetry is the sole path that opens readiness.
            InvalidateClientTelemetry();
        }
        if ((!message.IsReady && !IsInfectionSeriesIntermission) || !_clientTelemetryReady)
        {
            CancelPendingStart();
        }
        if (!_clientTelemetryReady && hostNowMicroseconds is { } now)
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
        var update = sample.ToRulesPosition(new PlayerId(PrivateMatchOptions.HostParticipantId));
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
        var accepted = _buffer.TryAdd(new TimestampedPlayerPosition(update, sequence, hostNowMicroseconds), out error);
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
            InvalidateHostTelemetry();
            return false;
        }
        var metadataChanged = _hostTelemetryReady &&
            (!string.Equals(update.MapId, _hostTelemetryMapId, StringComparison.Ordinal) ||
             update.SessionEpoch != _hostTelemetrySessionEpoch);
        _hostTelemetryReady = IsUsable(update);
        if (!_hostTelemetryReady || metadataChanged)
        {
            _hasValidCommonFrame = false;
            CancelPendingStart();
        }
        if (_hostTelemetryReady)
        {
            _hostTelemetryMapId = update.MapId;
            _hostTelemetrySessionEpoch = update.SessionEpoch;
        }
        return true;
    }

    public bool SubmitClientTelemetry(TelemetryMessage message, long hostNowMicroseconds, out string error)
    {
        if (!ClockSynchronized)
        {
            error = "clock synchronization is incomplete";
            return false;
        }
        if (!RefreshClockFairness(hostNowMicroseconds))
        {
            InvalidateClientTelemetry();
            error = "clock synchronization is outside the fairness envelope";
            return false;
        }
        if (!_clientIngress.TryAccept(message, hostNowMicroseconds, out var accepted, out error))
        {
            return false;
        }
        var matchesAdvertisedAvailability = _clientTelemetryAdvertised &&
            string.Equals(accepted.Update.MapId, _clientAdvertisedMapId, StringComparison.Ordinal) &&
            accepted.Update.SessionEpoch == _clientAdvertisedSessionEpoch;
        if (!matchesAdvertisedAvailability)
        {
            // ReadyUpdate is reliable while telemetry is expiring. A valid
            // datagram already in flight before a negative ReadyUpdate must
            // not reopen scoring after the reliable gate has closed.
            _diagnostics?.RecordNormalizedTelemetry(
                PrivateMatchDiagnosticDirection.Received,
                accepted.HostTimestampMicroseconds,
                accepted.Sequence,
                accepted.Update.PositionMeters,
                accepted.Update.IsValid,
                accepted.Update.Boundary,
                accepted: false,
                accepted.TrajectoryGeneration);
            InvalidateClientTelemetry();
            error = "telemetry availability is closed";
            return false;
        }
        var acceptedByBuffer = _buffer.TryAdd(new TimestampedPlayerPosition(
                accepted.Update,
                accepted.Sequence,
                accepted.HostTimestampMicroseconds), out error);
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
            InvalidateClientTelemetry();
            return false;
        }
        var metadataChanged = _clientTelemetryReady &&
            (!string.Equals(accepted.Update.MapId, _clientTelemetryMapId, StringComparison.Ordinal) ||
             accepted.Update.SessionEpoch != _clientTelemetrySessionEpoch);
        _clientTelemetryReady = IsUsable(accepted.Update);
        if (!_clientTelemetryReady || metadataChanged)
        {
            _hasValidCommonFrame = false;
            CancelPendingStart();
        }
        if (_clientTelemetryReady)
        {
            _clientTelemetryMapId = accepted.Update.MapId;
            _clientTelemetrySessionEpoch = accepted.Update.SessionEpoch;
        }
        return true;
    }

    public void RequestStart() => _startRequested = true;

    /// <summary>
    /// Arms a start on the host monotonic timeline after the client has
    /// completed the readiness-probe round trip. The rules remain entirely
    /// host authoritative; this only delays their transition to Countdown.
    /// </summary>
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
            InvalidateClientTelemetry();
            SubmitUnavailableFrame(hostNowMicroseconds);
            _diagnostics?.RecordSynchronizedFrame(
                hostNowMicroseconds,
                null,
                SynchronizedFrameStatus.FairnessGateClosed,
                null);
            return SynchronizedFrameStatus.FairnessGateClosed;
        }

        var processedFrames = 0;
        while (processedFrames < MaximumFramesPerAdvance && _engine.Phase != MatchPhase.Finished)
        {
            var status = _buffer.TryBuildFrame(hostNowMicroseconds, out var frame);
            if (status != SynchronizedFrameStatus.Ready)
            {
                if (processedFrames > 0)
                {
                    return SynchronizedFrameStatus.Ready;
                }

                _diagnostics?.RecordSynchronizedFrame(hostNowMicroseconds, null, status, null);
                if (status == SynchronizedFrameStatus.Stale)
                {
                    InvalidateHostTelemetry();
                    InvalidateClientTelemetry();
                    SubmitUnavailableFrame(hostNowMicroseconds);
                }
                else
                {
                    TryBeginScheduledStart(hostNowMicroseconds, _hasValidCommonFrame);
                }
                return status;
            }

            frame = ApplyParticipantNeutralTimingUncertainty(frame, hostNowMicroseconds);
            _diagnostics?.RecordSynchronizedFrame(
                hostNowMicroseconds,
                frame.HostTimestampMicroseconds,
                status,
                frame.Positions);
            ProcessReadyFrame(hostNowMicroseconds, frame);
            ObserveInfectionSeries(hostNowMicroseconds);
            processedFrames++;
        }

        // The current two-player buffer can expose at most 2 * capacity union
        // timestamps. Retaining the cap keeps hostile future inputs bounded.
        return SynchronizedFrameStatus.Ready;
    }

    private SynchronizedTelemetryFrame ApplyParticipantNeutralTimingUncertainty(
        SynchronizedTelemetryFrame frame,
        long hostNowMicroseconds)
    {
        // In the current two-player transport only one clock mapping is
        // uncertain. Split its conservative pairwise bound equally across the
        // two trajectories so swapping which physical pilot owns HOST cannot
        // change the detector's combined uncertainty. The detector sums both
        // endpoints; rounding upward keeps the original bound conservative.
        var carriedPairUncertainty = 0L;
        foreach (var position in frame.Positions)
        {
            carriedPairUncertainty = carriedPairUncertainty >
                long.MaxValue - position.TimingUncertaintyMicroseconds
                ? long.MaxValue
                : carriedPairUncertainty + position.TimingUncertaintyMicroseconds;
        }
        var pairUncertainty = Math.Max(
            _clientClockSync.OffsetUncertaintyAtHostTime(hostNowMicroseconds),
            carriedPairUncertainty);
        var perParticipantUncertainty = pairUncertainty / 2 + pairUncertainty % 2;
        return frame with
        {
            Positions = frame.Positions
                .Select(position => position with
                {
                    TimingUncertaintyMicroseconds = perParticipantUncertainty,
                })
                .ToArray(),
        };
    }

    private void ProcessReadyFrame(
        long hostNowMicroseconds,
        SynchronizedTelemetryFrame frame)
    {
        var currentFrameUsable = IsValidCommonFrame(frame.Positions);
        TryBeginScheduledStart(hostNowMicroseconds, currentFrameUsable);
        if (frame.HostTimestampMicroseconds > _clock.GetTimestamp())
        {
            var wasPausedBeforeFrame = _engine.Phase == MatchPhase.Paused;
            _clock.AdvanceTo(frame.HostTimestampMicroseconds);
            UpdateReadyState();
            _engine.SubmitFrame(frame.Positions);
            _lastFrame = frame.Positions;
            _hasValidCommonFrame = currentFrameUsable;
            _lastValidCommonFrameHostTimestampMicroseconds = currentFrameUsable
                ? frame.HostTimestampMicroseconds
                : -1;
            _unavailableSubmitted = false;

            // A frame that itself closed a fail-safe gate must remain paused
            // until a later clean baseline. Only a pre-existing pause may be
            // resumed by the frame currently being processed.
            if (wasPausedBeforeFrame && _engine.Phase == MatchPhase.Paused &&
                _engine.GetSnapshot().PauseReason != PauseReason.RoleTransition &&
                _hasValidCommonFrame && _hostTelemetryReady && _clientTelemetryReady &&
                ClockFairnessReady)
            {
                _engine.Resume();
            }
        }
        else if (!currentFrameUsable && _engine.Phase == MatchPhase.Paused)
        {
            _engine.ObservePausedDiscontinuity(frame.Positions);
            _hasValidCommonFrame = false;
            _lastValidCommonFrameHostTimestampMicroseconds = -1;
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

    public AuthoritativeState CreateAuthoritativeState()
    {
        var snapshot = _engine.GetSnapshot();
        ObserveInfectionSeries(_lastHostNowMicroseconds);
        var events = _engine.Events;
        var lastEvent = events.Count == 0 ? null : events[^1];
        var stateTimestamp = _infectionSeries?.IsBetweenRounds == true
            ? Math.Max(_clock.GetTimestamp(), _lastHostNowMicroseconds)
            : _clock.GetTimestamp();
        return AuthoritativeState.FromSnapshot(
            snapshot,
            lastEvent,
            stateTimestamp,
            _infectionSeries?.GetSnapshot(stateTimestamp));
    }

    public bool TryResumeRoleTransition(long resumeHostMicroseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(resumeHostMicroseconds);
        if (!RoleTransitionFairnessReady || _clock.GetTimestamp() < resumeHostMicroseconds ||
            _lastValidCommonFrameHostTimestampMicroseconds < resumeHostMicroseconds)
        {
            return false;
        }

        _engine.Resume();
        return true;
    }

    public void ClientDisconnected()
    {
        var disconnectedPhase = _engine.Phase;
        CancelPendingStart();
        _hostReportedReady = false;
        _clientReportedReady = false;
        _clientTelemetryAdvertised = false;
        _clientAdvertisedMapId = null;
        _clientAdvertisedSessionEpoch = 0;
        InvalidateHostTelemetry();
        InvalidateClientTelemetry();

        if (_infectionSeries is { IsTerminal: false })
        {
            if (_engine.Phase != MatchPhase.Finished)
            {
                _engine.Finish();
            }
            _infectionSeries.Abort();
            return;
        }

        if (disconnectedPhase is MatchPhase.Lobby or MatchPhase.Ready)
        {
            // Losing a lobby member is not a completed match. Clear the
            // authoritative ready flags so a later room cannot inherit them,
            // but do not manufacture a zero-time abandonment result.
            UpdateReadyState();
            return;
        }

        if (disconnectedPhase is MatchPhase.Countdown or MatchPhase.Running or MatchPhase.Paused)
        {
            _engine.ParticipantAbandoned(new PlayerId(PrivateMatchOptions.ClientParticipantId));
        }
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
    /// Starts a new lobby on the existing authenticated connection. Sequence
    /// guards and clock synchronization remain valid, but gameplay intent and
    /// telemetry must be supplied again for the new match.
    /// </summary>
    public bool ResetForRematch()
    {
        if (_engine.Phase != MatchPhase.Finished || IsInfectionSeriesIntermission)
        {
            return false;
        }

        _engine.ResetForRematch();
        _infectionSeries = null;
        _buffer.ResetForRematch();
        _hostReportedReady = false;
        _hostTelemetryReady = false;
        _hostTelemetryMapId = null;
        _hostTelemetrySessionEpoch = 0;
        _clientReportedReady = false;
        _clientTelemetryReady = false;
        _clientTelemetryMapId = null;
        _clientTelemetrySessionEpoch = 0;
        _clientTelemetryAdvertised = false;
        _clientAdvertisedMapId = null;
        _clientAdvertisedSessionEpoch = 0;
        _startRequested = false;
        _scheduledStartHostTimestampMicroseconds = null;
        _unavailableSubmitted = false;
        _lastFrame = null;
        _hasValidCommonFrame = false;
        _lastValidCommonFrameHostTimestampMicroseconds = -1;
        _clockFairnessReady = false;
        return true;
    }

    private void UpdateReadyState()
    {
        if (_engine.Phase is not (MatchPhase.Lobby or MatchPhase.Ready))
        {
            return;
        }
        var snapshot = _engine.GetSnapshot();
        var host = snapshot.Players.Single(player => player.PlayerId.Value == PrivateMatchOptions.HostParticipantId);
        var client = snapshot.Players.Single(player => player.PlayerId.Value == PrivateMatchOptions.ClientParticipantId);
        // The lobby's Ready state represents the players' explicit intent.
        // Telemetry validity, map agreement and clock synchronization remain
        // separate authoritative prerequisites in ReadyToStart.
        var hostReady = _hostReportedReady;
        var clientReady = _clientReportedReady;
        if (host.IsReady != hostReady)
        {
            _engine.SetReady(host.PlayerId, hostReady);
        }
        if (client.IsReady != clientReady)
        {
            _engine.SetReady(client.PlayerId, clientReady);
        }
    }

    private void SubmitUnavailableFrame(long hostNowMicroseconds)
    {
        if (_unavailableSubmitted || _lastFrame is null ||
            _engine.Phase is not (MatchPhase.Countdown or MatchPhase.Running))
        {
            return;
        }

        // Accepted remote telemetry may legitimately map a little ahead of
        // the packet-receive clock. A later reliable unavailability message
        // must still close scoring immediately instead of being ignored only
        // because its native receive timestamp is behind that mapped frame.
        var current = _clock.GetTimestamp();
        var pauseAt = hostNowMicroseconds > current
            ? hostNowMicroseconds
            : current == long.MaxValue
                ? current
                : current + 1;
        if (pauseAt == current)
        {
            _engine.Pause();
            _unavailableSubmitted = true;
            return;
        }
        _clock.AdvanceTo(pauseAt);
        _engine.SubmitFrame(_lastFrame.Select(update => update with { IsValid = false }));
        _unavailableSubmitted = true;
    }

    private static bool IsUsable(PlayerPositionUpdate update) =>
        update.IsValid && update.HasFinitePosition && update.Boundary == PositionBoundary.None &&
        !string.IsNullOrWhiteSpace(update.MapId);

    private static bool IsValidCommonFrame(IReadOnlyList<PlayerPositionUpdate> frame) =>
        frame.All(IsUsable) && frame.Select(update => update.MapId).Distinct(StringComparer.Ordinal).Count() == 1;

    private string ResolveInitialHunterId()
    {
        if (_options.Rules.GameMode == ChaseAndTagGameMode.Infection)
        {
            _infectionSeries ??= new InfectionSeriesRuntime(
                _options.Rules,
                [PrivateMatchOptions.HostParticipantId, PrivateMatchOptions.ClientParticipantId],
                _options.InitialHunterId,
                _options.RematchAutoReturnSeconds,
                _infectionHunterOrderSelector);
            return _infectionSeries.CurrentInitialHunter.Value;
        }

        if (!string.Equals(_options.InitialHunterId, PrivateMatchOptions.RandomHunterId, StringComparison.Ordinal))
        {
            return _options.InitialHunterId;
        }

        var selected = _initialHunterSelector.SelectInitialHunter([
            PrivateMatchOptions.HostParticipantId,
            PrivateMatchOptions.ClientParticipantId,
        ]);
        if (selected is not (PrivateMatchOptions.HostParticipantId or PrivateMatchOptions.ClientParticipantId))
        {
            throw new InvalidOperationException("The random hunter selector returned an invalid participant.");
        }
        return selected;
    }

    private void CancelPendingStart()
    {
        _startRequested = false;
        _scheduledStartHostTimestampMicroseconds = null;
    }

    private void InvalidateHostTelemetry()
    {
        _hostTelemetryReady = false;
        _hasValidCommonFrame = false;
        _lastValidCommonFrameHostTimestampMicroseconds = -1;
        CancelPendingStart();
    }

    private void InvalidateClientTelemetry()
    {
        _clientTelemetryReady = false;
        _hasValidCommonFrame = false;
        _lastValidCommonFrameHostTimestampMicroseconds = -1;
        CancelPendingStart();
    }

    private bool RefreshClockFairness(long hostNowMicroseconds)
    {
        _clockFairnessReady = ClockSynchronized &&
            _clientClockSync.LatestRoundTripMicroseconds < MaximumFairRoundTripMicroseconds &&
            _clientClockSync.OffsetUncertaintyAtHostTime(hostNowMicroseconds) <=
                MaximumFairOffsetUncertaintyMicroseconds &&
            _clientClockSync.IsFreshAtHostTime(
                hostNowMicroseconds,
                MaximumClockMappingAgeMicroseconds);
        return _clockFairnessReady;
    }

    private void TryBeginScheduledStart(long hostNowMicroseconds, bool currentFrameUsable)
    {
        if (_scheduledStartHostTimestampMicroseconds is not { } scheduledStart ||
            hostNowMicroseconds < scheduledStart)
        {
            return;
        }
        if (!ReadyToStart || !currentFrameUsable || !_hasValidCommonFrame ||
            _engine.Phase != MatchPhase.Ready)
        {
            CancelPendingStart();
            return;
        }
        if (_clock.GetTimestamp() >= scheduledStart)
        {
            CancelPendingStart();
            throw new InvalidOperationException("The scheduled start timeline was reached out of order.");
        }

        _clock.AdvanceTo(scheduledStart);
        StartCurrentRound();
        _scheduledStartHostTimestampMicroseconds = null;
        _startRequested = false;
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
        _hostTelemetryReady = false;
        _hostTelemetryMapId = null;
        _hostTelemetrySessionEpoch = 0;
        _clientTelemetryReady = false;
        _clientTelemetryMapId = null;
        _clientTelemetrySessionEpoch = 0;
        _clientTelemetryAdvertised = false;
        _clientAdvertisedMapId = null;
        _clientAdvertisedSessionEpoch = 0;
        _startRequested = false;
        _scheduledStartHostTimestampMicroseconds = null;
        _unavailableSubmitted = false;
        _lastFrame = null;
        _hasValidCommonFrame = false;
        _lastValidCommonFrameHostTimestampMicroseconds = -1;
        _clockFairnessReady = false;
        UpdateReadyState();
    }
}
