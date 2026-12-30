using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Replication;
using FPVChaseAndTag.Networking.Security;
using FPVChaseAndTag.Networking.Telemetry;
using FPVChaseAndTag.Networking.Testing;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using Valve.Sockets;

partial class Program
{
    static DirectInvitation NewInvitation(DateTimeOffset? expires = null)
    {
        var now = DateTimeOffset.UtcNow;
        var expiry = expires ?? now.AddMinutes(5);
        using var authority = NetworkingCertificateAuthority.Create(now.AddMinutes(-1), TimeSpan.FromHours(48));
        const string clientIdentity = "str:test-client";
        var certificate = authority.Issue(clientIdentity, now.AddMinutes(-1), TimeSpan.FromHours(47));
        return DirectInvitation.Create(
            IPAddress.IPv6Loopback,
            45678,
            "str:test-host",
            clientIdentity,
            authority.RootCertificate,
            certificate,
            expiry);
    }

    static void PublicRoomCreationOmitsAdministratorHeader()
    {
        var publicRequest = CaptureRoomCreationRequest(creationKey: null);
        Assert.False(publicRequest.Contains("X-FPVCT-Creation-Key:", StringComparison.OrdinalIgnoreCase));

        var administratorRequest = CaptureRoomCreationRequest(new string('K', 32));
        Assert.True(administratorRequest.Contains("X-FPVCT-Creation-Key:", StringComparison.OrdinalIgnoreCase));
    }

