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

partial class Program
{
    static void ConfigurationRoundTrips()
    {
        var source = Options() with
        {
            Rules = Options().Rules with
            {
                GameMode = ChaseAndTagGameMode.Infection,
                EasyHunterEnabled = true,
                EasyHunterMaximumRadiusMeters = 1.5f,
                EasyHunterRampDuration = TimeSpan.FromSeconds(20),
                ScoreGapEasyHunterEnabled = true,
                ScoreGapEasyHunterMaximumRadiusMeters = 2.5f,
                ScoreGapEasyHunterFullAssistGap = TimeSpan.FromSeconds(90),
                RearmDistanceMeters = 3f,
                PlayerCaptureRadii = [
                    new PlayerCaptureRadius(
                        new PlayerId(PrivateMatchOptions.ClientParticipantId),
                        1f),
                ],
            },
        };
        var roundTrip = PrivateMatchOptions.FromConfiguration(source.ToConfiguration());
        Equal(source.SessionId, roundTrip.SessionId);
        Equal(source.MatchId, roundTrip.MatchId);
        Equal(source.Rules.CaptureRadiusMeters, roundTrip.Rules.CaptureRadiusMeters);
        Equal(source.Rules.MatchDuration, roundTrip.Rules.MatchDuration);
        Equal(source.Rules.GameMode, roundTrip.Rules.GameMode);
        Equal(source.Rules.EasyHunterEnabled, roundTrip.Rules.EasyHunterEnabled);
        Equal(source.Rules.EasyHunterMaximumRadiusMeters, roundTrip.Rules.EasyHunterMaximumRadiusMeters);
        Equal(source.Rules.EasyHunterRampDuration, roundTrip.Rules.EasyHunterRampDuration);
        Equal(source.Rules.ScoreGapEasyHunterEnabled, roundTrip.Rules.ScoreGapEasyHunterEnabled);
        Equal(source.Rules.ScoreGapEasyHunterMaximumRadiusMeters,
            roundTrip.Rules.ScoreGapEasyHunterMaximumRadiusMeters);
        Equal(source.Rules.ScoreGapEasyHunterFullAssistGap,
            roundTrip.Rules.ScoreGapEasyHunterFullAssistGap);
        Equal(1, roundTrip.Rules.PlayerCaptureRadii.Count);
        Equal(PrivateMatchOptions.ClientParticipantId,
            roundTrip.Rules.PlayerCaptureRadii[0].PlayerId.Value);
        Equal(1f, roundTrip.Rules.PlayerCaptureRadii[0].CaptureRadiusMeters);
        Equal(source.HostAvatarBase64, roundTrip.HostAvatarBase64);
        Equal(source.ClientAvatarBase64, roundTrip.ClientAvatarBase64);
        Equal(source.RematchAutoReturnSeconds, roundTrip.RematchAutoReturnSeconds);
        Equal(true, roundTrip.ToConfiguration().RequiresRealTelemetry);

        var random = PrivateMatchOptions.FromConfiguration((source with
        {
            InitialHunterId = PrivateMatchOptions.RandomHunterId,
        }).ToConfiguration());
        Equal(PrivateMatchOptions.RandomHunterId, random.InitialHunterId);

        Throws<ArgumentOutOfRangeException>(() => (source with { RematchAutoReturnSeconds = 4 }).ToConfiguration());
        Throws<ArgumentOutOfRangeException>(() => (source with { RematchAutoReturnSeconds = 31 }).ToConfiguration());
    }

