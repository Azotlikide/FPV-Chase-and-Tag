using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.Services;

namespace FPVChaseAndTag.App.ViewModels;

internal sealed class HudEditorViewModel : ObservableObject, IDisposable
{
    private readonly MainViewModel _mainViewModel;
    private readonly OverlayEditorSession _session;
    private readonly bool _previewMode;
    private readonly Dictionary<OverlayScene, string> _selectionByScene = [];
    private HudEditorElementViewModel? _selectedElement;
    private OverlayScene _selectedScene = OverlayScene.Game;
    private bool _started;
    private bool _ended;
    private bool _refreshing;
    private bool _syncingFromCanvas;
    private bool _hasSaveError;
    private string _statusMessage = string.Empty;
    private int _overlapCount;
    private bool _isResetConfirmationVisible;

    public HudEditorViewModel(MainViewModel mainViewModel, bool previewMode)
    {
        _mainViewModel = mainViewModel;
        _previewMode = previewMode;
        _session = new OverlayEditorSession(previewMode ? OverlayLayout.Default : OverlayLayoutStore.Load());
        _session.Changed += SessionChanged;

        UndoCommand = new RelayCommand(Undo, () => _session.CanUndo);
        RedoCommand = new RelayCommand(Redo, () => _session.CanRedo);
        SelectGameCommand = new RelayCommand(() => SelectScene(OverlayScene.Game));
        SelectResultCommand = new RelayCommand(() => SelectScene(OverlayScene.Result));
        SelectTransitionsCommand = new RelayCommand(() => SelectScene(OverlayScene.Transitions));

        TimerModes =
        [
            new(OverlayTimerMode.TotalEscape, LocalizationService.Get("OverlayTimerTotal")),
            new(OverlayTimerMode.CurrentAttempt, LocalizationService.Get("OverlayTimerAttempt")),
            new(OverlayTimerMode.TotalWithAttempt, LocalizationService.Get("OverlayTimerCombined")),
        ];
        PlayerModes =
        [
            new(OverlayPlayerListMode.AvatarsOnly, LocalizationService.Get("OverlayPlayersAvatars")),
            new(OverlayPlayerListMode.AvatarsAndNames, LocalizationService.Get("OverlayPlayersNames")),
        ];
        GapReferences =
        [
            new(OverlayGapReference.Leader, LocalizationService.Get("OverlayGapLeader")),
            new(OverlayGapReference.Previous, LocalizationService.Get("OverlayGapPrevious")),
        ];
        RoleModes =
        [
            new(OverlayRoleDisplayMode.IconAndText, LocalizationService.Get("HudRoleFull")),
            new(OverlayRoleDisplayMode.IconOnly, LocalizationService.Get("HudRoleIconOnly")),
        ];

        RebuildElements();
    }

    public ObservableCollection<HudEditorElementViewModel> Elements { get; } = [];

    public RelayCommand UndoCommand { get; }

    public RelayCommand RedoCommand { get; }

    public ICommand SelectGameCommand { get; }

    public ICommand SelectResultCommand { get; }

    public ICommand SelectTransitionsCommand { get; }

    public IReadOnlyList<HudEditorOption<OverlayTimerMode>> TimerModes { get; }

    public IReadOnlyList<HudEditorOption<OverlayPlayerListMode>> PlayerModes { get; }

    public IReadOnlyList<HudEditorOption<OverlayGapReference>> GapReferences { get; }

    public IReadOnlyList<HudEditorOption<OverlayRoleDisplayMode>> RoleModes { get; }

    public bool IsGameSelected => _selectedScene == OverlayScene.Game;

    public bool IsResultSelected => _selectedScene == OverlayScene.Result;

    public bool IsTransitionsSelected => _selectedScene == OverlayScene.Transitions;

    public string SelectedElementName => _selectedElement?.DisplayName ?? string.Empty;

    public string SelectedElementDescription => _selectedElement is null
        ? string.Empty
        : DescriptionFor(_selectedElement.Id);

    public bool IsSelectedVisible
    {
        get => SelectedSettings?.IsVisible == true;
        set
        {
            if (_refreshing || SelectedSettings is not { } settings || settings.IsVisible == value)
            {
                return;
            }
            UpdateSelected(widget => widget with { IsVisible = value });
        }
    }

