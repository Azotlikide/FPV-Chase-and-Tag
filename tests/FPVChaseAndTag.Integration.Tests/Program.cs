using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Security;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using FPVChaseAndTag.Telemetry;
using Valve.Sockets;

if (args is ["--drone-profile-loopback", var side, var invitationPath])
{
    return RunDroneProfileLoopback(side, invitationPath);
}

var tests = new (string Name, Action Run)[]
{
    ("private match configuration round-trips", ConfigurationRoundTrips),
    ("group options validate immutable two-to-eight participant rosters", GroupOptionsValidateRoster),
    ("group runtime requires every authenticated participant before start", GroupRuntimeRequiresEveryParticipant),
    ("group runtime applies infection captures immediately", GroupRuntimeAppliesInfectionImmediately),
    ("group runtime advances the measured staggered telemetry cadence", GroupRuntimeAdvancesMeasuredStaggeredCadence),
    ("SIMULATION / DEMO - group host and hunter permutations preserve capture scores and prompt delivery", GroupCaptureMatrix),
    ("SIMULATION / DEMO - coincident Classic and Infection contacts preserve tie rules", GroupCollisionMatrix),
    ("SIMULATION / DEMO - group recovery, ties and rematches survive loss, reordering and drift", GroupRecoveryMatrix),
    ("SIMULATION / DEMO - late telemetry is distinct from replay and wrong identity", GroupEnvelopeReordering),
    ("SIMULATION / DEMO - group timer traffic cannot defer events or a clean rematch", GroupBroadcastCadence),
    ("SIMULATION / DEMO - delayed boundaries still interrupt a paused attempt", DelayedBoundaryAfterUnavailability),
    ("SIMULATION / DEMO - direct runtime retains delayed boundaries without rewinding", DirectDelayedBoundary),
    ("infection hunter permutation repeats once per configured rotation", InfectionPermutationRepeatsAcrossRotations),
    ("direct infection rounds wait for the authoritative delay and fresh telemetry", DirectInfectionRoundsAdvanceAutomatically),
    ("group infection rounds replicate the intermission reset and wait for a fresh quorum", GroupInfectionRoundsAdvanceAutomatically),
    ("group runtime journals redacted telemetry frames captures and state", GroupRuntimeWritesBoundedDiagnosticJournal),
    ("group client binds roster telemetry profiles and authenticated peer identity", GroupClientBindsRosterAndPeerIdentity),
    ("group peers receive the latest drone snapshots and clear stale identities", GroupDroneProfilesDeliverLatestSnapshots),
    ("group client keeps the session through a countdown pause and recovery", GroupClientKeepsSessionThroughCountdownPause),
    ("group rematch preserves peers but requires fresh quorum and telemetry", GroupRematchRequiresFreshQuorum),
    ("group rematch accepts safe rule changes without changing its roster", GroupRematchAppliesSafeConfiguration),
    ("group client preserves replica guards and profiles across rematch", GroupClientPreservesRematchGuards),
    ("group rematch invalidates stale synchronized-start acknowledgements", GroupRematchInvalidatesStartAcknowledgement),
    ("private match avatars are bounded image-only payloads", AvatarPayloadsAreBounded),
    ("private invitation parsing is non-throwing and rejects non-canonical links", InvitationParsingIsNonThrowing),
    ("secure integration messages round-trip", ProtocolRoundTrips),
    ("common-time buffer interpolates both participants", BufferInterpolatesCommonTime),
    ("common-time buffer emits the union grid independently of host assignment", BufferGridIsHostAssignmentNeutral),
    ("common-time buffer turns an overlong segment into a gap", BufferRejectsOverlongInterpolation),
    ("common-time buffer turns a normalized sequence hole into a gap", BufferRejectsNormalizedSequenceHole),
    ("SIMULATION / DEMO - overflow blocks the first surviving crossing", GroupOverflowBlocksFirstCrossing),
    ("common-time buffer reports rather than interpolates through a boundary", BufferRejectsBoundaryBridge),
    ("common-time buffer surfaces a boundary between peer sample times", BufferSurfacesAsynchronousBoundary),
    ("common-time buffer surfaces transient invalid telemetry", BufferSurfacesTransientInvalidTelemetry),
    ("common-time buffer rejects replay and stale frames", BufferRejectsReplayAndStale),
    ("rematch buffer requires fresh samples without weakening replay guards", BufferRematchRequiresFreshSamples),
    ("host runtime rejects simulated telemetry", HostRejectsSimulation),
    ("buffered sample timestamp preserves collection age", BufferedTimestampPreservesCollectionAge),
    ("client runtime rejects simulated telemetry", ClientRejectsSimulation),
    ("client repeats trajectory generation but emits its boundary once", ClientRepeatsGenerationButNotBoundary),
    ("ready intent synchronizes without telemetry", ReadyIntentSynchronizesWithoutTelemetry),
    ("secure join waits for host-side security verification", SecureJoinWaitsForHostSecurityVerification),
    ("lobby configuration updates before start", LobbyConfigurationUpdatesBeforeStart),
    ("host resolves a random starting hunter authoritatively", HostResolvesRandomHunterAuthoritatively),
    ("host readiness is explicit before an authoritative start", HostReadinessIsExplicit),
    ("host start waits for ready and exact schedule acknowledgements", StartHandshakeRequiresScheduleAcknowledgement),
    ("client accepts only the schedule for its acknowledged ready probe", ClientValidatesAcknowledgedSchedule),
    ("role transition waits for an exact timely acknowledgement", RoleTransitionRequiresExactTimelyAcknowledgement),
    ("role transition rejects acknowledgements processed after their deadline", RoleTransitionRejectsAcknowledgementsProcessedAfterDeadline),
    ("client preserves an unsafe schedule only until cancellation", ClientPreservesUnsafeScheduleIdentityUntilCancellation),
    ("client waits for cancellation when an exact commit becomes unsafe", ClientWaitsForCancellationAfterUnsafeCommit),
    ("role transition reschedule refreshes the timeline anchor", RoleTransitionRescheduleRefreshesTimelineAnchor),
    ("role transition cancellation forces a fresh identity", RoleTransitionCancellationForcesNewIdentity),
    ("committed role transition rejects late cancellation and remains frozen without reveal proof", RoleTransitionCommitIsIrrevocable),
    ("client holds role state until the shared reveal and resume deadlines", ClientHoldsRoleStateUntilSharedDeadlines),
    ("client buffers an early resume state until its safe local deadline", ClientBuffersEarlyResumeStateUntilLocalDeadline),
    ("client applies a due reliable resume before a newer routine state", ClientAppliesDueReliableResumeBeforeNewerState),
    ("client applies a coherent finished state during a buffered role transition", ClientFinishedStateInterruptsBufferedRoleTransition),
    ("client accepts a same-participant map change after the transition baseline", ClientAcceptsMapChangeAfterRoleTransitionBaseline),
    ("lost role transition stages never authorize the host to resume", LostRoleTransitionStagesNeverAuthorizeHostResume),
    ("runtime applies confirmed roles without an artificial reveal delay", RuntimeAppliesRoleTransitionWithoutArtificialDelay),
    ("immediate role transition still fails closed on telemetry boundaries", ImmediateRoleTransitionStillFailsClosedOnBoundary),
    ("host runtime does not enter countdown before the committed instant", RuntimeWaitsForScheduledStart),
    ("host cancels a committed start when telemetry becomes stale", RuntimeCancelsScheduledStartWhenTelemetryStales),
    ("client presentation projects authoritative timers through transport age", ClientProjectsAuthoritativeTimeline),
    ("host runtime detects a synchronized high-speed capture", RuntimeDetectsHighSpeedCapture),
    ("host runtime capture is invariant when network and gameplay roles swap", RuntimeCaptureIsHostAssignmentNeutral),
    ("host runtime closes fairness gate for stale clock mapping", RuntimeRejectsStaleClockMapping),
    ("host runtime closes fairness gate for critical clock RTT", RuntimeRejectsCriticalClockRoundTrip),
    ("host runtime bounds clock offset uncertainty and can recover freshness", RuntimeBoundsClockUncertaintyAndRecovers),
    ("host runtime drains the two-player union grid in one advance", RuntimeDrainsUnionGridInOneAdvance),
    ("host runtime stops draining buffered telemetry when the match finishes", RuntimeStopsDrainWhenMatchFinishes),
    ("positive availability cannot revive unaccepted telemetry", ClientAvailabilityCannotReviveStaleTelemetry),
    ("source sequence holes pause symmetrically without capture", RuntimeRejectsSourceSequenceHoles),
    ("timing ambiguity remains paused until a later clean baseline", RuntimeKeepsTimingAmbiguityPaused),
    ("clock refresh cannot erase buffered timing uncertainty", ClockRefreshCannotEraseBufferedUncertainty),
    ("client telemetry unavailability pauses the host immediately", ClientUnavailabilityPausesImmediately),
    ("host runtime never captures across an asynchronous spatial jump", RuntimeRejectsCaptureAcrossSpatialJump),
    ("host runtime pauses and rebases across invalid same-map telemetry", RuntimeRebasesAcrossInvalidSameMapTelemetry),
    ("host runtime pauses and rebases across a refreshed clock mapping", RuntimeRebasesAcrossClockMappingChange),
    ("host runtime refuses to start across different maps", RuntimeRefusesMapMismatch),
    ("host runtime pauses when synchronized telemetry becomes stale", RuntimePausesOnStaleTelemetry),
    ("authoritative state carries complete player statistics", AuthoritativeStateCarriesCompleteStatistics),
    ("session control keeps compatibility close-by-default and supports a persistent peer", SessionControlSupportsPersistentPeer),
    ("session control consumes one rematch request and clears prior intent", SessionControlResetsForRematch),
    ("session control wakes the bounded network loop on local activity", SessionControlSignalsActivity),
    ("session control publishes bounded versioned drone profiles", SessionControlPublishesDroneProfiles),
    ("client telemetry carries validated local orientation", ClientTelemetryCarriesOrientation),
    ("readiness loss consumes the pending start intent", SessionControlCancelsStartIntentAfterReadinessLoss),
    ("client disconnect distinguishes lobby loss from active abandonment", ClientDisconnectDistinguishesLobbyFromActiveMatch),
    ("missing telemetry waits in the lobby but fails closed during an active match", MissingTelemetryTimeoutRequiresActiveMatch),
    ("connection diagnostics refresh locally every half second", ConnectionDiagnosticsRefreshIsBounded),
    ("host runtime resets a finished match and requires fresh readiness and telemetry", HostRuntimeResetsForRematch),
    ("completed session outcome survives later cancellation", CompletedOutcomeSurvivesCancellation),
    ("transport failures preserve only bounded safe reasons", TransportFailuresAreBounded),
    ("session failures preserve only bounded safe reasons", SessionFailuresAreBounded),
    ("opt-in diagnostic trace is bounded, identity-redacted and marked sensitive", DiagnosticTraceIsBoundedAndRedacted),
    ("diagnostic trace coalesces idle synchronization polling", DiagnosticTraceCoalescesIdleSynchronizationPolling),
    ("opt-in diagnostic trace records capture accept and reject decisions", DiagnosticTraceRecordsCaptureDecisions),
    ("diagnostic trace preserves accepted capture evidence across routine wrap", DiagnosticTracePreservesAcceptedCaptures),
    ("diagnostic trace records redacted connection lifecycle evidence", DiagnosticTraceRecordsConnectionLifecycle),
    ("diagnostic temporary journal retains the complete bounded stream", DiagnosticJournalRetainsCompleteBoundedStream),
};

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
Console.WriteLine($"{tests.Length - failures}/{tests.Length} real-integration preparation tests passed.");
return failures == 0 ? 0 : 1;

partial class Program
{
}
