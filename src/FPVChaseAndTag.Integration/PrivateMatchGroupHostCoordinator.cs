using System.Security.Cryptography;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.Integration;

public enum PrivateMatchGroupInvitationSlotState
{
    Vacant = 0,
    Connected,
    Consumed,
}

public sealed record PrivateMatchGroupInvitationSlot(
    string ParticipantId,
    string InvitationCode,
    string InvitationLink,
    DateTimeOffset ExpiresAtUtc,
    PrivateMatchGroupInvitationSlotState State = PrivateMatchGroupInvitationSlotState.Vacant);

/// <summary>
/// Authenticated direct-GNS coordinator for one fixed two-to-eight-player
/// room. The signaling socket is owned by <see cref="GnsAssistedHostGroup"/>
/// and is used only for native rendezvous signals; every message processed
/// here travels on a verified peer connection.
/// </summary>
public sealed partial class PrivateMatchGroupHostCoordinator : IAsyncDisposable
{
    internal const long GroupRosterAssemblyTimeoutMicroseconds = 30L * 60L * 1_000_000L;
    private const int MaximumProtocolViolations = 16;
    private const int MaximumPendingClockResponses = 8;
    private const long StartRetryMicroseconds = 2_000_000;
    private const long MinimumScheduleAcknowledgementLeadMicroseconds = 250_000;
    private readonly GnsAssistedHostGroup _transport;
    private readonly string _sessionId;
    private readonly string _matchId;
    private readonly string _hostDisplayName;
    private readonly string? _hostAvatarBase64;
    private readonly PrivateMatchDiagnosticTrace? _diagnostics;
    private readonly object _configurationGate = new();
    private ChaseAndTagRules _rules;
    private string _initialHunterId;
    private int _rematchAutoReturnSeconds = 10;
    private PendingLobbyConfiguration? _pendingLobbyConfiguration;
    private readonly Dictionary<string, PeerContext> _peers;
    private readonly IReadOnlyList<PrivateMatchGroupInvitationSlot> _invitationSlots;
    private readonly Dictionary<string, DroneProfileUpdateMessage> _droneProfiles =
        new(StringComparer.Ordinal);
    private readonly Queue<DroneProfileUpdateMessage> _profileEvents = [];
    private readonly Queue<GroupTelemetryUpdateMessage> _telemetryEvents = [];
    private PrivateMatchGroupHostRuntime? _runtime;
    private ulong _hostTelemetrySequence;
    private bool _hostHasSourceSequence;
    private uint _hostLastSourceSequence;
    private uint _hostLastSessionEpoch;
    private bool _startRequested;
    private ulong _startRequestId;
    private long _nextStartProbeAt;
    private StartScheduleMessage? _pendingSchedule;
    private bool _startCommitted;
    private bool _disposed;

    private PrivateMatchGroupHostCoordinator(
        GnsAssistedHostGroup transport,
        string sessionId,
        string matchId,
        string hostDisplayName,
        string? hostAvatarBase64,
        ChaseAndTagRules rules,
        string initialHunterId,
        IReadOnlyList<PrivateMatchGroupInvitationSlot> invitationSlots,
        PrivateMatchDiagnosticTrace? diagnostics)
    {
        _transport = transport;
        _sessionId = sessionId;
        _matchId = matchId;
        _hostDisplayName = hostDisplayName;
        _hostAvatarBase64 = hostAvatarBase64;
        _diagnostics = diagnostics;
        _rules = rules;
        _initialHunterId = initialHunterId;
        _invitationSlots = invitationSlots;
        _peers = invitationSlots.ToDictionary(
            slot => slot.ParticipantId,
            slot => new PeerContext(slot.ParticipantId),
            StringComparer.Ordinal);
    }

    public IReadOnlyList<PrivateMatchGroupInvitationSlot> InvitationSlots => _invitationSlots
        .Select(slot => slot with
        {
            State = _peers.TryGetValue(slot.ParticipantId, out var peer)
                ? peer.SecurityVerified
                    ? PrivateMatchGroupInvitationSlotState.Connected
                    : peer.EverAuthenticated
                        ? PrivateMatchGroupInvitationSlotState.Consumed
                        : PrivateMatchGroupInvitationSlotState.Vacant
                : PrivateMatchGroupInvitationSlotState.Consumed,
        })
        .ToArray();

    public string SessionId => _sessionId;

    public string MatchId => _matchId;

    public long NowMicroseconds => _transport.NowMicroseconds;

    public bool RosterReady => _runtime is not null;

    public int AuthenticatedParticipantCount => 1 + _peers.Values.Count(peer =>
        peer.SecurityVerified && peer.Join is not null);

    public MatchSnapshot? Snapshot => _runtime?.Snapshot;

    public IReadOnlyDictionary<string, DroneProfileUpdateMessage> DroneProfiles => _droneProfiles;