    public double ScalePercent
    {
        get => SelectedSettings?.ScalePercent ?? 100;
        set
        {
            if (_refreshing || SelectedSettings is not { } settings)
            {
                return;
            }
            var normalized = Math.Clamp((int)Math.Round(value), 50, 150);
            if (settings.ScalePercent != normalized)
            {
                UpdateSelected(
                    widget => widget with { ScalePercent = normalized },
                    $"scale:{_selectedElement?.Id ?? string.Empty}");
            }
        }
    }

    public string ScaleText => ((int)Math.Round(ScalePercent)).ToString(CultureInfo.InvariantCulture) + "%";

    public double OpacityPercent
    {
        get => SelectedSettings?.OpacityPercent ?? 100;
        set
        {
            if (_refreshing || SelectedSettings is not { } settings)
            {
                return;
            }
            var normalized = Math.Clamp((int)Math.Round(value), 30, 100);
            if (settings.OpacityPercent != normalized)
            {
                UpdateSelected(
                    widget => widget with { OpacityPercent = normalized },
                    $"opacity:{_selectedElement?.Id ?? string.Empty}");
            }
        }
    }

    public string OpacityText => ((int)Math.Round(OpacityPercent)).ToString(CultureInfo.InvariantCulture) + "%";

    public bool HasLeaderboardOptions => SelectedSettings?.Leaderboard is not null;

    public bool HasTimerOptions => SelectedSettings?.Timer is not null;

    public bool HasPlayerOptions => SelectedSettings?.Players is not null;

    public bool HasResultOptions => SelectedSettings?.Result is not null;

    public bool HasRoleOptions => SelectedSettings?.Role is not null;

    public bool HasDirectionOptions => SelectedSettings?.Direction is not null;

    public bool HasNoContentOptions =>
        !HasLeaderboardOptions && !HasTimerOptions && !HasPlayerOptions &&
        !HasResultOptions && !HasRoleOptions && !HasDirectionOptions;

    public bool ShowLeaderboardRank
    {
        get => SelectedSettings?.Leaderboard?.ShowRank == true;
        set => UpdateLeaderboard(options => options with { ShowRank = value });
    }

    public bool ShowLeaderboardName
    {
        get => SelectedSettings?.Leaderboard?.ShowName == true;
        set => UpdateLeaderboard(options => options with { ShowName = value });
    }

    public bool ShowLeaderboardTotal
    {
        get => SelectedSettings?.Leaderboard?.ShowTotal == true;
        set => UpdateLeaderboard(options => options with { ShowTotal = value });
    }

    public bool ShowLeaderboardGap
    {
        get => SelectedSettings?.Leaderboard?.ShowGap == true;
        set => UpdateLeaderboard(options => options with { ShowGap = value });
    }

    public bool ShowLeaderboardTenths
    {
        get => SelectedSettings?.Leaderboard?.ShowTenths == true;
        set => UpdateLeaderboard(options => options with { ShowTenths = value });
    }

    public OverlayGapReference SelectedGapReference
    {
        get => SelectedSettings?.Leaderboard?.GapReference ?? OverlayGapReference.Leader;
        set => UpdateLeaderboard(options => options with { GapReference = value });
    }

    public OverlayTimerMode SelectedTimerMode
    {
        get => SelectedSettings?.Timer?.Mode ?? OverlayTimerMode.TotalEscape;
        set => UpdateTimer(options => options with { Mode = value });
    }

    public bool ShowTimerTenths
    {
        get => SelectedSettings?.Timer?.ShowTenths == true;
        set => UpdateTimer(options => options with { ShowTenths = value });
    }

    public OverlayPlayerListMode SelectedPlayerMode
    {
        get => SelectedSettings?.Players?.Mode ?? OverlayPlayerListMode.AvatarsAndNames;
        set => UpdatePlayers(options => options with { Mode = value });
    }

    public bool ShowBestAttempt
    {
        get => SelectedSettings?.Result?.ShowBestAttempt == true;
        set => UpdateResult(options => options with { ShowBestAttempt = value });
    }

    public OverlayRoleDisplayMode SelectedRoleMode
    {
        get => SelectedSettings?.Role?.Mode ?? OverlayRoleDisplayMode.IconAndText;
        set => UpdateRole(options => options with { Mode = value });
    }

