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

partial class Program
{
    static void InvitationEntryRejectsHostileText()
    {
        Equal(false, MainViewModel.IsInvitationTextValid(string.Empty));
        const string invalidCode = "FPVCT-MATCH4." + "not-a-real-invitation";
        Equal(false, MainViewModel.IsInvitationTextValid(invalidCode));
        Equal(false, MainViewModel.IsInvitationTextValid(" " + invalidCode));
        Equal(false, MainViewModel.IsInvitationTextValid(invalidCode + " "));
        Equal(false, MainViewModel.IsInvitationTextValid(new string('a', PrivateMatchInvitationCode.MaximumCodeCharacters + 1)));
    }

    static void InvitationValidationStateBelongsOnlyToJoin()
    {
        Equal(true, MainViewModel.IsInvitationInputInvalidForMode(true, true, "aa"));
        Equal(false, MainViewModel.IsInvitationInputInvalidForMode(false, true, "aa"));
        Equal(false, MainViewModel.IsInvitationInputInvalidForMode(true, false, "aa"));
        Equal(false, MainViewModel.IsInvitationInputInvalidForMode(true, true, string.Empty));
    }

    static void JoinNeverGrantsHostSettingEdits()
    {
        Equal(true, MainViewModel.CanEditMatchSettings(true, true, false, false));
        Equal(false, MainViewModel.CanEditMatchSettings(false, true, false, false));
        Equal(false, MainViewModel.CanEditMatchSettings(true, false, false, false));
        Equal(false, MainViewModel.CanEditMatchSettings(true, true, true, false));
        Equal(false, MainViewModel.CanEditMatchSettings(true, true, false, true));
    }

    static void InvitationCountdownFormattingIsBounded()
    {
        Equal("1:31", MainViewModel.FormatInvitationCountdown(TimeSpan.FromSeconds(90.2)));
        Equal("0:01", MainViewModel.FormatInvitationCountdown(TimeSpan.FromMilliseconds(1)));
        Equal("0:00", MainViewModel.FormatInvitationCountdown(TimeSpan.FromSeconds(-1)));
    }

    static void HostRoomCreationRequiresExplicitAction()
    {
        Equal(true, MainViewModel.ShouldCreateHostRoom(HostRoomCreationTrigger.ExplicitCreate));
        Equal(true, MainViewModel.ShouldCreateHostRoom(HostRoomCreationTrigger.ExplicitRenewal));
        Equal(false, MainViewModel.ShouldCreateHostRoom(HostRoomCreationTrigger.Startup));
        Equal(false, MainViewModel.ShouldCreateHostRoom(HostRoomCreationTrigger.InvitationExpired));
        Equal(false, MainViewModel.ShouldCreateHostRoom(HostRoomCreationTrigger.SessionEnded));
    }

    static void CreateTabCreatesInvitation()
    {
        RunOnSta(() =>
        {
            using var viewModel = new MainViewModel(persistSettings: false, enableNetwork: false);

            ((IAsyncRelayCommand)viewModel.SelectCreateCommand).ExecuteAsync().GetAwaiter().GetResult();

            Equal("7K4M-2Q9D", viewModel.InvitationCode);
        });
    }

    static void JoinAdmissionRejectsDuplicateSessions()
    {
        Equal(true, MainViewModel.CanAttemptJoin(
            isBusy: false,
            sessionActive: false,
            invitationValid: true));
        Equal(false, MainViewModel.CanAttemptJoin(
            isBusy: true,
            sessionActive: false,
            invitationValid: true));
        Equal(false, MainViewModel.CanAttemptJoin(
            isBusy: false,
            sessionActive: true,
            invitationValid: true));
        Equal(false, MainViewModel.CanAttemptJoin(
            isBusy: false,
            sessionActive: false,
            invitationValid: false));
    }

    static void JoinConsumesInvitationText()
    {
        RunOnSta(() =>
        {
            using var viewModel = new MainViewModel(persistSettings: false, enableNetwork: false);
            ((IAsyncRelayCommand)viewModel.SelectJoinCommand).ExecuteAsync().GetAwaiter().GetResult();
            viewModel.InvitationInput = "single-use-private-invitation";

            ((IAsyncRelayCommand)viewModel.JoinSessionCommand).ExecuteAsync().GetAwaiter().GetResult();

            Equal(string.Empty, viewModel.InvitationInput);
        });
    }

    static void PastingInvitationRequiresExplicitJoin()
    {
        RunOnSta(() =>
        {
            using var viewModel = new MainViewModel(persistSettings: false, enableNetwork: false);
            ((IAsyncRelayCommand)viewModel.SelectJoinCommand).ExecuteAsync().GetAwaiter().GetResult();
            var statusBeforePaste = viewModel.StatusText;

            viewModel.ApplyPastedInvitationText("single-use-private-invitation");

            Equal("single-use-private-invitation", viewModel.InvitationInput);
            Equal(statusBeforePaste, viewModel.StatusText);
            Equal(false, viewModel.IsBusy);
            Equal(false, viewModel.IsJoinConnectionPending);
            Equal(1, viewModel.Participants.Count);

            ((IAsyncRelayCommand)viewModel.JoinSessionCommand).ExecuteAsync().GetAwaiter().GetResult();

            Equal(string.Empty, viewModel.InvitationInput);
            Equal(LocalizationService.Get("ConnectingSecurePeer"), viewModel.StatusText);
        });
    }

