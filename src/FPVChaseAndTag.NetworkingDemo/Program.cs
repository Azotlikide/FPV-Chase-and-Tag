using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Diagnostics;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Replication;
using FPVChaseAndTag.Networking.Security;
using FPVChaseAndTag.Networking.Telemetry;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;

Console.WriteLine("SIMULATION / DEMO");

if (args.Length != 0 && args[0] is "ice-host" or "ice-client")
{
    Console.WriteLine("TRANSPORT=GameNetworkingSockets ICE Custom Signaling Authenticated");
    try
    {
        return args[0] switch
        {
            "ice-host" when args.Length == 3 => await RunIceHostAsync(args[1], new Uri(args[2])).ConfigureAwait(false),
            "ice-client" when args.Length == 2 => await RunIceClientAsync(args[1]).ConfigureAwait(false),
            _ => 2,
        };
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine($"FAIL code={SafeErrorCode(exception)}");
        Console.Error.WriteLine($"DETAIL={SafeDetail(exception)}");
        return 1;
    }
}

Console.WriteLine("TRANSPORT=GameNetworkingSockets Direct Authenticated");

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: FPVChaseAndTag.NetworkingDemo host|client <invitation-file>");
    Console.Error.WriteLine("       FPVChaseAndTag.NetworkingDemo host-lan <invitation-file> <private-local-ipv4>");
    Console.Error.WriteLine("       FPVChaseAndTag.NetworkingDemo ice-host <invitation-file> <signaling-base-uri>");
    Console.Error.WriteLine("       FPVChaseAndTag.NetworkingDemo ice-client <invitation-file>");
    return 2;
}

static async Task<int> RunIceHostAsync(string invitationPath, Uri signalingService)
{
    var creationKey = Environment.GetEnvironmentVariable("FPVCT_SIGNALING_CREATION_KEY");
    if (string.IsNullOrEmpty(creationKey))
    {
        throw new InvalidOperationException("signaling-creation-key-missing");
    }

    var timer = Stopwatch.StartNew();
    await using var host = await GnsAssistedPeer.CreateHostAsync(
        signalingService,
        creationKey,
        TimeSpan.FromMinutes(2),
        allowInsecureLoopback: true).ConfigureAwait(false);
    var invitation = host.Invitation ?? throw new InvalidOperationException("invitation-invalid");
    var invitationBytes = invitation.Export();
    try
    {
        WriteAssistedInvitation(invitationPath, invitationBytes);
    }
    finally
    {
        CryptographicOperations.ZeroMemory(invitationBytes);
    }
    Console.WriteLine("ASSISTED_INVITATION_READY");

    var securityReported = false;
    var readySent = false;
    var pingPrefix = "ICE-PING"u8.ToArray();
    var pongPayload = CreateIcePayload("ICE-PONG"u8);
    var readyPayload = CreateIcePayload("ICE-READY"u8);
    var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(30);
    while (DateTimeOffset.UtcNow < deadline)
    {
        host.Poll();
        if (host.SecurityVerified && !securityReported)
        {
            Console.WriteLine("NATIVE_PEER_AUTHENTICATED");
            Console.WriteLine("NATIVE_ENCRYPTION_VERIFIED");
            Console.WriteLine($"ICE_ESTABLISHED_MS={timer.ElapsedMilliseconds}");
            securityReported = true;
        }
        if (host.SecurityVerified && !readySent)
        {
            readySent = host.TrySend(readyPayload, reliable: true);
        }
        while (host.TryReceive(out var packet))
        {
            if (packet.Data.AsSpan().StartsWith(pingPrefix) && host.TrySend(pongPayload, reliable: true))
            {
                Console.WriteLine("PASS native ICE host exchanged encrypted game data outside signaling");
                return 0;
            }
        }
        await Task.Delay(2).ConfigureAwait(false);
    }

    var hostMetrics = host.GetMetrics();
    var hostTraffic = host.GetTrafficMetrics();
    Console.Error.WriteLine($"METRICS=RTT:{hostMetrics.RoundTripMilliseconds},QUALITY:{hostMetrics.LocalQualityPercent:F0},PENDING:{hostMetrics.PendingReliableBytes}/{hostMetrics.PendingUnreliableBytes}");
    Console.Error.WriteLine($"TRAFFIC=OUT:{hostTraffic.OutPacketsPerSecond:F1}/{hostTraffic.OutBytesPerSecond:F0},IN:{hostTraffic.InPacketsPerSecond:F1}/{hostTraffic.InBytesPerSecond:F0},UNACK:{hostTraffic.SentUnacknowledgedReliableBytes}");
    Console.Error.WriteLine($"TRANSPORT_STATE={host.LastState} END={host.LastEndReason} FAILURE={host.FailureCode ?? "none"} NATIVE={host.NativeDiagnosticCode ?? "none"}");
    throw new TimeoutException("ice-host-timeout");
}