    public bool ShowDirectionDistance
    {
        get => SelectedSettings?.Direction?.ShowDistance == true;
        set => UpdateDirection(options => options with { ShowDistance = value });
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set
        {
            if (SetProperty(ref _statusMessage, value))
            {
                OnPropertyChanged(nameof(HasStatusMessage));
            }
        }
    }

    public bool HasSaveError
    {
        get => _hasSaveError;
        private set => SetProperty(ref _hasSaveError, value);
    }

    public bool HasStatusMessage => StatusMessage.Length > 0;

    public int OverlapCount
    {
        get => _overlapCount;
        set
        {
            var normalized = Math.Max(0, value);
            if (SetProperty(ref _overlapCount, normalized))
            {
                OnPropertyChanged(nameof(HasOverlapWarning));
                OnPropertyChanged(nameof(OverlapWarningText));
                OnPropertyChanged(nameof(OverlapCompactText));
            }
        }
    }

    public bool HasOverlapWarning => OverlapCount > 0;

    public bool IsResetConfirmationVisible
    {
        get => _isResetConfirmationVisible;
        private set => SetProperty(ref _isResetConfirmationVisible, value);
    }

    public string OverlapWarningText => LocalizationService.Get("HudOverlapWarning").Replace(
        "{0}",
        OverlapCount.ToString(CultureInfo.CurrentCulture),
        StringComparison.Ordinal);

    public string OverlapCompactText => LocalizationService.Get("HudOverlapCompactFormat").Replace(
        "{0}",
        OverlapCount.ToString(CultureInfo.CurrentCulture),
        StringComparison.Ordinal);

    private OverlayWidgetSettings? SelectedSettings => _selectedElement is null
        ? null
        : _session.Draft.GetWidget(_selectedElement.Id);

    public void Start()
    {
        if (_started || _previewMode)
        {
            return;
        }

        _started = true;
        _mainViewModel.HudEditorDraftLayoutChanged += HudEditorDraftLayoutChanged;
        _mainViewModel.HudEditorSelectedWidgetChanged += HudEditorSelectedWidgetChanged;
        _mainViewModel.HudEditorWidgetDragCompleted += HudEditorWidgetDragCompleted;
        _mainViewModel.BeginHudEditorSession(_session.Draft, _selectedScene, _selectedElement?.Id);
        OverlapCount = _mainViewModel.GetHudEditorOverlapCount();
    }

    public void SelectScene(OverlayScene scene)
    {
        if (_selectedScene == scene && Elements.Count > 0)
        {
            return;
        }

        _selectedScene = scene;
        OnPropertyChanged(nameof(IsGameSelected));
        OnPropertyChanged(nameof(IsResultSelected));
        OnPropertyChanged(nameof(IsTransitionsSelected));
        var synchronizeCanvas = _started && !_syncingFromCanvas;
        if (synchronizeCanvas)
        {
            _syncingFromCanvas = true;
        }
        try
        {
            RebuildElements();
            if (synchronizeCanvas)
            {
                _mainViewModel.SetHudEditorScene(scene);
                _mainViewModel.SelectHudEditorWidget(_selectedElement?.Id);
            }
        }
        finally
        {
            if (synchronizeCanvas)
            {
                _syncingFromCanvas = false;
            }
        }
        if (synchronizeCanvas)
        {
            OverlapCount = _mainViewModel.GetHudEditorOverlapCount();
        }
    }

    public void SelectWidget(string id)
    {
        var definition = OverlayWidgetRegistry.Get(id);
        if (definition.Scene != _selectedScene)
        {
            SelectScene(definition.Scene);
        }

        var element = Elements.First(item => string.Equals(item.Id, id, StringComparison.Ordinal));
        if (ReferenceEquals(element, _selectedElement))
        {
            return;
        }

        if (_selectedElement is not null)
        {
            _selectedElement.IsSelected = false;
        }
        _selectedElement = element;
        _selectedElement.IsSelected = true;
        _selectionByScene[_selectedScene] = id;
        RefreshSelectedProperties();
        if (_started && !_syncingFromCanvas)
        {
            _mainViewModel.SelectHudEditorWidget(id);
        }
    }

