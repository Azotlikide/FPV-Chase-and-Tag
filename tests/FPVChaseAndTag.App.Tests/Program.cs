using FPVChaseAndTag.App;
using FPVChaseAndTag.App.Gameplay;
using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Installation;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Persistence;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media.Imaging;

var tests = new (string Name, Action Run)[]
{
    ("local settings round-trip bounded values", LocalSettingsRoundTrip),
    ("HUD editor placement persists bounded pixel geometry", HudEditorPlacementIsBounded),
    ("HUD editor uses representative fictional data without touching match state", HudEditorPreviewIsRepresentative),
    ("fresh lobby settings use the requested defaults", FreshLobbyDefaultsMatchRequestedValues),
    ("Windows component terms require explicit, per-text local consent", WindowsTermsRequireConsent),
    ("network dependency check uses the three x64 system runtimes", NetworkRuntimePresence),
    ("Steam sharing preserves saved choices regardless of the legacy version marker", SteamSharingPreservesSavedChoices),
    ("settings recovery keeps Steam sharing off until a valid choice is available", SteamSharingRecoversPrivately),
    ("local settings reject non-finite and hostile values", LocalSettingsRejectHostileValues),
    ("local settings bound depth and size, quarantine corruption and save atomically", LocalSettingsAreBoundedQuarantinedAndAtomic),
    ("persistence boundary owns bounded JSON, atomic files and safe archives", PersistenceBoundaryOwnsLocalStorage),
    ("legacy shared role volume migrates to both role channels", LegacyRoleVolumeMigrates),
    ("role-sound catalogue exposes thirteen complete pairs", RoleSoundCatalogueIsComplete),
    ("role and capture audio produce one fresh cue even when the local role is unchanged", RoleSoundPolicyRequiresCaptureTransition),
    ("result-sound catalogue exposes one bounded win and loss cue", ResultSoundCatalogueIsComplete),
    ("result audio selects a unique local win or loss once", ResultSoundPolicySelectsUniqueOutcome),
    ("automated previews have no audio output, including a local victory", PreviewAudioIsDisconnected),
    ("an injected audio output receives a single victory for repeated results", InjectedAudioReceivesOneVictory),
    ("master and channel volume combine deterministically", AudioVolumeMixIsDeterministic),
    ("invalid settings JSON falls back safely", InvalidSettingsFallsBack),
    ("public signaling configuration accepts only clean Cloudflare origins", PublicSignalingConfigurationAcceptsOnlyCleanCloudflareOrigins),
    ("public service configuration is bounded and fail-closed", PublicServiceConfigurationIsBoundedAndFailClosed),
    ("private updates accept only bounded GitHub App client IDs", GitHubAppClientIdIsBounded),
    ("updates check revocation without cookies or automatic redirects", UpdateTransportChecksCertificates),
    ("detailed diagnostics remain opt-in and export redacted sensitive JSON", DetailedDiagnosticsAreExplicitAndRedacted),
    ("diagnostic export exposes sensitivity preview, progress and cancellation", DiagnosticExportSupportsPreviewProgressAndCancellation),
    ("each connection receives an isolated diagnostic trace", DiagnosticSessionsAreIsolated),
    ("diagnostic export groups multiple temporary sessions", DiagnosticBundleGroupsMultipleTemporarySessions),
    ("diagnostic storage purges only abandoned owned trees", DiagnosticTemporaryStoragePurgesOnlyAbandonedOwnedTrees),
    ("diagnostic retention keeps four completed sessions", DiagnosticRetentionKeepsFourCompletedSessions),
    ("animation preference refreshes without restart", AnimationPreferenceRefreshesWithoutRestart),
    ("telemetry setup distinguishes missing, current and outdated installs", TelemetrySetupStatusIsDeterministic),
    ("telemetry retrieves only bounded, verified upstream archives", TelemetryArchiveDownloadIsBounded),
    ("current telemetry remains ready across restart despite stale component metadata", TelemetrySetupCurrentContentSurvivesRestart),
    ("telemetry accepts an exact empty pre-install registry backup", TelemetrySetupAcceptsEmptyRegistryBackup),
    ("telemetry startup retries only transient manifest states", TelemetryStartupRetriesOnlyTransientStates),
    ("a recognized prior telemetry module updates without replacing UE4SS", TelemetryPriorModuleUpdatePreservesUe4ssCore),
    ("an interrupted telemetry module update recovers without replacing UE4SS", TelemetryTornModuleUpdateRecovers),
    ("telemetry mutations use a bounded interprocess lock", TelemetryMutationLockIsExclusiveAndBounded),
    ("telemetry installer payload matches source and rejects tampering", TelemetryInstallerPayloadMatchesSourceAndRejectsTampering),
    ("telemetry setup recognizes an explicitly audited game migration", TelemetrySetupRecognizesAuditedGameMigration),
    ("telemetry setup blocks a changed Uncrashed executable", TelemetrySetupBlocksChangedGameBuild),
    ("telemetry setup ignores a forged manifest game hash", TelemetrySetupRejectsForgedGameHash),
    ("telemetry setup requires the exact pinned UE4SS inventory", TelemetrySetupRequiresExactUe4ssInventory),
    ("telemetry setup rejects an invalid mutable telemetry file", TelemetrySetupRejectsInvalidFile),
    ("telemetry setup marks an escaping managed path as NeedsRepair", TelemetrySetupRejectsEscapingManagedPath),
    ("telemetry setup preserves the confirmed action when state changes", TelemetrySetupIntentDoesNotEscalate),
    ("telemetry setup failures expose only stable UI diagnostics", TelemetrySetupFailuresExposeStableDiagnostics),
    ("drone identity monitoring accepts identity-only frames before a map or pawn exists", DroneProfileIdentityMonitoringAcceptsPreMapFrames),
    ("saved drone selection takes priority and guards stale or reset IPC", SavedDroneSelectionHasPriorityOverFreshIpc),
    ("a drone selected before connecting reaches each fresh room without a new observation", SelectedDronePublishesToEveryNewRoom),
    ("saved drone cache stores names and resolves only unambiguous bounded images", SavedDroneCacheUsesExactAndUnambiguousNames),
    ("saved JPEG crop enlarges small drones and retains edge-touching propellers", SavedDroneThumbnailCropPreservesTheSubject),
    ("drone card extraction is deterministic bounded and ambiguity-safe", DroneThumbnailExtractionIsBounded),
    ("drone image cache requires telemetry identity and stays bounded", DroneThumbnailCacheRequiresIdentity),
    ("drone thumbnail cache recovers storage and upgrades legacy previews", DroneThumbnailCacheRecoversAndUpgrades),
    ("unknown local and remote drone identities show the waiting label", ParticipantDronePlaceholderTracksKnownIdentity),
    ("participant drone profiles decode the bounded direct payload", ParticipantDroneProfileUsesBoundedPayload),
    ("remote actor diagnostics expose only bounded ephemeral tokens", RemoteActorDiagnosticsAreBounded),
    ("Steam persona discovery selects the most recent local profile", SteamPersonaSelectsMostRecentProfile),
    ("Steam persona discovery rejects malformed and oversized input", SteamPersonaRejectsHostileInput),
    ("Steam avatar is normalized without transporting an account identifier", SteamAvatarIsPrivateAndBounded),
    ("Steam identity sharing defaults on and can still be disabled", SteamIdentitySharingDefaultsOnAndCanBeDisabled),
    ("installer script diagnostics redact every Windows path form", InstallerScriptDiagnosticsRedactPaths),
    ("run report archive verifies final regular-file paths", RunReportArchiveVerifiesOpenedPaths),
    ("application updater deletes installers that fail launch validation", ApplicationUpdaterDeletesRejectedInstaller),
    ("portable update results are bounded, newest-first and consumed once", PortableUpdateResultsAreConsumedOnce),
    ("portable update release details are bounded, matched and consumed once", PendingApplicationUpdateDetailsAreConsumedOnce),
    ("overlay layout migrates, round-trips and clamps hostile positions", OverlayLayoutRoundTripsSafely),
    ("overlay layout schema three preserves schema two and normalizes visual options", OverlayLayoutSchemaThreeMigratesSafely),
    ("overlay editor draft history is bounded transactional and coalesced", OverlayEditorSessionIsTransactional),
    ("overlay player list applies stable role colors", OverlayPlayerListUsesRoleColors),
    ("group direction indicators accept fresh authenticated telemetry with participant-scoped epochs", GroupDirectionIndicatorUsesOnlyFreshCoherentTelemetry),
    ("group lobby builds bounded two-to-eight host rules", GroupLobbyBuildsBoundedHostRules),
    ("group presentation expires and progress coalesces per participant", GroupPresentationExpiresAndProgressCoalesces),
    ("overlay leaderboard gaps, ranks and local identity are deterministic", OverlayLeaderboardIsDeterministic),
    ("overlay canvas containment snapping and overlap geometry are deterministic", OverlayCanvasGeometryIsDeterministic),
    ("final results replace every live HUD widget outside edit mode", FinalResultsReplaceLiveHudOutsideEditMode),
    ("HUD anchors avoid collisions across display sizes and preserve manual positions", FlightAnchorsAndManualPositionsAreStable),
    ("HUD clears stale status and reuses stable projections", FlightStatusAndProjectionReuseAreDeterministic),
    ("HUD bearings prioritize the nearest target without shifting bearings", CrowdedBearingsRemainTruthful),
    ("overlay result ranking is deterministic", OverlayResultRankingIsDeterministic),
    ("infection overlay separates round intermission and final series results", InfectionOverlaySeriesPresentationIsDeterministic),
    ("result rematch readiness and automatic lobby return stay local and deterministic", OverlayRematchFlowIsDeterministic),
    ("pre-match finished states never become results and new sessions clear cached results", OverlayRejectsPreMatchResultsAndResetsNewSessions),
    ("start overlay presents a bounded three-two-one-go sequence", MatchStartCountdownIsDeterministic),
    ("starting beam follows the authoritative clock through lights out", StartingBeamTracksAuthoritativeClock),
    ("authoritative start presentation follows its local monotonic deadlines", AuthoritativeStartPresentationUsesMonotonicDeadlines),
    ("session progress replaces obsolete snapshots without dropping phase transitions", SessionProgressCoalescesObsoleteSnapshots),
    ("session progress remains bounded without breaking its producer", SessionProgressRemainsBoundedWithoutBreakingProducer),
    ("interleaved group progress cannot saturate the dispatcher queue", InterleavedGroupProgressCannotSaturateDispatcherQueue),
    ("session progress survives a handler exception without blocking later notifications", SessionProgressSurvivesHandlerException),
    ("victory celebration stays deterministic, bounded and motion-aware", VictoryCelebrationStaysDeterministic),
    ("active and finished matches replace ready state with roles", MatchPhasesShowPlayerRoles),
    ("finished matches prepare an automatic ready-driven rematch", FinishedMatchPreparesAutomaticRematch),
    ("invitation entry rejects malformed and whitespace-altered text", InvitationEntryRejectsHostileText),
    ("invitation validation state belongs only to Join", InvitationValidationStateBelongsOnlyToJoin),
    ("Join never grants host match-setting edits", JoinNeverGrantsHostSettingEdits),
    ("invitation countdown formatting is bounded", InvitationCountdownFormattingIsBounded),
    ("host rooms are created only by an explicit user action", HostRoomCreationRequiresExplicitAction),
    ("selecting Create creates an invitation", CreateTabCreatesInvitation),
    ("Join rejects duplicate activation while a session is active", JoinAdmissionRejectsDuplicateSessions),
    ("pasting an invitation waits for explicit Join activation", PastingInvitationRequiresExplicitJoin),
    ("Join consumes invitation text instead of silently retrying it", JoinConsumesInvitationText),
    ("attempted invitations are remembered only through bounded fingerprints", InvitationAttemptsAreRememberedWithoutKeepingSecrets),
    ("completed sessions preserve only authoritative finished results", CompletedSessionsKeepOnlyAuthoritativeResults),
    ("connection failures expose safe actionable summaries", ConnectionFailuresExposeSafeSummaries),
    ("latency quality thresholds and compact text are deterministic", LatencyQualityThresholdsAreDeterministic),
    ("latency presentation is throttled and stabilizes color changes", LatencyPresentationIsStable),
    ("session latency reaches both current participant rows", SessionLatencyTargetsBothCurrentRows),
    ("clipboard feedback uses a one-second monotonic window", ClipboardFeedbackUsesOneSecondMonotonicWindow),
    ("match guidance explains each start prerequisite", MatchGuidanceExplainsEachStartPrerequisite),
    ("fixed windows scroll instead of globally shrinking across 100-400 percent DPI", WindowViewportUsesScrollingAcrossDpiRange),
    ("high contrast palette follows Windows system colors", HighContrastPaletteUsesWindowsColors),
    ("long-running UI commands reject duplicate activation", AsyncRelayCommandRejectsDuplicateActivation),
    ("async UI commands expose task state and cooperative cancellation", AsyncRelayCommandExposesTaskAndCancellation),
    ("async UI commands surface failures without staying busy", AsyncRelayCommandSurfacesFailures),
    ("WPF exception boundary emits only redacted stable reports", AppExceptionBoundaryRedactsFailures),
    ("process wait deadlines use the injected monotonic clock", ProcessWaitDeadlineUsesMonotonicClock),
    ("lobby keeps the host first and Random last", LobbyOrderingIsStable),
    ("Ready requires a live multi-participant group and resets on loss", ReadyRequiresActiveGroup),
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

Console.WriteLine($"{tests.Length - failures}/{tests.Length} desktop app tests passed.");
return failures == 0 ? 0 : 1;

partial class Program
{
}