    /// <summary>
    /// Replaces host-owned lobby rules while preserving the room's immutable
    /// authenticated roster. Once the runtime exists, the change is queued for
    /// the coordinator thread and fanned out as personalized configuration.
    /// </summary>
    public bool TryUpdateLobbyConfiguration(
        ChaseAndTagRules rules,
        string initialHunterId,
        int? rematchAutoReturnSeconds = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ObjectDisposedException.ThrowIf(_disposed, this);
        var normalized = rules with { MaximumPlayers = _peers.Count + 1 };
        normalized.Validate();
        var participantIds = _peers.Keys
            .Append(PrivateMatchOptions.HostParticipantId)
            .Select(value => new PlayerId(value))
            .ToArray();
        normalized.ValidateParticipantOverrides(participantIds);
        if (!string.Equals(initialHunterId, PrivateMatchOptions.RandomHunterId, StringComparison.Ordinal) &&
            !participantIds.Any(value => string.Equals(value.Value, initialHunterId, StringComparison.Ordinal)))
        {
            throw new ArgumentException("The initial hunter is not in the configured room.", nameof(initialHunterId));
        }
        var normalizedAutoReturnSeconds = rematchAutoReturnSeconds ?? _rematchAutoReturnSeconds;
        if (normalizedAutoReturnSeconds is < 5 or > 30)
        {
            throw new ArgumentOutOfRangeException(nameof(rematchAutoReturnSeconds));
        }

        lock (_configurationGate)
        {
            if (_runtime is null)
            {
                _rules = normalized;
                _initialHunterId = initialHunterId;
                _rematchAutoReturnSeconds = normalizedAutoReturnSeconds;
                return true;
            }
            if (_runtime.Snapshot.Phase is not (MatchPhase.Lobby or MatchPhase.Ready))
            {
                return false;
            }
            _pendingLobbyConfiguration = new(
                normalized,
                initialHunterId,
                normalizedAutoReturnSeconds);
            return true;
        }
    }

    public static Task<PrivateMatchGroupHostCoordinator> CreateAsync(
        Uri signalingEndpoint,
        string hostDisplayName,
        int maximumPlayers,
        ChaseAndTagRules rules,
        string initialHunterId = PrivateMatchOptions.HostParticipantId,
        AssistedTransportOptions? transportOptions = null,
        bool allowInsecureLoopback = false,
        string? hostAvatarBase64 = null,
        PrivateMatchDiagnosticTrace? diagnostics = null,
        CancellationToken cancellationToken = default) => CreateCoreAsync(
            signalingEndpoint,
            creationKey: null,
            hostDisplayName,
            maximumPlayers,
            rules,
            initialHunterId,
            transportOptions,
            allowInsecureLoopback,
            hostAvatarBase64,
            diagnostics,
            cancellationToken);

    public static Task<PrivateMatchGroupHostCoordinator> CreateAsync(
        Uri signalingEndpoint,
        string creationKey,
        string hostDisplayName,
        int maximumPlayers,
        ChaseAndTagRules rules,
        string initialHunterId = PrivateMatchOptions.HostParticipantId,
        AssistedTransportOptions? transportOptions = null,
        bool allowInsecureLoopback = false,
        string? hostAvatarBase64 = null,
        PrivateMatchDiagnosticTrace? diagnostics = null,
        CancellationToken cancellationToken = default) => CreateCoreAsync(
            signalingEndpoint,
            creationKey,
            hostDisplayName,
            maximumPlayers,
            rules,
            initialHunterId,
            transportOptions,
            allowInsecureLoopback,
            hostAvatarBase64,
            diagnostics,
            cancellationToken);