static async Task<int> RunIceClientAsync(string invitationPath)
{
    if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("FPVCT_SIGNALING_CREATION_KEY")))
    {
        throw new InvalidOperationException("client-received-creation-key");
    }
    Console.WriteLine("CLIENT_CREATION_KEY_ABSENT");

    var invitationBytes = ReadAssistedInvitation(invitationPath);
    AssistedInvitation invitation;
    try
    {
        invitation = AssistedInvitation.Import(invitationBytes, allowInsecureLoopback: true);
    }
    finally
    {
        CryptographicOperations.ZeroMemory(invitationBytes);
    }

    using (invitation)
    {
        var timer = Stopwatch.StartNew();
        await using var client = await GnsAssistedPeer.ConnectClientAsync(invitation).ConfigureAwait(false);
        var pingPayload = CreateIcePayload("ICE-PING"u8);
        var pongPrefix = "ICE-PONG"u8.ToArray();
        var readyPrefix = "ICE-READY"u8.ToArray();
        var pingSent = false;
        var securityReported = false;
        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(30);
        while (DateTimeOffset.UtcNow < deadline)
        {
            client.Poll();
            if (client.SecurityVerified && !securityReported)
            {
                Console.WriteLine("NATIVE_PEER_AUTHENTICATED");
                Console.WriteLine("NATIVE_ENCRYPTION_VERIFIED");
                Console.WriteLine($"ICE_ESTABLISHED_MS={timer.ElapsedMilliseconds}");
                securityReported = true;
            }
            while (client.TryReceive(out var packet))
            {
                if (!pingSent && packet.Data.AsSpan().StartsWith(readyPrefix))
                {
                    pingSent = client.TrySend(pingPayload, reliable: true);
                    if (pingSent)
                    {
                        Console.WriteLine("GAME_SEND_ACCEPTED");
                    }
                    continue;
                }
                if (packet.Data.AsSpan().StartsWith(pongPrefix))
                {
                    Console.WriteLine("PASS native ICE client exchanged encrypted game data outside signaling");
                    return 0;
                }
            }
            await Task.Delay(2).ConfigureAwait(false);
        }

        var clientMetrics = client.GetMetrics();
        var clientTraffic = client.GetTrafficMetrics();
        Console.Error.WriteLine($"METRICS=RTT:{clientMetrics.RoundTripMilliseconds},QUALITY:{clientMetrics.LocalQualityPercent:F0},PENDING:{clientMetrics.PendingReliableBytes}/{clientMetrics.PendingUnreliableBytes}");
        Console.Error.WriteLine($"TRAFFIC=OUT:{clientTraffic.OutPacketsPerSecond:F1}/{clientTraffic.OutBytesPerSecond:F0},IN:{clientTraffic.InPacketsPerSecond:F1}/{clientTraffic.InBytesPerSecond:F0},UNACK:{clientTraffic.SentUnacknowledgedReliableBytes}");
        Console.Error.WriteLine($"TRANSPORT_STATE={client.LastState} END={client.LastEndReason} FAILURE={client.FailureCode ?? "none"} NATIVE={client.NativeDiagnosticCode ?? "none"}");
        throw new TimeoutException("ice-client-timeout");
    }
}

