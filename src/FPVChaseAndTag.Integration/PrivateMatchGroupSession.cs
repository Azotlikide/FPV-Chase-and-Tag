using System.Diagnostics;
using System.Threading.Channels;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Transport;
using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.Integration;

public sealed record PrivateMatchGroupProgress(
    string Phase,
    string Detail,
    AssistedConnectionDiagnostics? Diagnostics = null,
    PrivateMatchStateSnapshot? State = null,
    IReadOnlyList<PrivateMatchGroupInvitationSlot>? InvitationSlots = null,
    GroupMatchConfigurationMessage? Configuration = null,
    DroneProfileUpdateMessage? DroneProfile = null,
    GroupTelemetryUpdateMessage? RemoteTelemetry = null,
    GroupLatencyUpdateMessage? Latency = null,
    string? SourceParticipantId = null,
    int? ConnectedPlayers = null);

public sealed record PrivateMatchGroupReport(
    string Outcome,
    string? FailureCode,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset CompletedAtUtc,
    int ConfiguredPlayers,
    int ConnectedPlayers,
    int LocalTelemetrySamples,
    int RemoteProfileUpdates,
    ulong FinalStateVersion,
    string FinalPhase);

public sealed partial class PrivateMatchGroupHostCoordinator
{
    internal const long GroupDiagnosticsIntervalMicroseconds = 500_000;