    static string CaptureRoomCreationRequest(string? creationKey)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var endpoint = (IPEndPoint)listener.LocalEndpoint;
        var capture = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
            await using var stream = client.GetStream();
            using var buffer = new MemoryStream();
            var single = new byte[1];
            while (buffer.Length < 16_384)
            {
                if (await stream.ReadAsync(single).ConfigureAwait(false) != 1)
                {
                    break;
                }
                buffer.WriteByte(single[0]);
                if (buffer.Length >= 4)
                {
                    var bytes = buffer.GetBuffer();
                    var length = checked((int)buffer.Length);
                    if (bytes[length - 4] == '\r' && bytes[length - 3] == '\n' &&
                        bytes[length - 2] == '\r' && bytes[length - 1] == '\n')
                    {
                        break;
                    }
                }
            }
            var headers = Encoding.ASCII.GetString(buffer.GetBuffer(), 0, checked((int)buffer.Length));
            var response = Encoding.ASCII.GetBytes("HTTP/1.1 400 Bad Request\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(response).ConfigureAwait(false);
            return headers;
        });

        var service = new Uri($"http://127.0.0.1:{endpoint.Port}/", UriKind.Absolute);
        try
        {
            if (creationKey is null)
            {
                _ = GnsAssistedPeer.PrepareHostAsync(
                    service,
                    TimeSpan.FromMinutes(1),
                    allowInsecureLoopback: true).GetAwaiter().GetResult();
            }
            else
            {
                _ = GnsAssistedPeer.PrepareHostAsync(
                    service,
                    creationKey,
                    TimeSpan.FromMinutes(1),
                    allowInsecureLoopback: true).GetAwaiter().GetResult();
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or HttpRequestException)
        {
            // The bounded fake endpoint deliberately rejects the request after capture.
        }
        return capture.GetAwaiter().GetResult();
    }

    static void SignalingErrorEnvelopesAreBounded()
    {
        var expired = GnsCustomSignalingBridge.ClassifyInboundPayload(
            Encoding.UTF8.GetBytes("{\"type\":\"error\",\"version\":1,\"code\":\"room-expired\"}"));
        Assert.Equal(SignalingInboundPayloadKind.Error, expired.Kind);
        Assert.Equal("room-expired", expired.FailureCode);

        var unknown = GnsCustomSignalingBridge.ClassifyInboundPayload(
            Encoding.UTF8.GetBytes("{\"type\":\"error\",\"version\":1,\"code\":\"hostile-detail-must-not-escape\"}"));
        Assert.Equal(SignalingInboundPayloadKind.Error, unknown.Kind);
        Assert.Equal("signaling-request-rejected", unknown.FailureCode);

        var extraField = GnsCustomSignalingBridge.ClassifyInboundPayload(
            Encoding.UTF8.GetBytes("{\"type\":\"error\",\"version\":1,\"code\":\"room-expired\",\"detail\":\"secret\"}"));
        Assert.Equal(SignalingInboundPayloadKind.Invalid, extraField.Kind);

        Assert.Equal("room-expired", GnsCustomSignalingBridge.NormalizeCloseReason("room-expired"));
        Assert.Equal("signaling-closed", GnsCustomSignalingBridge.NormalizeCloseReason("untrusted-detail"));
    }

    static void AssistedHostGroupSlotsAreBounded()
    {
        Assert.True(GnsAssistedHostGroup.AreParticipantIdsValid(["CLIENT-1"]));
        Assert.True(GnsAssistedHostGroup.AreParticipantIdsValid(
            Enumerable.Range(1, GnsAssistedHostGroup.MaximumClients)
                .Select(index => $"CLIENT-{index}")
                .ToArray()));
        Assert.False(GnsAssistedHostGroup.AreParticipantIdsValid([]));
        Assert.False(GnsAssistedHostGroup.AreParticipantIdsValid(
            Enumerable.Range(1, GnsAssistedHostGroup.MaximumClients + 1)
                .Select(index => $"CLIENT-{index}")
                .ToArray()));
        Assert.False(GnsAssistedHostGroup.AreParticipantIdsValid(["CLIENT-1", "CLIENT-1"]));
        Assert.False(GnsAssistedHostGroup.AreParticipantIdsValid(["CLIENT/1"]));
        Assert.False(GnsAssistedHostGroup.AreParticipantIdsValid([new string('A', 33)]));
    }

    static void GroupSignalingSequencesAreIndependent()
    {
        var guard = new SignalingPeerSequenceGuard(["str:client-a", "str:client-b"]);
        Assert.True(guard.TryAccept("str:client-a", 1));
        Assert.True(guard.TryAccept("str:client-b", 1));
        Assert.False(guard.TryAccept("str:client-a", 1));
        Assert.True(guard.TryAccept("str:client-a", 2));
        Assert.False(guard.TryAccept("str:client-b", 0));
        Assert.False(guard.TryAccept("str:client-c", 1));
    }

    static void ConcurrentSignalingProducersPreserveSequenceOrder()
    {
        const int producerCount = 32;
        const int signalsPerProducer = 256;
        const int totalSignals = producerCount * signalsPerProducer;
        const string targetPeerId = "str:concurrent-target";
        var queue = new SequencedSignalingOutboundQueue(totalSignals);
        var ownedPayloads = new byte[totalSignals][];
        using var barrier = new Barrier(producerCount);
        var producers = Enumerable.Range(0, producerCount)
            .Select(producer => Task.Factory.StartNew(
                () =>
                {
                    barrier.SignalAndWait();
                    for (var index = 0; index < signalsPerProducer; index++)
                    {
                        var id = producer * signalsPerProducer + index;
                        var payload = new byte[sizeof(int)];
                        BinaryPrimitives.WriteInt32LittleEndian(payload, id);
                        ownedPayloads[id] = payload;
                        Assert.True(queue.TryEnqueueOwned(targetPeerId, payload));
                        if ((index & 7) == 0)
                        {
                            Thread.Yield();
                        }
                    }
                },
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default))
            .ToArray();

        Task.WhenAll(producers).GetAwaiter().GetResult();
        queue.Complete();

        var observedIds = new HashSet<int>();
        for (var index = 0; index < totalSignals; index++)
        {
            Assert.Equal(SignalingOutboundReadResult.Success, queue.TryRead(out var signal));
            var ownedSignal = signal!;
            using (ownedSignal)
            {
                Assert.Equal((ulong)index + 1, ownedSignal.Sequence);
                Assert.Equal(targetPeerId, ownedSignal.TargetPeerId);
                Assert.True(observedIds.Add(BinaryPrimitives.ReadInt32LittleEndian(ownedSignal.Payload)));
            }
        }

        Assert.Equal(totalSignals, observedIds.Count);
        Assert.Equal(SignalingOutboundReadResult.Empty, queue.TryRead(out _));
        Assert.True(ownedPayloads.All(payload => payload.All(value => value == 0)));

        var boundedQueue = new SequencedSignalingOutboundQueue(1);
        var pendingPayload = new byte[] { 1, 2, 3 };
        var rejectedPayload = new byte[] { 4, 5, 6 };
        Assert.True(boundedQueue.TryEnqueueOwned(targetPeerId, pendingPayload));
        Assert.False(boundedQueue.TryEnqueueOwned(targetPeerId, rejectedPayload));
        Assert.True(rejectedPayload.All(value => value == 0));
        boundedQueue.Complete();
        boundedQueue.ClearPending();
        Assert.True(pendingPayload.All(value => value == 0));
    }

    static void PreConnectionExpiryIsDetected()
    {
        var now = new DateTimeOffset(2026, 10, 25, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal(
            "room-expired",
            GnsAssistedPeer.ResolvePreConnectionFailure(false, null, now, now));
        Assert.Equal<string?>(
            null,
            GnsAssistedPeer.ResolvePreConnectionFailure(true, "room-expired", now, now.AddMinutes(1)));
        Assert.Equal(
            "rate-limited",
            GnsAssistedPeer.ResolvePreConnectionFailure(false, "rate-limited", now.AddMinutes(1), now));
        Assert.Equal<string?>(
            null,
            GnsAssistedPeer.ResolvePreConnectionFailure(false, null, now.AddMinutes(1), now));
    }

    static void P2PReadinessIsHonest()
    {
        var capabilities = GnsTransportCapabilities.Current;
        Assert.Equal("0.3.1", capabilities.BindingVersion);
        Assert.True(capabilities.AuthenticatedDirectIp);
        Assert.False(capabilities.NativeIce);
        Assert.True(capabilities.CustomSignalingBinding);
        Assert.True(capabilities.SelfHostableSignalingService);
        Assert.False(capabilities.AssistedInternetReady);
        Assert.False(capabilities.Relay);
        Assert.Equal("gns-native-ice-disabled", capabilities.InternetDiagnosticCode);
    }

    static void AssistedInvitationRoundTrips()
    {
        var bytes = NewAssistedInvitationBytes();
        try
        {
            using var invitation = AssistedInvitation.Import(bytes, allowInsecureLoopback: true);
            var exported = invitation.Export();
            try
            {
                using var reparsed = AssistedInvitation.Import(exported, allowInsecureLoopback: true);
                Assert.Equal(invitation.HostIdentity, reparsed.HostIdentity);
                Assert.Equal(invitation.ClientIdentity, reparsed.ClientIdentity);
                Assert.Equal(invitation.SignalingWebSocketUri, reparsed.SignalingWebSocketUri);
                Assert.False(invitation.ToString().Contains("accessToken", StringComparison.OrdinalIgnoreCase));
                Assert.True(invitation.ToString().Contains("<redacted>", StringComparison.Ordinal));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(exported);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    static void AssistedInvitationRejectsRemoteWs()
    {
        var bytes = NewAssistedInvitationBytes("ws://203.0.113.1:8080/v1/rooms/AAAAAAAAAAAAAAAAAAAAAA/peers/str%3Aclient-assisted");
        try
        {
            Assert.Throws<FormatException>(() => AssistedInvitation.Import(bytes));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    static void AssistedInvitationRejectsUnknownField()
    {
        var bytes = NewAssistedInvitationBytes();
        var json = Encoding.UTF8.GetString(bytes);
        CryptographicOperations.ZeroMemory(bytes);
        var altered = Encoding.UTF8.GetBytes(json[..^1] + ",\"extra\":true}");
        try
        {
            Assert.Throws<FormatException>(() => AssistedInvitation.Import(altered, allowInsecureLoopback: true));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(altered);
        }
    }

    static void AssistedInvitationTryImportIsNonThrowing()
    {
        var hostileDocuments = new[]
        {
            "null",
            "{}",
            "{\"version\":1,\"signalingWebSocketUri\":null,\"hostIdentity\":null,\"clientIdentity\":null,\"rootCertificate\":null,\"clientCertificateBase64\":null,\"accessToken\":null,\"expiresAt\":null}",
            "{\"version\":1,\"signalingWebSocketUri\":\"wss://signal.example/v1/rooms/x/peers/y\",\"hostIdentity\":\"str:host\",\"clientIdentity\":\"str:client\",\"rootCertificate\":\"%%%\",\"clientCertificateBase64\":\"%%%\",\"accessToken\":\"%%%\",\"expiresAt\":\"2026-01-01T00:00:00Z\"}",
        };
        foreach (var document in hostileDocuments)
        {
            var bytes = Encoding.UTF8.GetBytes(document);
            try
            {
                Assert.False(AssistedInvitation.TryImport(
                    bytes,
                    allowInsecureLoopback: false,
                    out var invitation,
                    out var error));
                Assert.Equal<AssistedInvitation?>(null, invitation);
                Assert.True(!string.IsNullOrWhiteSpace(error));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }
    }

    static byte[] NewAssistedInvitationBytes(
        string endpoint = "ws://127.0.0.1:8080/v1/rooms/AAAAAAAAAAAAAAAAAAAAAA/peers/str%3Aclient-assisted")
    {
        var now = DateTimeOffset.UtcNow;
        var expiry = now.AddMinutes(5);
        using var authority = NetworkingCertificateAuthority.Create(now.AddMinutes(-1), TimeSpan.FromHours(1));
        var certificate = authority.Issue("str:client-assisted", now.AddMinutes(-1), TimeSpan.FromMinutes(10));
        try
        {
            var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
            return JsonSerializer.SerializeToUtf8Bytes(new
            {
                version = AssistedInvitation.CurrentVersion,
                signalingWebSocketUri = endpoint,
                hostIdentity = "str:host-assisted",
                clientIdentity = "str:client-assisted",
                rootCertificate = authority.RootCertificate,
                clientCertificateBase64 = Convert.ToBase64String(certificate),
                accessToken = token,
                expiresAt = expiry,
            });
        }
        finally
        {
            CryptographicOperations.ZeroMemory(certificate);
        }
    }

    static void LoopbackPathIsExplicit()
    {
        Assert.Equal(ConnectionPath.DirectLocal, GnsTransportCapabilities.ClassifyEstablishedPath(
            isLan: false,
            isRelayed: false,
            isLoopback: true));
    }

    static void ConnectionDiagnosticsAreBounded()
    {
        var metrics = new DirectConnectionMetrics(
            true,
            42,
            97.5f,
            -1,
            7,
            DroppedExpiringPackets: 5,
            RejectedReliablePackets: 1);
        var snapshot = ConnectionDiagnosticSnapshot.Create(
            metrics,
            ConnectionPath.DirectLan,
            TimeSpan.FromMilliseconds(125));
        Assert.Equal(ConnectionDiagnosticState.Connected, snapshot.State);
        Assert.Equal(ConnectionPath.DirectLan, snapshot.Path);
        Assert.Equal(42, snapshot.RoundTripMilliseconds);
        Assert.Equal(2.5f, snapshot.EstimatedPacketLossPercent);
        Assert.Equal(125L, snapshot.TelemetryAgeMilliseconds);
        Assert.Equal(0, snapshot.PendingReliableBytes);
        Assert.Equal(7, snapshot.PendingUnreliableBytes);
        Assert.Equal(5L, snapshot.DroppedExpiringPackets);
        Assert.Equal(1L, snapshot.RejectedReliablePackets);
        Assert.Equal("connected", snapshot.DiagnosticCode);
    }

    static void ConnectionDiagnosticsDistinguishFailure()
    {
        var disconnected = new DirectConnectionMetrics(false, -1, float.NaN, 0, 0);
        var reconnecting = ConnectionDiagnosticSnapshot.Create(
            disconnected,
            ConnectionPath.DirectInternet,
            reconnecting: true);
        Assert.Equal(ConnectionDiagnosticState.Reconnecting, reconnecting.State);
        Assert.Equal(100f, reconnecting.EstimatedPacketLossPercent);

        var failed = ConnectionDiagnosticSnapshot.Create(
            disconnected,
            ConnectionPath.Failed,
            failureCode: "host\r\ninjected");
        Assert.Equal(ConnectionDiagnosticState.Failed, failed.State);
        Assert.Equal("transport-failed", failed.DiagnosticCode);
    }

    static void UnavailableRelayIsFailure()
    {
        Assert.Equal(ConnectionPath.DirectLan, GnsTransportCapabilities.ClassifyEstablishedPath(isLan: true, isRelayed: false));
        Assert.Equal(ConnectionPath.DirectInternet, GnsTransportCapabilities.ClassifyEstablishedPath(isLan: false, isRelayed: false));
        Assert.Equal(ConnectionPath.Failed, GnsTransportCapabilities.ClassifyEstablishedPath(isLan: false, isRelayed: true));
    }

    static void LanHostingRejectsUnsafeAddress()
    {
        Assert.Throws<ArgumentException>(() =>
            GnsDirectHost.CreateLan(IPAddress.Parse("203.0.113.1"), TimeSpan.FromMinutes(1)));
    }

    static void AssistedOptionsValidateStun()
    {
        AssistedTransportOptions.InternetDirectOnly.Validate();
        Assert.Equal(
            AssistedTransportOptions.UpstreamTestStunServer,
            AssistedTransportOptions.ParseStunServers(AssistedTransportOptions.UpstreamTestStunServer).Single());
        Assert.Throws<ArgumentException>(() => AssistedTransportOptions.ParseStunServers("https://stun.example:3478"));
        Assert.Throws<ArgumentException>(() => AssistedTransportOptions.ParseStunServers("stun.example:3478,stun.example:3478"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AssistedTransportOptions
        {
            InitialTimeoutMilliseconds = 1,
        }.Validate());
    }

    static void NetworkTestInvitationRoundTrips()
    {
        var bytes = NewAssistedInvitationBytes();
        try
        {
            using var assisted = AssistedInvitation.Import(bytes, allowInsecureLoopback: true);
            const string testId = "0123456789abcdef0123456789abcdef";
            var code = NetworkTestInvitationCode.Create(testId, assisted, AssistedTransportOptions.LocalOnly);
            var link = NetworkTestInvitationCode.CreateShareLink(code, new Uri("http://127.0.0.1:8080"));
            using var fromCode = NetworkTestInvitationCode.Parse(code, allowInsecureLoopback: true);
            using var fromLink = NetworkTestInvitationCode.Parse(link, allowInsecureLoopback: true);
            Assert.Equal(testId, fromCode.TestId);
            Assert.Equal(testId, fromLink.TestId);
            Assert.Equal(assisted.HostIdentity, fromLink.TransportInvitation.HostIdentity);
            Assert.False(link.Contains("accessToken", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    static void NetworkTestWireRoundTrips()
    {
        var payload = Convert.ToBase64String(RandomNumberGenerator.GetBytes(1_024));
        var source = new NetworkTestWireMessage(
            NetworkTestWireProtocol.CurrentVersion,
            NetworkTestMessageType.ReliableProbe,
            "0123456789abcdef0123456789abcdef",
            7,
            123,
            0,
            0,
            null,
            payload,
            null);
        var encoded = NetworkTestWireProtocol.Encode(source);
        try
        {
            Assert.True(NetworkTestWireProtocol.TryDecode(encoded, out var decoded, out _));
            Assert.Equal(source, decoded);
            Assert.Equal(NetworkTestWireProtocol.HashPayload(payload), NetworkTestWireProtocol.HashPayload(decoded!.PayloadBase64));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(encoded);
        }
    }

    static void NetworkTestWireRejectsUnknownField()
    {
        var json = "{\"version\":1,\"type\":1,\"testId\":\"0123456789abcdef0123456789abcdef\",\"sequence\":1,\"timestampMicroseconds\":0,\"auxiliaryTimestampOne\":0,\"auxiliaryTimestampTwo\":0,\"code\":\"hello\",\"payloadBase64\":null,\"invitationCode\":null,\"extra\":true}";
        Assert.False(NetworkTestWireProtocol.TryDecode(Encoding.UTF8.GetBytes(json), out _, out _));
    }

    static void NetworkTestReportRedactsIp()
    {
        Assert.Equal("<ip-redacted>", NetworkTestReport.RedactSignalingHost(new Uri("https://203.0.113.10")));
        Assert.Equal("signal.example.org", NetworkTestReport.RedactSignalingHost(new Uri("https://signal.example.org")));
    }

}