static byte[] CreateIcePayload(ReadOnlySpan<byte> prefix)
{
    var payload = RandomNumberGenerator.GetBytes(256);
    prefix.CopyTo(payload);
    return payload;
}

try
{
    return args[0] switch
    {
        "host" when args.Length == 2 => RunHost(args[1], null),
        "host-lan" when args.Length == 3 && IPAddress.TryParse(args[2], out var lanAddress) => RunHost(args[1], lanAddress),
        "client" when args.Length == 2 => RunClient(args[1]),
        _ => 2,
    };
}
catch (Exception exception)
{
    Console.Error.WriteLine($"FAIL code={SafeErrorCode(exception)}");
    Console.Error.WriteLine($"DETAIL={SafeDetail(exception)}");
    return 1;
}

static int RunHost(string invitationPath, IPAddress? lanAddress)
{
    var establishmentTimer = Stopwatch.StartNew();
    using var host = lanAddress is null
        ? GnsDirectHost.Create(TimeSpan.FromMinutes(5))
        : GnsDirectHost.CreateLan(lanAddress, TimeSpan.FromMinutes(5));
    Console.WriteLine(lanAddress is null ? "PATH=Direct Local" : "PATH=Direct LAN");
    using var authenticator = new InvitationAuthenticator(host.Invitation, DateTimeOffset.UtcNow);
    WriteInvitation(invitationPath, host.Invitation.Encode());
    Console.WriteLine("INVITATION_READY");

    var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(20);
    byte[]? serverNonce = null;
    var authenticated = false;
    var clockSynchronized = false;
    var clockSync = new ClockSyncEstimator();
    TimeSyncResponseMessage? pendingSync = null;
    var demoClock = new DemoClock();
    var engine = CreateEngine(demoClock);
    TelemetryIngress? telemetryIngress = null;
    var telemetryFrames = 0;
    ulong sendSequence = 0;
    ulong expectedAcknowledgement = 0;
    ulong completedAcknowledgement = 0;
    var completionSent = false;
    var receiveSequences = new ProtocolSequenceGuard();
    var transportSecurityReported = false;

    while (DateTimeOffset.UtcNow < deadline)
    {
        host.Poll();
        if (host.SecurityVerified && !transportSecurityReported)
        {
            Console.WriteLine("NATIVE_PEER_AUTHENTICATED");
            Console.WriteLine("NATIVE_ENCRYPTION_VERIFIED");
            Console.WriteLine("NATIVE_AUTHENTICATION_READY");
            Console.WriteLine($"NATIVE_ESTABLISHED_MS={establishmentTimer.ElapsedMilliseconds}");
            transportSecurityReported = true;
        }

        if (host.SecurityVerified && serverNonce is null)
        {
            serverNonce = authenticator.CreateChallenge(DateTimeOffset.UtcNow);
            SendHost(host, new ChallengeMessage(host.Invitation.SessionId, Convert.ToBase64String(serverNonce)), ++sendSequence, true);
        }

        while (host.TryReceive(out var packet))
        {
            if (!ProtocolCodec.TryDecode(packet.Data, out var envelope, out _) ||
                !ProtocolCodec.IsAllowedFromClient(envelope.MessageType) ||
                !receiveSequences.TryAccept(envelope.Channel, envelope.Sequence))
            {
                continue;
            }

            switch (envelope.Message)
            {
                case JoinRequestMessage join when serverNonce is not null && !authenticated:
                    if (!string.Equals(join.SessionId, host.Invitation.SessionId, StringComparison.Ordinal) ||
                        !TryBase64(join.ClientNonce, 32, out var clientNonce) ||
                        !TryBase64(join.Proof, 32, out var proof) ||
                        !authenticator.Verify(join.ParticipantId, serverNonce, clientNonce, proof, DateTimeOffset.UtcNow, out _))
                    {
                        throw new InvalidOperationException("authentication-rejected");
                    }

                    authenticated = true;
                    telemetryIngress = new(host.Invitation.SessionId, join.ParticipantId, clockSync);
                    SendHost(host, new JoinAcceptedMessage(host.Invitation.SessionId, join.ParticipantId), ++sendSequence, true);
                    Console.WriteLine("AUTHENTICATED");
                    break;

                case TimeSyncRequestMessage sync when authenticated:
                    var receiveTime = host.NowMicroseconds;
                    pendingSync = new(sync.ClientSendMicroseconds, receiveTime, host.NowMicroseconds);
                    SendHost(host, pendingSync, ++sendSequence, true);
                    break;

                case TimeSyncResultMessage result when authenticated && pendingSync is not null:
                    if (result.ClientSendMicroseconds != pendingSync.ClientSendMicroseconds ||
                        result.HostReceiveMicroseconds != pendingSync.HostReceiveMicroseconds ||
                        result.HostSendMicroseconds != pendingSync.HostSendMicroseconds ||
                        !clockSync.TryAddSample(
                            result.ClientSendMicroseconds,
                            result.HostReceiveMicroseconds,
                            result.HostSendMicroseconds,
                            result.ClientReceiveMicroseconds,
                            out _))
                    {
                        throw new InvalidOperationException("clock-sync-rejected");
                    }

                    clockSynchronized = true;
                    Console.WriteLine("CLOCK_SYNCHRONIZED");
                    break;

                case TelemetryMessage telemetry when clockSynchronized && telemetryIngress is not null:
                    if (!telemetryIngress.TryAccept(telemetry, host.NowMicroseconds, out var accepted, out _))
                    {
                        throw new InvalidOperationException("telemetry-rejected");
                    }

                    telemetryFrames++;
                    if (telemetryFrames == 1)
                    {
                        engine.SubmitFrame([
                            Position("HOST", -5),
                            accepted.Update,
                        ]);
                        engine.Start(new PlayerId("HOST"));
                    }
                    else if (telemetryFrames == 2)
                    {
                        demoClock.Advance(TimeSpan.FromMilliseconds(100));
                        engine.SubmitFrame([
                            Position("HOST", 5),
                            accepted.Update,
                        ]);
                    }
                    else
                    {
                        break;
                    }

                    var state = AuthoritativeState.FromSnapshot(engine.GetSnapshot(), engine.Events[^1]);
                    expectedAcknowledgement = state.StateVersion;
                    SendHost(host, new StateUpdateMessage(state), ++sendSequence, true);
                    break;

                case StateAcknowledgementMessage acknowledgement when
                    !completionSent &&
                    telemetryFrames == 2 &&
                    acknowledgement.MatchId == "DEMO-MATCH" &&
                    acknowledgement.StateVersion == expectedAcknowledgement:
                    var snapshot = engine.GetSnapshot();
                    var capture = engine.Events.SingleOrDefault(gameEvent => gameEvent.Kind == GameEventKind.Capture);
                    if (snapshot.Hunter != new PlayerId("CLIENT") || capture?.Target != new PlayerId("CLIENT"))
                    {
                        throw new InvalidOperationException("authoritative-state-incoherent");
                    }

                    completedAcknowledgement = acknowledgement.StateVersion;
                    SendHost(host, new GoodbyeMessage("demo-complete"), ++sendSequence, true);
                    completionSent = true;
                    break;
            }
        }

        if (completionSent)
        {
            var metrics = host.GetMetrics();
            if (!metrics.Connected ||
                (metrics.PendingReliableBytes == 0 && metrics.SentUnacknowledgedReliableBytes == 0))
            {
                Console.WriteLine($"STATE_ACK={completedAcknowledgement}");
                Console.WriteLine("PASS authenticated two-process authoritative state");
                return 0;
            }
        }

        Thread.Sleep(2);
    }

    Console.Error.WriteLine($"TRANSPORT_STATE={host.LastState} END={host.LastEndReason} FAILURE={host.FailureCode ?? "none"} NATIVE={host.NativeDiagnosticCode ?? "none"}");
    throw new TimeoutException("demo-timeout");
}

