using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Transport;

namespace FPVChaseAndTag.Integration;

public sealed record PrivateMatchProgress(
    string Phase,
    string Detail,
    AssistedConnectionDiagnostics? Diagnostics = null,
    PrivateMatchStateSnapshot? State = null,
    MatchConfigurationMessage? Configuration = null,
    PrivateMatchStartPresentation? StartPresentation = null,
    bool CancelStartPresentation = false,
    DroneProfileUpdateMessage? DroneProfile = null);

/// <summary>
/// UI-only projection of the host-authoritative start schedule onto the
/// process-wide Stopwatch timeline. It never changes rules or carries a
/// trajectory; consumers can compensate for Dispatcher delay by comparing the
/// absolute timestamp with StopwatchClock.
/// </summary>
public sealed record PrivateMatchStartPresentation(
    long CountdownStartStopwatchTimestamp,
    long RunningStartStopwatchTimestamp);

public sealed record PrivateMatchPlayerSnapshot(
    string ParticipantId,
    string DisplayName,
    bool IsReady,
    PlayerRole Role,
    TimeSpan CurrentEscape,
    TimeSpan BestEscape,
    TimeSpan TotalEscape)
{
    public TimeSpan LastCompletedEscape { get; init; }

    public TimeSpan RoundEscape { get; init; }

    public TimeSpan SeriesTotalEscape { get; init; }
}

