using System.IO;
using System.Windows;
using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.Integration;

namespace FPVChaseAndTag.App.ViewModels;

public sealed partial class MainViewModel
{
    private const int MaximumCompletedDiagnosticSessions =
        DiagnosticTraceExportService.MaximumBundledSessions;
    private static readonly string? s_diagnosticJournalRoot =
        DiagnosticTemporaryStorage.TryCreateProcessRoot();

    private PrivateMatchDiagnosticTrace? _activeDiagnosticTrace;
    private readonly List<CompletedDiagnosticTrace> _completedDiagnosticTraces = [];
    private readonly AsyncRelayCommand _exportDiagnosticsCommand;
    private bool _activeDiagnosticWasHost;
    private bool _diagnosticCaptureEnabled;
    private string? _diagnosticExportStatusKey;
    private bool _isDiagnosticExporting;
    private int _diagnosticExportProgress;
    private string _diagnosticExportProgressText = string.Empty;

    private sealed record CompletedDiagnosticTrace(
        PrivateMatchDiagnosticTrace Trace,
        bool WasHost);

    public bool DiagnosticCaptureEnabled
    {
        get => _diagnosticCaptureEnabled;
        set
        {
            if (!SetProperty(ref _diagnosticCaptureEnabled, value))
            {
                return;
            }

            _diagnosticExportStatusKey = null;
            OnPropertyChanged(nameof(DiagnosticStatusText));
            SaveSettings();
        }
    }

    public bool CanExportDiagnostics =>
        !IsDiagnosticExporting &&
        (_activeDiagnosticTrace is { ExportEntryCount: > 0 } ||
         _completedDiagnosticTraces.Any(item => item.Trace.ExportEntryCount > 0));

    public bool IsDiagnosticExporting
    {
        get => _isDiagnosticExporting;
        private set
        {
            if (!SetProperty(ref _isDiagnosticExporting, value))
            {
                return;
            }
            OnPropertyChanged(nameof(CanExportDiagnostics));
            _exportDiagnosticsCommand.NotifyCanExecuteChanged();
            ((RelayCommand)CancelDiagnosticExportCommand).RaiseCanExecuteChanged();
        }
    }

    public int DiagnosticExportProgress
    {
        get => _diagnosticExportProgress;
        private set => SetProperty(ref _diagnosticExportProgress, Math.Clamp(value, 0, 100));
    }

    public string DiagnosticExportProgressText
    {
        get => _diagnosticExportProgressText;
        private set => SetProperty(ref _diagnosticExportProgressText, value);
    }

    public string DiagnosticStatusText
    {
        get
        {
            string detail;
            var completedEntries = SumRetainedEntries(_completedDiagnosticTraces.Select(item => item.Trace));
            var completedDrops = SumDroppedEntries(_completedDiagnosticTraces.Select(item => item.Trace));
            if (_activeDiagnosticTrace is { } active && completedEntries > 0)
            {
                detail = FormatDiagnosticStatus(
                    "DiagnosticActiveAndCompletedFormat",
                    active.ExportEntryCount,
                    active.ExportDroppedEntries,
                    completedEntries,
                    completedDrops);
            }
            else if (_activeDiagnosticTrace is { } activeOnly)
            {
                detail = FormatDiagnosticStatus(
                    "DiagnosticRecordingFormat",
                    activeOnly.ExportEntryCount,
                    activeOnly.ExportDroppedEntries);
            }
            else if (completedEntries > 0)
            {
                detail = FormatDiagnosticStatus(
                    "DiagnosticEntriesFormat",
                    completedEntries,
                    completedDrops);
            }
            else
            {
                detail = LocalizationService.Get(DiagnosticCaptureEnabled
                    ? "DiagnosticCaptureNextConnection"
                    : "DiagnosticCaptureOff");
            }

            return _diagnosticExportStatusKey is null
                ? detail
                : $"{LocalizationService.Get(_diagnosticExportStatusKey)} · {detail}";
        }
    }

    private PrivateMatchDiagnosticTrace? GetDiagnosticTraceForSession()
    {
        _diagnosticExportStatusKey = null;
        if (!DiagnosticCaptureEnabled)
        {
            RefreshDiagnosticStatus();
            return null;
        }

        CompleteActiveDiagnosticTrace();
        TrimCompletedDiagnosticTraces(DiagnosticTraceExportService.MaximumBundledSessions - 1);
        _activeDiagnosticTrace = CreateDiagnosticTrace();
        _activeDiagnosticWasHost = IsHost;
        RefreshDiagnosticStatus();
        return _activeDiagnosticTrace;
    }

    internal static PrivateMatchDiagnosticTrace CreateDiagnosticTrace(string? journalDirectory = null) =>
        new(new PrivateMatchDiagnosticTraceOptions
        {
            Capacity = 8_192,
            MaximumSerializedBytes = 64 * 1024 * 1024,
            ApplicationVersion = ApplicationUpdateService.CurrentApplicationVersion,
            JournalDirectory = journalDirectory ?? s_diagnosticJournalRoot,
            MaximumJournalBytes = DiagnosticTraceExportService.MaximumProductTraceBytes,
            JournalSegmentBytes = 8 * 1024 * 1024,
        });