    public void ToggleVisibility(string id)
    {
        var settings = _session.Draft.GetWidget(id);
        _session.UpdateWidget(id, widget => widget with { IsVisible = !settings.IsVisible });
    }

    public void EndSliderChange() => _session.EndCoalescedChange();

    public bool NudgeSelectedWidget(double horizontalDip, double verticalDip) =>
        _started && _mainViewModel.NudgeHudEditorWidget(horizontalDip, verticalDip);

    public void ResetSelectedElement()
    {
        if (_selectedElement is null)
        {
            return;
        }

        var definition = OverlayWidgetRegistry.Get(_selectedElement.Id);
        _session.UpdateWidget(_selectedElement.Id, _ => definition.DefaultSettings);
    }

    public void ResetScene()
    {
        var layout = _session.Draft;
        foreach (var definition in OverlayWidgetRegistry.ForScene(_selectedScene))
        {
            layout = layout.WithWidget(definition.DefaultSettings);
        }
        _session.ReplaceDraft(layout);
    }

    public void ShowResetConfirmation() => IsResetConfirmationVisible = true;

    public void HideResetConfirmation() => IsResetConfirmationVisible = false;

    public void ConfirmResetAll()
    {
        _session.ReplaceDraft(OverlayLayout.Default);
        IsResetConfirmationVisible = false;
    }

    public bool Apply()
    {
        HasSaveError = false;
        StatusMessage = string.Empty;
        if (!_previewMode && !OverlayLayoutStore.TrySave(_session.Draft))
        {
            HasSaveError = true;
            StatusMessage = LocalizationService.Get("HudSaveFailed");
            return false;
        }

        _session.Apply();
        _mainViewModel.RefreshHudVisibilitySummary();
        StatusMessage = LocalizationService.Get("HudApplied");
        return true;
    }

    public bool Done()
    {
        if (!Apply())
        {
            return false;
        }

        EndSession();
        return true;
    }

    public void Cancel()
    {
        if (_ended)
        {
            return;
        }

        _session.Cancel();
        EndSession();
    }

    public void Undo()
    {
        StatusMessage = string.Empty;
        _session.Undo();
    }

    public void Redo()
    {
        StatusMessage = string.Empty;
        _session.Redo();
    }

    public void ShowPersistenceError(string message)
    {
        HasSaveError = true;
        StatusMessage = string.IsNullOrWhiteSpace(message)
            ? LocalizationService.Get("HudSaveFailed")
            : message;
    }

    public void Dispose()
    {
        _session.Changed -= SessionChanged;
        _mainViewModel.HudEditorDraftLayoutChanged -= HudEditorDraftLayoutChanged;
        _mainViewModel.HudEditorSelectedWidgetChanged -= HudEditorSelectedWidgetChanged;
        _mainViewModel.HudEditorWidgetDragCompleted -= HudEditorWidgetDragCompleted;
        if (_started && !_ended)
        {
            _session.Cancel();
            EndSession();
        }
    }

    private void EndSession()
    {
        if (_ended)
        {
            return;
        }

        _ended = true;
        if (_started)
        {
            _mainViewModel.HudEditorDraftLayoutChanged -= HudEditorDraftLayoutChanged;
            _mainViewModel.HudEditorSelectedWidgetChanged -= HudEditorSelectedWidgetChanged;
            _mainViewModel.HudEditorWidgetDragCompleted -= HudEditorWidgetDragCompleted;
            _mainViewModel.EndHudEditorSession(_session.Draft);
        }
    }

    private void RebuildElements()
    {
        var remembered = _selectionByScene.GetValueOrDefault(_selectedScene);
        Elements.Clear();
        foreach (var definition in OverlayWidgetRegistry.ForScene(_selectedScene))
        {
            Elements.Add(new HudEditorElementViewModel(
                this,
                definition.Id,
                DisplayNameFor(definition.Id),
                _session.Draft.GetWidget(definition.Id).IsVisible));
        }

        var selected = Elements.FirstOrDefault(item => string.Equals(item.Id, remembered, StringComparison.Ordinal))
            ?? Elements.FirstOrDefault();
        _selectedElement = null;
        if (selected is not null)
        {
            SelectWidget(selected.Id);
        }
        else
        {
            RefreshSelectedProperties();
        }
    }

