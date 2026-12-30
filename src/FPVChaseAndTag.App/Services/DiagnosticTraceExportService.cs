using System.IO;
using System.IO.Compression;
using System.Text.Json;
using FPVChaseAndTag.Integration;
using Microsoft.Win32;

namespace FPVChaseAndTag.App.Services;

internal enum DiagnosticTraceExportResult
{
    Cancelled = 0,
    Exported,
    Failed,
    ConfirmationRequired,
}

internal sealed record DiagnosticTraceExportPreview(
    int SessionCount,
    long RetainedEntries,
    ulong DroppedEntries,
    long MaximumPossibleBytes,
    bool ContainsExactTrajectory,
    bool DirectIdentifiersRedacted);

internal sealed record DiagnosticTraceExportProgress(int Percentage, string Phase);

internal static class DiagnosticTraceExportService
{
    private const int MaximumBundleEnvelopeBytes = 64 * 1024;
    internal const long MaximumProductTraceBytes = 192L * 1024 * 1024;
    internal const int MaximumBundledSessions = 4;

    public static DiagnosticTraceExportPreview CreatePreview(PrivateMatchDiagnosticTrace trace)
    {
        ArgumentNullException.ThrowIfNull(trace);
        return new(
            SessionCount: 1,
            trace.ExportEntryCount,
            trace.ExportDroppedEntries,
            trace.MaximumExportBytes,
            ContainsExactTrajectory: true,
            DirectIdentifiersRedacted: true);
    }

    public static DiagnosticTraceExportPreview CreatePreview(
        IReadOnlyList<PrivateMatchDiagnosticTrace> traces)
    {
        ValidateTraces(traces);
        long retained = 0;
        ulong dropped = 0;
        long maximumBytes = 0;
        foreach (var trace in traces)
        {
            retained = retained > long.MaxValue - trace.ExportEntryCount
                ? long.MaxValue
                : retained + trace.ExportEntryCount;
            dropped = dropped > ulong.MaxValue - trace.ExportDroppedEntries
                ? ulong.MaxValue
                : dropped + trace.ExportDroppedEntries;
            maximumBytes = maximumBytes > long.MaxValue - trace.MaximumExportBytes
                ? long.MaxValue
                : maximumBytes + trace.MaximumExportBytes;
        }
        if (traces.Count > 1)
        {
            maximumBytes = maximumBytes > long.MaxValue - MaximumBundleEnvelopeBytes
                ? long.MaxValue
                : maximumBytes + MaximumBundleEnvelopeBytes;
        }

        return new(
            traces.Count,
            retained,
            dropped,
            maximumBytes,
            ContainsExactTrajectory: true,
            DirectIdentifiersRedacted: true);
    }

    public static async Task<DiagnosticTraceExportResult> ShowSaveDialogAsync(
        PrivateMatchDiagnosticTrace trace,
        bool isHost,
        bool sensitivityConfirmed,
        IProgress<DiagnosticTraceExportProgress>? progress = null,
        CancellationToken cancellationToken = default)
        => await ShowSaveDialogAsync(
            [trace],
            isHost ? "host" : "client",
            sensitivityConfirmed,
            progress,
            cancellationToken).ConfigureAwait(true);

    public static async Task<DiagnosticTraceExportResult> ShowSaveDialogAsync(
        IReadOnlyList<PrivateMatchDiagnosticTrace> traces,
        string fileLabel,
        bool sensitivityConfirmed,
        IProgress<DiagnosticTraceExportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ValidateTraces(traces);
        if (fileLabel is not ("host" or "client" or "bundle"))
        {
            throw new ArgumentException("The diagnostic export label is invalid.", nameof(fileLabel));
        }
        if (!sensitivityConfirmed)
        {
            return DiagnosticTraceExportResult.ConfirmationRequired;
        }

        var dialog = new SaveFileDialog
        {
            AddExtension = true,
            CheckPathExists = true,
            DefaultExt = ".json.gz",
            FileName = $"FPVChaseAndTag-Diagnostics-{fileLabel}-{DateTimeOffset.Now:yyyyMMdd-HHmmss}.json.gz",
            Filter = "Compressed JSON (*.json.gz)|*.json.gz|JSON (*.json)|*.json",
            OverwritePrompt = true,
            Title = LocalizationService.Get("ExportDiagnostics"),
            ValidateNames = true,
        };

        if (dialog.ShowDialog() != true)
        {
            return DiagnosticTraceExportResult.Cancelled;
        }

        try
        {
            await WriteToPathAsync(traces, dialog.FileName, progress, cancellationToken).ConfigureAwait(true);
            return DiagnosticTraceExportResult.Exported;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return DiagnosticTraceExportResult.Cancelled;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                          ArgumentException or InvalidOperationException)
        {
            return DiagnosticTraceExportResult.Failed;
        }
    }

