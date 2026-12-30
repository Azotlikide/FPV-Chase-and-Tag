namespace FPVChaseAndTag.Networking.Transport;

public enum ConnectionDiagnosticState
{
    Connecting,
    Connected,
    Reconnecting,
    Failed,
}

/// <summary>
/// A presentation-safe snapshot. Packet loss is explicitly an estimate derived
/// from GameNetworkingSockets local connection quality, not a packet capture.
/// </summary>
public readonly record struct ConnectionDiagnosticSnapshot(
    ConnectionDiagnosticState State,
    ConnectionPath Path,
    int RoundTripMilliseconds,
    float EstimatedPacketLossPercent,
    long? TelemetryAgeMilliseconds,
    int PendingReliableBytes,
    int PendingUnreliableBytes,
    string DiagnosticCode,
    long DroppedExpiringPackets = 0,
    long RejectedReliablePackets = 0)
{
    public static ConnectionDiagnosticSnapshot Create(
        DirectConnectionMetrics metrics,
        ConnectionPath path,
        TimeSpan? telemetryAge = null,
        bool reconnecting = false,
        string? failureCode = null)
    {
        var failed = path == ConnectionPath.Failed || !string.IsNullOrEmpty(failureCode);
        var state = failed
            ? ConnectionDiagnosticState.Failed
            : metrics.Connected
                ? ConnectionDiagnosticState.Connected
                : reconnecting
                    ? ConnectionDiagnosticState.Reconnecting
                    : ConnectionDiagnosticState.Connecting;

        var quality = float.IsFinite(metrics.LocalQualityPercent)
            ? Math.Clamp(metrics.LocalQualityPercent, 0f, 100f)
            : 0f;
        long? ageMilliseconds = telemetryAge.HasValue
            ? Math.Clamp((long)Math.Max(0, telemetryAge.Value.TotalMilliseconds), 0, 86_400_000)
            : null;

        return new(
            state,
            path,
            Math.Clamp(metrics.RoundTripMilliseconds, 0, 120_000),
            100f - quality,
            ageMilliseconds,
            Math.Max(0, metrics.PendingReliableBytes),
            Math.Max(0, metrics.PendingUnreliableBytes),
            failed ? SanitizeFailureCode(failureCode) : StateCode(state),
            Math.Max(0, metrics.DroppedExpiringPackets),
            Math.Max(0, metrics.RejectedReliablePackets));
    }

    private static string StateCode(ConnectionDiagnosticState state) => state switch
    {
        ConnectionDiagnosticState.Connecting => "connecting",
        ConnectionDiagnosticState.Connected => "connected",
        ConnectionDiagnosticState.Reconnecting => "reconnecting",
        _ => "transport-failed",
    };

    private static string SanitizeFailureCode(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 64 ||
            value.Any(character =>
                !(char.IsAsciiLetterOrDigit(character) || character is '-' or '_')))
        {
            return "transport-failed";
        }

        return value;
    }
}