static int RunClient(string invitationPath)
{
    var establishmentTimer = Stopwatch.StartNew();
    var encoded = ReadInvitation(invitationPath);
    if (!DirectInvitation.TryParse(encoded, DateTimeOffset.UtcNow, out var parsed, out _))
    {
        throw new InvalidOperationException("invitation-invalid");
    }

    using var invitation = parsed!;
    using var client = GnsDirectClient.Connect(invitation);
    var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(20);
    var replica = new AuthoritativeStateReplica("DEMO-MATCH");
    var clockSync = new ClockSyncEstimator();
    ulong sendSequence = 0;
    var authenticated = false;
    var telemetrySent = 0;
    ulong appliedStateVersion = 0;
    var awaitingCompletion = false;
    var receiveSequences = new ProtocolSequenceGuard();
    var transportSecurityReported = false;

    while (DateTimeOffset.UtcNow < deadline)
    {
        client.Poll();
        if (client.SecurityVerified && !transportSecurityReported)
        {
            Console.WriteLine("NATIVE_PEER_AUTHENTICATED");
            Console.WriteLine("NATIVE_ENCRYPTION_VERIFIED");
            Console.WriteLine("NATIVE_AUTHENTICATION_READY");
            Console.WriteLine($"NATIVE_ESTABLISHED_MS={establishmentTimer.ElapsedMilliseconds}");
            transportSecurityReported = true;
        }

        while (client.TryReceive(out var packet))
        {
            if (!ProtocolCodec.TryDecode(packet.Data, out var envelope, out _) ||
                !ProtocolCodec.IsAllowedFromHost(envelope.MessageType) ||
                !receiveSequences.TryAccept(envelope.Channel, envelope.Sequence))
            {
                continue;
            }

            switch (envelope.Message)
            {
                case ChallengeMessage challenge when !authenticated:
                    if (!string.Equals(challenge.SessionId, invitation.SessionId, StringComparison.Ordinal) ||
                        !TryBase64(challenge.ServerNonce, 32, out var serverNonce))
                    {
                        throw new InvalidOperationException("challenge-invalid");
                    }

                    var clientNonce = RandomNumberGenerator.GetBytes(32);
                    var proof = invitation.CreateProof("CLIENT", serverNonce, clientNonce);
                    SendClient(client, new JoinRequestMessage(
                        invitation.SessionId,
                        "CLIENT",
                        "Demo Client",
                        Convert.ToBase64String(clientNonce),
                        Convert.ToBase64String(proof)), ++sendSequence, true);
                    break;

                case JoinAcceptedMessage accepted when accepted.SessionId == invitation.SessionId && accepted.ParticipantId == "CLIENT":
                    authenticated = true;
                    Console.WriteLine("AUTHENTICATED");
                    SendClient(client, new TimeSyncRequestMessage(client.NowMicroseconds), ++sendSequence, true);
                    break;

                case TimeSyncResponseMessage sync when authenticated:
                    var receiveTime = client.NowMicroseconds;
                    if (!clockSync.TryAddSample(
                        sync.ClientSendMicroseconds,
                        sync.HostReceiveMicroseconds,
                        sync.HostSendMicroseconds,
                        receiveTime,
                        out _))
                    {
                        throw new InvalidOperationException("clock-sync-rejected");
                    }

                    SendClient(client, new TimeSyncResultMessage(
                        sync.ClientSendMicroseconds,
                        sync.HostReceiveMicroseconds,
                        sync.HostSendMicroseconds,
                        receiveTime), ++sendSequence, true);
                    Console.WriteLine("CLOCK_SYNCHRONIZED");
                    SendTelemetry(client, invitation.SessionId, ++sendSequence, 1, client.NowMicroseconds, 5);
                    telemetrySent = 1;
                    break;

                case StateUpdateMessage update when telemetrySent > 0:
                    if (!replica.TryApply(update.State, out _))
                    {
                        throw new InvalidOperationException("state-rejected");
                    }

                    if (telemetrySent == 1)
                    {
                        SendTelemetry(client, invitation.SessionId, ++sendSequence, 2, client.NowMicroseconds, -5);
                        telemetrySent = 2;
                        break;
                    }

                    if (update.State.Hunter != "CLIENT" || update.State.LastEvent?.Kind != GameEventKind.Capture ||
                        update.State.LastEvent.Target != "CLIENT")
                    {
                        throw new InvalidOperationException("state-incoherent");
                    }

                    SendClient(client, new StateAcknowledgementMessage(update.State.MatchId, update.State.StateVersion), ++sendSequence, true);
                    appliedStateVersion = update.State.StateVersion;
                    awaitingCompletion = true;
                    break;

                case GoodbyeMessage goodbye when awaitingCompletion && goodbye.Reason == "demo-complete":
                    Console.WriteLine($"STATE_APPLIED={appliedStateVersion}");
                    Console.WriteLine("PASS authenticated client replica");
                    return 0;
            }
        }

        if (client.FailureCode is not null)
        {
            Console.Error.WriteLine($"TRANSPORT_STATE={client.LastState} END={client.LastEndReason} FAILURE={client.FailureCode} NATIVE={client.NativeDiagnosticCode ?? "none"}");
            throw new InvalidOperationException(client.FailureCode);
        }

        Thread.Sleep(2);
    }

    Console.Error.WriteLine($"TRANSPORT_STATE={client.LastState} END={client.LastEndReason} FAILURE={client.FailureCode ?? "none"} NATIVE={client.NativeDiagnosticCode ?? "none"}");
    throw new TimeoutException("demo-timeout");
}

