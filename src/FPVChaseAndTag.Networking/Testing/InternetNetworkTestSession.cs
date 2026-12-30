using System.Diagnostics;
using System.Numerics;
using System.Security.Cryptography;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Networking.Transport;

namespace FPVChaseAndTag.Networking.Testing;

public sealed class InternetNetworkTestHost : IAsyncDisposable
{
    private const int ReliableProbeCount = 8;
    private const int UnreliableProbeCount = 100;
    private const int ClockSampleCount = 7;
    private readonly List<GnsAssistedPeer> _peers = [];
    private readonly Uri _signalingEndpoint;
    private readonly string _creationKey;
    private readonly AssistedTransportOptions _transportOptions;
    private readonly bool _allowInsecureLoopback;
    private readonly IProgress<NetworkTestProgress>? _progress;
    private readonly DateTimeOffset _startedAt = DateTimeOffset.UtcNow;
    private readonly string _testId;
    private GnsAssistedPeer _peer;
    private ulong _sendSequence;
    private bool _disposed;

    private InternetNetworkTestHost(
        Uri signalingEndpoint,
        string creationKey,
        AssistedTransportOptions transportOptions,
        bool allowInsecureLoopback,
        IProgress<NetworkTestProgress>? progress,
        string testId,
        GnsAssistedPeer peer,
        string invitationCode,
        string invitationLink)
    {
        _signalingEndpoint = signalingEndpoint;
        _creationKey = creationKey;
        _transportOptions = transportOptions;
        _allowInsecureLoopback = allowInsecureLoopback;
        _progress = progress;
        _testId = testId;
        _peer = peer;
        _peers.Add(peer);
        InvitationCode = invitationCode;
        InvitationLink = invitationLink;
    }

    public string InvitationCode { get; }
    public string InvitationLink { get; }