    internal static void WriteToPath(PrivateMatchDiagnosticTrace trace, string path) =>
        WriteToPathAsync(trace, path).GetAwaiter().GetResult();

    internal static Task WriteToPathAsync(
        PrivateMatchDiagnosticTrace trace,
        string path,
        IProgress<DiagnosticTraceExportProgress>? progress = null,
        CancellationToken cancellationToken = default)
        => WriteToPathAsync([trace], path, progress, cancellationToken);

    internal static Task WriteToPathAsync(
        IReadOnlyList<PrivateMatchDiagnosticTrace> traces,
        string path,
        IProgress<DiagnosticTraceExportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ValidateTraces(traces);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return WriteToPathWithLeasesAsync(traces, path, progress, cancellationToken);
    }

    private static async Task WriteToPathWithLeasesAsync(
        IReadOnlyList<PrivateMatchDiagnosticTrace> traces,
        string path,
        IProgress<DiagnosticTraceExportProgress>? progress,
        CancellationToken cancellationToken)
    {
        var leases = new List<IDisposable>(traces.Count);
        try
        {
            foreach (var trace in traces)
            {
                leases.Add(trace.AcquireExportLease());
            }

            await Task.Run(
                () => WriteToPathCore(traces, path, progress, cancellationToken),
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            for (var index = leases.Count - 1; index >= 0; index--)
            {
                leases[index].Dispose();
            }
        }
    }

    private static void WriteToPathCore(
        IReadOnlyList<PrivateMatchDiagnosticTrace> traces,
        string path,
        IProgress<DiagnosticTraceExportProgress>? progress,
        CancellationToken cancellationToken)
    {
        var fullPath = Path.GetFullPath(path);
        var compressed = fullPath.EndsWith(".json.gz", StringComparison.OrdinalIgnoreCase);
        if (!compressed && !fullPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Diagnostic exports must use a .json or .json.gz file.", nameof(path));
        }

        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new InvalidOperationException("Diagnostic export path has no parent directory.");
        var temporaryPath = Path.Combine(
            directory,
            $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        cancellationToken.ThrowIfCancellationRequested();
        progress?.Report(new(5, "preparing"));
        try
        {
            using (var stream = new FileStream(
                       temporaryPath,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None,
                       bufferSize: 64 * 1024,
                       FileOptions.WriteThrough))
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(new(15, compressed ? "compressing" : "serializing"));
                if (!compressed)
                {
                    WriteDocument(traces, stream, cancellationToken);
                }
                else
                {
                    using var gzip = new GZipStream(stream, CompressionLevel.Optimal, leaveOpen: true);
                    WriteDocument(traces, gzip, cancellationToken);
                }
                cancellationToken.ThrowIfCancellationRequested();
                stream.Flush(flushToDisk: true);
            }

            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new(90, "publishing"));
            File.Move(temporaryPath, fullPath, overwrite: true);
            progress?.Report(new(100, "complete"));
        }
        finally
        {
            try
            {
                File.Delete(temporaryPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Preserve the original export result.
            }
        }
    }

    private static void WriteDocument(
        IReadOnlyList<PrivateMatchDiagnosticTrace> traces,
        Stream destination,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (traces.Count == 1)
        {
            traces[0].WriteJson(destination, cancellationToken);
            return;
        }

        using var writer = new Utf8JsonWriter(destination);
        writer.WriteStartObject();
        writer.WriteNumber("schemaVersion", 1);
        writer.WriteString("documentType", "fpv-chase-and-tag-diagnostic-bundle");
        writer.WriteString("exportedAtUtc", DateTimeOffset.UtcNow);
        writer.WriteBoolean("publicShareSafe", false);
        writer.WriteBoolean("directIdentifiersRedacted", true);
        writer.WriteBoolean("containsExactTrajectory", true);
        writer.WriteNumber("sessionCount", traces.Count);
        writer.WriteStartArray("sessions");
        foreach (var trace in traces)
        {
            cancellationToken.ThrowIfCancellationRequested();
            trace.WriteJson(writer, cancellationToken);
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.Flush();
    }

    private static void ValidateTraces(IReadOnlyList<PrivateMatchDiagnosticTrace> traces)
    {
        ArgumentNullException.ThrowIfNull(traces);
        if (traces.Count is < 1 or > MaximumBundledSessions || traces.Any(trace => trace is null))
        {
            throw new ArgumentException("The diagnostic bundle has an invalid session count.", nameof(traces));
        }
    }
}
