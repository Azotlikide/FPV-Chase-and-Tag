using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.Integration;

public sealed partial class PrivateMatchHostSession
{
    public Task<PrivateMatchReport> RunAsync(
        ITelemetryProvider telemetryProvider,
        CancellationToken cancellationToken = default) =>
        RunAsync(telemetryProvider, control: null, cancellationToken);

    private static void ThrowIfConnectionTimedOut(
        bool securityVerified,
        bool runtimeCreated,
        long nowMicroseconds,
        long sessionStartedAt,
        long secureConnectedAt,
        long lastAcceptedPacketAt)
    {
        if (!securityVerified &&
            HasElapsed(nowMicroseconds, sessionStartedAt, ConnectionStageTimeoutMicroseconds))
        {
            throw new InvalidOperationException("secure-connection-timeout");
        }
        if (securityVerified && !runtimeCreated &&
            HasElapsed(nowMicroseconds, secureConnectedAt, ConnectionStageTimeoutMicroseconds))
        {
            throw new InvalidOperationException("secure-join-timeout");
        }
        if (runtimeCreated &&
            HasElapsed(nowMicroseconds, lastAcceptedPacketAt, PeerIdleTimeoutMicroseconds))
        {
            throw new InvalidOperationException("peer-idle-timeout");
        }
    }

    private static void UpdateMeasurements(
        PrivateMatchMeasurements measurements,
        PrivateMatchHostRuntime runtime)
    {
        var snapshot = runtime.Snapshot;
        measurements.FinalStateVersion = snapshot.StateVersion;
        measurements.FinalPhase = snapshot.Phase.ToString();
        measurements.MapId = snapshot.MapId;
        measurements.SameMapObserved |= !string.IsNullOrWhiteSpace(snapshot.MapId);
        measurements.Captures = runtime.CaptureCount;
        measurements.SpatialJumps = runtime.SpatialJumpCount;
        measurements.Pauses = runtime.PauseCount;
    }

    private static bool HasPassed(PrivateMatchMeasurements measurements) =>
        measurements.RealTelemetryObserved && measurements.SameMapObserved &&
        measurements.LocalTelemetrySamples > 0 && measurements.RemoteTelemetrySamples > 0 &&
        measurements.ClockSamples >= RequiredClockSamples && measurements.AuthoritativeStates > 0 &&
        measurements.Captures > 0;
}
