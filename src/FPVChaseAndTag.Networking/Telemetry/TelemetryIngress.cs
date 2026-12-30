using System.Numerics;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Timing;

namespace FPVChaseAndTag.Networking.Telemetry;

public readonly record struct AcceptedTelemetry(
    PlayerPositionUpdate Update,
    ulong Sequence,
    long HostTimestampMicroseconds,
    ulong TrajectoryGeneration);

public sealed class TelemetryIngress(
    string expectedSessionId,
    string expectedParticipantId,
    ClockSyncEstimator clockSync)
{
    public const long MaximumAgeMicroseconds = 500_000;
    public const long MaximumFutureLeadMicroseconds = 100_000;
    public const long MaximumContinuousMappingShiftMicroseconds = 10_000;
    public const float MaximumCoordinateMagnitudeMeters = 100_000f;

    private ulong _lastSequence;
    private ulong _lastTrajectoryGeneration;
    private bool _hasSequence;
    private bool _hasTrajectoryGeneration;
    private bool _hasAcceptedTimestamp;
    private long _lastClientTimestampMicroseconds;
    private long _lastHostTimestampMicroseconds;
    private long _lastClockOffsetMicroseconds;

    public bool TryAccept(
        TelemetryMessage message,
        long hostNowMicroseconds,
        out AcceptedTelemetry accepted,
        out string error)
    {
        accepted = default;
        error = string.Empty;
        if (hostNowMicroseconds < 0)
        {
            error = "host monotonic timestamp is invalid";
            return false;
        }

        if (!string.Equals(message.SessionId, expectedSessionId, StringComparison.Ordinal) ||
            !string.Equals(message.ParticipantId, expectedParticipantId, StringComparison.Ordinal))
        {
            error = "telemetry identity mismatch";
            return false;
        }

        if ((_hasSequence && message.Sequence <= _lastSequence) || message.Sequence == 0)
        {
            error = "telemetry sequence is duplicate or out of order";
            return false;
        }
        var sequenceGap = _hasSequence && _lastSequence != ulong.MaxValue &&
            message.Sequence > _lastSequence + 1;
        if (message.TrajectoryGeneration == 0 ||
            _hasTrajectoryGeneration && message.TrajectoryGeneration < _lastTrajectoryGeneration)
        {
            error = "telemetry trajectory generation is invalid or out of order";
            return false;
        }

        if (_hasAcceptedTimestamp && message.ClientTimestampMicroseconds <= _lastClientTimestampMicroseconds)
        {
            error = "telemetry timestamp is duplicate or out of order";
            return false;
        }

        long hostTimestamp;
        long clockOffset;
        try
        {
            clockOffset = clockSync.EstimatedHostMinusClientMicroseconds;
            hostTimestamp = checked(message.ClientTimestampMicroseconds + clockOffset);
        }
        catch (Exception exception) when (exception is InvalidOperationException or OverflowException)
        {
            error = "clock synchronization unavailable";
            return false;
        }

        if (hostTimestamp < hostNowMicroseconds &&
            AbsoluteDifference(hostNowMicroseconds, hostTimestamp) > MaximumAgeMicroseconds)
        {
            error = "telemetry is stale";
            return false;
        }

        if (hostTimestamp > hostNowMicroseconds &&
            AbsoluteDifference(hostTimestamp, hostNowMicroseconds) > MaximumFutureLeadMicroseconds)
        {
            error = "telemetry timestamp is in the future";
            return false;
        }

        var position = new Vector3(message.X, message.Y, message.Z);
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z) ||
            MathF.Abs(position.X) > MaximumCoordinateMagnitudeMeters ||
            MathF.Abs(position.Y) > MaximumCoordinateMagnitudeMeters ||
            MathF.Abs(position.Z) > MaximumCoordinateMagnitudeMeters ||
            string.IsNullOrWhiteSpace(message.MapId) || message.MapId.Length > 128 ||
            !Enum.IsDefined(message.Boundary))
        {
            error = "telemetry values are invalid";
            return false;
        }

        var trajectoryBoundary = !_hasTrajectoryGeneration || message.TrajectoryGeneration == _lastTrajectoryGeneration
            ? PositionBoundary.None
            : message.Boundary == PositionBoundary.None
                ? PositionBoundary.Gap
                : message.Boundary;
        var mappingChangedDiscontinuously = _hasAcceptedTimestamp &&
            (AbsoluteDifference(clockOffset, _lastClockOffsetMicroseconds) > MaximumContinuousMappingShiftMicroseconds ||
             hostTimestamp <= _lastHostTimestampMicroseconds);
        if (mappingChangedDiscontinuously && hostTimestamp <= _lastHostTimestampMicroseconds)
        {
            // Emit a strictly increasing boundary marker. It is never eligible
            // for trajectory scoring, and prevents the synchronized buffer from
            // joining positions across a backwards mapping adjustment.
            hostTimestamp = checked(_lastHostTimestampMicroseconds + 1);
        }
        var boundary = trajectoryBoundary != PositionBoundary.None
            ? trajectoryBoundary
            : sequenceGap
                ? PositionBoundary.Gap
            : mappingChangedDiscontinuously
                ? PositionBoundary.Gap
                : PositionBoundary.None;
        _lastSequence = message.Sequence;
        _hasSequence = true;
        _lastTrajectoryGeneration = message.TrajectoryGeneration;
        _hasTrajectoryGeneration = true;
        _lastClientTimestampMicroseconds = message.ClientTimestampMicroseconds;
        _lastHostTimestampMicroseconds = hostTimestamp;
        _lastClockOffsetMicroseconds = clockOffset;
        _hasAcceptedTimestamp = true;
        accepted = new(
            new PlayerPositionUpdate(
                new PlayerId(message.ParticipantId),
                position,
                message.IsValid,
                message.MapId,
                message.SessionEpoch,
                boundary,
                clockSync.OffsetUncertaintyAtHostTime(hostNowMicroseconds)),
            message.Sequence,
            hostTimestamp,
            message.TrajectoryGeneration);
        return true;
    }

    private static ulong AbsoluteDifference(long left, long right) => left >= right
        ? (ulong)left - (ulong)right
        : (ulong)right - (ulong)left;
}
