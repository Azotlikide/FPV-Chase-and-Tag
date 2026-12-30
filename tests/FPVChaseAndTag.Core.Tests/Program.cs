using System.Numerics;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Telemetry;

var tests = new (string Name, Func<Task> Run)[]
{
    ("default rules match specification", Run(DefaultRulesMatchSpecification)),
    ("drone profile names require a real model character", Run(DroneProfileNamesRequireModelCharacter)),
    ("rules reject unsafe values", Run(RulesRejectUnsafeValues)),
    ("start requires two ready players", Run(StartRequiresTwoReadyPlayers)),
    ("start requires valid telemetry", Run(StartRequiresValidTelemetry)),
    ("ready phase exposes immutable match settings", Run(ReadyPhaseExposesSettings)),
    ("countdown excludes score and carries exact remainder", Run(CountdownExcludesScore)),
    ("configured radius captures at its inclusive boundary", Run(ConfiguredRadiusCapturesAtBoundary)),
    ("movement outside the capture radius does not capture", Run(OutsideRadiusDoesNotCapture)),
    ("high-speed crossing captures on common interval", Run(HighSpeedCrossingCaptures)),
    ("coincident start requires clean separation before capture", Run(CoincidentStartRequiresSeparation)),
    ("geometric crossing at different times does not capture", Run(DifferentTimesDoNotCapture)),
    ("asynchronous segments use their common interval", Run(AsynchronousSegmentsUseCommonInterval)),
    ("capture detection is commutative under timing uncertainty", Run(CaptureDetectionIsCommutativeUnderUncertainty)),
    ("ambiguous clock alignment rejects a high-speed capture", Run(AmbiguousClockAlignmentRejectsCapture)),
    ("capture detector distinguishes conservative margin outcomes", Run(CaptureDetectorDistinguishesMarginOutcomes)),
    ("capture detector distinguishes single-envelope and unproved timing windows", Run(CaptureDetectorRejectsUnsafeTimingWindows)),
    ("timing ambiguity pauses without awarding escape time", Run(TimingAmbiguityPausesWithoutScoring)),
    ("contact possible only in a trimmed timing edge remains ambiguous", Run(EdgeBandContactIsTimingAmbiguous)),
    ("capture time is the first radius entry and survives frame partitioning", Run(CaptureEntryTimeSurvivesPartitioning)),
    ("near-static relative motion is handled", Run(NearStaticRelativeMotionIsHandled)),
    ("capture swaps roles and records statistics", Run(CaptureSwapsRolesAndRecordsStatistics)),
    ("simultaneous captures resolve deterministically", Run(SimultaneousCapturesResolveDeterministically)),
    ("player-specific radius targets only configured evader", Run(PlayerSpecificRadiusTargetsOnlyConfiguredEvader)),
    ("easy hunter radius is continuous and partition independent", Run(EasyHunterRadiusIsContinuousAndPartitionIndependent)),
    ("score-gap easy hunter is pairwise and never additive", Run(ScoreGapEasyHunterIsPairwiseAndNeverAdditive)),
    ("score-gap easy hunter is continuous and partition independent", Run(ScoreGapEasyHunterIsContinuousAndPartitionIndependent)),
    ("infection applies simultaneous captures atomically", Run(InfectionAppliesSimultaneousCapturesAtomically)),
    ("infection resolves chained contacts inside one frame without partition bias", Run(InfectionChainedContactsArePartitionIndependent)),
    ("infection series repeats one complete hunter cycle per rotation", Run(InfectionSeriesRepeatsCompleteHunterCycles)),
    ("infection series accumulates once and aborts incomplete rounds", Run(InfectionSeriesAccumulatesOnceAndAbortsSafely)),
    ("classic same-frame chain honors pair protection", Run(ClassicSameFrameChainHonorsPairProtection)),
    ("same-frame chain stops exactly at match duration", Run(SameFrameChainStopsAtMatchDuration)),
    ("post-capture ambiguity freezes only the unresolved remainder", Run(PostCaptureAmbiguityFreezesUnresolvedRemainder)),
    ("synchronized role transition stops a same-frame chain", Run(SynchronizedRoleTransitionStopsSameFrameChain)),
    ("other evaders keep their active escape", Run(OtherEvadersKeepEscape)),
    ("recapture requires cooldown and separation", Run(RecaptureRequiresCooldownAndSeparation)),
    ("protected evader time increases cumulative escape", Run(ProtectedEvaderTimeCounts)),
    ("ranking uses cumulative escape across multiple runs", Run(RankingUsesCumulativeEscape)),
    ("cumulative ranking includes every completed and final active run", Run(CumulativeRankingIncludesEveryRun)),
    ("manual pause freezes every clock", Run(ManualPauseFreezesClocks)),
    ("SIMULATION / DEMO - pauses do not spend recapture protection", Run(PausePreservesRecaptureProtection)),
    ("SIMULATION / DEMO - boundaries during a pause disarm contact and interrupt once", Run(PausedBoundaryInterruptsOnce)),
    ("SIMULATION / DEMO - delayed map mismatch interrupts all active attempts", Run(PausedMapMismatchInterruptsAll)),
    ("invalid telemetry pauses and resume clears history", Run(InvalidTelemetryPausesAndResumeClearsHistory)),
    ("spatial jump interrupts affected evader", Run(SpatialJumpInterruptsEvader)),
    ("hunter spatial jump interrupts every evader", Run(HunterSpatialJumpInterruptsEveryEvader)),
    ("trajectory boundary requires fresh separation before capture", Run(BoundaryRequiresFreshSeparation)),
    ("map mismatch pauses the match", Run(MapMismatchPausesMatch)),
    ("gap boundary freezes score and interrupts attempt", Run(GapBoundaryFreezesAndInterrupts)),
    ("time limit includes and closes the active escape", Run(TimeLimitFinishesExactly)),
    ("finished match resets into a clean rematch lobby", Run(FinishedMatchResetsIntoCleanLobby)),
    ("rematch reset is rejected before a match finishes", Run(RematchResetRequiresFinishedMatch)),
    ("host departure preserves results", Run(HostDeparturePreservesResults)),
    ("participant abandonment interrupts its attempt and preserves results", Run(ParticipantAbandonmentIsExplicit)),
    ("event ids and state versions are monotonic", Run(EventIdsAndVersionsAreMonotonic)),
    ("non-increasing host timestamps are rejected", Run(NonIncreasingTimestampsAreRejected)),
    ("player limit is enforced", Run(PlayerLimitIsEnforced)),
    ("eight-player match advances every role clock", Run(EightPlayerMatchAdvancesEveryRoleClock)),
    ("telemetry adapter preserves every trajectory boundary", Run(TelemetryAdapterPreservesBoundaries)),
    ("simulated provider is permanently labelled", SimulatedProviderIsLabelled),
};

var failures = 0;
foreach (var test in tests)
{
    try
    {
        await test.Run();
        Console.WriteLine($"PASS {test.Name}");
    }
    catch (Exception exception)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {test.Name}: {exception.Message}");
    }
}

Console.WriteLine($"{tests.Length - failures}/{tests.Length} core rules tests passed.");
return failures == 0 ? 0 : 1;

partial class Program
{
}