public sealed record PrivateMatchStateSnapshot(
    MatchPhase Phase,
    IReadOnlyList<PrivateMatchPlayerSnapshot> Players,
    TimeSpan CountdownRemaining,
    TimeSpan RunningElapsed,
    TimeSpan? MatchRemaining,
    bool CanStart,
    AuthoritativeEvent? LastEvent)
{
    public ulong StateVersion { get; init; }

    public long HostTimelineTimestampMicroseconds { get; init; }

    public ChaseAndTagGameMode GameMode { get; init; } = ChaseAndTagGameMode.Classic;

    public IReadOnlyList<string> Hunters { get; init; } = Array.Empty<string>();

    public AuthoritativeInfectionSeriesState? InfectionSeries { get; init; }

    public bool IsInfectionIntermission => InfectionSeries is
    {
        Status: InfectionSeriesStatus.InProgress,
    } series && series.CompletedRounds == series.CurrentRound;

    public static PrivateMatchStateSnapshot FromHost(
        MatchSnapshot snapshot,
        bool canStart,
        GameEvent? lastEvent,
        InfectionSeriesSnapshot? infectionSeries = null)
    {
        var seriesPlayers = infectionSeries?.Players.ToDictionary(player => player.PlayerId);
        return new(
        snapshot.Phase,
        snapshot.Players.Select(player => new PrivateMatchPlayerSnapshot(
            player.PlayerId.Value,
            player.DisplayName,
            player.IsReady,
            player.Role,
            player.CurrentEscape,
            player.BestValidEscape,
            player.TotalActiveEscape)
        {
            LastCompletedEscape = player.LastCompletedEscape,
            RoundEscape = seriesPlayers?.GetValueOrDefault(player.PlayerId)?.RoundEscape ??
                player.TotalActiveEscape,
            SeriesTotalEscape = seriesPlayers?.GetValueOrDefault(player.PlayerId)?.SeriesTotalEscape ??
                player.TotalActiveEscape,
        }).ToArray(),
        snapshot.CountdownRemaining,
        snapshot.RunningElapsed,
        snapshot.MatchRemaining,
        canStart,
        lastEvent is null ? null : new AuthoritativeEvent(
            lastEvent.EventId,
            lastEvent.StateVersion,
            lastEvent.Kind,
            lastEvent.Actor?.Value,
            lastEvent.Target?.Value)
        {
            CaptureCountDelta = lastEvent.CaptureCountDelta,
        })
        {
            StateVersion = snapshot.StateVersion,
            GameMode = snapshot.Rules.GameMode,
            Hunters = snapshot.Hunters.Select(player => player.Value).ToArray(),
            InfectionSeries = infectionSeries is null
            ? null
            : new AuthoritativeInfectionSeriesState(
                infectionSeries.HunterOrder.Select(player => player.Value).ToArray(),
                infectionSeries.CurrentRound,
                infectionSeries.CompletedRounds,
                infectionSeries.TotalRounds,
                infectionSeries.Status,
                infectionSeries.IntermissionRemaining.Ticks,
                infectionSeries.PreparingNextRound),
        };
    }

    public static PrivateMatchStateSnapshot FromClient(AuthoritativeState state) =>
        FromClient(state, state.HostTimelineTimestampMicroseconds);

    /// <summary>
    /// Projects a received snapshot to the client's estimate of host-now. This
    /// removes wire and receive-loop age from visible countdowns and timers
    /// without ever comparing the two PCs' raw monotonic timestamps.
    /// </summary>
    public static PrivateMatchStateSnapshot FromClient(
        AuthoritativeState state,
        long estimatedHostNowMicroseconds)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentOutOfRangeException.ThrowIfNegative(estimatedHostNowMicroseconds);
        var ageTicks = ProjectedAgeTicks(
            state.HostTimelineTimestampMicroseconds,
            estimatedHostNowMicroseconds);
        var runningAgeTicks = state.Phase == MatchPhase.Running ? ageTicks : 0;
        return new PrivateMatchStateSnapshot(
            state.Phase,
            state.Players.Select(player =>
            {
                var activeAgeTicks = state.Phase == MatchPhase.Running && player.HasActiveAttempt
                    ? ageTicks
                    : 0;
                return new PrivateMatchPlayerSnapshot(
                    player.PlayerId,
                    player.DisplayName,
                    player.IsReady,
                    player.Role,
                    TimeSpan.FromTicks(SaturatingAdd(player.CurrentEscapeTicks, activeAgeTicks)),
                    TimeSpan.FromTicks(player.BestValidEscapeTicks),
                    TimeSpan.FromTicks(SaturatingAdd(player.TotalActiveEscapeTicks, activeAgeTicks)))
                {
                    LastCompletedEscape = TimeSpan.FromTicks(player.LastCompletedEscapeTicks),
                    RoundEscape = TimeSpan.FromTicks(SaturatingAdd(
                        state.InfectionSeries is null ? player.TotalActiveEscapeTicks : player.RoundEscapeTicks,
                        activeAgeTicks)),
                    SeriesTotalEscape = TimeSpan.FromTicks(SaturatingAdd(
                        state.InfectionSeries is null ? player.TotalActiveEscapeTicks : player.SeriesTotalEscapeTicks,
                        activeAgeTicks)),
                };
            }).ToArray(),
            TimeSpan.FromTicks(SaturatingSubtract(state.CountdownRemainingTicks, ageTicks)),
            TimeSpan.FromTicks(SaturatingAdd(state.RunningElapsedTicks, runningAgeTicks)),
            state.MatchRemainingTicks is { } ticks
                ? TimeSpan.FromTicks(SaturatingSubtract(ticks, runningAgeTicks))
                : null,
            state.Phase == MatchPhase.Ready,
            state.LastEvent)
        {
            StateVersion = state.StateVersion,
            HostTimelineTimestampMicroseconds = state.HostTimelineTimestampMicroseconds,
            GameMode = state.GameMode,
            Hunters = state.Hunters.ToArray(),
            InfectionSeries = state.InfectionSeries is null
                ? null
                : state.InfectionSeries with
                {
                    IntermissionRemainingTicks = SaturatingSubtract(
                        state.InfectionSeries.IntermissionRemainingTicks,
                        ageTicks),
                },
        };
    }

    private static long ProjectedAgeTicks(long snapshotMicroseconds, long estimatedHostNowMicroseconds)
    {
        if (snapshotMicroseconds < 0 || estimatedHostNowMicroseconds <= snapshotMicroseconds)
        {
            return 0;
        }

        var ageMicroseconds = (ulong)estimatedHostNowMicroseconds - (ulong)snapshotMicroseconds;
        var maximumMicroseconds = (ulong)(TimeSpan.MaxValue.Ticks / 10);
        return checked((long)Math.Min(ageMicroseconds, maximumMicroseconds) * 10);
    }

    private static long SaturatingAdd(long value, long increment) =>
        increment > 0 && value > long.MaxValue - increment ? long.MaxValue : value + increment;

    private static long SaturatingSubtract(long value, long decrement) =>
        decrement >= value ? 0 : value - decrement;
}

