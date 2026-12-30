namespace FPVChaseAndTag.App.Services;

internal sealed class OverlayEditorSession
{
    internal const int HistoryCapacity = 100;

    private readonly List<OverlayLayout> _undo = [];
    private readonly List<OverlayLayout> _redo = [];
    private string? _activeCoalesceKey;

    public OverlayEditorSession(OverlayLayout initial)
    {
        ArgumentNullException.ThrowIfNull(initial);
        Baseline = Clone(initial);
        Draft = Clone(initial);
    }

    public OverlayLayout Baseline { get; private set; }

    public OverlayLayout Draft { get; private set; }

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public bool IsDirty => !LayoutsEqual(Baseline, Draft);

    public event EventHandler? Changed;

    public void UpdateWidget(
        string id,
        Func<OverlayWidgetSettings, OverlayWidgetSettings> update,
        string? coalesceKey = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(update);

        var updated = update(Draft.GetWidget(id))
            ?? throw new InvalidOperationException("An overlay widget update cannot return null.");
        ReplaceDraft(Draft.WithWidget(updated with { Id = id }), coalesceKey);
    }

    public void ReplaceDraft(OverlayLayout layout, string? coalesceKey = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var replacement = Clone(layout);
        if (LayoutsEqual(Draft, replacement))
        {
            if (coalesceKey is null ||
                !string.Equals(_activeCoalesceKey, coalesceKey, StringComparison.Ordinal))
            {
                _activeCoalesceKey = null;
            }
            return;
        }

        var isContinuation = coalesceKey is not null &&
            string.Equals(_activeCoalesceKey, coalesceKey, StringComparison.Ordinal);
        if (!isContinuation)
        {
            PushBounded(_undo, Draft);
        }

        _redo.Clear();
        Draft = replacement;
        _activeCoalesceKey = coalesceKey;
        OnChanged();
    }

    public void EndCoalescedChange() => _activeCoalesceKey = null;

    public bool Undo()
    {
        if (_undo.Count == 0)
        {
            return false;
        }

        PushBounded(_redo, Draft);
        Draft = PopLast(_undo);
        _activeCoalesceKey = null;
        OnChanged();
        return true;
    }

    public bool Redo()
    {
        if (_redo.Count == 0)
        {
            return false;
        }

        PushBounded(_undo, Draft);
        Draft = PopLast(_redo);
        _activeCoalesceKey = null;
        OnChanged();
        return true;
    }

    public void Apply()
    {
        var stateChanged = IsDirty || CanUndo || CanRedo || _activeCoalesceKey is not null;
        Baseline = Clone(Draft);
        Draft = Clone(Baseline);
        ClearHistory();
        if (stateChanged)
        {
            OnChanged();
        }
    }

    public void Cancel()
    {
        var stateChanged = IsDirty || CanUndo || CanRedo || _activeCoalesceKey is not null;
        Draft = Clone(Baseline);
        ClearHistory();
        if (stateChanged)
        {
            OnChanged();
        }
    }

    private void ClearHistory()
    {
        _undo.Clear();
        _redo.Clear();
        _activeCoalesceKey = null;
    }

    private static OverlayLayout Clone(OverlayLayout layout) => OverlayLayoutStore.Normalize(layout);

    private static bool LayoutsEqual(OverlayLayout left, OverlayLayout right)
    {
        if (left.Widgets.Count != right.Widgets.Count)
        {
            return false;
        }

        foreach (var definition in OverlayWidgetRegistry.All)
        {
            if (!left.Widgets.TryGetValue(definition.Id, out var leftWidget) ||
                !right.Widgets.TryGetValue(definition.Id, out var rightWidget) ||
                leftWidget != rightWidget)
            {
                return false;
            }
        }

        return true;
    }

    private static void PushBounded(List<OverlayLayout> history, OverlayLayout layout)
    {
        if (history.Count == HistoryCapacity)
        {
            history.RemoveAt(0);
        }
        history.Add(Clone(layout));
    }

    private static OverlayLayout PopLast(List<OverlayLayout> history)
    {
        var index = history.Count - 1;
        var layout = history[index];
        history.RemoveAt(index);
        return Clone(layout);
    }

    private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
