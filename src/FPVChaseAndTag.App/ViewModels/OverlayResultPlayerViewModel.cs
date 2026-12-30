using System.Windows.Media;
using FPVChaseAndTag.App.Services;

namespace FPVChaseAndTag.App.ViewModels;

public sealed record OverlayResultPlayerViewModel(
    string ParticipantId,
    string RankText,
    string DisplayName,
    string TimeText,
    string BestAttemptText,
    bool IsWinner,
    bool IsLocal,
    bool IsReady,
    ImageSource? AvatarSource = null)
{
    public bool HasAvatar => AvatarSource is not null;

    public string ReadyStatusText => LocalizationService.Get(IsReady ? "Ready" : "NotReady");
}

public sealed record OverlayLeaderboardRowViewModel(
    string ParticipantId,
    string RankText,
    string DisplayName,
    string TotalText,
    string GapText,
    bool IsLocal,
    bool IsHunter)
{
    public string LocalAccent => IsHunter ? "#FF5263" : "#087FF5";

    public double LocalBorderThickness => IsLocal ? 2d : 0d;
}

internal enum OverlayMatchOutcome
{
    Victory,
    Defeat,
    Draw,
}

internal sealed record OverlayResultSummary(
    OverlayMatchOutcome Outcome,
    IReadOnlyList<OverlayResultPlayerViewModel> Players);
