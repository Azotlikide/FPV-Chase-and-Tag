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
    static void PreviewAudioIsDisconnected() => RunOnSta(() =>
    {
        using var model = new MainViewModel(persistSettings: false, enableNetwork: false);
        Equal(false, model.PersistsSettings);
        Equal(false, model.HasAudioOutput);
        var win = FinishedState(TimeSpan.FromSeconds(43), TimeSpan.Zero);
        model.SetParticipantRosterForPreview(win.Players, 2, win.Phase);
        var settings = new LocalSettings();
        model.PreviewRoleSound(PlayerRole.Hunter, settings);
        model.PreviewResultSound(MatchResultSoundCue.Victory, settings);
        model.PreviewResultSound(MatchResultSoundCue.Defeat, settings);
        Equal(false, model.HasAudioOutput);
    });

    static void InjectedAudioReceivesOneVictory() => RunOnSta(() =>
    {
        var recorder = new RecordingRoleAudio();
        using var model = new MainViewModel(
            persistSettings: false,
            enableNetwork: false,
            clock: null,
            roleAudio: recorder);
        var win = FinishedState(TimeSpan.FromSeconds(43), TimeSpan.Zero);
        model.SetParticipantRosterForPreview(win.Players, 2, win.Phase);
        model.SetParticipantRosterForPreview(win.Players, 2, win.Phase);
        Equal(MatchResultSoundCue.Victory, recorder.Results.Single());
        Equal(0, recorder.Roles.Count);
    });

    static void RoleSoundCatalogueIsComplete()
    {
        Equal(13, RoleSoundCatalog.Options.Count);
        Equal(13, RoleSoundCatalog.Options.Select(option => option.Id).Distinct(StringComparer.Ordinal).Count());
        Equal(26, RoleSoundCatalog.Options
            .SelectMany(option => new[] { option.EvaderFileName, option.HunterFileName })
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count());
        Equal(true, RoleSoundCatalog.Options.All(option =>
            option.EvaderFileName.EndsWith("_evader.wav", StringComparison.Ordinal) &&
            option.HunterFileName.EndsWith("_hunter.wav", StringComparison.Ordinal)));
        Equal(RoleSoundCatalog.DefaultSoundId, RoleSoundCatalog.NormalizeId("../../escape"));
    }

    static void RoleSoundPolicyRequiresCaptureTransition()
    {
        var capture = new AuthoritativeEvent("capture-7", 7, GameEventKind.Capture, "HOST", "CLIENT");
        Equal(false, RoleTransitionSoundPolicy.TrySelect(null, PlayerRole.Hunter, capture, 0, out _));
        Equal(false, RoleTransitionSoundPolicy.TrySelect(PlayerRole.Hunter, PlayerRole.Hunter, capture, 0, out _));
        Equal(true, RoleTransitionSoundPolicy.TrySelect(PlayerRole.Evader, PlayerRole.Hunter, capture, 0, out var version));
        Equal((ulong)7, version);
        Equal(false, RoleTransitionSoundPolicy.TrySelect(PlayerRole.Evader, PlayerRole.Hunter, capture, 7, out _));
        Equal(false, RoleTransitionSoundPolicy.TrySelect(
            PlayerRole.Hunter,
            PlayerRole.Evader,
            capture with { Kind = GameEventKind.ProtectionRearmed, StateVersion = 8 },
            7,
            out _));

        Equal(false, CaptureFeedbackSoundPolicy.TrySelect(
            null,
            capture,
            0,
            roleTransitionCuePlayed: false,
            out _,
            out _));
        Equal(true, CaptureFeedbackSoundPolicy.TrySelect(
            PlayerRole.Hunter,
            capture,
            0,
            roleTransitionCuePlayed: false,
            out var unchangedRoleVersion,
            out var unchangedRoleFallback));
        Equal((ulong)7, unchangedRoleVersion);
        Equal(true, unchangedRoleFallback);
        Equal(true, CaptureFeedbackSoundPolicy.TrySelect(
            PlayerRole.Evader,
            capture,
            0,
            roleTransitionCuePlayed: true,
            out var changedRoleVersion,
            out var changedRoleFallback));
        Equal((ulong)7, changedRoleVersion);
        Equal(false, changedRoleFallback);
        Equal(false, CaptureFeedbackSoundPolicy.TrySelect(
            PlayerRole.Hunter,
            capture,
            7,
            roleTransitionCuePlayed: false,
            out _,
            out _));
        Equal(false, CaptureFeedbackSoundPolicy.TrySelect(
            PlayerRole.Hunter,
            capture with { Kind = GameEventKind.ProtectionRearmed, StateVersion = 8 },
            7,
            roleTransitionCuePlayed: false,
            out _,
            out _));
    }

    static void ResultSoundCatalogueIsComplete()
    {
        Equal(1, MatchResultSoundCatalog.VictoryOptions.Count);
        Equal(1, MatchResultSoundCatalog.DefeatOptions.Count);
        Equal("result-win.wav", MatchResultSoundCatalog.VictoryOptions[0].FileName);
        Equal("result-loss.wav", MatchResultSoundCatalog.DefeatOptions[0].FileName);
        Equal(MatchResultSoundCatalog.DefaultVictorySoundId,
            MatchResultSoundCatalog.NormalizeVictoryId("../../escape"));
        Equal(MatchResultSoundCatalog.DefaultDefeatSoundId,
            MatchResultSoundCatalog.NormalizeDefeatId("../../escape"));
    }

    static void ResultSoundPolicySelectsUniqueOutcome()
    {
        var state = FinishedState(TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(7));
        Equal(true, MatchResultSoundPolicy.TrySelect(
            MatchPhase.Running,
            state,
            PrivateMatchOptions.HostParticipantId,
            out var hostCue));
        Equal(MatchResultSoundCue.Victory, hostCue);
        Equal(true, MatchResultSoundPolicy.TrySelect(
            MatchPhase.Running,
            state,
            PrivateMatchOptions.ClientParticipantId,
            out var clientCue));
        Equal(MatchResultSoundCue.Defeat, clientCue);
        Equal(false, MatchResultSoundPolicy.TrySelect(
            MatchPhase.Finished,
            state,
            PrivateMatchOptions.HostParticipantId,
            out _));
        Equal(false, MatchResultSoundPolicy.TrySelect(
            MatchPhase.Running,
            FinishedState(TimeSpan.FromSeconds(9), TimeSpan.FromSeconds(9)),
            PrivateMatchOptions.HostParticipantId,
            out _));
        Equal(false, MatchResultSoundPolicy.TrySelect(MatchPhase.Running, state, "missing", out _));

        var intermediate = InfectionOverlayState(
            MatchPhase.Finished,
            currentRound: 1,
            completedRounds: 1,
            InfectionSeriesStatus.InProgress,
            hostRoundSeconds: 0,
            clientRoundSeconds: 12,
            hostTotalSeconds: 0,
            clientTotalSeconds: 12,
            intermissionSeconds: 5);
        Equal(false, MatchResultSoundPolicy.TrySelect(
            MatchPhase.Running,
            intermediate,
            PrivateMatchOptions.HostParticipantId,
            out _));
        Equal(false, MatchResultSoundPolicy.TrySelect(
            MatchPhase.Running,
            intermediate with
            {
                InfectionSeries = intermediate.InfectionSeries! with
                {
                    Status = InfectionSeriesStatus.Aborted,
                    IntermissionRemainingTicks = 0,
                },
            },
            PrivateMatchOptions.HostParticipantId,
            out _));

        var final = InfectionOverlayState(
            MatchPhase.Finished,
            currentRound: 2,
            completedRounds: 2,
            InfectionSeriesStatus.Complete,
            hostRoundSeconds: 30,
            clientRoundSeconds: 0,
            hostTotalSeconds: 30,
            clientTotalSeconds: 12);
        Equal(true, MatchResultSoundPolicy.TrySelect(
            MatchPhase.Running,
            final,
            PrivateMatchOptions.HostParticipantId,
            out hostCue));
        Equal(MatchResultSoundCue.Victory, hostCue);
    }

    static void AudioVolumeMixIsDeterministic()
    {
        Equal(0.4d, RoleAudioService.CalculateVolume(80, 50));
        Equal(0d, RoleAudioService.CalculateVolume(0, 100));
        Equal(1d, RoleAudioService.CalculateVolume(500, 500));
        Equal(0d, RoleAudioService.CalculateVolume(-5, 100));
    }

}