    private void SessionChanged(object? sender, EventArgs e)
    {
        foreach (var element in Elements)
        {
            element.IsVisible = _session.Draft.GetWidget(element.Id).IsVisible;
        }
        RefreshSelectedProperties();
        UndoCommand.RaiseCanExecuteChanged();
        RedoCommand.RaiseCanExecuteChanged();
        if (_started && !_ended)
        {
            _mainViewModel.SetHudEditorDraft(_session.Draft);
            OverlapCount = _mainViewModel.GetHudEditorOverlapCount();
        }
    }

    private void HudEditorDraftLayoutChanged(object? sender, OverlayDraftLayoutChangedEventArgs e)
    {
        _syncingFromCanvas = true;
        try
        {
            _session.ReplaceDraft(e.Layout, $"canvas:{e.WidgetId}");
        }
        finally
        {
            _syncingFromCanvas = false;
        }
    }

    private void HudEditorSelectedWidgetChanged(object? sender, OverlaySelectedWidgetChangedEventArgs e)
    {
        if (_syncingFromCanvas || e.WidgetId is null)
        {
            return;
        }

        _syncingFromCanvas = true;
        try
        {
            SelectScene(e.Scene);
            SelectWidget(e.WidgetId);
        }
        finally
        {
            _syncingFromCanvas = false;
        }
    }

    private void HudEditorWidgetDragCompleted(object? sender, OverlayWidgetDragCompletedEventArgs e)
    {
        _session.EndCoalescedChange();
        OverlapCount = _mainViewModel.GetHudEditorOverlapCount();
    }

    private void RefreshSelectedProperties()
    {
        _refreshing = true;
        OnPropertyChanged(nameof(SelectedElementName));
        OnPropertyChanged(nameof(SelectedElementDescription));
        OnPropertyChanged(nameof(IsSelectedVisible));
        OnPropertyChanged(nameof(ScalePercent));
        OnPropertyChanged(nameof(ScaleText));
        OnPropertyChanged(nameof(OpacityPercent));
        OnPropertyChanged(nameof(OpacityText));
        OnPropertyChanged(nameof(HasLeaderboardOptions));
        OnPropertyChanged(nameof(HasTimerOptions));
        OnPropertyChanged(nameof(HasPlayerOptions));
        OnPropertyChanged(nameof(HasResultOptions));
        OnPropertyChanged(nameof(HasRoleOptions));
        OnPropertyChanged(nameof(HasDirectionOptions));
        OnPropertyChanged(nameof(HasNoContentOptions));
        OnPropertyChanged(nameof(ShowLeaderboardRank));
        OnPropertyChanged(nameof(ShowLeaderboardName));
        OnPropertyChanged(nameof(ShowLeaderboardTotal));
        OnPropertyChanged(nameof(ShowLeaderboardGap));
        OnPropertyChanged(nameof(ShowLeaderboardTenths));
        OnPropertyChanged(nameof(SelectedGapReference));
        OnPropertyChanged(nameof(SelectedTimerMode));
        OnPropertyChanged(nameof(ShowTimerTenths));
        OnPropertyChanged(nameof(SelectedPlayerMode));
        OnPropertyChanged(nameof(ShowBestAttempt));
        OnPropertyChanged(nameof(SelectedRoleMode));
        OnPropertyChanged(nameof(ShowDirectionDistance));
        _refreshing = false;
    }

    private void UpdateSelected(
        Func<OverlayWidgetSettings, OverlayWidgetSettings> update,
        string? coalesceKey = null)
    {
        if (_refreshing || _selectedElement is null)
        {
            return;
        }
        _session.UpdateWidget(_selectedElement.Id, update, coalesceKey);
    }

    private void UpdateLeaderboard(Func<OverlayLeaderboardOptions, OverlayLeaderboardOptions> update)
    {
        if (_refreshing || SelectedSettings?.Leaderboard is not { } options)
        {
            return;
        }
        UpdateSelected(widget => widget with { Leaderboard = update(options) });
    }

    private void UpdateTimer(Func<OverlayTimerOptions, OverlayTimerOptions> update)
    {
        if (_refreshing || SelectedSettings?.Timer is not { } options)
        {
            return;
        }
        UpdateSelected(widget => widget with { Timer = update(options) });
    }

