using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Core.Gameplay;

partial class Program
{
    static void FinishedMatchPreparesAutomaticRematch()
    {
        Equal("PreparingRematchAction", MainViewModel.PrimaryActionResourceKey(MatchPhase.Finished, true, false));
        Equal("WaitingForHost", MainViewModel.PrimaryActionResourceKey(MatchPhase.Finished, false, false));
        Equal("StopMatch", MainViewModel.PrimaryActionResourceKey(MatchPhase.Running, true, true));
        Equal("Ready", MainViewModel.PrimaryActionResourceKey(MatchPhase.Lobby, true, false));
        Equal("StartMatch", MainViewModel.PrimaryActionResourceKey(MatchPhase.Lobby, true, true));
        Equal("Ready", MainViewModel.PrimaryActionResourceKey(MatchPhase.Lobby, false, false));
        Equal("NotReady", MainViewModel.PrimaryActionResourceKey(MatchPhase.Lobby, false, true));
        Equal(true, MainViewModel.CanUseFooterPrimaryAction(
            isHost: false,
            isLocalReady: false,
            canToggleReady: true,
            isBusy: false,
            disabledForPreview: false,
            networkEnabled: true,
            phase: MatchPhase.Lobby,
            canStart: false));
        Equal(true, MainViewModel.CanUseFooterPrimaryAction(
            isHost: false,
            isLocalReady: true,
            canToggleReady: true,
            isBusy: false,
            disabledForPreview: false,
            networkEnabled: true,
            phase: MatchPhase.Lobby,
            canStart: false));
        Equal(false, MainViewModel.CanUseFooterPrimaryAction(
            isHost: true,
            isLocalReady: true,
            canToggleReady: true,
            isBusy: false,
            disabledForPreview: false,
            networkEnabled: true,
            phase: MatchPhase.Lobby,
            canStart: false));
        Equal(true, MainViewModel.CanUseFooterPrimaryAction(
            isHost: true,
            isLocalReady: true,
            canToggleReady: true,
            isBusy: false,
            disabledForPreview: false,
            networkEnabled: true,
            phase: MatchPhase.Ready,
            canStart: true));

        Equal(false, MainViewModel.CanUsePrimaryMatchAction(true, false, false, true, MatchPhase.Finished, false));
        Equal(false, MainViewModel.CanUsePrimaryMatchAction(false, false, false, true, MatchPhase.Finished, false));
        Equal(false, MainViewModel.CanUsePrimaryMatchAction(true, true, false, true, MatchPhase.Finished, false));
        Equal(false, MainViewModel.CanUsePrimaryMatchAction(true, false, true, true, MatchPhase.Finished, false));

        Equal(false, MainViewModel.CanToggleReadyForPhase(MatchPhase.Finished));
        Equal(true, MainViewModel.CanToggleReadyForPhase(MatchPhase.Lobby));
        Equal(true, MainViewModel.ShouldLockSettingsForPhase(MatchPhase.Finished));
        Equal(false, MainViewModel.ShouldLockSettingsForPhase(MatchPhase.Lobby));
        Equal(true, MainViewModel.ShouldAutomaticallyPrepareRematch(true, MatchPhase.Running, MatchPhase.Finished));
        Equal(true, MainViewModel.ShouldAutomaticallyPrepareRematch(true, MatchPhase.Countdown, MatchPhase.Finished));
        Equal(true, MainViewModel.ShouldAutomaticallyPrepareRematch(true, MatchPhase.Paused, MatchPhase.Finished));
        Equal(false, MainViewModel.ShouldAutomaticallyPrepareRematch(true, MatchPhase.Lobby, MatchPhase.Finished));
        Equal(false, MainViewModel.ShouldAutomaticallyPrepareRematch(true, MatchPhase.Ready, MatchPhase.Finished));
        Equal(false, MainViewModel.ShouldAutomaticallyPrepareRematch(true, null, MatchPhase.Finished));
        Equal(false, MainViewModel.ShouldAutomaticallyPrepareRematch(false, MatchPhase.Running, MatchPhase.Finished));
        Equal(false, MainViewModel.ShouldAutomaticallyPrepareRematch(true, MatchPhase.Finished, MatchPhase.Finished));
        Equal(false, MainViewModel.ShouldAutomaticallyPrepareRematch(
            true,
            MatchPhase.Running,
            MatchPhase.Finished,
            hasCompleteRoster: false));
        Equal(true, MainViewModel.ShouldAutomaticallyStartRematch(true, true, MatchPhase.Ready, true));
        Equal(false, MainViewModel.ShouldAutomaticallyStartRematch(true, false, MatchPhase.Ready, true));
        Equal(false, MainViewModel.ShouldAutomaticallyStartRematch(true, true, MatchPhase.Ready, false));
    }
}
