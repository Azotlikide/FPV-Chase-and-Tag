using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Replication;
using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.Integration;

public sealed class PrivateMatchClientRuntime
{
    private PrivateMatchOptions _options;
    private readonly AuthoritativeStateReplica _replica;
    private readonly PrivateMatchDiagnosticTrace? _diagnostics;
    private ulong _telemetrySequence;
    private ulong _trajectoryGeneration = 1;
    private bool _hasSourceSequence;
    private uint _lastSourceSequence;
    private uint _lastSourceSessionEpoch;
    private bool _telemetryValid;
    private string? _telemetryMapId;
    private uint _telemetrySessionEpoch;

    public PrivateMatchClientRuntime(
        PrivateMatchOptions options,
        PrivateMatchDiagnosticTrace? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _options = options;
        _diagnostics = diagnostics;
        _replica = new AuthoritativeStateReplica(
            options.MatchId,
            [PrivateMatchOptions.HostParticipantId, PrivateMatchOptions.ClientParticipantId]);
    }

    public AuthoritativeState? CurrentState => _replica.Current;

    public IReadOnlyList<AuthoritativeEvent> Events => _replica.Events;

    public int CaptureCount => _replica.CaptureCount;

    public int PauseCount => _replica.PauseCount;

    public MatchConfigurationMessage Configuration => _options.ToConfiguration();

    public void UpdateConfiguration(MatchConfigurationMessage message)
    {
        var options = PrivateMatchOptions.FromConfiguration(message);
        if (!string.Equals(options.SessionId, _options.SessionId, StringComparison.Ordinal) ||
            !string.Equals(options.MatchId, _options.MatchId, StringComparison.Ordinal) ||
            !string.Equals(options.HostDisplayName, _options.HostDisplayName, StringComparison.Ordinal) ||
            !string.Equals(options.ClientDisplayName, _options.ClientDisplayName, StringComparison.Ordinal) ||
            !string.Equals(options.HostAvatarBase64, _options.HostAvatarBase64, StringComparison.Ordinal) ||
            !string.Equals(options.ClientAvatarBase64, _options.ClientAvatarBase64, StringComparison.Ordinal) ||
            CurrentState?.Phase is MatchPhase.Countdown or MatchPhase.Running or MatchPhase.Paused or MatchPhase.Finished)
        {
            throw new InvalidOperationException("The received lobby configuration cannot replace the active match configuration.");
        }
        _options = options;
    }

    public ReadyUpdateMessage CreateReadyUpdate(bool isReady) => new(
        _options.SessionId,
        PrivateMatchOptions.ClientParticipantId,
        isReady,
        _telemetryValid,
        _telemetryMapId,
        _telemetrySessionEpoch);

    public ReadyUpdateMessage CreateReadyUpdate(TelemetrySample sample, bool isReady)
    {
        ArgumentNullException.ThrowIfNull(sample);
        if (sample.IsSimulation)
        {
            throw new InvalidOperationException("Real Uncrashed telemetry is required.");
        }
        var valid = sample.PositionValid && sample.Discontinuity is TelemetryDiscontinuity.None or TelemetryDiscontinuity.Started &&
            !string.IsNullOrWhiteSpace(sample.MapId);
        ObserveTelemetryAvailability(sample, valid);
        return new ReadyUpdateMessage(
            _options.SessionId,
            PrivateMatchOptions.ClientParticipantId,
            isReady,
            valid,
            valid ? sample.MapId : null,
            valid ? sample.SessionEpoch : 0);
    }

    public TelemetryMessage CreateTelemetry(TelemetrySample sample, long clientNowMicroseconds)
    {
        ArgumentNullException.ThrowIfNull(sample);
        if (sample.IsSimulation)
        {
            throw new InvalidOperationException("Real Uncrashed telemetry is required.");
        }
        if (clientNowMicroseconds < 0 || string.IsNullOrWhiteSpace(sample.MapId))
        {
            throw new InvalidOperationException("Telemetry is not ready for transmission.");
        }
        ObserveTelemetryAvailability(
            sample,
            sample.PositionValid &&
            sample.Discontinuity is TelemetryDiscontinuity.None or TelemetryDiscontinuity.Started);
        var sequence = ++_telemetrySequence;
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
        _diagnostics?.RecordNormalizedTelemetry(
            PrivateMatchDiagnosticDirection.Sent,
            clientNowMicroseconds,
            sequence,
            sample.PositionMeters,
            sample.PositionValid,
            boundary,
            accepted: true,
            trajectoryGeneration: _trajectoryGeneration);
        return new TelemetryMessage(
            _options.SessionId,
            PrivateMatchOptions.ClientParticipantId,
            sequence,
            clientNowMicroseconds,
            sample.PositionMeters.X,
            sample.PositionMeters.Y,
            sample.PositionMeters.Z,
            sample.PositionValid,
            sample.MapId,
            sample.SessionEpoch,
            _trajectoryGeneration,
            boundary,
            sample.OrientationValid,
            sample.OrientationValid ? sample.RotationDegrees.X : 0,
            sample.OrientationValid ? sample.RotationDegrees.Y : 0,
            sample.OrientationValid ? sample.RotationDegrees.Z : 0);
    }

    private void ObserveTelemetryAvailability(TelemetrySample sample, bool valid)
    {
        _telemetryValid = valid && !string.IsNullOrWhiteSpace(sample.MapId);
        _telemetryMapId = _telemetryValid ? sample.MapId : null;
        _telemetrySessionEpoch = _telemetryValid ? sample.SessionEpoch : 0;
    }

    public bool TryApply(StateUpdateMessage message, out string error)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.State.GameMode != _options.Rules.GameMode)
        {
            error = "authoritative game mode does not match the accepted configuration";
            return false;
        }
        return _replica.TryApply(message.State, out error);
    }
}