    public static async Task<InternetNetworkTestHost> CreateAsync(
        Uri signalingEndpoint,
        string creationKey,
        AssistedTransportOptions? transportOptions = null,
        bool allowInsecureLoopback = false,
        IProgress<NetworkTestProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        transportOptions ??= AssistedTransportOptions.InternetDirectOnly;
        transportOptions.Validate();
        var testId = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        progress?.Report(new NetworkTestProgress("creating-room", "creating-secure-room"));
        var peer = await GnsAssistedPeer.CreateHostAsync(
            signalingEndpoint,
            creationKey,
            TimeSpan.FromMinutes(10),
            allowInsecureLoopback,
            transportOptions,
            cancellationToken).ConfigureAwait(false);
        try
        {
            var invitation = peer.Invitation ?? throw new InvalidOperationException("invitation-missing");
            var code = NetworkTestInvitationCode.Create(testId, invitation, transportOptions);
            var link = NetworkTestInvitationCode.CreateShareLink(code, signalingEndpoint);
            progress?.Report(new NetworkTestProgress("invitation-ready", "invitation-ready"));
            return new InternetNetworkTestHost(
                signalingEndpoint,
                creationKey,
                transportOptions,
                allowInsecureLoopback,
                progress,
                testId,
                peer,
                code,
                link);
        }
        catch
        {
            await peer.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public async Task<NetworkTestReport> RunAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var measurements = new TestMeasurements("host", _startedAt, _signalingEndpoint);
        try
        {
            await WaitForConnectedAsync(_peer, measurements, cancellationToken).ConfigureAwait(false);
            measurements.InitialPath = _peer.GetDiagnostics().Path.ToString();
            measurements.PeerAuthenticated = _peer.SecurityVerified;
            measurements.EncryptionVerified = _peer.SecurityVerified;

            Send(_peer, NetworkTestMessageType.Hello, reliable: true, code: "hello");
            _ = await WaitForAsync(_peer, NetworkTestMessageType.HelloAcknowledgement, measurements, cancellationToken)
                .ConfigureAwait(false);

            await RunClockSynchronizationAsync(measurements, cancellationToken).ConfigureAwait(false);
            await RunReliableProbesAsync(measurements, cancellationToken).ConfigureAwait(false);
            await RunUnreliableProbesAsync(measurements, cancellationToken).ConfigureAwait(false);
            await RunCaptureSimulationAsync(measurements, cancellationToken).ConfigureAwait(false);
            await RunReconnectAsync(measurements, cancellationToken).ConfigureAwait(false);

            Send(_peer, NetworkTestMessageType.Complete, reliable: true, code: "complete");
            measurements.Outcome = "passed";
            _progress?.Report(new NetworkTestProgress("complete", "all-tests-passed", _peer.GetDiagnostics()));
        }
        catch (OperationCanceledException)
        {
            measurements.Outcome = "cancelled";
            measurements.FailureCode = "cancelled";
        }
        catch (Exception exception)
        {
            measurements.Outcome = "failed";
            measurements.FailureCode = SafeFailure(exception, _peer);
            _progress?.Report(new NetworkTestProgress("failed", measurements.FailureCode, SafeDiagnostics(_peer)));
        }
        return measurements.Build();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        foreach (var peer in _peers.AsEnumerable().Reverse())
        {
            await peer.DisposeAsync().ConfigureAwait(false);
        }
        _peers.Clear();
    }

    private async Task RunClockSynchronizationAsync(TestMeasurements measurements, CancellationToken cancellationToken)
    {
        var samples = new List<ClockSynchronizationSample>(ClockSampleCount);
        for (var index = 0; index < ClockSampleCount; index++)
        {
            var hostSend = _peer.NowMicroseconds;
            Send(_peer, NetworkTestMessageType.TimeRequest, true, timestamp: hostSend);
            var response = await WaitForAsync(
                _peer,
                NetworkTestMessageType.TimeResponse,
                measurements,
                cancellationToken,
                message => message.AuxiliaryTimestampOne == hostSend).ConfigureAwait(false);
            var hostReceive = _peer.NowMicroseconds;
            try
            {
                samples.Add(MonotonicClockSynchronization.EstimateSample(
                    hostSend,
                    response.AuxiliaryTimestampTwo,
                    response.TimestampMicroseconds,
                    hostReceive));
            }
            catch (ArgumentOutOfRangeException)
            {
                throw new InvalidOperationException("clock-response-invalid");
            }
            await Task.Delay(5, cancellationToken).ConfigureAwait(false);
        }

        var best = MonotonicClockSynchronization.SelectBest(samples);
        measurements.ClockSamples = samples.Count;
        measurements.ClockRoundTripMilliseconds = best.RoundTripMicroseconds / 1_000d;
        measurements.ClockOffsetMilliseconds = best.OffsetMicroseconds / 1_000d;
        Send(
            _peer,
            NetworkTestMessageType.TimeResult,
            true,
            code: $"clock:{best.RoundTripMicroseconds}:{best.OffsetMicroseconds}");
        _progress?.Report(new NetworkTestProgress("clock", "clock-synchronized", _peer.GetDiagnostics()));
    }

    private async Task RunReliableProbesAsync(TestMeasurements measurements, CancellationToken cancellationToken)
    {
        for (var index = 0; index < ReliableProbeCount; index++)
        {
            var sentAt = _peer.NowMicroseconds;
            var payload = Convert.ToBase64String(RandomNumberGenerator.GetBytes(1_024));
            var sequence = Send(_peer, NetworkTestMessageType.ReliableProbe, true, sentAt, payloadBase64: payload);
            measurements.ReliableSent++;
            var acknowledgement = await WaitForAsync(
                _peer,
                NetworkTestMessageType.ReliableAcknowledgement,
                measurements,
                cancellationToken,
                message => message.Sequence == sequence).ConfigureAwait(false);
            if (!string.Equals(acknowledgement.Code, NetworkTestWireProtocol.HashPayload(payload), StringComparison.Ordinal))
            {
                throw new InvalidOperationException("reliable-payload-mismatch");
            }
            measurements.ReliableAcknowledged++;
            measurements.ApplicationRoundTrips.Add((_peer.NowMicroseconds - sentAt) / 1_000d);
        }
        _progress?.Report(new NetworkTestProgress("reliable", "reliable-probes-passed", _peer.GetDiagnostics()));
    }

    private async Task RunUnreliableProbesAsync(TestMeasurements measurements, CancellationToken cancellationToken)
    {
        var outstanding = new Dictionary<ulong, string>();
        for (var index = 0; index < UnreliableProbeCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var payload = Convert.ToBase64String(RandomNumberGenerator.GetBytes(256));
            var sequence = Send(
                _peer,
                NetworkTestMessageType.UnreliableProbe,
                reliable: false,
                timestamp: _peer.NowMicroseconds,
                payloadBase64: payload);
            outstanding.Add(sequence, NetworkTestWireProtocol.HashPayload(payload));
            measurements.UnreliableSent++;
            DrainUnreliableAcknowledgements(_peer, outstanding, measurements);
            await Task.Delay(15, cancellationToken).ConfigureAwait(false);
        }

        var deadline = Stopwatch.GetTimestamp() + (long)(Stopwatch.Frequency * 1.5);
        while (outstanding.Count != 0 && Stopwatch.GetTimestamp() < deadline)
        {
            _peer.Poll();
            measurements.Sample(_peer.GetDiagnostics());
            DrainUnreliableAcknowledgements(_peer, outstanding, measurements);
            await Task.Delay(5, cancellationToken).ConfigureAwait(false);
        }
        measurements.UnreliableLossPercent = measurements.UnreliableSent == 0
            ? 100
            : 100d * (measurements.UnreliableSent - measurements.UnreliableAcknowledged) / measurements.UnreliableSent;
        if (measurements.UnreliableAcknowledged == 0)
        {
            throw new InvalidOperationException("unreliable-exchange-failed");
        }
        _progress?.Report(new NetworkTestProgress("unreliable", "unreliable-probes-complete", _peer.GetDiagnostics()));
    }

    private async Task RunCaptureSimulationAsync(TestMeasurements measurements, CancellationToken cancellationToken)
    {
        var capture = SimulateCapture();
        if (!capture.RoleChanged)
        {
            throw new InvalidOperationException("capture-simulation-failed");
        }
        Send(_peer, NetworkTestMessageType.CaptureEvent, true, code: capture.Code);
        var acknowledgement = await WaitForAsync(
            _peer,
            NetworkTestMessageType.CaptureAcknowledgement,
            measurements,
            cancellationToken).ConfigureAwait(false);
        if (!string.Equals(acknowledgement.Code, capture.Code, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("capture-acknowledgement-invalid");
        }
        measurements.CaptureEventSimulated = true;
        measurements.CaptureRoleChangeVerified = true;
        _progress?.Report(new NetworkTestProgress("capture", "capture-role-change-verified", _peer.GetDiagnostics()));
    }

    private async Task RunReconnectAsync(TestMeasurements measurements, CancellationToken cancellationToken)
    {
        _progress?.Report(new NetworkTestProgress("reconnecting", "preparing-fresh-invitation", _peer.GetDiagnostics()));
        using var preparation = await GnsAssistedPeer.PrepareHostAsync(
            _signalingEndpoint,
            _creationKey,
            TimeSpan.FromMinutes(5),
            _allowInsecureLoopback,
            _transportOptions,
            cancellationToken).ConfigureAwait(false);
        var nextInvitation = preparation.Invitation;
        var code = NetworkTestInvitationCode.Create(_testId, nextInvitation, _transportOptions);
        Send(_peer, NetworkTestMessageType.ReconnectOffer, true, invitationCode: code);
        _ = await WaitForAsync(
            _peer,
            NetworkTestMessageType.Goodbye,
            measurements,
            cancellationToken,
            message => string.Equals(message.Code, "reconnect-ready", StringComparison.Ordinal)).ConfigureAwait(false);

        await _peer.DisposeAsync().ConfigureAwait(false);
        _peers.Remove(_peer);
        var nextPeer = await preparation.ActivateAsync(cancellationToken).ConfigureAwait(false);
        _peers.Add(nextPeer);
        await WaitForConnectedAsync(nextPeer, measurements, cancellationToken).ConfigureAwait(false);
        _peer = nextPeer;
        _ = await WaitForAsync(_peer, NetworkTestMessageType.ReconnectAcknowledgement, measurements, cancellationToken)
            .ConfigureAwait(false);
        measurements.ReconnectionVerified = true;
        measurements.ReconnectedPath = _peer.GetDiagnostics().Path.ToString();
        _progress?.Report(new NetworkTestProgress("reconnected", "reconnection-verified", _peer.GetDiagnostics()));
    }

    private static void DrainUnreliableAcknowledgements(
        GnsAssistedPeer peer,
        Dictionary<ulong, string> outstanding,
        TestMeasurements measurements)
    {
        peer.Poll();
        while (peer.TryReceive(out var packet))
        {
            if (NetworkTestWireProtocol.TryDecode(packet.Data, out var message, out _) &&
                message!.Type == NetworkTestMessageType.UnreliableAcknowledgement &&
                outstanding.TryGetValue(message.Sequence, out var expectedHash))
            {
                if (!string.Equals(message.Code, expectedHash, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("unreliable-payload-mismatch");
                }
                outstanding.Remove(message.Sequence);
                measurements.UnreliableAcknowledged++;
            }
        }
        measurements.Sample(peer.GetDiagnostics());
    }

    private ulong Send(
        GnsAssistedPeer peer,
        NetworkTestMessageType type,
        bool reliable,
        long? timestamp = null,
        string? code = null,
        string? payloadBase64 = null,
        string? invitationCode = null)
    {
        var sequence = ++_sendSequence;
        var message = new NetworkTestWireMessage(
            NetworkTestWireProtocol.CurrentVersion,
            type,
            _testId,
            sequence,
            timestamp ?? peer.NowMicroseconds,
            0,
            0,
            code,
            payloadBase64,
            invitationCode);
        SendMessage(peer, message, reliable);
        return sequence;
    }

    private static (string Code, bool RoleChanged) SimulateCapture()
    {
        var clock = new ManualTestClock();
        var rules = new ChaseAndTagRules
        {
            InitialCountdown = TimeSpan.Zero,
            CaptureRadiusMeters = 1,
            RearmDistanceMeters = 2,
            RecaptureProtection = TimeSpan.FromSeconds(3),
            MatchDuration = TimeSpan.FromMinutes(1),
        };
        var engine = new ChaseAndTagEngine("NETWORK-TEST", new PlayerId("HOST"), rules, clock);
        engine.AddPlayer(new PlayerId("HOST"), "Host");
        engine.AddPlayer(new PlayerId("CLIENT"), "Client");
        engine.SetReady(new PlayerId("HOST"), true);
        engine.SetReady(new PlayerId("CLIENT"), true);
        engine.SubmitFrame([
            Position("HOST", -5),
            Position("CLIENT", 0),
        ]);
        engine.Start(new PlayerId("HOST"));
        clock.Advance(TimeSpan.FromMilliseconds(100));
        engine.SubmitFrame([
            Position("HOST", 5),
            Position("CLIENT", 0),
        ]);
        var snapshot = engine.GetSnapshot();
        var capture = engine.Events.LastOrDefault(item => item.Kind == GameEventKind.Capture);
        return ("capture:HOST:CLIENT:role-swap", capture is not null && snapshot.Hunter == new PlayerId("CLIENT"));
    }

    private static PlayerPositionUpdate Position(string player, float x) => new(
        new PlayerId(player),
        new Vector3(x, 0, 0),
        true,
        "NETWORK-TEST-MAP",
        1);

    private sealed class ManualTestClock : IMonotonicClock
    {
        private long _ticks;
        public long GetTimestamp() => _ticks;
        public TimeSpan GetElapsedTime(long startingTimestamp, long endingTimestamp) =>
            TimeSpan.FromTicks(endingTimestamp - startingTimestamp);
        public void Advance(TimeSpan elapsed) => _ticks = checked(_ticks + elapsed.Ticks);
    }

    internal static async Task WaitForConnectedAsync(
        GnsAssistedPeer peer,
        TestMeasurements measurements,
        CancellationToken cancellationToken)
    {
        var deadline = Stopwatch.GetTimestamp() + 60L * Stopwatch.Frequency;
        while (Stopwatch.GetTimestamp() < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            peer.Poll();
            var diagnostics = peer.GetDiagnostics();
            measurements.Sample(diagnostics);
            if (peer.SecurityVerified && peer.Connected)
            {
                return;
            }
            if (!string.IsNullOrEmpty(peer.FailureCode))
            {
                throw new InvalidOperationException(peer.FailureCode);
            }
            await Task.Delay(5, cancellationToken).ConfigureAwait(false);
        }
        throw new TimeoutException("ice-direct-timeout-no-turn");
    }

    internal static async Task<NetworkTestWireMessage> WaitForAsync(
        GnsAssistedPeer peer,
        NetworkTestMessageType type,
        TestMeasurements measurements,
        CancellationToken cancellationToken,
        Func<NetworkTestWireMessage, bool>? predicate = null)
    {
        var deadline = Stopwatch.GetTimestamp() + 15L * Stopwatch.Frequency;
        while (Stopwatch.GetTimestamp() < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            peer.Poll();
            while (peer.TryReceive(out var packet))
            {
                if (!NetworkTestWireProtocol.TryDecode(packet.Data, out var message, out _))
                {
                    throw new InvalidOperationException("invalid-peer-message");
                }
                if (message!.Type == type && (predicate is null || predicate(message)))
                {
                    measurements.Sample(peer.GetDiagnostics());
                    return message;
                }
            }
            measurements.Sample(peer.GetDiagnostics());
            if (!string.IsNullOrEmpty(peer.FailureCode))
            {
                throw new InvalidOperationException(peer.FailureCode);
            }
            await Task.Delay(3, cancellationToken).ConfigureAwait(false);
        }
        throw new TimeoutException($"message-timeout-{type.ToString().ToLowerInvariant()}");
    }

    internal static void SendMessage(GnsAssistedPeer peer, NetworkTestWireMessage message, bool reliable)
    {
        var bytes = NetworkTestWireProtocol.Encode(message);
        try
        {
            if (!peer.TrySend(bytes, reliable))
            {
                throw new InvalidOperationException("native-send-rejected");
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    internal static AssistedConnectionDiagnostics? SafeDiagnostics(GnsAssistedPeer peer)
    {
        try
        {
            return peer.GetDiagnostics();
        }
        catch (Exception)
        {
            return null;
        }
    }

    internal static string SafeFailure(Exception exception, GnsAssistedPeer peer)
    {
        if (string.Equals(peer.FailureCode, "connection-closed", StringComparison.Ordinal) &&
            peer.NativeDiagnosticCode?.EndsWith("-ice", StringComparison.Ordinal) == true)
        {
            return "ice-direct-failed-no-turn";
        }
        if (!string.IsNullOrEmpty(peer.FailureCode))
        {
            return SanitizeCode(peer.FailureCode);
        }
        if (exception is TimeoutException)
        {
            return exception.Message.Contains("ice-direct", StringComparison.Ordinal)
                ? "ice-direct-timeout-no-turn"
                : "test-timeout";
        }
        return SanitizeCode(exception.Message);
    }

    private static string SanitizeCode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 96 ||
            value.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '-' and not '_'))
        {
            return "test-failed";
        }
        return value;
    }

    internal sealed class TestMeasurements(string role, DateTimeOffset startedAt, Uri endpoint)
    {
        public string Role { get; } = role;
        public DateTimeOffset StartedAt { get; } = startedAt;
        public Uri Endpoint { get; } = endpoint;
        public string Outcome { get; set; } = "failed";
        public string InitialPath { get; set; } = ConnectionPath.Failed.ToString();
        public string ReconnectedPath { get; set; } = ConnectionPath.Failed.ToString();
        public bool PeerAuthenticated { get; set; }
        public bool EncryptionVerified { get; set; }
        public int ReliableSent { get; set; }
        public int ReliableAcknowledged { get; set; }
        public int UnreliableSent { get; set; }
        public int UnreliableAcknowledged { get; set; }
        public double UnreliableLossPercent { get; set; }
        public List<double> ApplicationRoundTrips { get; } = [];
        public int NativeRttMilliseconds { get; set; }
        public double MaximumJitterMilliseconds { get; set; }
        public int ClockSamples { get; set; }
        public double ClockRoundTripMilliseconds { get; set; }
        public double ClockOffsetMilliseconds { get; set; }
        public bool CaptureEventSimulated { get; set; }
        public bool CaptureRoleChangeVerified { get; set; }
        public bool ReconnectionVerified { get; set; }
        public string FailureCode { get; set; } = "none";

        public void Sample(AssistedConnectionDiagnostics diagnostics)
        {
            NativeRttMilliseconds = Math.Max(NativeRttMilliseconds, diagnostics.RoundTripMilliseconds);
            MaximumJitterMilliseconds = Math.Max(
                MaximumJitterMilliseconds,
                diagnostics.MaximumJitterMicroseconds / 1_000d);
        }

        public NetworkTestReport Build()
        {
            var ordered = ApplicationRoundTrips.Order().ToArray();
            var average = ordered.Length == 0 ? 0 : ordered.Average();
            var p95 = ordered.Length == 0 ? 0 : ordered[(int)Math.Ceiling(ordered.Length * 0.95) - 1];
            return new NetworkTestReport(
                1,
                "FPV Chase & Tag — Network Test",
                Role,
                StartedAt,
                DateTimeOffset.UtcNow,
                Outcome,
                NetworkTestReport.RedactSignalingHost(Endpoint),
                "GameNetworkingSockets ICE custom signaling; authenticated and encrypted",
                InitialPath,
                ReconnectedPath,
                PeerAuthenticated,
                EncryptionVerified,
                ReliableSent,
                ReliableAcknowledged,
                UnreliableSent,
                UnreliableAcknowledged,
                Math.Round(UnreliableLossPercent, 3),
                Math.Round(average, 3),
                Math.Round(p95, 3),
                NativeRttMilliseconds,
                Math.Round(MaximumJitterMilliseconds, 3),
                ClockSamples,
                Math.Round(ClockRoundTripMilliseconds, 3),
                Math.Round(ClockOffsetMilliseconds, 3),
                CaptureEventSimulated,
                CaptureRoleChangeVerified,
                ReconnectionVerified,
                false,
                FailureCode,
                [
                    "SIMULATION / DEMO: no Uncrashed process or telemetry is used.",
                    "The signaling service carries only GNS rendezvous messages.",
                    "TURN is not configured; restrictive NAT must fail instead of being mislabeled as direct P2P.",
                    "Clock offset maps two independent monotonic clocks; it is not wall-clock skew.",
                    "No public IP address, peer identity, invitation secret, user name, or local path is included.",
                ]);
        }
    }
}

public static class InternetNetworkTestClient
{
    public static async Task<NetworkTestReport> RunAsync(
        string invitationText,
        bool allowInsecureLoopback = false,
        IProgress<NetworkTestProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        using var invitation = NetworkTestInvitationCode.Parse(invitationText, allowInsecureLoopback);
        var endpoint = new UriBuilder(invitation.TransportInvitation.SignalingWebSocketUri)
        {
            Scheme = invitation.TransportInvitation.SignalingWebSocketUri.Scheme == "wss" ? "https" : "http",
            Path = "/",
            Query = string.Empty,
            Fragment = string.Empty,
        }.Uri;
        var measurements = new InternetNetworkTestHost.TestMeasurements("client", DateTimeOffset.UtcNow, endpoint);
        var peers = new List<GnsAssistedPeer>();
        GnsAssistedPeer? peer = null;
        ulong sendSequence = 0;
        try
        {
            progress?.Report(new NetworkTestProgress("connecting", "connecting-ice"));
            peer = await GnsAssistedPeer.ConnectClientAsync(
                invitation.TransportInvitation,
                invitation.TransportOptions,
                cancellationToken).ConfigureAwait(false);
            peers.Add(peer);
            await InternetNetworkTestHost.WaitForConnectedAsync(peer, measurements, cancellationToken).ConfigureAwait(false);
            measurements.InitialPath = peer.GetDiagnostics().Path.ToString();
            measurements.PeerAuthenticated = peer.SecurityVerified;
            measurements.EncryptionVerified = peer.SecurityVerified;
            progress?.Report(new NetworkTestProgress("connected", "secure-peer-connected", peer.GetDiagnostics()));

            var deadline = Stopwatch.GetTimestamp() + 180L * Stopwatch.Frequency;
            while (Stopwatch.GetTimestamp() < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();
                peer.Poll();
                while (peer.TryReceive(out var packet))
                {
                    if (!NetworkTestWireProtocol.TryDecode(packet.Data, out var message, out _) ||
                        !string.Equals(message!.TestId, invitation.TestId, StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException("invalid-peer-message");
                    }

                    switch (message.Type)
                    {
                        case NetworkTestMessageType.Hello:
                            Send(NetworkTestMessageType.HelloAcknowledgement, true, message.Sequence, code: "hello");
                            break;
                        case NetworkTestMessageType.TimeRequest:
                            var clientReceive = peer.NowMicroseconds;
                            Send(
                                NetworkTestMessageType.TimeResponse,
                                true,
                                message.Sequence,
                                timestamp: peer.NowMicroseconds,
                                auxiliaryOne: message.TimestampMicroseconds,
                                auxiliaryTwo: clientReceive);
                            measurements.ClockSamples++;
                            if (measurements.ClockSamples > 32)
                            {
                                throw new InvalidOperationException("clock-sample-limit-exceeded");
                            }
                            break;
                        case NetworkTestMessageType.TimeResult:
                            var clockParts = message.Code?.Split(':', StringSplitOptions.None);
                            if (clockParts is not ["clock", var roundTripText, var offsetText] ||
                                !long.TryParse(roundTripText, out var roundTripMicroseconds) ||
                                !long.TryParse(offsetText, out var offsetMicroseconds) ||
                                roundTripMicroseconds is < 0 or > 5_000_000)
                            {
                                throw new InvalidOperationException("clock-result-invalid");
                            }
                            measurements.ClockRoundTripMilliseconds = roundTripMicroseconds / 1_000d;
                            measurements.ClockOffsetMilliseconds = offsetMicroseconds / 1_000d;
                            progress?.Report(new NetworkTestProgress("clock", "clock-synchronized", peer.GetDiagnostics()));
                            break;
                        case NetworkTestMessageType.ReliableProbe:
                            measurements.ReliableSent++;
                            Send(
                                NetworkTestMessageType.ReliableAcknowledgement,
                                true,
                                message.Sequence,
                                code: NetworkTestWireProtocol.HashPayload(message.PayloadBase64));
                            measurements.ReliableAcknowledged++;
                            break;
                        case NetworkTestMessageType.UnreliableProbe:
                            measurements.UnreliableSent++;
                            Send(
                                NetworkTestMessageType.UnreliableAcknowledgement,
                                false,
                                message.Sequence,
                                code: NetworkTestWireProtocol.HashPayload(message.PayloadBase64));
                            measurements.UnreliableAcknowledged++;
                            break;
                        case NetworkTestMessageType.CaptureEvent:
                            if (!string.Equals(message.Code, "capture:HOST:CLIENT:role-swap", StringComparison.Ordinal))
                            {
                                throw new InvalidOperationException("capture-event-invalid");
                            }
                            measurements.CaptureEventSimulated = true;
                            measurements.CaptureRoleChangeVerified = true;
                            Send(NetworkTestMessageType.CaptureAcknowledgement, true, message.Sequence, code: message.Code);
                            progress?.Report(new NetworkTestProgress("capture", "capture-role-change-verified", peer.GetDiagnostics()));
                            break;
                        case NetworkTestMessageType.ReconnectOffer:
                            using (var reconnectInvitation = NetworkTestInvitationCode.Parse(
                                       message.InvitationCode!,
                                       allowInsecureLoopback))
                            {
                                if (!string.Equals(reconnectInvitation.TestId, invitation.TestId, StringComparison.Ordinal))
                                {
                                    throw new InvalidOperationException("reconnect-test-id-mismatch");
                                }
                                Send(NetworkTestMessageType.Goodbye, true, message.Sequence, code: "reconnect-ready");
                                await Task.Delay(150, cancellationToken).ConfigureAwait(false);
                                await peer.DisposeAsync().ConfigureAwait(false);
                                peers.Remove(peer);
                                progress?.Report(new NetworkTestProgress("reconnecting", "old-connection-closed"));
                                peer = await GnsAssistedPeer.ConnectClientAsync(
                                    reconnectInvitation.TransportInvitation,
                                    reconnectInvitation.TransportOptions,
                                    cancellationToken).ConfigureAwait(false);
                                peers.Add(peer);
                                await InternetNetworkTestHost.WaitForConnectedAsync(peer, measurements, cancellationToken)
                                    .ConfigureAwait(false);
                                measurements.ReconnectionVerified = true;
                                measurements.ReconnectedPath = peer.GetDiagnostics().Path.ToString();
                                Send(NetworkTestMessageType.ReconnectAcknowledgement, true, ++sendSequence, code: "reconnected");
                                progress?.Report(new NetworkTestProgress("reconnected", "reconnection-verified", peer.GetDiagnostics()));
                            }
                            break;
                        case NetworkTestMessageType.Complete:
                            measurements.Outcome = "passed";
                            measurements.UnreliableLossPercent = 0;
                            progress?.Report(new NetworkTestProgress("complete", "all-tests-passed", peer.GetDiagnostics()));
                            return measurements.Build();
                        default:
                            throw new InvalidOperationException("unexpected-peer-message");
                    }
                }
                measurements.Sample(peer.GetDiagnostics());
                if (!string.IsNullOrEmpty(peer.FailureCode))
                {
                    throw new InvalidOperationException(peer.FailureCode);
                }
                await Task.Delay(3, cancellationToken).ConfigureAwait(false);
            }
            throw new TimeoutException("client-test-timeout");

            void Send(
                NetworkTestMessageType type,
                bool reliable,
                ulong sequence,
                long? timestamp = null,
                long auxiliaryOne = 0,
                long auxiliaryTwo = 0,
                string? code = null)
            {
                var response = new NetworkTestWireMessage(
                    NetworkTestWireProtocol.CurrentVersion,
                    type,
                    invitation.TestId,
                    sequence,
                    timestamp ?? peer.NowMicroseconds,
                    auxiliaryOne,
                    auxiliaryTwo,
                    code,
                    null,
                    null);
                InternetNetworkTestHost.SendMessage(peer, response, reliable);
            }
        }
        catch (OperationCanceledException)
        {
            measurements.Outcome = "cancelled";
            measurements.FailureCode = "cancelled";
        }
        catch (Exception exception)
        {
            measurements.Outcome = "failed";
            measurements.FailureCode = peer is null
                ? "connection-setup-failed"
                : InternetNetworkTestHost.SafeFailure(exception, peer);
            progress?.Report(new NetworkTestProgress(
                "failed",
                measurements.FailureCode,
                peer is null ? null : InternetNetworkTestHost.SafeDiagnostics(peer)));
        }
        finally
        {
            foreach (var item in peers.AsEnumerable().Reverse())
            {
                await item.DisposeAsync().ConfigureAwait(false);
            }
        }
        return measurements.Build();
    }
}