    private static async Task<PrivateMatchGroupHostCoordinator> CreateCoreAsync(
        Uri signalingEndpoint,
        string? creationKey,
        string hostDisplayName,
        int maximumPlayers,
        ChaseAndTagRules rules,
        string initialHunterId,
        AssistedTransportOptions? transportOptions,
        bool allowInsecureLoopback,
        string? hostAvatarBase64,
        PrivateMatchDiagnosticTrace? diagnostics,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(signalingEndpoint);
        ArgumentException.ThrowIfNullOrWhiteSpace(hostDisplayName);
        if (hostDisplayName.Length > 64 || hostDisplayName.Any(char.IsControl))
        {
            throw new ArgumentOutOfRangeException(nameof(hostDisplayName));
        }
        if (!AvatarPayload.IsValidOptional(hostAvatarBase64))
        {
            throw new ArgumentException("The host avatar payload is invalid.", nameof(hostAvatarBase64));
        }
        if (maximumPlayers is < 2 or > 8)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumPlayers));
        }
        ArgumentNullException.ThrowIfNull(rules);
        var normalizedRules = rules with { MaximumPlayers = maximumPlayers };
        normalizedRules.Validate();
        var remoteIds = Enumerable.Range(1, maximumPlayers - 1)
            .Select(index => $"CLIENT-{index}")
            .ToArray();
        if (!string.Equals(initialHunterId, PrivateMatchOptions.RandomHunterId, StringComparison.Ordinal) &&
            !string.Equals(initialHunterId, PrivateMatchOptions.HostParticipantId, StringComparison.Ordinal) &&
            !remoteIds.Contains(initialHunterId, StringComparer.Ordinal))
        {
            throw new ArgumentException("The initial hunter is not in the configured room.", nameof(initialHunterId));
        }

        transportOptions ??= AssistedTransportOptions.InternetDirectOnly;
        transportOptions.Validate();
        var transport = creationKey is null
            ? await GnsAssistedHostGroup.CreateAsync(
                signalingEndpoint,
                remoteIds,
                TimeSpan.FromMinutes(30),
                allowInsecureLoopback,
                transportOptions,
                cancellationToken).ConfigureAwait(false)
            : await GnsAssistedHostGroup.CreateAsync(
                signalingEndpoint,
                creationKey,
                remoteIds,
                TimeSpan.FromMinutes(30),
                allowInsecureLoopback,
                transportOptions,
                cancellationToken).ConfigureAwait(false);
        try
        {
            var sessionId = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            var matchId = "match-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
            diagnostics?.SetSessionContext("host", sessionId, matchId);
            var invitationSlots = transport.InvitationSlots.Select(slot =>
            {
                var code = PrivateMatchInvitationCode.Create(
                    sessionId,
                    matchId,
                    slot.Invitation,
                    transportOptions,
                    slot.ParticipantId);
                return new PrivateMatchGroupInvitationSlot(
                    slot.ParticipantId,
                    code,
                    PrivateMatchInvitationCode.CreateShareLink(code, signalingEndpoint),
                    slot.Invitation.ExpiresAt.ToUniversalTime());
            }).ToArray();
            return new PrivateMatchGroupHostCoordinator(
                transport,
                sessionId,
                matchId,
                hostDisplayName,
                hostAvatarBase64,
                normalizedRules,
                initialHunterId,
                invitationSlots,
                diagnostics);
        }
        catch
        {
            await transport.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public void Poll()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _transport.Poll();
        SynchronizeConnections();
        while (_transport.TryReceive(out var received))
        {
            ProcessPacket(received);
        }
        TryCreateRuntime();
        FlushDroneProfiles();
        ApplyPendingLobbyConfiguration();
        TickStartHandshake();
    }

    public void ReportHostReady(bool ready) => _runtime?.ReportHostReady(ready);

    public void RequestStart()
    {
        if (_startRequested || _pendingSchedule is not null || _startCommitted)
        {
            return;
        }
        _startRequested = true;
        _pendingSchedule = null;
        foreach (var peer in _peers.Values)
        {
            peer.StartProbeAcknowledged = false;
            peer.StartScheduleAcknowledged = false;
        }
    }

    public bool SubmitLocalTelemetry(TelemetrySample sample, out string error)
    {
        if (_runtime is null)
        {
            error = "group roster is incomplete";
            return false;
        }
        var accepted = _runtime.SubmitLocalTelemetry(sample, NowMicroseconds, out error);
        if (!accepted || string.IsNullOrWhiteSpace(sample.MapId))
        {
            return accepted;
        }

        var boundary = sample.Discontinuity.ToPositionBoundary();
        var sourceGap = _hostHasSourceSequence &&
            (sample.SessionEpoch != _hostLastSessionEpoch ||
             sample.Sequence <= _hostLastSourceSequence ||
             _hostLastSourceSequence != uint.MaxValue && sample.Sequence > _hostLastSourceSequence + 1);
        if (sourceGap && boundary == PositionBoundary.None)
        {
            boundary = PositionBoundary.Gap;
        }
        _hostHasSourceSequence = true;
        _hostLastSourceSequence = sample.Sequence;
        _hostLastSessionEpoch = sample.SessionEpoch;
        var message = new GroupTelemetryUpdateMessage(
            _sessionId,
            PrivateMatchOptions.HostParticipantId,
            ++_hostTelemetrySequence,
            NowMicroseconds,
            sample.PositionMeters.X,
            sample.PositionMeters.Y,
            sample.PositionMeters.Z,
            sample.PositionValid,
            sample.MapId,
            sample.SessionEpoch,
            boundary,
            sample.OrientationValid,
            sample.OrientationValid ? sample.RotationDegrees.X : 0,
            sample.OrientationValid ? sample.RotationDegrees.Y : 0,
            sample.OrientationValid ? sample.RotationDegrees.Z : 0);
        EnqueueBounded(_telemetryEvents, message);
        Broadcast(message, reliable: false, ProtocolChannel.ExpiringTelemetry);
        return true;
    }

    public SynchronizedFrameStatus Advance()
    {
        if (_runtime is null)
        {
            return SynchronizedFrameStatus.AwaitingSamples;
        }
        return _runtime.Advance(NowMicroseconds);
    }

    public bool BroadcastState(bool reliable)
    {
        if (_runtime is null)
        {
            return false;
        }
        Broadcast(
            new StateUpdateMessage(
                _runtime.CreateAuthoritativeState(),
                RequiresAcknowledgement: reliable),
            reliable,
            reliable ? ProtocolChannel.ReliableControl : ProtocolChannel.ExpiringState);
        return true;
    }

    public void Finish() => _runtime?.Finish();

    public bool ResetForRematch()
    {
        if (_runtime is null || !_runtime.ResetForRematch())
        {
            return false;
        }

        lock (_configurationGate)
        {
            _rules = _runtime.Configuration.Rules;
            _initialHunterId = _runtime.Configuration.InitialHunterId;
            _rematchAutoReturnSeconds = _runtime.Configuration.RematchAutoReturnSeconds;
            _pendingLobbyConfiguration = null;
        }
        ResetStartHandshakeForRematch();
        _telemetryEvents.Clear();
        BroadcastConfiguration();
        return true;
    }

    public bool TryTakeDroneProfileUpdate(out DroneProfileUpdateMessage update)
    {
        if (_profileEvents.TryDequeue(out var item))
        {
            update = item;
            return true;
        }
        update = null!;
        return false;
    }

    public bool TryTakeRemoteTelemetry(out GroupTelemetryUpdateMessage update)
    {
        if (_telemetryEvents.TryDequeue(out var item))
        {
            update = item;
            return true;
        }
        update = null!;
        return false;
    }

    public bool PublishHostDroneProfile(DroneProfileUpdateMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!string.Equals(message.SessionId, _sessionId, StringComparison.Ordinal) ||
            !string.Equals(message.ParticipantId, PrivateMatchOptions.HostParticipantId, StringComparison.Ordinal))
        {
            return false;
        }
        if (_droneProfiles.TryGetValue(message.ParticipantId, out var current) &&
            !CanAcceptDroneProfileUpdate(current, message))
        {
            return false;
        }
        var encoded = ProtocolCodec.Encode(message, 1, ProtocolChannel.ReliableControl);
        if (!ProtocolCodec.TryDecode(encoded, out var envelope, out _))
        {
            return false;
        }
        _droneProfiles[message.ParticipantId] = (DroneProfileUpdateMessage)envelope.Message;
        return true;
    }

    internal static bool IsMessageBoundToAuthenticatedPeer(
        string authenticatedParticipantId,
        string expectedSessionId,
        string expectedMatchId,
        IProtocolMessage message) => message switch
        {
            SecureJoinRequestMessage join =>
                string.Equals(join.ParticipantId, authenticatedParticipantId, StringComparison.Ordinal) &&
                string.Equals(join.SessionId, expectedSessionId, StringComparison.Ordinal) &&
                string.Equals(join.MatchId, expectedMatchId, StringComparison.Ordinal),
            ReadyUpdateMessage ready =>
                string.Equals(ready.ParticipantId, authenticatedParticipantId, StringComparison.Ordinal) &&
                string.Equals(ready.SessionId, expectedSessionId, StringComparison.Ordinal),
            TelemetryMessage telemetry =>
                string.Equals(telemetry.ParticipantId, authenticatedParticipantId, StringComparison.Ordinal) &&
                string.Equals(telemetry.SessionId, expectedSessionId, StringComparison.Ordinal),
            DroneProfileUpdateMessage profile =>
                string.Equals(profile.ParticipantId, authenticatedParticipantId, StringComparison.Ordinal) &&
                string.Equals(profile.SessionId, expectedSessionId, StringComparison.Ordinal),
            StartReadinessAcknowledgementMessage acknowledgement => string.Equals(
                acknowledgement.MatchId,
                expectedMatchId,
                StringComparison.Ordinal),
            StartScheduleAcknowledgementMessage acknowledgement => string.Equals(
                acknowledgement.MatchId,
                expectedMatchId,
                StringComparison.Ordinal),
            StateAcknowledgementMessage acknowledgement => string.Equals(
                acknowledgement.MatchId,
                expectedMatchId,
                StringComparison.Ordinal),
            _ => true,
        };

    internal static bool CanAcceptDroneProfileUpdate(
        DroneProfileUpdateMessage? current,
        DroneProfileUpdateMessage incoming) =>
        DroneProfileUpdatePolicy.ShouldAccept(current, incoming);

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        await _transport.DisposeAsync().ConfigureAwait(false);
    }

    private void SynchronizeConnections()
    {
        foreach (var snapshot in _transport.GetPeerSnapshots())
        {
            var peer = _peers[snapshot.ParticipantId];
            var connected = snapshot.Connected && snapshot.SecurityVerified;
            if (peer.SecurityVerified == connected)
            {
                continue;
            }
            peer.SecurityVerified = connected;
            peer.EverAuthenticated |= connected;
            if (!connected)
            {
                peer.ResetAfterDisconnect();
            }
            if (_runtime is not null)
            {
                _runtime.SetParticipantConnected(peer.ParticipantId, connected && peer.Join is not null);
            }
        }
    }

    private void ProcessPacket(AssistedGroupReceivedPacket received)
    {
        var peer = _peers[received.ParticipantId];
        if (!peer.SecurityVerified ||
            !ProtocolCodec.TryDecode(received.Packet.Data, out var envelope, out _))
        {
            RegisterViolation(peer);
            return;
        }
        var decision = CheckClientEnvelope(
            envelope, peer.ReceiveSequences, peer.ParticipantId, _sessionId, _matchId);
        var accepted = decision == ProtocolSequenceDecision.Accept;
        _diagnostics?.RecordTransport(
            PrivateMatchDiagnosticDirection.Received,
            envelope.MessageType,
            envelope.Sequence,
            received.Packet.ReceivedAtMicroseconds,
            accepted);
        if (!accepted)
        {
            // Expiring packets can arrive out of order on a healthy link.
            // Still discard them before ingress, readiness or fanout.
            if (decision != ProtocolSequenceDecision.DropLateTelemetry || peer.Join is null || _runtime is null)
            {
                RegisterViolation(peer);
            }
            return;
        }

        switch (envelope.Message)
        {
            case SecureJoinRequestMessage join:
                ProcessJoin(peer, join);
                break;
            case TimeSyncRequestMessage request when peer.Join is not null:
                var response = new TimeSyncResponseMessage(
                    request.ClientSendMicroseconds,
                    received.Packet.ReceivedAtMicroseconds,
                    NowMicroseconds);
                peer.PendingClock[request.ClientSendMicroseconds] = response;
                while (peer.PendingClock.Count > MaximumPendingClockResponses)
                {
                    peer.PendingClock.Remove(peer.PendingClock.Keys.Min());
                }
                Send(peer, response, reliable: true, ProtocolChannel.ReliableControl);
                break;
            case TimeSyncResultMessage result when peer.Join is not null:
                if (!peer.PendingClock.Remove(result.ClientSendMicroseconds, out var expected) ||
                    expected.HostReceiveMicroseconds != result.HostReceiveMicroseconds ||
                    expected.HostSendMicroseconds != result.HostSendMicroseconds ||
                    !peer.Clock.TryAddSample(
                        result.ClientSendMicroseconds,
                        result.HostReceiveMicroseconds,
                        result.HostSendMicroseconds,
                        result.ClientReceiveMicroseconds,
                        out var clockSample))
                {
                    RegisterViolation(peer);
                }
                else
                {
                    _diagnostics?.RecordClockMapping(NowMicroseconds, clockSample, peer.Clock);
                }
                break;
            case ReadyUpdateMessage ready when _runtime is not null:
                _runtime.ReportParticipantReady(ready, received.Packet.ReceivedAtMicroseconds);
                break;
            case TelemetryMessage telemetry when _runtime is not null:
                if (_runtime.SubmitRemoteTelemetry(
                    telemetry,
                    received.Packet.ReceivedAtMicroseconds,
                    out _))
                {
                    var relayed = new GroupTelemetryUpdateMessage(
                        telemetry.SessionId,
                        telemetry.ParticipantId,
                        telemetry.Sequence,
                        received.Packet.ReceivedAtMicroseconds,
                        telemetry.X,
                        telemetry.Y,
                        telemetry.Z,
                        telemetry.IsValid,
                        telemetry.MapId,
                        telemetry.SessionEpoch,
                        telemetry.Boundary,
                        telemetry.OrientationValid,
                        telemetry.PitchDegrees,
                        telemetry.YawDegrees,
                        telemetry.RollDegrees);
                    EnqueueBounded(_telemetryEvents, relayed);
                    Broadcast(
                        relayed,
                        reliable: false,
                        ProtocolChannel.ExpiringTelemetry);
                }
                break;
            case DroneProfileUpdateMessage profile when _runtime is not null:
                ProcessDroneProfile(peer, profile);
                break;
            case StartReadinessAcknowledgementMessage acknowledgement when
                _runtime is not null && IsCurrentStartReadinessAcknowledgement(
                    acknowledgement,
                    _matchId,
                    _startRequested,
                    _startRequestId):
                peer.StartProbeAcknowledged = true;
                TryCreateStartSchedule();
                break;
            case StartScheduleAcknowledgementMessage acknowledgement when
                _pendingSchedule is { } schedule &&
                acknowledgement.RequestId == schedule.RequestId &&
                acknowledgement.CountdownStartHostMicroseconds == schedule.CountdownStartHostMicroseconds &&
                string.Equals(acknowledgement.MatchId, _matchId, StringComparison.Ordinal):
                peer.StartScheduleAcknowledged = true;
                TryCommitStartSchedule();
                break;
            case StateAcknowledgementMessage acknowledgement when
                _runtime is not null &&
                string.Equals(acknowledgement.MatchId, _matchId, StringComparison.Ordinal) &&
                acknowledgement.StateVersion <= _runtime.Snapshot.StateVersion:
                peer.LastAcknowledgedStateVersion = Math.Max(
                    peer.LastAcknowledgedStateVersion,
                    acknowledgement.StateVersion);
                break;
            case GoodbyeMessage:
                _ = _transport.Disconnect(peer.ParticipantId, "peer goodbye");
                break;
        }
    }

    private void ProcessJoin(PeerContext peer, SecureJoinRequestMessage join)
    {
        if (!string.Equals(join.SessionId, _sessionId, StringComparison.Ordinal) ||
            !string.Equals(join.MatchId, _matchId, StringComparison.Ordinal) ||
            peer.Join is not null && peer.Join != join || _runtime is not null)
        {
            RegisterViolation(peer);
            return;
        }
        peer.Join ??= join;
        Send(
            peer,
            new JoinAcceptedMessage(_sessionId, peer.ParticipantId),
            reliable: true,
            ProtocolChannel.ReliableControl);
    }

    private void TryCreateRuntime()
    {
        if (_peers.Values.Any(peer => !peer.SecurityVerified || peer.Join is null))
        {
            return;
        }
        var participants = new List<PrivateMatchGroupParticipant>(_peers.Count + 1)
        {
            new(PrivateMatchOptions.HostParticipantId, _hostDisplayName, _hostAvatarBase64),
        };
        participants.AddRange(_peers.Values
            .OrderBy(peer => peer.ParticipantId, StringComparer.Ordinal)
            .Select(peer => new PrivateMatchGroupParticipant(
                peer.ParticipantId,
                peer.Join!.DisplayName,
                peer.Join.AvatarBase64)));
        PrivateMatchGroupOptions options;
        lock (_configurationGate)
        {
            if (_runtime is not null)
            {
                return;
            }
            options = new PrivateMatchGroupOptions
            {
                SessionId = _sessionId,
                MatchId = _matchId,
                HostParticipantId = PrivateMatchOptions.HostParticipantId,
                Participants = participants,
                Rules = _rules,
                InitialHunterId = _initialHunterId,
                RematchAutoReturnSeconds = _rematchAutoReturnSeconds,
            };
            _runtime = new PrivateMatchGroupHostRuntime(
                options,
                _peers.ToDictionary(
                    pair => pair.Key,
                    pair => pair.Value.Clock,
                    StringComparer.Ordinal),
                diagnostics: _diagnostics);
        }
        foreach (var peer in _peers.Values)
        {
            _runtime.SetParticipantConnected(peer.ParticipantId, connected: true);
            Send(peer, options.ToConfiguration(peer.ParticipantId), reliable: true, ProtocolChannel.ReliableControl);
        }
    }

    private void ApplyPendingLobbyConfiguration()
    {
        PendingLobbyConfiguration? pending;
        lock (_configurationGate)
        {
            pending = _pendingLobbyConfiguration;
            _pendingLobbyConfiguration = null;
        }
        if (pending is null || _runtime is null ||
            !_runtime.UpdateConfiguration(
                pending.Rules,
                pending.InitialHunterId,
                pending.RematchAutoReturnSeconds))
        {
            return;
        }

        lock (_configurationGate)
        {
            _rules = pending.Rules;
            _initialHunterId = pending.InitialHunterId;
            _rematchAutoReturnSeconds = pending.RematchAutoReturnSeconds;
        }
        BroadcastConfiguration();
    }

    private void ProcessDroneProfile(PeerContext peer, DroneProfileUpdateMessage profile)
    {
        if (_droneProfiles.TryGetValue(peer.ParticipantId, out var current) &&
            !CanAcceptDroneProfileUpdate(current, profile))
        {
            return;
        }
        _droneProfiles[peer.ParticipantId] = profile;
        EnqueueBounded(_profileEvents, profile);
    }

    private void FlushDroneProfiles()
    {
        // The reliable join/configuration stream must establish the roster
        // before any of these presentation-only messages are delivered.
        if (_runtime is null)
        {
            return;
        }
        foreach (var peer in _peers.Values)
        {
            if (!peer.SecurityVerified || peer.Join is null || NowMicroseconds < peer.NextDroneProfileSendAt)
            {
                continue;
            }
            foreach (var update in PendingDroneProfiles(peer.ParticipantId, _droneProfiles, peer.SentDroneProfiles))
            {
                if (!Send(peer, update, reliable: true, ProtocolChannel.ReliableControl))
                {
                    peer.NextDroneProfileSendAt = NowMicroseconds + DroneProfileUpdatePolicy.SendRetryMicroseconds;
                    break;
                }
                peer.SentDroneProfiles[update.ParticipantId] = update;
            }
        }
    }

    internal static IEnumerable<DroneProfileUpdateMessage> PendingDroneProfiles(
        string recipientId,
        IReadOnlyDictionary<string, DroneProfileUpdateMessage> profiles,
        IReadOnlyDictionary<string, DroneProfileUpdateMessage> sent) =>
        profiles.Values.Where(profile =>
            !string.Equals(profile.ParticipantId, recipientId, StringComparison.Ordinal) &&
            (!sent.TryGetValue(profile.ParticipantId, out var previous) || !ReferenceEquals(previous, profile)));

    private void TickStartHandshake()
    {
        if (_runtime?.AutomaticSeriesStartRequested == true &&
            !_startRequested && _pendingSchedule is null && !_startCommitted)
        {
            RequestStart();
        }
        if (_startCommitted)
        {
            if (_runtime?.Snapshot.Phase != MatchPhase.Ready)
            {
                _startCommitted = false;
            }
            return;
        }
        if (_runtime is null || !_startRequested || !_runtime.ReadyToStart)
        {
            if (_pendingSchedule is not null || _peers.Values.Any(peer => peer.StartProbeAcknowledged))
            {
                CancelStart("readiness-lost");
            }
            return;
        }
        if (_pendingSchedule is { } schedule)
        {
            if (NowMicroseconds >= schedule.CountdownStartHostMicroseconds -
                MinimumScheduleAcknowledgementLeadMicroseconds)
            {
                CancelStart("schedule-timeout");
            }
            return;
        }
        if (_peers.Values.All(peer => peer.StartProbeAcknowledged))
        {
            TryCreateStartSchedule();
            return;
        }
        if (NowMicroseconds < _nextStartProbeAt)
        {
            return;
        }
        _startRequestId = InvalidateStartRequestId(_startRequestId);
        foreach (var peer in _peers.Values)
        {
            peer.StartProbeAcknowledged = false;
            peer.StartScheduleAcknowledged = false;
        }
        Broadcast(
            new StartReadinessProbeMessage(_matchId, _startRequestId),
            reliable: true,
            ProtocolChannel.ReliableControl);
        _nextStartProbeAt = SaturatingAdd(NowMicroseconds, StartRetryMicroseconds);
    }

    private void TryCreateStartSchedule()
    {
        if (_runtime is null || !_runtime.ReadyToStart ||
            !_peers.Values.All(peer => peer.StartProbeAcknowledged) || _pendingSchedule is not null)
        {
            return;
        }
        var maximumRtt = _transport.GetPeerSnapshots().Max(snapshot => snapshot.Metrics.RoundTripMilliseconds);
        var lead = HostStartSynchronizer.CalculateScheduleLeadMicroseconds(maximumRtt, 0);
        var countdownStart = SaturatingAdd(NowMicroseconds, lead);
        var runningStart = SaturatingAdd(countdownStart, _rules.InitialCountdown.Ticks / 10);
        _pendingSchedule = new StartScheduleMessage(
            _matchId,
            _startRequestId,
            countdownStart,
            runningStart);
        Broadcast(_pendingSchedule, reliable: true, ProtocolChannel.ReliableControl);
    }

    private void TryCommitStartSchedule()
    {
        if (_runtime is null || _pendingSchedule is not { } schedule ||
            !_peers.Values.All(peer => peer.StartScheduleAcknowledged) ||
            NowMicroseconds >= schedule.CountdownStartHostMicroseconds -
                MinimumScheduleAcknowledgementLeadMicroseconds ||
            !_runtime.ScheduleStart(schedule.CountdownStartHostMicroseconds))
        {
            return;
        }
        _pendingSchedule = null;
        _startRequested = false;
        _startCommitted = true;
        foreach (var peer in _peers.Values)
        {
            peer.StartProbeAcknowledged = false;
            peer.StartScheduleAcknowledged = false;
        }
    }

    private void CancelStart(string reason)
    {
        if (_startRequestId > 0)
        {
            Broadcast(
                new StartScheduleCancellationMessage(_matchId, _startRequestId, reason),
                reliable: true,
                ProtocolChannel.ReliableControl);
        }
        _pendingSchedule = null;
        _startRequested = false;
        _startCommitted = false;
        foreach (var peer in _peers.Values)
        {
            peer.StartProbeAcknowledged = false;
            peer.StartScheduleAcknowledged = false;
        }
    }

    private void ResetStartHandshakeForRematch()
    {
        // Invalidate the previous round immediately. Poll processes inbound
        // acknowledgements before the next handshake tick, so merely retaining
        // the old id would leave a short window where a delayed ACK could count.
        _startRequestId = checked(_startRequestId + 1);
        _startRequested = false;
        _pendingSchedule = null;
        _startCommitted = false;
        _nextStartProbeAt = NowMicroseconds;
        foreach (var peer in _peers.Values)
        {
            peer.StartProbeAcknowledged = false;
            peer.StartScheduleAcknowledged = false;
        }
    }

    private void BroadcastConfiguration()
    {
        if (_runtime is null)
        {
            return;
        }
        foreach (var peer in _peers.Values.Where(peer => peer.SecurityVerified))
        {
            Send(
                peer,
                _runtime.Configuration.ToConfiguration(peer.ParticipantId),
                reliable: true,
                ProtocolChannel.ReliableControl);
        }
    }

    internal static ulong InvalidateStartRequestId(ulong currentRequestId) =>
        checked(currentRequestId + 1);

    internal static bool IsCurrentStartReadinessAcknowledgement(
        StartReadinessAcknowledgementMessage acknowledgement,
        string matchId,
        bool startRequested,
        ulong currentRequestId) =>
        startRequested &&
        acknowledgement.RequestId == currentRequestId &&
        string.Equals(acknowledgement.MatchId, matchId, StringComparison.Ordinal);

    private bool Send<T>(PeerContext peer, T message, bool reliable, ProtocolChannel channel)
        where T : IProtocolMessage
    {
        var sequence = ++peer.SendSequence;
        var encoded = ProtocolCodec.Encode(message, sequence, channel);
        var sent = _transport.TrySend(peer.ParticipantId, encoded, reliable);
        var sentAt = NowMicroseconds;
        _diagnostics?.RecordTransport(
            PrivateMatchDiagnosticDirection.Sent,
            T.MessageType,
            sequence,
            sentAt,
            sent);
        if (sent && message is StateUpdateMessage stateUpdate)
        {
            _diagnostics?.RecordAuthoritativeState(
                PrivateMatchDiagnosticDirection.Sent,
                sentAt,
                stateUpdate.State);
        }
        if (!sent && T.MessageType != ProtocolMessageType.DroneProfileUpdate)
        {
            throw new InvalidOperationException("group-transport-send-failed");
        }
        return sent;
    }

    private void Broadcast<T>(
        T message,
        bool reliable,
        ProtocolChannel channel,
        string? exceptParticipantId = null)
        where T : IProtocolMessage
    {
        foreach (var peer in _peers.Values)
        {
            if (!peer.SecurityVerified ||
                string.Equals(peer.ParticipantId, exceptParticipantId, StringComparison.Ordinal))
            {
                continue;
            }
            Send(peer, message, reliable, channel);
        }
    }

    internal static ProtocolSequenceDecision CheckClientEnvelope(
        DecodedEnvelope envelope,
        ProtocolSequenceGuard guard,
        string participantId,
        string sessionId,
        string matchId) =>
        ProtocolCodec.IsAllowedFromClient(envelope.MessageType) &&
        IsMessageBoundToAuthenticatedPeer(participantId, sessionId, matchId, envelope.Message)
            ? guard.CheckAndAdvance(envelope.Channel, envelope.Sequence)
            : ProtocolSequenceDecision.Reject;

    private void RegisterViolation(PeerContext peer)
    {
        peer.ProtocolViolations = checked(peer.ProtocolViolations + 1);
        if (peer.ProtocolViolations >= MaximumProtocolViolations)
        {
            _ = _transport.Disconnect(peer.ParticipantId, "protocol violation budget exceeded");
        }
    }

    private static long SaturatingAdd(long value, long increment) =>
        increment > 0 && value > long.MaxValue - increment ? long.MaxValue : value + increment;

    private static void EnqueueBounded<T>(Queue<T> queue, T item)
    {
        const int maximumEvents = 64;
        if (queue.Count >= maximumEvents)
        {
            queue.Dequeue();
        }
        queue.Enqueue(item);
    }

    private sealed class PeerContext(string participantId)
    {
        public string ParticipantId { get; } = participantId;

        public ClockSyncEstimator Clock { get; } = new();

        public ProtocolSequenceGuard ReceiveSequences { get; } = new();

        public Dictionary<long, TimeSyncResponseMessage> PendingClock { get; } = [];

        public Dictionary<string, DroneProfileUpdateMessage> SentDroneProfiles { get; } = new(StringComparer.Ordinal);

        public long NextDroneProfileSendAt { get; set; }

        public bool SecurityVerified { get; set; }

        public bool EverAuthenticated { get; set; }

        public SecureJoinRequestMessage? Join { get; set; }

        public ulong SendSequence { get; set; }

        public int ProtocolViolations { get; set; }

        public bool StartProbeAcknowledged { get; set; }

        public bool StartScheduleAcknowledged { get; set; }

        public ulong LastAcknowledgedStateVersion { get; set; }

        public void ResetAfterDisconnect()
        {
            Join = null;
            PendingClock.Clear();
            SentDroneProfiles.Clear();
            NextDroneProfileSendAt = 0;
            StartProbeAcknowledged = false;
            StartScheduleAcknowledged = false;
        }
    }

    private sealed record PendingLobbyConfiguration(
        ChaseAndTagRules Rules,
        string InitialHunterId,
        int RematchAutoReturnSeconds);
}