    public async Task<PrivateMatchGroupReport> RunAsync(
        ITelemetryProvider telemetryProvider,
        PrivateMatchSessionControl control,
        IProgress<PrivateMatchGroupProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(telemetryProvider);
        ArgumentNullException.ThrowIfNull(control);
        PrivateMatchHostSession.ValidateRealProvider(telemetryProvider);
        ObjectDisposedException.ThrowIf(_disposed, this);

        var startedAt = DateTimeOffset.UtcNow;
        var startedAtMicroseconds = NowMicroseconds;
        using var telemetryCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var (telemetryChannel, telemetryPump) = PrivateMatchHostSession.StartTelemetryPump(
            telemetryProvider,
            control.NotifyActivity,
            telemetryCancellation.Token);
        var localTelemetrySamples = 0;
        var remoteProfileUpdates = 0;
        var lastProfileRevision = -1L;
        ulong lastProgressVersion = 0;
        var broadcasts = new GroupStateBroadcastPolicy();
        var rosterReported = false;
        var lastReportedConnectedPlayers = -1;
        string? lastReportedSlotStates = null;
        var lastDiagnosticsAt = -1L;
        var secureConnectionReported = false;
        var retainedConnectionReported = false;
        var outcome = "incomplete";
        string? failure = null;
        _diagnostics?.RecordConnection(PrivateMatchConnectionState.Starting, startedAtMicroseconds);
        _diagnostics?.RecordConnection(PrivateMatchConnectionState.WaitingForPeer, startedAtMicroseconds);
        progress?.Report(new PrivateMatchGroupProgress(
            "room",
            "group-invitations-ready",
            InvitationSlots: InvitationSlots));
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                if (control.TryGetLocalDroneProfileUpdate(
                        lastProfileRevision,
                        _sessionId,
                        PrivateMatchOptions.HostParticipantId,
                        out var profileRevision,
                        out var profile))
                {
                    lastProfileRevision = profileRevision;
                    _ = PublishHostDroneProfile(profile);
                }
                Poll();
                var connectedPlayers = AuthenticatedParticipantCount;
                if (ShouldTerminateForParticipantLoss(
                        RosterReady,
                        connectedPlayers,
                        _peers.Count + 1))
                {
                    // A group runtime has an immutable authenticated roster.
                    // Once one of those peers disappears it cannot safely be
                    // replaced in-place. End the room before the abandonment
                    // state can be replicated as a zero-duration match result
                    // or retained as a phantom rematch lobby.
                    throw new InvalidOperationException("group-participant-disconnected");
                }
                var invitationSlots = InvitationSlots;
                var slotStates = string.Join(
                    ',',
                    invitationSlots.Select(slot => (int)slot.State));
                if (!secureConnectionReported && connectedPlayers > 1)
                {
                    secureConnectionReported = true;
                    _diagnostics?.RecordConnection(
                        PrivateMatchConnectionState.SecureConnected,
                        NowMicroseconds);
                }
                if (connectedPlayers != lastReportedConnectedPlayers ||
                    !string.Equals(slotStates, lastReportedSlotStates, StringComparison.Ordinal))
                {
                    lastReportedConnectedPlayers = connectedPlayers;
                    lastReportedSlotStates = slotStates;
                    progress?.Report(new PrivateMatchGroupProgress(
                        "lobby",
                        "group-roster-progress",
                        InvitationSlots: invitationSlots,
                        ConnectedPlayers: connectedPlayers));
                }
                if (lastDiagnosticsAt < 0 ||
                    NowMicroseconds - lastDiagnosticsAt >= GroupDiagnosticsIntervalMicroseconds)
                {
                    lastDiagnosticsAt = NowMicroseconds;
                    var peerSnapshots = _transport.GetPeerSnapshots();
                    foreach (var peer in peerSnapshots.Where(snapshot =>
                                 snapshot.SecurityVerified &&
                                 _peers[snapshot.ParticipantId].Join is not null))
                    {
                        progress?.Report(new PrivateMatchGroupProgress(
                            "connection",
                            "connection-diagnostics",
                            peer.Diagnostics,
                            SourceParticipantId: peer.ParticipantId,
                            ConnectedPlayers: connectedPlayers));
                    }
                    if (RosterReady && TryBuildGroupLatencyUpdate(peerSnapshots, out var latency))
                    {
                        Broadcast(
                            latency,
                            reliable: false,
                            ProtocolChannel.ExpiringState);
                        progress?.Report(new PrivateMatchGroupProgress(
                            "connection",
                            "group-latency-updated",
                            Latency: latency,
                            ConnectedPlayers: connectedPlayers));
                    }
                }
                if (_transport.FailureCode is { } transportFailure)
                {
                    throw new InvalidOperationException(transportFailure);
                }
                if (!RosterReady && NowMicroseconds - startedAtMicroseconds >
                    GroupRosterAssemblyTimeoutMicroseconds)
                {
                    throw new InvalidOperationException("group-roster-timeout");
                }
                if (RosterReady && !rosterReported)
                {
                    rosterReported = true;
                    progress?.Report(new PrivateMatchGroupProgress(
                        "lobby",
                        "group-roster-ready",
                        State: Snapshot is { } snapshot
                            ? PrivateMatchStateSnapshot.FromHost(
                                snapshot,
                                _runtime!.ReadyToStart,
                                _runtime.LastEvent,
                                _runtime.CurrentInfectionSeries)
                            : null,
                        Configuration: _runtime!.Configuration.ToConfiguration(
                            PrivateMatchOptions.HostParticipantId),
                        ConnectedPlayers: connectedPlayers));
                }

                if (RosterReady)
                {
                    if (Snapshot?.Phase == Core.Gameplay.MatchPhase.Finished &&
                        _runtime?.IsInfectionSeriesIntermission != true &&
                        control.KeepConnectionOpenAfterMatch &&
                        control.TryConsumeRematchRequest())
                    {
                        // Clear local intent before publishing the new lobby so
                        // an App-level pending rematch intent can be applied to
                        // the new round rather than overwritten afterwards.
                        control.PrepareForRematch();
                        if (!ResetForRematch())
                        {
                            throw new InvalidOperationException("group-rematch-reset-failed");
                        }
                        while (telemetryChannel.Reader.TryRead(out _))
                        {
                            // Samples buffered before the reset belong to the
                            // completed round and must not establish the new
                            // common telemetry baseline.
                        }
                        outcome = "incomplete";
                        retainedConnectionReported = false;
                        progress?.Report(new PrivateMatchGroupProgress(
                            "lobby",
                            "group-rematch-prepared",
                            Configuration: _runtime!.Configuration.ToConfiguration(
                                PrivateMatchOptions.HostParticipantId),
                            ConnectedPlayers: connectedPlayers));
                    }
                    ReportHostReady(control.IsReady);
                    while (telemetryChannel.Reader.TryRead(out var buffered))
                    {
                        var sampleTimestamp = PrivateMatchHostSession.MapBufferedTimestamp(
                            NowMicroseconds,
                            Stopwatch.GetElapsedTime(buffered.BufferedAtStopwatchTimestamp));
                        if (_runtime!.SubmitLocalTelemetry(buffered.Sample, sampleTimestamp, out _))
                        {
                            localTelemetrySamples++;
                            _ = SubmitLocalTelemetryForRelay(buffered.Sample);
                        }
                    }
                    PrivateMatchHostSession.ThrowIfPumpFailed(telemetryPump);

                    if ((control.StartRequested || _runtime!.AutomaticSeriesStartRequested) &&
                        Snapshot?.Phase == Core.Gameplay.MatchPhase.Ready)
                    {
                        RequestStart();
                    }
                    if (control.FinishRequested)
                    {
                        Finish();
                    }
                    _ = Advance();

                    var snapshot = Snapshot!;
                    var stateVersionChanged = snapshot.StateVersion != lastProgressVersion;
                    var lastEvent = stateVersionChanged ? _runtime!.LastEvent : null;
                    if (broadcasts.SelectChannel(snapshot, lastEvent, NowMicroseconds) is { } channel)
                    {
                        _ = BroadcastState(reliable: channel == ProtocolChannel.ReliableControl);
                    }
                    if (stateVersionChanged)
                    {
                        lastProgressVersion = snapshot.StateVersion;
                        progress?.Report(new PrivateMatchGroupProgress(
                            "match",
                            "group-state-updated",
                            State: PrivateMatchStateSnapshot.FromHost(
                                snapshot,
                                _runtime!.ReadyToStart,
                                lastEvent,
                                _runtime.CurrentInfectionSeries)));
                    }

                    while (TryTakeDroneProfileUpdate(out var profileUpdate))
                    {
                        remoteProfileUpdates++;
                        progress?.Report(new PrivateMatchGroupProgress(
                            "profile",
                            "drone-profile-updated",
                            DroneProfile: profileUpdate));
                    }
                    while (TryTakeRemoteTelemetry(out var telemetryUpdate))
                    {
                        progress?.Report(new PrivateMatchGroupProgress(
                            "telemetry",
                            "remote-telemetry-updated",
                            RemoteTelemetry: telemetryUpdate));
                    }

                    if (snapshot.Phase == Core.Gameplay.MatchPhase.Finished && _runtime!.IsSeriesTerminal)
                    {
                        outcome = "completed";
                        if (!control.KeepConnectionOpenAfterMatch)
                        {
                            break;
                        }
                        if (!retainedConnectionReported)
                        {
                            _diagnostics?.RecordConnection(
                                PrivateMatchConnectionState.MatchFinishedConnectionRetained,
                                NowMicroseconds,
                                "match-finished");
                            retainedConnectionReported = true;
                        }
                    }
                }

                await control.WaitForActivityAsync(
                    PrivateMatchHostSession.MaximumNetworkPollInterval,
                    cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            outcome = outcome == "incomplete" ? "cancelled" : outcome;
            failure = outcome == "cancelled" ? "cancelled" : null;
        }
        catch (Exception exception)
        {
            outcome = "failed";
            failure = exception.Message switch
            {
                "group-roster-timeout" or
                "group-participant-disconnected" or
                "group-transport-send-failed" => exception.Message,
                _ => PrivateMatchHostSession.SanitizeSessionFailure(exception),
            };
            _diagnostics?.RecordConnection(
                PrivateMatchConnectionState.Failed,
                NowMicroseconds,
                failure);
        }
        finally
        {
            if (outcome != "failed")
            {
                _diagnostics?.RecordConnection(
                    PrivateMatchConnectionState.Closed,
                    NowMicroseconds,
                    failure);
            }
            telemetryCancellation.Cancel();
            try
            {
                await telemetryPump.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        var final = Snapshot;
        return new PrivateMatchGroupReport(
            outcome,
            failure,
            startedAt,
            DateTimeOffset.UtcNow,
            _peers.Count + 1,
            _transport.ConnectedCount + 1,
            localTelemetrySamples,
            remoteProfileUpdates,
            final?.StateVersion ?? 0,
            final?.Phase.ToString() ?? "Lobby");
    }

    internal static bool ShouldTerminateForParticipantLoss(
        bool rosterInitialized,
        int authenticatedPlayers,
        int configuredPlayers) =>
        rosterInitialized && authenticatedPlayers != configuredPlayers;

    private bool SubmitLocalTelemetryForRelay(TelemetrySample sample)
    {
        if (string.IsNullOrWhiteSpace(sample.MapId))
        {
            return false;
        }
        var boundary = sample.Discontinuity.ToPositionBoundary();
        var sourceGap = _hostHasSourceSequence &&
            (sample.SessionEpoch != _hostLastSessionEpoch ||
             sample.Sequence <= _hostLastSourceSequence ||
             _hostLastSourceSequence != uint.MaxValue && sample.Sequence > _hostLastSourceSequence + 1);
        if (sourceGap && boundary == Core.Gameplay.PositionBoundary.None)
        {
            boundary = Core.Gameplay.PositionBoundary.Gap;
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

    private bool TryBuildGroupLatencyUpdate(
        IReadOnlyList<AssistedGroupPeerSnapshot> snapshots,
        out GroupLatencyUpdateMessage update)
    {
        var roundTrips = snapshots.ToDictionary(
            value => value.ParticipantId,
            value => value.SecurityVerified && _peers[value.ParticipantId].Join is not null
                ? Math.Clamp(value.Metrics.RoundTripMilliseconds, 0, 5_000)
                : (int?)null,
            StringComparer.Ordinal);
        var connected = roundTrips.Values.OfType<int>().ToArray();
        if (connected.Length == 0)
        {
            update = null!;
            return false;
        }

        update = BuildGroupLatencyUpdate(
            _sessionId,
            NowMicroseconds,
            PrivateMatchOptions.HostParticipantId,
            _peers.Keys.OrderBy(value => value, StringComparer.Ordinal).ToArray(),
            roundTrips);
        return true;
    }

    internal static GroupLatencyUpdateMessage BuildGroupLatencyUpdate(
        string sessionId,
        long hostTimestampMicroseconds,
        string hostParticipantId,
        IReadOnlyList<string> remoteParticipantIds,
        IReadOnlyDictionary<string, int?> remoteRoundTrips)
    {
        ArgumentNullException.ThrowIfNull(remoteParticipantIds);
        ArgumentNullException.ThrowIfNull(remoteRoundTrips);
        if (remoteParticipantIds.Count is < 1 or > 7 ||
            remoteParticipantIds.Distinct(StringComparer.Ordinal).Count() != remoteParticipantIds.Count ||
            remoteParticipantIds.Any(value => !remoteRoundTrips.ContainsKey(value)) ||
            remoteRoundTrips.Keys.Any(value => !remoteParticipantIds.Contains(value, StringComparer.Ordinal)))
        {
            throw new ArgumentException("The group latency roster is invalid.", nameof(remoteParticipantIds));
        }
        var connectedRoundTrips = remoteRoundTrips.Values.OfType<int>().ToArray();
        if (connectedRoundTrips.Length == 0)
        {
            throw new ArgumentException("At least one direct host connection is required.", nameof(remoteRoundTrips));
        }
        var hostAverageRoundTripMilliseconds = (int)Math.Round(
            connectedRoundTrips.Average(),
            MidpointRounding.AwayFromZero);

        var participants = new List<GroupParticipantLatency>(remoteParticipantIds.Count + 1)
        {
            new(hostParticipantId, Math.Clamp(hostAverageRoundTripMilliseconds, 0, 5_000)),
        };
        participants.AddRange(remoteParticipantIds.Select(participantId =>
            new GroupParticipantLatency(
                participantId,
                remoteRoundTrips[participantId] is { } value
                    ? Math.Clamp(value, 0, 5_000)
                    : null)));
        var message = new GroupLatencyUpdateMessage(
            sessionId,
            hostTimestampMicroseconds,
            participants);
        _ = ProtocolCodec.Encode(message, 1, ProtocolChannel.ExpiringState);
        return message;
    }
}
