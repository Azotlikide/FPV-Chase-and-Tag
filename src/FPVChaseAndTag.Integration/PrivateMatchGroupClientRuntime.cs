using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Replication;
using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.Integration;

/// <summary>
/// Client-side state for one personalized group configuration. It accepts
/// only the immutable roster in that configuration and never infers a peer
/// identity from display names or observed in-game pawns.
/// </summary>
public sealed class PrivateMatchGroupClientRuntime
{
    private PrivateMatchGroupOptions _options;
    private readonly string _localParticipantId;
    private readonly AuthoritativeStateReplica _replica;
    private readonly PrivateMatchDiagnosticTrace? _diagnostics;
    private readonly Dictionary<string, DroneProfileUpdateMessage> _droneProfiles =
        new(StringComparer.Ordinal);
    private readonly Dictionary<string, GroupTelemetryUpdateMessage> _remoteTelemetry =
        new(StringComparer.Ordinal);
    private readonly Dictionary<string, (ulong Sequence, long HostTimestampMicroseconds)> _remoteTelemetryGuards =
        new(StringComparer.Ordinal);
    private GroupLatencyUpdateMessage? _latency;
    private ulong _telemetrySequence;
    private ulong _trajectoryGeneration = 1;
    private bool _hasSourceSequence;
    private uint _lastSourceSequence;
    private uint _lastSourceSessionEpoch;
    private bool _telemetryValid;
    private string? _telemetryMapId;
    private uint _telemetrySessionEpoch;

    public PrivateMatchGroupClientRuntime(
        GroupMatchConfigurationMessage configuration,
        PrivateMatchDiagnosticTrace? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _options = PrivateMatchGroupOptions.FromConfiguration(configuration);
        _localParticipantId = configuration.RecipientParticipantId;
        _diagnostics = diagnostics;
        _replica = new AuthoritativeStateReplica(
            _options.MatchId,
            _options.Participants.Select(participant => participant.ParticipantId));
    }

    public string LocalParticipantId => _localParticipantId;

    public PrivateMatchGroupOptions Configuration => _options;

    public AuthoritativeState? CurrentState => _replica.Current;

    public IReadOnlyList<AuthoritativeEvent> Events => _replica.Events;

    public IReadOnlyDictionary<string, DroneProfileUpdateMessage> DroneProfiles => _droneProfiles;

    public IReadOnlyDictionary<string, GroupTelemetryUpdateMessage> RemoteTelemetry => _remoteTelemetry;

    public GroupLatencyUpdateMessage? Latency => _latency;

    public bool TryApplyConfiguration(
        GroupMatchConfigurationMessage message,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(message);
        PrivateMatchGroupOptions next;
        try
        {
            next = PrivateMatchGroupOptions.FromConfiguration(message);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or OverflowException)
        {
            error = "group configuration is invalid";
            return false;
        }

        if (!string.Equals(message.RecipientParticipantId, _localParticipantId, StringComparison.Ordinal) ||
            !HasSameImmutableRoster(_options, next))
        {
            error = "group configuration changed immutable room identity or roster";
            return false;
        }
        if (_replica.Current?.Phase is MatchPhase.Countdown or MatchPhase.Running or MatchPhase.Paused)
        {
            error = "group configuration cannot change during an active match";
            return false;
        }

        _options = next;
        PrepareForRematch();
        error = string.Empty;
        return true;
    }

    public ReadyUpdateMessage CreateReadyUpdate(bool isReady) => new(
        _options.SessionId,
        _localParticipantId,
        isReady,
        _telemetryValid,
        _telemetryMapId,
        _telemetrySessionEpoch);

    public ReadyUpdateMessage CreateReadyUpdate(TelemetrySample sample, bool isReady)
    {
        ArgumentNullException.ThrowIfNull(sample);
        EnsureRealTelemetry(sample);
        var valid = IsUsable(sample);
        ObserveTelemetryAvailability(sample, valid);
        return CreateReadyUpdate(isReady);
    }

    public TelemetryMessage CreateTelemetry(TelemetrySample sample, long clientNowMicroseconds)
    {
        ArgumentNullException.ThrowIfNull(sample);
        EnsureRealTelemetry(sample);
        if (clientNowMicroseconds < 0 || string.IsNullOrWhiteSpace(sample.MapId))
        {
            throw new InvalidOperationException("Telemetry is not ready for transmission.");
        }

        ObserveTelemetryAvailability(sample, IsUsable(sample));
        var boundary = sample.Discontinuity.ToPositionBoundary();
        var sourceGap = _hasSourceSequence &&
            (sample.SessionEpoch != _lastSourceSessionEpoch ||
             sample.Sequence <= _lastSourceSequence ||
             _lastSourceSequence != uint.MaxValue && sample.Sequence > _lastSourceSequence + 1);
        if (sourceGap && boundary == PositionBoundary.None)
        {
            boundary = PositionBoundary.Gap;
        }
        _hasSourceSequence = true;
        _lastSourceSequence = sample.Sequence;
        _lastSourceSessionEpoch = sample.SessionEpoch;
        if (boundary != PositionBoundary.None)
        {
            _trajectoryGeneration = checked(_trajectoryGeneration + 1);
        }

        var message = new TelemetryMessage(
            _options.SessionId,
            _localParticipantId,
            ++_telemetrySequence,
            clientNowMicroseconds,
            sample.PositionMeters.X,
            sample.PositionMeters.Y,
            sample.PositionMeters.Z,
            sample.PositionValid,
            sample.MapId!,
            sample.SessionEpoch,
            _trajectoryGeneration,
            boundary,
            sample.OrientationValid,
            sample.OrientationValid ? sample.RotationDegrees.X : 0,
            sample.OrientationValid ? sample.RotationDegrees.Y : 0,
            sample.OrientationValid ? sample.RotationDegrees.Z : 0);
        _diagnostics?.RecordNormalizedTelemetry(
            PrivateMatchDiagnosticDirection.Local,
            clientNowMicroseconds,
            message.Sequence,
            sample.PositionMeters,
            sample.PositionValid,
            boundary,
            accepted: true,
            _trajectoryGeneration);
        return message;
    }