    private void UpdatePlayers(Func<OverlayPlayersOptions, OverlayPlayersOptions> update)
    {
        if (_refreshing || SelectedSettings?.Players is not { } options)
        {
            return;
        }
        UpdateSelected(widget => widget with { Players = update(options) });
    }

    private void UpdateResult(Func<OverlayResultOptions, OverlayResultOptions> update)
    {
        if (_refreshing || SelectedSettings?.Result is not { } options)
        {
            return;
        }
        UpdateSelected(widget => widget with { Result = update(options) });
    }

    private void UpdateRole(Func<OverlayRoleOptions, OverlayRoleOptions> update)
    {
        if (_refreshing || SelectedSettings?.Role is not { } options)
        {
            return;
        }
        UpdateSelected(widget => widget with { Role = update(options) });
    }

    private void UpdateDirection(Func<OverlayDirectionOptions, OverlayDirectionOptions> update)
    {
        if (_refreshing || SelectedSettings?.Direction is not { } options)
        {
            return;
        }
        UpdateSelected(widget => widget with { Direction = update(options) });
    }

    private static string DisplayNameFor(string id) => id switch
    {
        OverlayWidgetIds.Leaderboard => LocalizationService.Get("OverlayWidgetLeaderboard"),
        OverlayWidgetIds.PersonalTimer => LocalizationService.Get("OverlayWidgetPersonalTimer"),
        OverlayWidgetIds.LocalRole => LocalizationService.Get("OverlayWidgetLocalRole"),
        OverlayWidgetIds.Players => LocalizationService.Get("OverlayWidgetPlayers"),
        OverlayWidgetIds.DirectionIndicator => LocalizationService.Get("HudElementDirectionIndicator"),
        OverlayWidgetIds.FinalResult => LocalizationService.Get("OverlayWidgetFinalResult"),
        OverlayWidgetIds.StartCountdown => LocalizationService.Get("HudElementStartCountdown"),
        _ => id,
    };

    private static string DescriptionFor(string id) => id switch
    {
        OverlayWidgetIds.Leaderboard => LocalizationService.Get("HudLeaderboardDescription"),
        OverlayWidgetIds.PersonalTimer => LocalizationService.Get("HudPersonalTimerDescription"),
        OverlayWidgetIds.LocalRole => LocalizationService.Get("HudLocalRoleDescription"),
        OverlayWidgetIds.Players => LocalizationService.Get("HudPlayersDescription"),
        OverlayWidgetIds.DirectionIndicator => LocalizationService.Get("HudDirectionDescription"),
        OverlayWidgetIds.FinalResult => LocalizationService.Get("HudFinalResultDescription"),
        OverlayWidgetIds.StartCountdown => LocalizationService.Get("HudStartCountdownDescription"),
        _ => string.Empty,
    };
}

internal sealed class HudEditorElementViewModel : ObservableObject
{
    private bool _isVisible;
    private bool _isSelected;

    public HudEditorElementViewModel(
        HudEditorViewModel owner,
        string id,
        string displayName,
        bool isVisible)
    {
        Id = id;
        DisplayName = displayName;
        _isVisible = isVisible;
        SelectCommand = new RelayCommand(() => owner.SelectWidget(Id));
        ToggleVisibilityCommand = new RelayCommand(() => owner.ToggleVisibility(Id));
    }

    public string Id { get; }

    public string DisplayName { get; }

    public ICommand SelectCommand { get; }

    public ICommand ToggleVisibilityCommand { get; }

    public string VisibilityAutomationName => LocalizationService.Get(
            IsVisible ? "HudHideElementAutomationFormat" : "HudShowElementAutomationFormat")
        .Replace("{0}", DisplayName, StringComparison.Ordinal);

    public bool IsVisible
    {
        get => _isVisible;
        internal set
        {
            if (SetProperty(ref _isVisible, value))
            {
                OnPropertyChanged(nameof(VisibilityAutomationName));
            }
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        internal set => SetProperty(ref _isSelected, value);
    }
}

internal sealed record HudEditorOption<T>(T Value, string Label)
{
    public override string ToString() => Label;
}