    static void InvitationParsingIsNonThrowing()
    {
        False(PrivateMatchInvitationCode.TryParse(
            null,
            allowInsecureLoopback: false,
            out var missing,
            out var missingError));
        Equal<PrivateMatchInvitation?>(null, missing);
        True(!string.IsNullOrWhiteSpace(missingError));

        var hostileJson = Encoding.UTF8.GetBytes(
            "{\"version\":4,\"sessionId\":null,\"matchId\":null," +
            "\"transportInvitationBase64\":null,\"stunServerList\":null," +
            "\"initialTimeoutMilliseconds\":45000}");
        var hostileCode = PrivateMatchInvitationCode.Prefix +
            Convert.ToBase64String(hostileJson).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Array.Clear(hostileJson);
        False(PrivateMatchInvitationCode.TryParse(
            hostileCode,
            allowInsecureLoopback: false,
            out var hostile,
            out _));
        Equal<PrivateMatchInvitation?>(null, hostile);

        False(PrivateMatchInvitationCode.TryParse(
            $"https://signal.example/not-join#{hostileCode}",
            allowInsecureLoopback: false,
            out _,
            out var pathError));
        Equal("invalid-link", pathError);
        False(PrivateMatchInvitationCode.TryParse(
            $"https://signal.example/join?source=untrusted#{hostileCode}",
            allowInsecureLoopback: false,
            out _,
            out var queryError));
        Equal("invalid-link", queryError);

        using var assisted = CreateAssistedInvitationForParserTest();
        var validCode = PrivateMatchInvitationCode.Create(
            SessionId,
            "match-parser-test",
            assisted,
            AssistedTransportOptions.LocalOnly);
        True(validCode.StartsWith(PrivateMatchInvitationCode.Prefix, StringComparison.Ordinal));
        var visibleFingerprint = validCode.AsSpan(
            PrivateMatchInvitationCode.Prefix.Length,
            PrivateMatchInvitationCode.VisibleFingerprintCharacters);
        Equal(PrivateMatchInvitationCode.VisibleFingerprintCharacters, visibleFingerprint.Length);
        True(visibleFingerprint.ToArray().All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '-' or '_'));
        True(validCode.AsSpan(
                PrivateMatchInvitationCode.Prefix.Length + PrivateMatchInvitationCode.VisibleFingerprintCharacters,
                PrivateMatchInvitationCode.VersionMarker.Length)
            .SequenceEqual(PrivateMatchInvitationCode.VersionMarker));
        var validLink = PrivateMatchInvitationCode.CreateShareLink(
            validCode,
            new Uri("http://127.0.0.1:8080"));
        True(PrivateMatchInvitationCode.TryParse(
            validLink,
            allowInsecureLoopback: true,
            out var parsed,
            out var parseError), parseError);
        Equal(PrivateMatchOptions.ClientParticipantId, parsed!.ParticipantId);
        parsed!.Dispose();

        using var parsedDirectly = PrivateMatchInvitationCode.Parse(
            validLink,
            allowInsecureLoopback: true);
        Equal(PrivateMatchOptions.ClientParticipantId, parsedDirectly.ParticipantId);
        Throws<FormatException>(() => PrivateMatchInvitationCode.Parse(
            "not-an-invitation",
            allowInsecureLoopback: false));

        var fingerprintOffset = PrivateMatchInvitationCode.Prefix.Length;
        var changedFingerprintCharacter = validCode[fingerprintOffset] == 'A' ? 'B' : 'A';
        var tamperedFingerprint = validCode[..fingerprintOffset] + changedFingerprintCharacter +
            validCode[(fingerprintOffset + 1)..];
        False(PrivateMatchInvitationCode.TryParse(
            tamperedFingerprint,
            allowInsecureLoopback: true,
            out _,
            out var fingerprintError));
        Equal("invalid-encoding", fingerprintError);

        var markerOffset = PrivateMatchInvitationCode.Prefix.Length +
            PrivateMatchInvitationCode.VisibleFingerprintCharacters;
        var legacyV7Code = validCode[..markerOffset] + "-MATCH7." +
            validCode[(markerOffset + PrivateMatchInvitationCode.VersionMarker.Length)..];
        False(PrivateMatchInvitationCode.TryParse(
            legacyV7Code,
            allowInsecureLoopback: true,
            out _,
            out var legacyVersionError));
        True(legacyVersionError is "invalid-encoding" or "invalid-invitation");