static ChaseAndTagEngine CreateEngine(DemoClock clock)
{
    var engine = new ChaseAndTagEngine(
        "DEMO-MATCH",
        new PlayerId("HOST"),
        new ChaseAndTagRules
        {
            CaptureRadiusMeters = 0.5f,
            InitialCountdown = TimeSpan.Zero,
            MatchDuration = null,
            RecaptureProtection = TimeSpan.FromSeconds(3),
            RearmDistanceMeters = 2,
        },
        clock);
    engine.AddPlayer(new PlayerId("HOST"), "Demo Host");
    engine.AddPlayer(new PlayerId("CLIENT"), "Demo Client");
    engine.SetReady(new PlayerId("HOST"), true);
    engine.SetReady(new PlayerId("CLIENT"), true);
    return engine;
}

static PlayerPositionUpdate Position(string playerId, float x) => new(
    new PlayerId(playerId),
    new Vector3(x, 0, 0),
    true,
    "SIMULATION / DEMO MAP",
    1);

static void SendTelemetry(
    GnsDirectClient client,
    string sessionId,
    ulong envelopeSequence,
    ulong telemetrySequence,
    long timestamp,
    float x) => SendClient(client, new TelemetryMessage(
        sessionId,
        "CLIENT",
        telemetrySequence,
        timestamp,
        x,
        0,
        0,
        true,
        "SIMULATION / DEMO MAP",
        1,
        1,
        PositionBoundary.None), envelopeSequence, false);

