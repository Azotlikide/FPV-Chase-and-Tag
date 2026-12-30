using System.Buffers.Binary;
using System.Numerics;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Telemetry;

var tests = new (string Name, Action Run)[]
{
    ("frame round-trip", FrameRoundTrip),
    ("extended v2 frame round-trip", ExtendedFrameRoundTrip),
    ("unknown drone identity preserves usable flight frames across a selection change", UnknownDronePreservesFlightFrames),
    ("legacy v1 frame remains readable", LegacyFrameRemainsReadable),
    ("newest slot wins", NewestSlotWins),
    ("sequence wrap selects zero after uint max", SequenceWrapSelectsZero),
    ("torn newest slot falls back", TornNewestSlotFallsBack),
    ("mixed epochs wait for a complete producer restart", MixedEpochSlotsWaitForRestart),
    ("ambiguous slot ordering is rejected", AmbiguousSlotOrderingRejected),
    ("managed IPC names enforce the recorded wire size", ManagedFileSizeMustMatchName),
    ("truncated file rejected", TruncatedFileRejected),
    ("protocol mismatch rejected", ProtocolMismatchRejected),
    ("non-finite position rejected", NonFinitePositionRejected),
    ("implausible position rejected", ImplausiblePositionRejected),
    ("non-finite orientation rejected", NonFiniteOrientationRejected),
    ("duplicate remote actor token rejected", DuplicateRemoteActorTokenRejected),
    ("partial drone identity rejected", PartialDroneIdentityRejected),
    ("punctuation-only drone identity rejected", PunctuationOnlyDroneIdentityRejected),
    ("unknown telemetry state bits are rejected", UnknownTelemetryStateRejected),
    ("map flag and payload must agree", MapFlagMismatchRejected),
    ("unflagged position and velocity cannot carry motion", UnflaggedMotionRejected),
    ("reserved telemetry bytes must remain zero", ReservedBytesRejected),
    ("centimetres normalize to metres", CoordinatesNormalizeToMeters),
    ("session change breaks continuity", SessionChangeBreaksContinuity),
    ("respawn breaks continuity", RespawnBreaksContinuity),
    ("map change breaks continuity", MapChangeBreaksContinuity),
    ("map change takes priority over respawn", MapChangeTakesPriorityOverRespawn),
    ("long gap breaks continuity", LongGapBreaksContinuity),
    ("receiver gap threshold and unknown map boundaries are exact", ReceiverGapAndMapBoundaries),
    ("missing producer sequence breaks continuity", MissingSequenceBreaksContinuity),
    ("receiver clock rollback breaks continuity", ReceiverClockRollbackBreaksContinuity),
    ("sequence wrap preserves continuity", SequenceWrapPreservesContinuity),
    ("position validity recovery breaks continuity", PositionValidityRecoveryBreaksContinuity),
    ("spatial jump breaks continuity", SpatialJumpBreaksContinuity),
    ("fast plausible motion keeps continuity", FastPlausibleMotionKeepsContinuity),
    ("default IPC path is app-local without manifest", DefaultPathIsAppLocal),
    ("validated install manifest selects module IPC", InstallManifestSelectsModuleIpc),
    ("legacy install manifest remains readable", LegacyInstallManifestSelectsModuleIpc),
    ("hostile install manifest falls back app-local", HostileManifestFallsBackAppLocal),
    ("protocol-drift manifest falls back app-local", ProtocolDriftManifestFallsBackAppLocal),
    ("incomplete or invalid manifest falls back safely", MalformedManifestFallsBackAppLocal),
    ("duplicate, redirected and oversized manifests are refused", AmbiguousManifestFallsBackAppLocal),
    ("missing, locked and removed IPC files report bounded failures", UnavailableIpcFailsWithoutCreatingFiles),
    ("cached IPC paths cannot cross a replaced scripts directory", ReplacedScriptsDirectoryIsRejected),
    ("cancellation releases the stream without publishing a cached frame", ProviderStopsWhileWaitingForProgress),
    ("real provider emits normalized non-simulation sample", ProviderEmitsNormalizedSample),
    ("a producer restart needs advancing frames and a new session boundary", ProviderRequiresProgressAfterRestart),
    ("an interrupted IPC read cannot resume with one cached frame", ProviderRequiresProgressAfterFailure),
    ("a new subscription has independent continuity", ProviderSubscriptionsAreIndependent),
    ("saved current profile publishes a stable label and coherent image", CurrentSavedDroneRequiresCoherentObservations),
    ("saved current profile rejects a JPEG written before the next configuration", CurrentSavedDroneDoesNotPairJpegWrittenBeforeNextConfiguration),
    ("saved current profile does not relabel existing artwork", CurrentSavedDroneDoesNotRelabelExistingArtwork),
    ("pending artwork is not relabelled after a selection change", PendingThumbnailCannotBeRelabelled),
    ("saved current profile identity uses stable appearance", CurrentSavedDroneIdentityUsesStableAppearance),
    ("saved current profile rejects hostile and ambiguous input", CurrentSavedDroneRejectsHostileAndAmbiguousInput),
    ("saved current profile rejects linked configurations", CurrentSavedDroneRejectsLinkedConfiguration),
    ("saved current profile rejects hostile thumbnails while retaining the name", CurrentSavedDroneRejectsUnsafeThumbnailButRetainsName),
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

Console.WriteLine($"{tests.Length - failures}/{tests.Length} telemetry tests passed.");
return failures == 0 ? 0 : 1;

partial class Program
{
}