    private async Task ExportDiagnosticsAsync(CancellationToken cancellationToken)
    {
        var traceItems = _completedDiagnosticTraces
            .Where(item => item.Trace.ExportEntryCount > 0)
            .ToList();
        if (_activeDiagnosticTrace is { ExportEntryCount: > 0 } active)
        {
            traceItems.Add(new(active, _activeDiagnosticWasHost));
        }
        if (traceItems.Count == 0)
        {
            return;
        }

        var traces = traceItems.Select(item => item.Trace).ToArray();
        var fileLabel = traceItems.All(item => item.WasHost)
            ? "host"
            : traceItems.All(item => !item.WasHost)
                ? "client"
                : "bundle";
        var preview = DiagnosticTraceExportService.CreatePreview(traces);
        var confirmation = FormatDiagnosticStatus(
            "DiagnosticExportConfirmationFormat",
            preview.RetainedEntries,
            preview.DroppedEntries,
            preview.MaximumPossibleBytes / (1024 * 1024));
        if (MessageBox.Show(
                confirmation,
                LocalizationService.Get("DiagnosticExportConfirmationTitle"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            return;
        }

        IsDiagnosticExporting = true;
        DiagnosticExportProgress = 0;
        DiagnosticExportProgressText = LocalizationService.Get("DiagnosticExportPreparing");
        var progress = new Progress<DiagnosticTraceExportProgress>(update =>
        {
            DiagnosticExportProgress = update.Percentage;
            var phaseKey = update.Phase switch
            {
                "serializing" => "DiagnosticExportSerializing",
                "compressing" => "DiagnosticExportCompressing",
                "publishing" => "DiagnosticExportPublishing",
                "complete" => "DiagnosticExported",
                _ => "DiagnosticExportPreparing",
            };
            DiagnosticExportProgressText = $"{LocalizationService.Get(phaseKey)} · {update.Percentage}%";
        });
        DiagnosticTraceExportResult result;
        try
        {
            result = await DiagnosticTraceExportService.ShowSaveDialogAsync(
                traces,
                fileLabel,
                sensitivityConfirmed: true,
                progress,
                cancellationToken);
        }
        finally
        {
            IsDiagnosticExporting = false;
        }
        _diagnosticExportStatusKey = result switch
        {
            DiagnosticTraceExportResult.Exported => "DiagnosticExported",
            DiagnosticTraceExportResult.Failed => "DiagnosticExportFailed",
            DiagnosticTraceExportResult.Cancelled => "DiagnosticExportCancelled",
            _ => null,
        };
        if (result != DiagnosticTraceExportResult.Exported)
        {
            DiagnosticExportProgress = 0;
        }
        DiagnosticExportProgressText = _diagnosticExportStatusKey is null
            ? string.Empty
            : LocalizationService.Get(_diagnosticExportStatusKey);
        RefreshDiagnosticStatus();
    }

    private void CompleteActiveDiagnosticTrace()
    {
        if (_activeDiagnosticTrace is not { } active)
        {
            RefreshDiagnosticStatus();
            return;
        }

        _activeDiagnosticTrace = null;
        active.Complete();
        if (active.ExportEntryCount > 0)
        {
            _completedDiagnosticTraces.Add(new(active, _activeDiagnosticWasHost));
            TrimCompletedDiagnosticTraces(MaximumCompletedDiagnosticSessions);
        }
        else
        {
            active.DeleteTemporaryJournal();
            active.Dispose();
        }
        RefreshDiagnosticStatus();
    }

    private void TrimCompletedDiagnosticTraces(int maximumCount)
    {
        while (_completedDiagnosticTraces.Count > maximumCount)
        {
            var discarded = _completedDiagnosticTraces[0];
            _completedDiagnosticTraces.RemoveAt(0);
            discarded.Trace.DeleteTemporaryJournal();
            discarded.Trace.Dispose();
        }
    }

    private void DisposeDiagnosticTraces()
    {
        CompleteActiveDiagnosticTrace();
        foreach (var completed in _completedDiagnosticTraces)
        {
            completed.Trace.DeleteTemporaryJournal();
            completed.Trace.Dispose();
        }
        _completedDiagnosticTraces.Clear();
        if (s_diagnosticJournalRoot is { } journalRoot)
        {
            DiagnosticTemporaryStorage.TryDeleteEmptyProcessRoot(journalRoot);
        }
    }

    private static long SumRetainedEntries(IEnumerable<PrivateMatchDiagnosticTrace> traces)
    {
        long total = 0;
        foreach (var trace in traces)
        {
            total = total > long.MaxValue - trace.ExportEntryCount
                ? long.MaxValue
                : total + trace.ExportEntryCount;
        }
        return total;
    }

    private static ulong SumDroppedEntries(IEnumerable<PrivateMatchDiagnosticTrace> traces)
    {
        ulong total = 0;
        foreach (var trace in traces)
        {
            total = total > ulong.MaxValue - trace.ExportDroppedEntries
                ? ulong.MaxValue
                : total + trace.ExportDroppedEntries;
        }
        return total;
    }

    private static string FormatDiagnosticStatus(string resourceKey, params object[] values)
    {
        var text = LocalizationService.Get(resourceKey);
        for (var index = 0; index < values.Length; index++)
        {
            text = text.Replace(
                $"{{{index}}}",
                Convert.ToString(values[index], System.Globalization.CultureInfo.CurrentCulture),
                StringComparison.Ordinal);
        }
        return text;
    }

    private void RefreshDiagnosticStatus()
    {
        OnPropertyChanged(nameof(DiagnosticStatusText));
        OnPropertyChanged(nameof(CanExportDiagnostics));
        _exportDiagnosticsCommand.NotifyCanExecuteChanged();
    }
}
