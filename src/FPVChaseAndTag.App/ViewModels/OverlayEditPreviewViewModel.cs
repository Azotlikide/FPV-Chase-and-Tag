using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.Core.Gameplay;

namespace FPVChaseAndTag.App.ViewModels;

/// <summary>
/// Fictional, deterministic presentation data used only while arranging the
/// HUD. It never enters match, telemetry, persistence, or network state.
/// </summary>
internal sealed class OverlayEditPreviewViewModel : ObservableObject
{
    private static readonly TimeSpan CurrentAttempt = TimeSpan.FromMilliseconds(38_200);
    private readonly PreviewPilot[] _pilots;
    private IReadOnlyList<OverlayLeaderboardRowViewModel> _leaderboard = [];
    private string _personalTime = string.Empty;
    private string _secondaryTime = string.Empty;
    private bool _showSecondaryTime;
    private bool _showLeaderboardRank;
    private bool _showLeaderboardName;
    private bool _showLeaderboardTotal;
    private bool _showLeaderboardGap;
    private bool _showPlayerNames;
    private bool _showResultBestAttempts;

    internal OverlayEditPreviewViewModel()
    {
        _pilots = CreatePilots();
        Players = _pilots.Select(pilot => new OverlayPlayerViewModel
        {
            ParticipantId = pilot.Id,
            DisplayName = pilot.DisplayName,
            AvatarSource = pilot.Avatar,
            IsLocal = pilot.IsLocal,
            Role = pilot.Role,
        }).ToArray();
        Results = _pilots.Select((pilot, index) => new OverlayResultPlayerViewModel(
            pilot.Id,
            OverlayViewModel.FormatRank(index + 1),
            pilot.DisplayName,
            OverlayViewModel.FormatTime(pilot.TotalEscape, showTenths: true),
            OverlayViewModel.FormatTime(pilot.BestAttempt, showTenths: true),
            IsWinner: index == 0,
            pilot.IsLocal,
            pilot.IsReady,
            pilot.Avatar)).ToArray();
        DirectionIndicators =
        [
            new(_pilots[1].Id, 28d, 24d, "#FF5263", "18 m"),
            new(_pilots[2].Id, 102d, 20d, "#087FF5", "42 m"),
            new(_pilots[3].Id, 188d, 28d, "#087FF5", "76 m"),
            new(_pilots[4].Id, 274d, 18d, "#087FF5", "128 m"),
            new(_pilots[5].Id, 350d, 22d, "#087FF5", "203 m"),
        ];

        RematchReadyCommand = new RelayCommand(static () => { });
        BackToLobbyCommand = new RelayCommand(static () => { });
        ApplyOptions(OverlayLayout.Default);
    }

    public IReadOnlyList<OverlayLeaderboardRowViewModel> Leaderboard
    {
        get => _leaderboard;
        private set => SetProperty(ref _leaderboard, value);
    }

    public IReadOnlyList<OverlayPlayerViewModel> Players { get; }

    public IReadOnlyList<OverlayResultPlayerViewModel> Results { get; }

    public IReadOnlyList<OverlayDirectionIndicatorViewModel> DirectionIndicators { get; }

    public PlayerRole LocalRole { get; } = PlayerRole.Evader;

    public string RoleText { get; } = "Evader";

    public bool IsHunter { get; }

    public string RoleAccent { get; } = "#087FF5";

    public string PersonalTime
    {
        get => _personalTime;
        private set => SetProperty(ref _personalTime, value);
    }

    public string SecondaryTime
    {
        get => _secondaryTime;
        private set => SetProperty(ref _secondaryTime, value);
    }

    public bool ShowSecondaryTime
    {
        get => _showSecondaryTime;
        private set => SetProperty(ref _showSecondaryTime, value);
    }

    public bool HasLiveMatch { get; } = true;
    public bool IsPaused { get; }
    public bool WasCaptured { get; }
    public string StandbyText { get; } = string.Empty;
    public string TimerLabel { get; private set; } = string.Empty;
    public string GapLabel { get; private set; } = string.Empty;

    public bool HasRoundIndicator { get; }

    public string RoundText { get; } = string.Empty;

    public bool IsTimerRunning { get; } = true;

    public bool ShowLeaderboardRank
    {
        get => _showLeaderboardRank;
        private set => SetProperty(ref _showLeaderboardRank, value);
    }

    public bool ShowLeaderboardName
    {
        get => _showLeaderboardName;
        private set => SetProperty(ref _showLeaderboardName, value);
    }