        False(PrivateMatchInvitationCode.TryParse(
            $"http://[::1]:8080/join#{validCode}",
            allowInsecureLoopback: true,
            out _,
            out var hostError));
        Equal("invalid-link", hostError);
        False(PrivateMatchInvitationCode.TryParse(
            $"http://127.0.0.1:8081/join#{validCode}",
            allowInsecureLoopback: true,
            out _,
            out var portError));
        Equal("invalid-link", portError);
    }

    static AssistedInvitation CreateAssistedInvitationForParserTest()
    {
        var now = DateTimeOffset.UtcNow;
        var expiry = now.AddMinutes(5);
        using var authority = NetworkingCertificateAuthority.Create(now.AddMinutes(-1), TimeSpan.FromHours(1));
        var certificate = authority.Issue("str:client-parser", now.AddMinutes(-1), TimeSpan.FromMinutes(10));
        var token = RandomNumberGenerator.GetBytes(32);
        byte[] document = [];
        try
        {
            document = JsonSerializer.SerializeToUtf8Bytes(new
            {
                version = AssistedInvitation.CurrentVersion,
                signalingWebSocketUri = "ws://127.0.0.1:8080/v1/rooms/AAAAAAAAAAAAAAAAAAAAAA/peers/str%3Aclient-parser",
                hostIdentity = "str:host-parser",
                clientIdentity = "str:client-parser",
                rootCertificate = authority.RootCertificate,
                clientCertificateBase64 = Convert.ToBase64String(certificate),
                accessToken = Convert.ToBase64String(token).TrimEnd('=').Replace('+', '-').Replace('/', '_'),
                expiresAt = expiry,
            });
            True(AssistedInvitation.TryImport(
                document,
                allowInsecureLoopback: true,
                out var invitation,
                out var error), error);
            return invitation!;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(certificate);
            CryptographicOperations.ZeroMemory(token);
            CryptographicOperations.ZeroMemory(document);
        }
    }

    static void SessionControlSupportsPersistentPeer()
    {
        var control = new PrivateMatchSessionControl();
        Equal(false, control.KeepConnectionOpenAfterMatch);
        Equal(true, PrivateMatchHostSession.ShouldCloseAfterCompletedMatch(control));

        control.KeepConnectionOpenAfterMatch = true;
        Equal(true, control.KeepConnectionOpenAfterMatch);
        Equal(false, PrivateMatchHostSession.ShouldCloseAfterCompletedMatch(control));
    }

    static void SessionControlResetsForRematch()
    {
        var control = new PrivateMatchSessionControl { IsReady = true };
        control.ConfigureHost(Options().Rules, PrivateMatchOptions.HostParticipantId, 30);
        var configured = control.GetHostConfiguration(
            Options().Rules,
            PrivateMatchOptions.ClientParticipantId);
        Equal(30, configured.RematchAutoReturnSeconds);
        control.RequestStart();
        control.RequestFinish();
        control.RequestRematch();

        Equal(true, control.StartRequested);
        Equal(true, control.FinishRequested);
        Equal(true, control.RematchRequested);
        Equal(true, control.TryConsumeRematchRequest());
        Equal(false, control.TryConsumeRematchRequest());

        control.RequestRematch();
        control.PrepareForRematch();
        Equal(false, control.IsReady);
        Equal(false, control.StartRequested);
        Equal(false, control.FinishRequested);
        Equal(false, control.RematchRequested);
    }

    static void SessionControlSignalsActivity()
    {
        var control = new PrivateMatchSessionControl();
        var wait = control.WaitForActivityAsync(TimeSpan.FromSeconds(1), CancellationToken.None).AsTask();
        control.IsReady = true;
        True(wait.Wait(TimeSpan.FromSeconds(1)), "The session loop did not wake for local activity.");

        // Multiple writes collapse into the single bounded wake token instead of
        // growing an unbounded UI-to-session work queue.
        control.RequestStart();
        control.RequestFinish();
        var coalesced = control.WaitForActivityAsync(TimeSpan.FromSeconds(1), CancellationToken.None).AsTask();
        True(coalesced.Wait(TimeSpan.FromSeconds(1)), "The coalesced activity token was lost.");
    }

    static void SessionControlPublishesDroneProfiles()
    {
        const string firstDroneId = "drone-v1-0123456789abcdef01234567";
        const string secondDroneId = "drone-v1-89abcdef0123456789abcdef";
        const string firstName = "Air 75 II Racing";
        const string secondName = "Meteor 75 Pro II";
        var control = new PrivateMatchSessionControl();
        control.ClearLocalDroneProfile();
        False(TryRead(-1, out _, out _));
        control.SetLocalDroneProfile(firstDroneId, firstName, 3, sourceEpoch: 10);

        True(TryRead(-1, out var revision, out var profile));
        Equal(1L, revision);
        Equal(firstDroneId, profile.DroneId);
        Equal(firstName, profile.DisplayName);
        Equal(1u, profile.ProfileGeneration);
        Equal<byte[]?>(null, profile.ThumbnailPng);
        Equal<string?>(null, profile.ThumbnailSha256);
        control.SetLocalDroneProfile(secondDroneId, secondName, 2, sourceEpoch: 10);
        False(TryRead(revision, out _, out _));

        // Transparent and solid 32x32 PNGs exercise the real wire validator.
        var thumbnail = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAACAAAAAgCAYAAABzenr0AAAAGklEQVR4nO3BAQEAAACCIP+vbkhAAQAAAJ0bECAAAcfZyxcAAAAASUVORK5CYII=");
        var hash = Convert.ToHexString(SHA256.HashData(thumbnail));
        control.SetLocalDroneProfile(firstDroneId, firstName, 3, thumbnail, hash, sourceEpoch: 10);
        True(TryRead(revision, out var enrichedRevision, out var enriched));
        Equal(profile.ProfileGeneration, enriched.ProfileGeneration);
        Equal(hash, enriched.ThumbnailSha256);
        thumbnail[0] = 0;
        True(enriched.ThumbnailPng is { } enrichedBytes && enrichedBytes[0] == 137);
        True(DroneProfileUpdatePolicy.ShouldAccept(profile, enriched));
        False(DroneProfileUpdatePolicy.ShouldAccept(enriched, profile));

        var improvedThumbnail = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAACAAAAAgCAYAAABzenr0AAAAMElEQVR4nO3OIQEAAAgDMKK8EJWpBjEwE/Or9OynEhAQEBAQEBAQEBAQEBAQyHPgAIrYqHnet3vcAAAAAElFTkSuQmCC");
        var improvedHash = Convert.ToHexString(SHA256.HashData(improvedThumbnail));
        control.SetLocalDroneProfile(firstDroneId, firstName, 3, improvedThumbnail, improvedHash, sourceEpoch: 10);
        True(TryRead(enrichedRevision, out var improvedRevision, out var improved));
        Equal(2u, improved.ProfileGeneration);
        True(DroneProfileUpdatePolicy.ShouldAccept(enriched, improved));
        control.SetLocalDroneProfile(firstDroneId, firstName, 3, improvedThumbnail, improvedHash, sourceEpoch: 10);
        control.SetLocalDroneProfile(firstDroneId, firstName, 3, sourceEpoch: 10);
        False(TryRead(improvedRevision, out _, out _));

        control.ClearLocalDroneProfile();
        True(TryRead(improvedRevision, out var clearedRevision, out var cleared));
        Equal(3u, cleared.ProfileGeneration);
        False(cleared.HasIdentity);
        True(DroneProfileUpdatePolicy.ShouldAccept(improved, cleared));
        False(DroneProfileUpdatePolicy.ShouldAccept(cleared, enriched));
        control.ClearLocalDroneProfile();
        False(TryRead(clearedRevision, out _, out _));

        control.SetLocalDroneProfile(secondDroneId, secondName, 1, sourceEpoch: 11);
        True(TryRead(clearedRevision, out var restartedRevision, out var restarted));
        Equal(4u, restarted.ProfileGeneration);
        Equal(secondDroneId, restarted.DroneId);
        True(DroneProfileUpdatePolicy.ShouldAccept(cleared, restarted));

        // Even if the launcher never observes a zero frame, a new epoch is a new room state.
        control.SetLocalDroneProfile(firstDroneId, firstName, 1, sourceEpoch: 12);
        True(TryRead(restartedRevision, out _, out var restartedAgain));
        Equal(5u, restartedAgain.ProfileGeneration);
        Equal(firstDroneId, restartedAgain.DroneId);

        Throws<ArgumentException>(() => control.SetLocalDroneProfile(
            "not-canonical",
            firstName,
            1));
        Throws<ArgumentException>(() => control.SetLocalDroneProfile(
            firstDroneId,
            firstName,
            1,
            [1, 2, 3],
            new string('0', 64)));
        Throws<ArgumentException>(() => control.SetLocalDroneProfile(string.Empty, string.Empty, 1));

        bool TryRead(long previousRevision, out long nextRevision, out DroneProfileUpdateMessage update) =>
            control.TryGetLocalDroneProfileUpdate(previousRevision, SessionId, "HOST", out nextRevision, out update);
    }

    static void ClientTelemetryCarriesOrientation()
    {
        var runtime = new PrivateMatchClientRuntime(Options());
        var sample = Sample(1, 4) with
        {
            RotationDegrees = new Vector3(-12.5f, 90f, 33.25f),
            OrientationValid = true,
        };
        var message = runtime.CreateTelemetry(sample, 10_000);
        Equal(true, message.OrientationValid);
        Equal(-12.5f, message.PitchDegrees);
        Equal(90f, message.YawDegrees);
        Equal(33.25f, message.RollDegrees);

        var withoutOrientation = runtime.CreateTelemetry(
            Sample(2, 5) with
            {
                RotationDegrees = new Vector3(1, 2, 3),
                OrientationValid = false,
            },
            20_000);
        Equal(false, withoutOrientation.OrientationValid);
        Equal(0f, withoutOrientation.PitchDegrees);
        Equal(0f, withoutOrientation.YawDegrees);
        Equal(0f, withoutOrientation.RollDegrees);
    }

    static void SessionControlCancelsStartIntentAfterReadinessLoss()
    {
        var control = new PrivateMatchSessionControl();
        Equal(false, control.CancelStartRequest());

        control.RequestStart();
        Equal(true, control.StartRequested);
        Equal(true, control.CancelStartRequest());
        Equal(false, control.StartRequested);
        Equal(false, control.CancelStartRequest());
    }

    static void ClientDisconnectDistinguishesLobbyFromActiveMatch()
    {
        var lobby = new PrivateMatchHostRuntime(Options(), SynchronizedClock());
        lobby.ClientDisconnected();
        Equal(MatchPhase.Lobby, lobby.Snapshot.Phase);
        Equal(true, lobby.Snapshot.Players.All(player => !player.IsReady));
        Equal(false, lobby.Events.Any(gameEvent =>
            gameEvent.Kind is GameEventKind.ParticipantAbandoned or GameEventKind.Finished));
        var lobbyMeasurements = new PrivateMatchMeasurements("host", DateTimeOffset.UnixEpoch);
        PrivateMatchHostSession.FinalizeRuntimeForSessionEnd(lobbyMeasurements, lobby);
        Equal(MatchPhase.Lobby, lobby.Snapshot.Phase);
        Equal(MatchPhase.Lobby.ToString(), lobbyMeasurements.FinalPhase);

        var ready = new PrivateMatchHostRuntime(Options(), SynchronizedClock());
        ready.ReportHostReady(true);
        ready.ReportClientReady(new ReadyUpdateMessage(
            SessionId,
            PrivateMatchOptions.ClientParticipantId,
            true,
            TelemetryValid: false,
            MapId: null,
            SessionEpoch: 0));
        Equal(MatchPhase.Ready, ready.Snapshot.Phase);
        ready.ClientDisconnected();
        Equal(MatchPhase.Lobby, ready.Snapshot.Phase);
        Equal(true, ready.Snapshot.Players.All(player => !player.IsReady));
        Equal(false, ready.Events.Any(gameEvent =>
            gameEvent.Kind is GameEventKind.ParticipantAbandoned or GameEventKind.Finished));
        var readyMeasurements = new PrivateMatchMeasurements("host", DateTimeOffset.UnixEpoch);
        PrivateMatchHostSession.FinalizeRuntimeForSessionEnd(readyMeasurements, ready);
        Equal(MatchPhase.Lobby, ready.Snapshot.Phase);
        Equal(MatchPhase.Lobby.ToString(), readyMeasurements.FinalPhase);

        var readyAtSessionEnd = new PrivateMatchHostRuntime(Options(), SynchronizedClock());
        readyAtSessionEnd.ReportHostReady(true);
        readyAtSessionEnd.ReportClientReady(new ReadyUpdateMessage(
            SessionId,
            PrivateMatchOptions.ClientParticipantId,
            true,
            TelemetryValid: false,
            MapId: null,
            SessionEpoch: 0));
        var readyAtSessionEndMeasurements = new PrivateMatchMeasurements("host", DateTimeOffset.UnixEpoch);
        PrivateMatchHostSession.FinalizeRuntimeForSessionEnd(
            readyAtSessionEndMeasurements,
            readyAtSessionEnd);
        Equal(MatchPhase.Ready, readyAtSessionEnd.Snapshot.Phase);
        Equal(MatchPhase.Ready.ToString(), readyAtSessionEndMeasurements.FinalPhase);

        var running = Runtime(out _);
        running.ReportClientReady(new ReadyUpdateMessage(
            SessionId,
            PrivateMatchOptions.ClientParticipantId,
            true,
            true,
            MapId,
            1));
        running.RequestStart();
        SubmitPair(running, 1, 1_000, -5, 5);
        Equal(MatchPhase.Running, running.Snapshot.Phase);
        running.ClientDisconnected();
        Equal(MatchPhase.Finished, running.Snapshot.Phase);
        Equal(MatchFinishReason.ParticipantAbandoned, running.Snapshot.FinishReason);

        var countdownOptions = Options() with
        {
            Rules = Options().Rules with { InitialCountdown = TimeSpan.FromSeconds(3) },
        };
        var countdown = new PrivateMatchHostRuntime(countdownOptions, SynchronizedClock());
        countdown.ReportHostReady(true);
        countdown.ReportClientReady(new ReadyUpdateMessage(
            SessionId,
            PrivateMatchOptions.ClientParticipantId,
            true,
            true,
            MapId,
            1));
        countdown.RequestStart();
        SubmitPair(countdown, 1, 1_000, -5, 5);
        Equal(MatchPhase.Countdown, countdown.Snapshot.Phase);
        countdown.ClientDisconnected();
        Equal(MatchPhase.Finished, countdown.Snapshot.Phase);
        Equal(MatchFinishReason.ParticipantAbandoned, countdown.Snapshot.FinishReason);

        var paused = Runtime(out _);
        paused.ReportClientReady(new ReadyUpdateMessage(
            SessionId,
            PrivateMatchOptions.ClientParticipantId,
            true,
            true,
            MapId,
            1));
        paused.RequestStart();
        SubmitPair(paused, 1, 1_000, -5, 5);
        paused.ReportClientReady(new ReadyUpdateMessage(
            SessionId,
            PrivateMatchOptions.ClientParticipantId,
            true,
            TelemetryValid: false,
            MapId: null,
            SessionEpoch: 0),
            hostNowMicroseconds: 2_000);
        Equal(MatchPhase.Paused, paused.Snapshot.Phase);
        paused.ClientDisconnected();
        Equal(MatchPhase.Finished, paused.Snapshot.Phase);
        Equal(MatchFinishReason.ParticipantAbandoned, paused.Snapshot.FinishReason);

        var activeAtSessionEnd = Runtime(out _);
        activeAtSessionEnd.ReportClientReady(new ReadyUpdateMessage(
            SessionId,
            PrivateMatchOptions.ClientParticipantId,
            true,
            true,
            MapId,
            1));
        activeAtSessionEnd.RequestStart();
        SubmitPair(activeAtSessionEnd, 1, 1_000, -5, 5);
        var activeMeasurements = new PrivateMatchMeasurements("host", DateTimeOffset.UnixEpoch);
        PrivateMatchHostSession.FinalizeRuntimeForSessionEnd(activeMeasurements, activeAtSessionEnd);
        Equal(MatchPhase.Finished, activeAtSessionEnd.Snapshot.Phase);
        Equal(MatchPhase.Finished.ToString(), activeMeasurements.FinalPhase);
    }

    static void MissingTelemetryTimeoutRequiresActiveMatch()
    {
        const long startedAt = 1_000;
        var afterTimeout = startedAt + PrivateMatchHostSession.ConnectionStageTimeoutMicroseconds + 1;

        Equal(false, PrivateMatchHostSession.ShouldFailForMissingLocalTelemetry(
            0, null, afterTimeout, startedAt));
        Equal(false, PrivateMatchHostSession.ShouldFailForMissingLocalTelemetry(
            0, MatchPhase.Lobby, afterTimeout, startedAt));
        Equal(false, PrivateMatchHostSession.ShouldFailForMissingLocalTelemetry(
            0, MatchPhase.Ready, afterTimeout, startedAt));
        Equal(false, PrivateMatchHostSession.ShouldFailForMissingLocalTelemetry(
            0, MatchPhase.Finished, afterTimeout, startedAt));
        Equal(false, PrivateMatchHostSession.ShouldFailForMissingLocalTelemetry(
            0, MatchPhase.Running, startedAt + 1, startedAt));
        Equal(false, PrivateMatchHostSession.ShouldFailForMissingLocalTelemetry(
            1, MatchPhase.Running, afterTimeout, startedAt));

        Equal(true, PrivateMatchHostSession.ShouldFailForMissingLocalTelemetry(
            0, MatchPhase.Countdown, afterTimeout, startedAt));
        Equal(true, PrivateMatchHostSession.ShouldFailForMissingLocalTelemetry(
            0, MatchPhase.Running, afterTimeout, startedAt));
        Equal(true, PrivateMatchHostSession.ShouldFailForMissingLocalTelemetry(
            0, MatchPhase.Paused, afterTimeout, startedAt));
    }

    static void HostRuntimeResetsForRematch()
    {
        var runtime = new PrivateMatchHostRuntime(Options(), SynchronizedClock());
        runtime.ReportHostReady(true);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, 1, 1_000, -5, 5);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
        runtime.Finish();

        var finishedVersion = runtime.Snapshot.StateVersion;
        Equal(MatchPhase.Finished, runtime.Snapshot.Phase);
        Equal(true, runtime.ResetForRematch());
        Equal(false, runtime.ResetForRematch());
        Equal(MatchPhase.Lobby, runtime.Snapshot.Phase);
        Equal(true, runtime.Snapshot.StateVersion > finishedVersion);
        Equal(true, runtime.Snapshot.Players.All(player => !player.IsReady));
        Equal(false, runtime.ReadyToStart);
        Equal(0, runtime.Events.Count);

        runtime.ReportHostReady(true);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        SubmitPair(runtime, 2, 2_000, -5, 5);
        Equal(MatchPhase.Ready, runtime.Snapshot.Phase);

        runtime.RequestStart();
        SubmitPair(runtime, 3, 3_000, -5, 5);
        Equal(MatchPhase.Running, runtime.Snapshot.Phase);
    }

    static void CompletedOutcomeSurvivesCancellation()
    {
        var completed = new PrivateMatchMeasurements("host", DateTimeOffset.UnixEpoch)
        {
            Outcome = "passed",
        };
        PrivateMatchHostSession.MarkCancelledIfIncomplete(completed);
        Equal("passed", completed.Outcome);
        Equal<string?>(null, completed.FailureCode);

        var active = new PrivateMatchMeasurements("client", DateTimeOffset.UnixEpoch);
        PrivateMatchHostSession.MarkCancelledIfIncomplete(active);
        Equal("cancelled", active.Outcome);
        Equal("cancelled", active.FailureCode);
    }

    static void TransportFailuresAreBounded()
    {
        Equal("room-expired", PrivateMatchHostSession.SanitizeTransportFailure("room-expired"));
        Equal("invalid-signal", PrivateMatchHostSession.SanitizeTransportFailure("invalid-signal"));
        Equal("signaling-request-rejected", PrivateMatchHostSession.SanitizeTransportFailure("signaling-request-rejected"));
        Equal("connection-failed", PrivateMatchHostSession.SanitizeTransportFailure("sensitive-or-unknown-detail"));
    }

    static void SessionFailuresAreBounded()
    {
        Equal("state-rejected", PrivateMatchHostSession.SanitizeSessionFailure(
            new InvalidOperationException("state-rejected")));
        Equal("configuration-update-rejected", PrivateMatchHostSession.SanitizeSessionFailure(
            new InvalidOperationException("The received lobby configuration cannot replace the active match configuration.")));
        Equal("clock-monotonic-rollback", PrivateMatchHostSession.SanitizeSessionFailure(
            new InvalidOperationException("The local monotonic clock moved backwards.")));
        Equal("group-participant-disconnected", PrivateMatchHostSession.SanitizeSessionFailure(
            new InvalidOperationException("group-participant-disconnected")));
        Equal("private-match-failed", PrivateMatchHostSession.SanitizeSessionFailure(
            new InvalidOperationException("hostile private detail")));
    }

    static void AvatarPayloadsAreBounded()
    {
        True(AvatarPayload.IsValidOptional(ValidAvatar()));
        False(AvatarPayload.IsValidOptional(Convert.ToBase64String([0x01, 0x02, 0x03, 0x04])));
        Throws<ArgumentException>(() => (Options() with
        {
            HostAvatarBase64 = new string('A', AvatarPayload.MaximumEncodedCharacters),
        }).Validate());
    }

}