    public bool TryApply(StateUpdateMessage message, out string error)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!string.Equals(message.State.MatchId, _options.MatchId, StringComparison.Ordinal) ||
            !_options.Participants.Select(participant => participant.ParticipantId)
                .ToHashSet(StringComparer.Ordinal)
                .SetEquals(message.State.Players.Select(player => player.PlayerId)))
        {
            error = "authoritative identity or roster does not match the accepted configuration";
            return false;
        }
        if (message.State.GameMode != _options.Rules.GameMode)
        {
            error = "authoritative game mode does not match the accepted configuration";
            return false;
        }
        var previousPhase = _replica.Current?.Phase;
        if (!_replica.TryApply(message.State, out error))
        {
            return false;
        }
        if (previousPhase == MatchPhase.Finished &&
            message.State.Phase is MatchPhase.Lobby or MatchPhase.Ready)
        {
            PrepareForRematch();
        }
        return true;
    }

    public bool TryApplyDroneProfile(DroneProfileUpdateMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!string.Equals(message.SessionId, _options.SessionId, StringComparison.Ordinal) ||
            string.Equals(message.ParticipantId, _localParticipantId, StringComparison.Ordinal) ||
            !_options.Participants.Any(participant => string.Equals(
                participant.ParticipantId,
                message.ParticipantId,
                StringComparison.Ordinal)) ||
            _droneProfiles.TryGetValue(message.ParticipantId, out var current) &&
            !DroneProfileUpdatePolicy.ShouldAccept(current, message))
        {
            return false;
        }
        _droneProfiles[message.ParticipantId] = message;
        return true;
    }

    public bool TryApplyRemoteTelemetry(GroupTelemetryUpdateMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!string.Equals(message.SessionId, _options.SessionId, StringComparison.Ordinal) ||
            !_options.Participants.Any(participant => string.Equals(
                participant.ParticipantId,
                message.ParticipantId,
                StringComparison.Ordinal)) ||
            _remoteTelemetryGuards.TryGetValue(message.ParticipantId, out var current) &&
            (message.Sequence <= current.Sequence ||
             message.HostTimestampMicroseconds < current.HostTimestampMicroseconds))
        {
            return false;
        }
        _remoteTelemetryGuards[message.ParticipantId] =
            (message.Sequence, message.HostTimestampMicroseconds);
        _remoteTelemetry[message.ParticipantId] = message;
        return true;
    }

    public bool TryApplyLatency(GroupLatencyUpdateMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var configuredIds = _options.Participants
            .Select(participant => participant.ParticipantId)
            .ToHashSet(StringComparer.Ordinal);
        if (!string.Equals(message.SessionId, _options.SessionId, StringComparison.Ordinal) ||
            message.Participants.Count != configuredIds.Count ||
            message.Participants.Any(value => !configuredIds.Contains(value.ParticipantId)) ||
            message.Participants.Select(value => value.ParticipantId)
                .Distinct(StringComparer.Ordinal).Count() != configuredIds.Count ||
            !message.Participants.Any(value =>
                string.Equals(value.ParticipantId, _options.HostParticipantId, StringComparison.Ordinal) &&
                value.RoundTripToHostMilliseconds.HasValue) ||
            _latency is { } current &&
                message.HostTimestampMicroseconds <= current.HostTimestampMicroseconds)
        {
            return false;
        }

        _latency = message;
        return true;
    }

    private static void EnsureRealTelemetry(TelemetrySample sample)
    {
        if (sample.IsSimulation)
        {
            throw new InvalidOperationException("Real Uncrashed telemetry is required.");
        }
    }

    private static bool IsUsable(TelemetrySample sample) =>
        sample.PositionValid &&
        sample.Discontinuity is TelemetryDiscontinuity.None or TelemetryDiscontinuity.Started &&
        !string.IsNullOrWhiteSpace(sample.MapId);

    private void ObserveTelemetryAvailability(TelemetrySample sample, bool valid)
    {
        _telemetryValid = valid;
        _telemetryMapId = valid ? sample.MapId : null;
        _telemetrySessionEpoch = valid ? sample.SessionEpoch : 0;
    }

    private void PrepareForRematch()
    {
        _telemetryValid = false;
        _telemetryMapId = null;
        _telemetrySessionEpoch = 0;
        _remoteTelemetry.Clear();
    }

    private static bool HasSameImmutableRoster(
        PrivateMatchGroupOptions current,
        PrivateMatchGroupOptions next) =>
        string.Equals(current.SessionId, next.SessionId, StringComparison.Ordinal) &&
        string.Equals(current.MatchId, next.MatchId, StringComparison.Ordinal) &&
        string.Equals(current.HostParticipantId, next.HostParticipantId, StringComparison.Ordinal) &&
        current.Participants.SequenceEqual(next.Participants);
}