    public bool ShowLeaderboardTotal
    {
        get => _showLeaderboardTotal;
        private set => SetProperty(ref _showLeaderboardTotal, value);
    }

    public bool ShowLeaderboardGap
    {
        get => _showLeaderboardGap;
        private set => SetProperty(ref _showLeaderboardGap, value);
    }

    public bool ShowPlayerNames
    {
        get => _showPlayerNames;
        private set => SetProperty(ref _showPlayerNames, value);
    }

    public bool ShowBestAttempts => ShowResultBestAttempts;

    public bool ShowResultBestAttempts
    {
        get => _showResultBestAttempts;
        private set => SetProperty(ref _showResultBestAttempts, value);
    }

    public bool ShowResultReadiness { get; } = true;

    public bool IsResultsVisible { get; } = true;

    public bool IsLocalReadyForRematch { get; }

    public string RematchButtonText { get; } = "Ready for rematch";

    public bool AnimateRematchIcon { get; }

    public double AutoReturnProgress { get; } = 0.36d;

    public bool IsAutoReturnActive { get; } = true;

    public bool IsCountdownVisible { get; } = true;

    public string CountdownText { get; } = "3";

    public string CountdownAccent { get; } = "#F6C94C";

    public bool IsVictory { get; } = true;

    public bool AnimateVictory { get; }

    public bool IsDefeat { get; }

    public bool IsDraw { get; }

    public bool IsIntermediateRound { get; }

    public bool ShowFinalActions { get; } = true;

    public bool ShowIntermediateAction { get; }

    public string ResultRoundText { get; } = string.Empty;

    public string ContinueText { get; } = string.Empty;

    public string ResultAccent { get; } = "#F6C94C";

    public string ResultTitle { get; } = "You win!";

    public ICommand RematchReadyCommand { get; }

    public ICommand BackToLobbyCommand { get; }

    internal void ApplyOptions(OverlayLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var leaderboard = layout.GetWidget(OverlayWidgetIds.Leaderboard).Leaderboard ?? new();
        var timer = layout.GetWidget(OverlayWidgetIds.PersonalTimer).Timer ?? new();
        var players = layout.GetWidget(OverlayWidgetIds.Players).Players ?? new();
        var result = layout.GetWidget(OverlayWidgetIds.FinalResult).Result ?? new();

        TimerLabel = timer.Mode == OverlayTimerMode.CurrentAttempt ? "Current attempt" : "Total escape";
        GapLabel = leaderboard.GapReference == OverlayGapReference.Previous ? "Gap to previous" : "Gap to leader";
        OnPropertyChanged(nameof(TimerLabel));
        OnPropertyChanged(nameof(GapLabel));
        ShowLeaderboardRank = leaderboard.ShowRank;
        ShowLeaderboardName = leaderboard.ShowName;
        ShowLeaderboardTotal = leaderboard.ShowTotal;
        ShowLeaderboardGap = leaderboard.ShowGap;
        ShowPlayerNames = players.Mode == OverlayPlayerListMode.AvatarsAndNames;
        ShowResultBestAttempts = result.ShowBestAttempt;

        Leaderboard = CreateLeaderboardRows(leaderboard);
        var showTenths = timer.ShowTenths;
        PersonalTime = OverlayViewModel.FormatTime(
            timer.Mode == OverlayTimerMode.CurrentAttempt ? CurrentAttempt : _pilots[0].TotalEscape,
            showTenths);
        SecondaryTime = timer.Mode == OverlayTimerMode.TotalWithAttempt
            ? OverlayViewModel.FormatTime(CurrentAttempt, showTenths)
            : string.Empty;
        ShowSecondaryTime = SecondaryTime.Length > 0;
    }

    private OverlayLeaderboardRowViewModel[] CreateLeaderboardRows(
        OverlayLeaderboardOptions options)
    {
        var leader = _pilots[0].TotalEscape;
        var rows = new OverlayLeaderboardRowViewModel[_pilots.Length];
        for (var index = 0; index < _pilots.Length; index++)
        {
            var pilot = _pilots[index];
            var reference = options.GapReference == OverlayGapReference.Previous && index > 0
                ? _pilots[index - 1].TotalEscape
                : leader;
            rows[index] = new OverlayLeaderboardRowViewModel(
                pilot.Id,
                OverlayViewModel.FormatRank(index + 1),
                pilot.DisplayName,
                OverlayViewModel.FormatTime(pilot.TotalEscape, options.ShowTenths),
                index == 0
                    ? string.Empty
                    : OverlayViewModel.FormatGap(pilot.TotalEscape - reference, options.ShowTenths),
                pilot.IsLocal,
                pilot.Role == PlayerRole.Hunter);
        }
        return rows;
    }