public sealed record PrivateMatchReport
{
    public const int CurrentSchemaVersion = 1;
    private static readonly JsonSerializerOptions s_jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public required string Side { get; init; }
    public required string Outcome { get; init; }
    public string? FailureCode { get; init; }
    public DateTimeOffset StartedAtUtc { get; init; }
    public DateTimeOffset CompletedAtUtc { get; init; }
    public string ConnectionPath { get; init; } = "Failed";
    public bool PeerAuthenticated { get; init; }
    public bool EncryptionVerified { get; init; }
    public bool RealTelemetryObserved { get; init; }
    public bool SameMapObserved { get; init; }
    public string? MapFingerprint { get; init; }
    public int LocalTelemetrySamples { get; init; }
    public int RemoteTelemetrySamples { get; init; }
    public int ClockSamples { get; init; }
    public int AuthoritativeStates { get; init; }
    public int Captures { get; init; }
    public int SpatialJumps { get; init; }
    public int Pauses { get; init; }
    public ulong FinalStateVersion { get; init; }
    public string FinalPhase { get; init; } = "Lobby";
    public int NativeRttMilliseconds { get; init; }
    public double MaximumJitterMilliseconds { get; init; }
    public double PacketLossPercent { get; init; }
    public bool TurnRelayConfigured { get; init; }

    public string ToJson() => JsonSerializer.Serialize(this, s_jsonOptions);

    public static string FingerprintMap(string? mapId)
    {
        if (string.IsNullOrWhiteSpace(mapId))
        {
            return string.Empty;
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(mapId)))[..16].ToLowerInvariant();
    }
}

internal sealed class PrivateMatchMeasurements(string side, DateTimeOffset startedAt)
{
    public string Side { get; } = side;
    public DateTimeOffset StartedAt { get; } = startedAt;
    public string Outcome { get; set; } = "incomplete";
    public string? FailureCode { get; set; }
    public bool RealTelemetryObserved { get; set; }
    public bool SameMapObserved { get; set; }
    public string? MapId { get; set; }
    public int LocalTelemetrySamples { get; set; }
    public int RemoteTelemetrySamples { get; set; }
    public int ClockSamples { get; set; }
    public int AuthoritativeStates { get; set; }
    public int Captures { get; set; }
    public int SpatialJumps { get; set; }
    public int Pauses { get; set; }
    public ulong FinalStateVersion { get; set; }
    public string FinalPhase { get; set; } = "Lobby";

    public PrivateMatchReport Build(GnsAssistedPeer? peer)
    {
        AssistedConnectionDiagnostics diagnostics;
        try
        {
            diagnostics = peer?.GetDiagnostics() ?? default;
        }
        catch (Exception exception) when (exception is ObjectDisposedException or InvalidOperationException)
        {
            diagnostics = default;
        }
        return new PrivateMatchReport
        {
            Side = Side,
            Outcome = Outcome,
            FailureCode = FailureCode,
            StartedAtUtc = StartedAt,
            CompletedAtUtc = DateTimeOffset.UtcNow,
            ConnectionPath = diagnostics.Connected ? diagnostics.Path.ToString() : ConnectionPath.Failed.ToString(),
            PeerAuthenticated = peer?.SecurityVerified == true,
            EncryptionVerified = peer?.SecurityVerified == true,
            RealTelemetryObserved = RealTelemetryObserved,
            SameMapObserved = SameMapObserved,
            MapFingerprint = string.IsNullOrEmpty(MapId) ? null : PrivateMatchReport.FingerprintMap(MapId),
            LocalTelemetrySamples = LocalTelemetrySamples,
            RemoteTelemetrySamples = RemoteTelemetrySamples,
            ClockSamples = ClockSamples,
            AuthoritativeStates = AuthoritativeStates,
            Captures = Captures,
            SpatialJumps = SpatialJumps,
            Pauses = Pauses,
            FinalStateVersion = FinalStateVersion,
            FinalPhase = FinalPhase,
            NativeRttMilliseconds = diagnostics.RoundTripMilliseconds,
            MaximumJitterMilliseconds = diagnostics.MaximumJitterMicroseconds / 1_000d,
            PacketLossPercent = Math.Clamp(100d - diagnostics.LocalQualityPercent, 0d, 100d),
            TurnRelayConfigured = false,
        };
    }
}