static void SendHost<T>(GnsDirectHost transport, T message, ulong sequence, bool reliable)
    where T : IProtocolMessage
{
    var channel = typeof(T) == typeof(TelemetryMessage) ? ProtocolChannel.ExpiringTelemetry : ProtocolChannel.ReliableControl;
    if (!transport.TrySend(ProtocolCodec.Encode(message, sequence, channel), reliable))
    {
        throw new InvalidOperationException("transport-send-failed");
    }
}

static void SendClient<T>(GnsDirectClient transport, T message, ulong sequence, bool reliable)
    where T : IProtocolMessage
{
    var channel = typeof(T) == typeof(TelemetryMessage) ? ProtocolChannel.ExpiringTelemetry : ProtocolChannel.ReliableControl;
    if (!transport.TrySend(ProtocolCodec.Encode(message, sequence, channel), reliable))
    {
        throw new InvalidOperationException("transport-send-failed");
    }
}

static bool TryBase64(string value, int expectedLength, out byte[] bytes)
{
    try
    {
        bytes = Convert.FromBase64String(value);
        return bytes.Length == expectedLength;
    }
    catch (FormatException)
    {
        bytes = [];
        return false;
    }
}

static string ReadInvitation(string path)
{
    var info = new FileInfo(Path.GetFullPath(path));
    if (!info.Exists || info.Length is <= 0 or > DirectInvitation.MaximumEncodedLength * 4)
    {
        throw new InvalidOperationException("invitation-file-invalid");
    }

    return File.ReadAllText(info.FullName, Encoding.UTF8).Trim();
}