    private static PreviewPilot[] CreatePilots()
    {
        var definitions = new[]
        {
            new PilotDefinition("preview-local", "SkyRider", PlayerRole.Evader, "#1677FF", "#55B8FF", 222_800, 34_600, true, true),
            new PilotDefinition("preview-rotorfox", "RotorFox", PlayerRole.Hunter, "#C92E45", "#FF7B62", 198_400, 32_900, false, true),
            new PilotDefinition("preview-neonwing", "NeonWing", PlayerRole.Evader, "#7956D9", "#C084FC", 187_100, 31_400, false, false),
            new PilotDefinition("preview-apexloop", "ApexLoop", PlayerRole.Evader, "#008F87", "#35D0BA", 174_600, 30_800, false, true),
            new PilotDefinition("preview-vortex", "Vortex", PlayerRole.Evader, "#C66A12", "#FFB454", 160_300, 29_700, false, false),
            new PilotDefinition("preview-bluecomet", "BlueComet", PlayerRole.Evader, "#2C63B7", "#63B3ED", 145_900, 28_900, false, true),
            new PilotDefinition("preview-driftbee", "DriftBee", PlayerRole.Evader, "#B13F91", "#F687D4", 131_700, 27_600, false, false),
            new PilotDefinition("preview-zerog", "ZeroG", PlayerRole.Evader, "#2E8A52", "#68D391", 116_200, 26_800, false, true),
        };

        return definitions.Select((definition, index) => new PreviewPilot(
            definition.Id,
            definition.DisplayName,
            definition.Role,
            CreateAvatar(definition.PrimaryHex, definition.SecondaryHex, index),
            TimeSpan.FromMilliseconds(definition.TotalMilliseconds),
            TimeSpan.FromMilliseconds(definition.BestMilliseconds),
            definition.IsLocal,
            definition.IsReady)).ToArray();
    }

    private static DrawingImage CreateAvatar(string primaryHex, string secondaryHex, int motif)
    {
        var group = new DrawingGroup();
        var bounds = new Rect(0d, 0d, 96d, 96d);
        group.Children.Add(new GeometryDrawing(
            CreateBrush(primaryHex),
            null,
            new RectangleGeometry(bounds)));

        var motifGeometry = new StreamGeometry();
        using (var context = motifGeometry.Open())
        {
            var offset = 8d + motif * 5d;
            context.BeginFigure(new Point(0d, offset), isFilled: true, isClosed: true);
            context.LineTo(new Point(96d, Math.Min(96d, offset + 34d)), isStroked: true, isSmoothJoin: false);
            context.LineTo(new Point(96d, Math.Min(96d, offset + 62d)), isStroked: true, isSmoothJoin: false);
            context.LineTo(new Point(0d, Math.Min(96d, offset + 28d)), isStroked: true, isSmoothJoin: false);
        }
        motifGeometry.Freeze();
        group.Children.Add(new GeometryDrawing(
            CreateBrush(secondaryHex, 0.72d),
            null,
            motifGeometry));

        var portraitBrush = CreateBrush("#F7FAFC", 0.96d);
        group.Children.Add(new GeometryDrawing(
            portraitBrush,
            null,
            new EllipseGeometry(new Point(48d, 35d), 17d, 17d)));
        group.Children.Add(new GeometryDrawing(
            portraitBrush,
            null,
            Geometry.Parse("M15,96 C17,69 29,55 48,55 C67,55 79,69 81,96 Z")));
        group.Children.Add(new GeometryDrawing(
            CreateBrush("#111418", 0.58d),
            null,
            new RectangleGeometry(new Rect(29d, 30d, 38d, 10d), 5d, 5d)));
        group.Freeze();

        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }

    private static SolidColorBrush CreateBrush(string hex, double opacity = 1d)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        var brush = new SolidColorBrush(color) { Opacity = opacity };
        brush.Freeze();
        return brush;
    }

    private sealed record PilotDefinition(
        string Id,
        string DisplayName,
        PlayerRole Role,
        string PrimaryHex,
        string SecondaryHex,
        double TotalMilliseconds,
        double BestMilliseconds,
        bool IsLocal,
        bool IsReady);

    private sealed record PreviewPilot(
        string Id,
        string DisplayName,
        PlayerRole Role,
        ImageSource Avatar,
        TimeSpan TotalEscape,
        TimeSpan BestAttempt,
        bool IsLocal,
        bool IsReady);
}
