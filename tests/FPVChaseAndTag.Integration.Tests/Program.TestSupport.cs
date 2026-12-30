using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Security;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using FPVChaseAndTag.Telemetry;
using Valve.Sockets;

partial class Program
{
    private const string SessionId = "0123456789abcdef0123456789abcdef";
    private const string MapId = "/Game/LEVELS/Test";

    static PrivateMatchHostRuntime Runtime(
        out ClockSyncEstimator clock,
        PrivateMatchDiagnosticTrace? diagnostics = null)
    {
        clock = SynchronizedClock();
        var runtime = new PrivateMatchHostRuntime(Options(), clock, diagnostics);
        runtime.ReportHostReady(true);
        return runtime;
    }

    static ClockSyncEstimator SynchronizedClock()
    {
        var clock = new ClockSyncEstimator();
        for (var index = 0; index < 4; index++)
        {
            True(clock.TryAddSample(1_000, 1_000, 1_000, 1_000, out _));
        }
        return clock;
    }

    static void SubmitPair(PrivateMatchHostRuntime runtime, ulong sequence, long timestamp, float hostX, float clientX)
    {
        True(runtime.SubmitLocalTelemetry(Sample((uint)sequence, hostX), timestamp, out var localError), localError);
        True(runtime.SubmitClientTelemetry(Remote(sequence, timestamp, clientX, MapId), timestamp, out var remoteError), remoteError);
        Equal(SynchronizedFrameStatus.Ready, runtime.Advance(timestamp));
    }

    static PrivateMatchOptions Options() => new()
    {
        SessionId = SessionId,
        MatchId = "MATCH",
        HostDisplayName = "Host",
        ClientDisplayName = "Friend",
        HostAvatarBase64 = ValidAvatar(),
        ClientAvatarBase64 = ValidAvatar(),
        InitialHunterId = "HOST",
        RematchAutoReturnSeconds = 10,
        Rules = new ChaseAndTagRules
        {
            CaptureRadiusMeters = 0.5f,
            RecaptureProtection = TimeSpan.FromSeconds(3),
            RearmDistanceMeters = 2,
            InitialCountdown = TimeSpan.Zero,
            MatchDuration = TimeSpan.FromMinutes(1),
            MaximumPlayers = 2,
        },
    };

    static string ValidAvatar() => Convert.ToBase64String([0xFF, 0xD8, 0x01, 0x02, 0xFF, 0xD9]);

    static SynchronizedTelemetryBuffer Buffer() => new([new PlayerId("HOST"), new PlayerId("CLIENT")]);

    static void Add(SynchronizedTelemetryBuffer buffer, string player, ulong sequence, long timestamp, float x,
        PositionBoundary boundary = PositionBoundary.None) =>
        True(buffer.TryAdd(Point(player, sequence, timestamp, x, boundary), out var error), error);

    static TimestampedPlayerPosition Point(string player, ulong sequence, long timestamp, float x,
        PositionBoundary boundary = PositionBoundary.None) => new(
            new PlayerPositionUpdate(new PlayerId(player), new Vector3(x, 0, 0), true, MapId, 1, boundary),
            sequence,
            timestamp);

    static TelemetrySample Sample(uint sequence, float x, bool simulation = false, string map = MapId) => new(
        1,
        sequence,
        1,
        sequence * 1_000,
        new Vector3(x, 0, 0),
        Vector3.Zero,
        map,
        true,
        simulation,
        TelemetryDiscontinuity.None);

    static TelemetryMessage Remote(ulong sequence, long timestamp, float x, string map) => new(
        SessionId,
        "CLIENT",
        sequence,
        timestamp,
        x,
        0,
        0,
        true,
        map,
        1,
        1,
        PositionBoundary.None);

    static void True(bool condition, string? message = null)
    {
        if (!condition) throw new InvalidOperationException(message ?? "Expected true.");
    }

    static void False(bool condition, string? message = null) => True(!condition, message ?? "Expected false.");

    static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
        }
    }

    static void Throws<TException>(Action action) where TException : Exception
    {
        try { action(); }
        catch (TException) { return; }
        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }

}