    static void InvitationAttemptsAreRememberedWithoutKeepingSecrets()
    {
        var registry = new InvitationAttemptRegistry();
        Equal(true, registry.TryRegister("private-invitation-0"));
        Equal(false, registry.TryRegister("private-invitation-0"));
        for (var index = 1; index <= InvitationAttemptRegistry.MaximumRememberedAttempts; index++)
        {
            Equal(true, registry.TryRegister($"private-invitation-{index}"));
        }
        Equal(InvitationAttemptRegistry.MaximumRememberedAttempts, registry.Count);
        Equal(true, registry.TryRegister("private-invitation-0"));
        registry.Clear();
        Equal(0, registry.Count);
    }

    static void CompletedSessionsKeepOnlyAuthoritativeResults()
    {
        Equal(false, MainViewModel.ShouldPreserveCompletedSessionPresentation(null, completedNormally: true));
        Equal(false, MainViewModel.ShouldPreserveCompletedSessionPresentation(MatchPhase.Lobby, completedNormally: true));
        Equal(false, MainViewModel.ShouldPreserveCompletedSessionPresentation(MatchPhase.Ready, completedNormally: true));
        Equal(false, MainViewModel.ShouldPreserveCompletedSessionPresentation(MatchPhase.Countdown, completedNormally: true));
        Equal(false, MainViewModel.ShouldPreserveCompletedSessionPresentation(MatchPhase.Running, completedNormally: true));
        Equal(false, MainViewModel.ShouldPreserveCompletedSessionPresentation(MatchPhase.Paused, completedNormally: true));
        Equal(false, MainViewModel.ShouldPreserveCompletedSessionPresentation(MatchPhase.Finished, completedNormally: false));
        Equal(true, MainViewModel.ShouldPreserveCompletedSessionPresentation(MatchPhase.Finished, completedNormally: true));
    }

    static void ConnectionFailuresExposeSafeSummaries()
    {
        Equal("ConnectionFailureDirectNoTurn", MainViewModel.FailureStatusKey("ConnectionFailed", "ice-direct-timeout-no-turn"));
        Equal("ConnectionFailureInvitationExpired", MainViewModel.FailureStatusKey("ConnectionFailed", "room-expired"));
        Equal("ConnectionFailureHostUnavailable", MainViewModel.FailureStatusKey("ConnectionFailed", "target-unavailable"));
        Equal("ConnectionFailureTelemetry", MainViewModel.FailureStatusKey("ConnectionFailed", "local-telemetry-timeout"));
        Equal("ConnectionFailureTelemetry", MainViewModel.FailureStatusKey("ConnectionFailed", "real-telemetry-required"));
        Equal("ConnectionFailureClockSync", MainViewModel.FailureStatusKey("ConnectionFailed", "clock-sync-rejected"));
        Equal("ConnectionFailureSignaling", MainViewModel.FailureStatusKey("ConnectionFailed", "signaling-closed"));
        Equal("ConnectionFailureInvitationRejected", MainViewModel.FailureStatusKey("ConnectionFailed", "invalid-input"));
        Equal("ConnectionFailureInvitationAttempted", MainViewModel.FailureStatusKey("ConnectionFailed", "signal-replay"));
        Equal("ConnectionFailureInvitationRejected", MainViewModel.FailureStatusKey("ConnectionFailed", "secure-join-session-mismatch"));
        Equal("ConnectionFailureRoomOccupied", MainViewModel.FailureStatusKey("ConnectionFailed", "peer-already-connected"));
        Equal("ConnectionFailureRateLimited", MainViewModel.FailureStatusKey("ConnectionFailed", "rate-limited"));
        Equal("ConnectionFailureClosed", MainViewModel.FailureStatusKey("ConnectionLost", "connection-failed"));
        Equal("ConnectionFailureClosed", MainViewModel.FailureStatusKey("ConnectionLost", "host-disconnected"));
        Equal("MatchStopped", MainViewModel.FailureStatusKey("MatchStopped", "cancelled"));
        Equal("ConnectionFailureGeneric", MainViewModel.FailureStatusKey("ConnectionFailed", "hostile private path C:\\secret"));
    }

    static void ProcessWaitDeadlineUsesMonotonicClock()
    {
        var clock = new AppManualClock();
        var startedAt = clock.GetTimestamp();

        Equal(false, MainViewModel.HasMonotonicElapsed(clock, startedAt, TimeSpan.FromSeconds(12)));
        clock.Advance(TimeSpan.FromMilliseconds(11_999));
        Equal(false, MainViewModel.HasMonotonicElapsed(clock, startedAt, TimeSpan.FromSeconds(12)));
        clock.Advance(TimeSpan.FromMilliseconds(1));
        Equal(true, MainViewModel.HasMonotonicElapsed(clock, startedAt, TimeSpan.FromSeconds(12)));
    }

}
