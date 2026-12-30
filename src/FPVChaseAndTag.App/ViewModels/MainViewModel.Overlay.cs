using System.Windows.Input;
using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.Core.Gameplay;

namespace FPVChaseAndTag.App.ViewModels;

public sealed partial class MainViewModel
{
    private readonly OverlayService _overlay = new();
    private readonly IRoleAudio? _roleAudio;
    internal bool HasAudioOutput => _roleAudio is not null;
    private bool _isOverlayVisible;
    private bool _isOverlayEditMode;
    private bool _hudEditorSessionActive;
    private bool _hudEditorOverlayWasVisible;
    private bool _hudEditorHideRequested;
    private bool _hudEditorShowRequested;
    private bool _showOverlayOnMatchStart = true;
    private ulong _lastRoleSoundVersion;
    private ulong _lastCaptureSoundVersion;
    private PlayerRole? _lastLocalRole;

    public ICommand ToggleOverlayCommand { get; }
    public ICommand ToggleOverlayEditCommand { get; }

    internal event EventHandler<OverlayDraftLayoutChangedEventArgs>? HudEditorDraftLayoutChanged;

    internal event EventHandler<OverlaySelectedWidgetChangedEventArgs>? HudEditorSelectedWidgetChanged;

    internal event EventHandler<OverlayWidgetDragCompletedEventArgs>? HudEditorWidgetDragCompleted;