static byte[] ReadAssistedInvitation(string path)
{
    var info = new FileInfo(Path.GetFullPath(path));
    if (!info.Exists || info.Length is <= 0 or > AssistedInvitation.MaximumSerializedBytes)
    {
        throw new InvalidOperationException("invitation-file-invalid");
    }
    return File.ReadAllBytes(info.FullName);
}

static void WriteInvitation(string path, string invitation)
{
    var bytes = new UTF8Encoding(false).GetBytes(invitation);
    try
    {
        WriteInvitationAtomically(path, bytes);
    }
    finally
    {
        CryptographicOperations.ZeroMemory(bytes);
    }
}

static void WriteAssistedInvitation(string path, ReadOnlySpan<byte> invitation)
{
    WriteInvitationAtomically(path, invitation);
}

static void WriteInvitationAtomically(string path, ReadOnlySpan<byte> invitation)
{
    var fullPath = Path.GetFullPath(path);
    var directory = Path.GetDirectoryName(fullPath) ??
        throw new InvalidOperationException("invitation-path-invalid");
    var fileName = Path.GetFileName(fullPath);
    if (fileName.Length == 0)
    {
        throw new InvalidOperationException("invitation-path-invalid");
    }

    Directory.CreateDirectory(directory);
    var temporaryPath = Path.Combine(directory, $".{fileName}.{Guid.NewGuid():N}.tmp");
    try
    {
        using (var stream = new FileStream(
            temporaryPath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 4096,
            options: FileOptions.WriteThrough))
        {
            stream.Write(invitation);
            stream.Flush(flushToDisk: true);
        }

        File.Move(temporaryPath, fullPath, overwrite: false);
    }
    finally
    {
        if (File.Exists(temporaryPath))
        {
            File.Delete(temporaryPath);
        }
    }
}

static string SafeErrorCode(Exception exception) => exception switch
{
    TimeoutException => "timeout",
    CryptographicException => "cryptography",
    SocketException socketException => $"socket-{socketException.SocketErrorCode}",
    IOException ioException => $"io-{ioException.InnerException?.GetType().Name ?? "none"}-{ioException.InnerException?.HResult ?? ioException.HResult}",
    _ => $"demo-{exception.GetType().Name}",
};

static string SafeDetail(Exception exception)
{
    string[] allowed =
    [
        "authentication-rejected",
        "challenge-invalid",
        "clock-sync-rejected",
        "connection-closed",
        "host-identity-mismatch",
        "identity-invalid",
        "invitation-invalid",
        "peer-unauthenticated",
        "transport-unencrypted",
    ];
    return allowed.Contains(exception.Message, StringComparer.Ordinal)
        ? exception.Message
        : "operation-failed";
}

file sealed class DemoClock : IMonotonicClock
{
    private long _ticks;

    public long GetTimestamp() => _ticks;

    public TimeSpan GetElapsedTime(long startingTimestamp, long endingTimestamp) =>
        TimeSpan.FromTicks(endingTimestamp - startingTimestamp);

    public void Advance(TimeSpan duration) => _ticks = checked(_ticks + duration.Ticks);
}
