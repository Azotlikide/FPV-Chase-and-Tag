using System.Security.Cryptography;
using System.Diagnostics;
using System.Threading.Channels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.Integration;

public sealed partial class PrivateMatchHostSession : IAsyncDisposable
{
    private const int RequiredClockSamples = 4;
    private const long StateBroadcastIntervalMicroseconds = 100_000;
    internal const long ConnectionDiagnosticsIntervalMicroseconds = 500_000;
    internal const long ConnectionStageTimeoutMicroseconds = 60_000_000;
    internal const long PeerIdleTimeoutMicroseconds = 30_000_000;
    private const long StateAcknowledgementRetryMicroseconds = 1_000_000;
    private const int MaximumStateDeliveryAttempts = 4;
    private const int MaximumProtocolViolations = 16;
    internal static readonly TimeSpan MaximumNetworkPollInterval = TimeSpan.FromMilliseconds(16);
    private readonly GnsAssistedPeer _peer;
    private readonly string _sessionId;
    private readonly string _matchId;
    private readonly string _hostDisplayName;
    private readonly string? _hostAvatarBase64;
    private readonly ChaseAndTagRules _rules;
    private readonly string _initialHunterId;
    private readonly IProgress<PrivateMatchProgress>? _progress;
    private readonly PrivateMatchDiagnosticTrace? _diagnostics;
    private ulong _sendSequence;
    private bool _disposed;

    private PrivateMatchHostSession(
        GnsAssistedPeer peer,
        string sessionId,
        string matchId,
        string hostDisplayName,
        string? hostAvatarBase64,
        ChaseAndTagRules rules,
        string initialHunterId,
        string invitationCode,
        string invitationLink,
        DateTimeOffset invitationExpiresAtUtc,
        IProgress<PrivateMatchProgress>? progress,
        PrivateMatchDiagnosticTrace? diagnostics)
    {
        _peer = peer;
        _sessionId = sessionId;
        _matchId = matchId;
        _hostDisplayName = hostDisplayName;
        _hostAvatarBase64 = hostAvatarBase64;
        _rules = rules;
        _initialHunterId = initialHunterId;
        InvitationCode = invitationCode;
        InvitationLink = invitationLink;
        InvitationExpiresAtUtc = invitationExpiresAtUtc.ToUniversalTime();
        _progress = progress;
        _diagnostics = diagnostics;
    }

    public string InvitationCode { get; }
    public string InvitationLink { get; }
    public DateTimeOffset InvitationExpiresAtUtc { get; }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        await _peer.DisposeAsync().ConfigureAwait(false);
    }

    internal static string SafeFailure(Exception exception, GnsAssistedPeer peer)
    {
        if (peer.FailureCode is { Length: > 0 } failure)
        {
            return SanitizeTransportFailure(failure);
        }
        return SanitizeSessionFailure(exception);
    }

    internal static string SanitizeSessionFailure(Exception exception) => exception.Message switch
    {
        "local-telemetry-timeout" => "local-telemetry-timeout",
        "secure-connection-timeout" => "secure-connection-timeout",
        "configuration-timeout" => "configuration-timeout",
        "peer-idle-timeout" => "peer-idle-timeout",
        "group-participant-disconnected" => "group-participant-disconnected",
        "transport-send-failed" => "transport-send-failed",
        "protocol-violation-budget-exceeded" => "protocol-violation-budget-exceeded",
        "join-acceptance-rejected" => "join-acceptance-rejected",
        "configuration-rejected" => "configuration-rejected",
        "The received lobby configuration cannot replace the active match configuration." =>
            "configuration-update-rejected",
        "No accepted clock sample is available." => "clock-sync-unavailable",
        "The local monotonic clock moved backwards." => "clock-monotonic-rollback",
        "clock-sync-timeout" => "clock-sync-timeout",
        "clock-sync-rejected" => "clock-sync-rejected",
        "start-schedule-rejected" => "start-schedule-rejected",
        "start-cancellation-rejected" => "start-cancellation-rejected",
        "role-transition-schedule-rejected" => "role-transition-schedule-rejected",
        "role-transition-commit-rejected" => "role-transition-commit-rejected",
        "role-transition-cancellation-rejected" => "role-transition-cancellation-rejected",
        "role-transition-state-revealed-early" => "role-transition-state-revealed-early",
        "role-transition-state-rejected" => "role-transition-state-rejected",
        "role-transition-state-incoherent" => "role-transition-state-incoherent",
        "role-transition-state-buffer-conflict" => "role-transition-state-buffer-conflict",
        "role-transition-capture-missing" => "role-transition-capture-missing",
        "state-rejected" => "state-rejected",
        "secure-join-rejected" => "secure-join-rejected",
        "secure-join-session-mismatch" => "secure-join-session-mismatch",
        "secure-join-match-mismatch" => "secure-join-match-mismatch",
        "secure-join-participant-mismatch" => "secure-join-participant-mismatch",
        "secure-join-conflict" => "secure-join-conflict",
        "drone-profile-identity-mismatch" => "drone-profile-identity-mismatch",
        "private-match-real-telemetry-required" => "real-telemetry-required",
        "real-match-evidence-incomplete" => "real-match-evidence-incomplete",
        _ => exception is FormatException or ArgumentException ? "invalid-input" : "private-match-failed",
    };

    internal static bool ShouldCloseAfterCompletedMatch(PrivateMatchSessionControl control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return !control.KeepConnectionOpenAfterMatch;
    }

    internal static void MarkCancelledIfIncomplete(PrivateMatchMeasurements measurements)
    {
        ArgumentNullException.ThrowIfNull(measurements);
        if (!string.Equals(measurements.Outcome, "incomplete", StringComparison.Ordinal))
        {
            return;
        }

        measurements.Outcome = "cancelled";
        measurements.FailureCode = "cancelled";
    }

    internal static void FinalizeRuntimeForSessionEnd(
        PrivateMatchMeasurements measurements,
        PrivateMatchHostRuntime runtime)
    {
        ArgumentNullException.ThrowIfNull(measurements);
        ArgumentNullException.ThrowIfNull(runtime);
        if (runtime.Snapshot.Phase is MatchPhase.Countdown or MatchPhase.Running or MatchPhase.Paused)
        {
            runtime.Finish();
        }
        UpdateMeasurements(measurements, runtime);
    }

    internal static string SanitizeTransportFailure(string failure) => failure switch
    {
        "ice-direct-timeout-no-turn" or
        "ice-direct-failed-no-turn" or
        "room-expired" or
        "room-unavailable" or
        "connection-stale" or
        "invalid-signal" or
        "peer-already-connected" or
        "rate-limited" or
        "signal-replay" or
        "target-backpressure" or
        "target-not-authorized" or
        "target-unavailable" or
        "unauthorized" or
        "signaling-closed" or
        "signaling-send-failed" or
        "signaling-receive-failed" or
        "signaling-request-rejected" or
        "signaling-invalid-message-type" or
        "signaling-invalid-envelope" or
        "signal-envelope-too-large" or
        "native-signal-rejected" or
        "connection-closed" => failure,
        _ => "connection-failed",
    };
}
