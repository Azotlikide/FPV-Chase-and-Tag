using System.Net;
using System.Text.Json;
using FPVChaseAndTag.Networking.Transport;

namespace FPVChaseAndTag.Networking.Testing;

public sealed record NetworkTestReport(
    int SchemaVersion,
    string Application,
    string Role,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset FinishedAtUtc,
    string Outcome,
    string SignalingHost,
    string Transport,
    string InitialConnectionPath,
    string ReconnectedPath,
    bool PeerAuthenticated,
    bool EncryptionVerified,
    int ReliableSent,
    int ReliableAcknowledged,
    int UnreliableSent,
    int UnreliableAcknowledged,
    double UnreliableRoundTripLossPercent,
    double ApplicationRttAverageMilliseconds,
    double ApplicationRttP95Milliseconds,
    int NativeRttMilliseconds,
    double MaximumJitterMilliseconds,
    int ClockSamples,
    double ClockRoundTripMilliseconds,
    double ClockOffsetMilliseconds,
    bool CaptureEventSimulated,
    bool CaptureRoleChangeVerified,
    bool ReconnectionVerified,
    bool TurnRelayConfigured,
    string FailureCode,
    IReadOnlyList<string> Notes)
{
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    public string ToJson() => JsonSerializer.Serialize(this, s_json);

    public static string RedactSignalingHost(Uri endpoint) =>
        IPAddress.TryParse(endpoint.Host, out _) ? "<ip-redacted>" : endpoint.IdnHost.ToLowerInvariant();
}

public readonly record struct NetworkTestProgress(
    string Stage,
    string Detail,
    AssistedConnectionDiagnostics? Diagnostics = null);