    public bool IsOverlayVisible
    {
        get => _isOverlayVisible;
        private set
        {
            if (SetProperty(ref _isOverlayVisible, value))
            {
                OnPropertyChanged(nameof(OverlayButtonText));
                OnPropertyChanged(nameof(HudVisibilityButtonText));
                ((RelayCommand)ToggleOverlayEditCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsOverlayEditMode
    {
        get => _isOverlayEditMode;
        private set
        {
            if (SetProperty(ref _isOverlayEditMode, value))
            {
                OnPropertyChanged(nameof(OverlayEditButtonText));
            }
        }
    }

    public string OverlayButtonText => LocalizationService.Get(IsOverlayVisible ? "HideOverlay" : "ShowOverlay");
    public string OverlayEditButtonText => LocalizationService.Get(IsOverlayEditMode ? "LockOverlay" : "EditOverlay");
    public string HudVisibilityButtonText => LocalizationService.Get(IsOverlayVisible ? "HideHud" : "ShowHud");

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Performance",
        "CA1822:Mark members as static",
        Justification = "WPF binds this summary as an instance property and refreshes it through INotifyPropertyChanged.")]
    public string HudVisibilitySummary
    {
        get
        {
            var layout = _persistSettings ? OverlayLayoutStore.Load() : OverlayLayout.Default;
            var visible = OverlayWidgetRegistry.All.Count(definition => layout.GetWidget(definition.Id).IsVisible);
            return LocalizationService.Get("HudElementsVisibleFormat")
                .Replace("{0}", visible.ToString(System.Globalization.CultureInfo.CurrentCulture), StringComparison.Ordinal)
                .Replace("{1}", OverlayWidgetRegistry.All.Count.ToString(System.Globalization.CultureInfo.CurrentCulture), StringComparison.Ordinal);
        }
    }

    private void OverlayRematchReadyRequested(object? sender, RematchReadyRequestedEventArgs e)
    {
        if (_sessionControl is null)
        {
            return;
        }
        if (!HasActiveReadyGroup)
        {
            ClearLocalReadyIntent();
            return;
        }
        if (_matchState?.Phase == MatchPhase.Finished)
        {
            _pendingRematchReady = e.IsReady;
            return;
        }
        if (CanToggleReadyForPhase(_matchState?.Phase))
        {
            ApplyLocalReadyIntent(e.IsReady);
        }
    }

    private void OverlayBackToLobbyRequested(object? sender, EventArgs e)
    {
        if (_hudEditorSessionActive)
        {
            _hudEditorHideRequested = true;
            return;
        }

        _overlay.Hide();
        IsOverlayVisible = false;
    }

    private void ToggleOverlay()
    {
        if (_overlay.IsVisible)
        {
            _overlay.Hide();
            IsOverlayVisible = false;
            if (!_hudEditorSessionActive)
            {
                IsOverlayEditMode = false;
                _overlay.SetEditMode(false);
            }
            return;
        }
        UpdateOverlay();
        _overlay.Show();
        IsOverlayVisible = true;
    }

    private void ToggleOverlayEdit()
    {
        IsOverlayEditMode = !IsOverlayEditMode;
        _overlay.SetEditMode(IsOverlayEditMode);
    }

    private void OverlayEditModeCompleted(object? sender, EventArgs e) => IsOverlayEditMode = false;

    internal void RefreshOverlayPlacement() => _overlay.Reposition();

    internal void RefreshOverlayLayout() => _overlay.ReloadLayout();

    internal void RefreshHudVisibilitySummary() => OnPropertyChanged(nameof(HudVisibilitySummary));

    internal void BeginHudEditorSession(
        OverlayLayout draft,
        OverlayScene scene,
        string? selectedWidgetId)
    {
        if (_hudEditorSessionActive)
        {
            return;
        }

        _hudEditorSessionActive = true;
        _hudEditorHideRequested = false;
        _hudEditorShowRequested = false;
        ((RelayCommand)ToggleOverlayCommand).RaiseCanExecuteChanged();
        _hudEditorOverlayWasVisible = _overlay.IsVisible;
        _overlay.DraftLayoutChanged += OverlayDraftLayoutChanged;
        _overlay.SelectedWidgetChanged += OverlaySelectedWidgetChanged;
        _overlay.WidgetDragCompleted += OverlayWidgetDragCompleted;
        if (!_overlay.IsVisible)
        {
            UpdateOverlay();
            _overlay.Show();
            IsOverlayVisible = true;
        }
        IsOverlayEditMode = true;
        _overlay.BeginEditSession(draft, scene, selectedWidgetId);
    }

    internal void SetHudEditorDraft(OverlayLayout draft) => _overlay.SetDraftLayout(draft);

    internal void SetHudEditorScene(OverlayScene scene) => _overlay.SetEditorScene(scene);

    internal void SelectHudEditorWidget(string? widgetId) => _overlay.SelectWidget(widgetId);

    internal bool NudgeHudEditorWidget(double horizontalDip, double verticalDip) =>
        _overlay.NudgeSelectedWidget(horizontalDip, verticalDip);

    internal int GetHudEditorOverlapCount() =>
        _overlay.GetWidgetCanvasBounds().Count(item => item.Overlaps);

    internal void EndHudEditorSession(OverlayLayout restoredLayout)
    {
        if (!_hudEditorSessionActive)
        {
            return;
        }

        _overlay.DraftLayoutChanged -= OverlayDraftLayoutChanged;
        _overlay.SelectedWidgetChanged -= OverlaySelectedWidgetChanged;
        _overlay.WidgetDragCompleted -= OverlayWidgetDragCompleted;
        _overlay.EndEditSession(restoredLayout);
        _hudEditorSessionActive = false;
        ((RelayCommand)ToggleOverlayCommand).RaiseCanExecuteChanged();
        IsOverlayEditMode = false;
        if ((_hudEditorOverlayWasVisible || _hudEditorShowRequested) && !_hudEditorHideRequested)
        {
            if (!_overlay.IsVisible)
            {
                _overlay.Show();
            }
            IsOverlayVisible = true;
        }
        else
        {
            _overlay.Hide();
            IsOverlayVisible = false;
        }
        _hudEditorHideRequested = false;
        _hudEditorShowRequested = false;
        RefreshHudVisibilitySummary();
    }

    private void OverlayDraftLayoutChanged(object? sender, OverlayDraftLayoutChangedEventArgs e) =>
        HudEditorDraftLayoutChanged?.Invoke(this, e);

    private void OverlaySelectedWidgetChanged(object? sender, OverlaySelectedWidgetChangedEventArgs e) =>
        HudEditorSelectedWidgetChanged?.Invoke(this, e);

    private void OverlayWidgetDragCompleted(object? sender, OverlayWidgetDragCompletedEventArgs e) =>
        HudEditorWidgetDragCompleted?.Invoke(this, e);

    private LocalSettings LoadAudioSettings() => _persistSettings ? LocalSettings.Load() : new LocalSettings();

    internal void PreviewRoleSound(PlayerRole role, LocalSettings settings) => _roleAudio?.Play(role, settings);

    internal void PreviewResultSound(MatchResultSoundCue cue, LocalSettings settings) =>
        _roleAudio?.PlayResult(cue, settings);

    private void UpdateOverlay()
    {
        if (_matchState is not null)
        {
            _overlay.ViewModel.Apply(
                _matchState,
                IsHost,
                Participants,
                RematchAutoReturnSeconds);
        }
    }
}
