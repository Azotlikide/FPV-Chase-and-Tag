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

if (args is ["--verify-native-runtime"])
{
    VerifyNativeRuntime();
    Console.WriteLine("PASS pinned native runtime initialization, callback and teardown.");
    return 0;
}

var withoutLocalListeners = args.Length == 1 &&
    string.Equals(args[0], "--without-local-listeners", StringComparison.Ordinal);
if (args.Length != 0 && !withoutLocalListeners)
{
    Console.Error.WriteLine("Usage: FPVChaseAndTag.Networking.Tests [--without-local-listeners | --verify-native-runtime]");
    return 2;
}

var tests = new (string Name, Action Run)[]
{
    ("invitation round-trips every bounded field", InvitationRoundTrips),
    ("invitation secrets and session ids are random", InvitationIsRandom),
    ("invitation string representation is redacted", InvitationIsRedacted),
    ("expired invitation is rejected", ExpiredInvitationIsRejected),
    ("overlong invitation lifetime is rejected", OverlongInvitationLifetimeIsRejected),
    ("duplicate invitation field is rejected", DuplicateInvitationFieldIsRejected),
    ("unknown invitation protocol is rejected", UnknownInvitationProtocolIsRejected),
    ("non-literal invitation host is rejected", NonLiteralHostIsRejected),
    ("oversized invitation is rejected", OversizedInvitationIsRejected),
    ("valid invitation proof authenticates once", ValidProofAuthenticatesOnce),
    ("wrong invitation proof is rejected", WrongProofIsRejected),
    ("authentication challenge replay is rejected", ChallengeReplayIsRejected),
    ("five failures revoke the invitation", FailuresRevokeInvitation),
    ("invalid participant identity is rejected", InvalidParticipantIsRejected),
    ("assisted invitation round-trips and redacts bearer material", AssistedInvitationRoundTrips),
    ("assisted invitation rejects insecure remote signaling", AssistedInvitationRejectsRemoteWs),
    ("assisted invitation rejects unknown fields", AssistedInvitationRejectsUnknownField),
    ("assisted invitation TryImport is non-throwing for null and malformed fields", AssistedInvitationTryImportIsNonThrowing),
    ("protocol envelope round-trips telemetry", ProtocolRoundTripsTelemetry),
    ("routine state snapshots use an independent expiring channel", ProtocolRoundTripsExpiringState),
    ("synchronized start handshake messages are bounded and directional", ProtocolRoundTripsSynchronizedStart),
    ("synchronized role transition messages round-trip and stay directional", ProtocolRoundTripsSynchronizedRoleTransition),
    ("synchronized role transition rejects incoherent schedules", ProtocolRejectsIncoherentRoleTransitionSchedule),
    ("protocol rejects a truncated envelope", ProtocolRejectsTruncation),
    ("protocol rejects unknown version", ProtocolRejectsUnknownVersion),
    ("protocol rejects unknown message type", ProtocolRejectsUnknownType),
    ("protocol rejects wrong channel", ProtocolRejectsWrongChannel),
    ("protocol rejects unmapped JSON fields", ProtocolRejectsUnknownJsonField),
    ("protocol rejects hostile avatar payloads", ProtocolRejectsHostileAvatar),
    ("protocol rejects an unbounded rematch return delay", ProtocolRejectsUnboundedRematchReturn),
    ("protocol bounds game modes and adaptive capture radii", ProtocolBoundsGameModesAndCaptureRadii),
    ("protocol carries bounded orientation and drone profile updates", ProtocolRoundTripsDroneProfileAndOrientation),
    ("protocol bounds group rosters and host-normalized telemetry", ProtocolBoundsGroupRosterAndTelemetry),
    ("protocol rejects hostile drone profile images", ProtocolRejectsHostileDroneProfiles),
    ("protocol rejects non-finite telemetry", ProtocolRejectsNonFiniteTelemetry),
    ("protocol enforces NFC and rejects invisible Unicode separators", ProtocolRejectsAmbiguousUnicodeText),
    ("client and host message allowlists reject control escalation", DirectionAllowlistsAreStrict),
    ("protocol sequence guard rejects replay per channel", ProtocolSequenceGuardRejectsReplay),
    ("late telemetry is dropped once and replay stays rejected", TelemetryReorderingWindowIsBounded),
    ("clock sample computes RTT and offset", ClockComputesRttAndOffset),
    ("clock mapping waits safely for an accepted sample", ClockTryMappingWaitsForAcceptedSample),
    ("clock estimator uses a bounded median", ClockEstimatorIsBounded),
    ("clock estimator rejects impossible samples", ClockRejectsImpossibleSamples),
    ("clock estimator rejects high-jitter outlier", ClockRejectsJitterOutlier),
    ("clock estimator bounds an abrupt refresh mapping shift", ClockRejectsAbruptMappingShift),
    ("clock estimator exposes asymmetric-path uncertainty and freshness", ClockExposesUncertaintyAndFreshness),
    ("clock refresh scheduler resynchronizes throughout a long match", ClockRefreshesThroughoutLongMatch),
    ("clock refresh scheduler keeps one request in flight and bounds retries", ClockRefreshRetriesAreBounded),
    ("clock refresh scheduler uses managed processing time after native queueing", ClockRefreshUsesProcessingTimestamp),
    ("telemetry ingress converts synchronized timestamp", TelemetryIngressAccepts),
    ("telemetry ingress rejects duplicate and out-of-order sequences", TelemetryIngressRejectsSequenceReplay),
    ("telemetry ingress rejects stale and future values", TelemetryIngressRejectsAge),
    ("telemetry ingress handles extreme monotonic timestamps without overflow", TelemetryIngressHandlesExtremeTimestamps),
    ("telemetry ingress rejects identity mismatch", TelemetryIngressRejectsIdentityMismatch),
    ("telemetry ingress preserves SpatialJump boundary", TelemetryIngressPreservesSpatialJump),
    ("telemetry ingress turns an ordinary sequence hole into a gap", TelemetryIngressTurnsSequenceHoleIntoGap),
    ("telemetry ingress recovers a boundary after one unreliable packet is lost", TelemetryIngressRecoversLostBoundaryPacket),
    ("telemetry ingress rebases a non-monotonic refreshed mapping", TelemetryIngressRebasesNonMonotonicMapping),
    ("telemetry ingress rebases a refreshed mapping lacuna", TelemetryIngressRebasesMappingLacuna),
    ("telemetry ingress keeps a small refreshed mapping adjustment continuous", TelemetryIngressKeepsSmallMappingAdjustmentContinuous),
    ("state replica rejects duplicate and older versions", ReplicaRejectsOldVersions),
    ("state replica rejects another match", ReplicaRejectsAnotherMatch),
    ("protocol and replica reject incoherent hunter roles", IncoherentHunterRolesAreRejected),
    ("infection series protocol and replica reject hostile progression", InfectionSeriesProtocolAndReplicaAreStrict),
    ("state replica deduplicates authoritative events", ReplicaDeduplicatesEvents),
    ("state replica starts rematches with fresh event history", ReplicaStartsRematchWithFreshEventHistory),
    ("state replica accepts an authoritative countdown pause and recovery", ReplicaAcceptsCountdownPauseRecovery),
    ("bounded inbox rejects flooding", InboxRejectsFlooding),
    ("bounded inbox preserves critical traffic under expiring flood", InboxPrioritizesCriticalTraffic),
    ("bounded inbox reports critical overflow explicitly", InboxRejectsCriticalOverflow),
    ("rate limiter resets only after its window", RateLimiterIsBounded),
    ("rate limiter rejects a monotonic clock rollback", RateLimiterRejectsClockRollback),
    ("loopback test transport rejects non-loopback targets", TestTransportRejectsRemoteTarget),
    ("locked GNS capability report does not overclaim Internet P2P", P2PReadinessIsHonest),
    ("unavailable relay path is classified as failure", UnavailableRelayIsFailure),
    ("loopback path is not mislabeled as LAN", LoopbackPathIsExplicit),
    ("connection diagnostics expose bounded RTT loss and telemetry age", ConnectionDiagnosticsAreBounded),
    ("connection diagnostics distinguish reconnect and safe failure", ConnectionDiagnosticsDistinguishFailure),
    ("LAN hosting rejects non-private non-local addresses", LanHostingRejectsUnsafeAddress),
    ("native GNS loading fails closed without the pinned binary", NativeGnsLoadingFailsClosed),
    ("direct Internet ICE options validate bounded STUN endpoints", AssistedOptionsValidateStun),
    ("assisted host groups accept one to seven unique participant slots", AssistedHostGroupSlotsAreBounded),
    ("group signaling tracks replay independently for every peer", GroupSignalingSequencesAreIndependent),
    ("signaling error envelopes preserve only bounded failure codes", SignalingErrorEnvelopesAreBounded),
    ("concurrent signaling producers preserve outbound sequence order", ConcurrentSignalingProducersPreserveSequenceOrder),
    ("pre-connection signaling expiry is detected without breaking an established peer", PreConnectionExpiryIsDetected),
    ("public room creation omits the administrator header", PublicRoomCreationOmitsAdministratorHeader),
    ("network test invitation accepts code and fragment link", NetworkTestInvitationRoundTrips),
    ("network test wire protocol round-trips bounded probes", NetworkTestWireRoundTrips),
    ("network test wire protocol rejects unknown fields", NetworkTestWireRejectsUnknownField),
    ("network test report redacts literal signaling IP", NetworkTestReportRedactsIp),
    ("monotonic clock synchronization estimates and selects the lowest-delay sample", MonotonicClockSynchronizationWorks),
};

if (withoutLocalListeners)
{
    tests = tests
        .Where(test => !string.Equals(
            test.Name,
            "public room creation omits the administrator header",
            StringComparison.Ordinal))
        .ToArray();
}

var failures = 0;
foreach (var test in tests)
{
    try
    {
        test.Run();
        Console.WriteLine($"PASS {test.Name}");
    }
    catch (Exception exception)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {test.Name}: {exception.Message}");
    }
}

Console.WriteLine($"{tests.Length - failures}/{tests.Length} networking tests passed.");
return failures == 0 ? 0 : 1;

partial class Program
{
}
