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
    static void InvalidSettingsFallsBack()
    {
        using var scope = new TemporaryDirectory();
        var path = Path.Combine(scope.Path, "settings.json");
        File.WriteAllText(path, "{not-json");
        Equal(new LocalSettings(ShareSteamProfileWithPeers: false), LocalSettings.LoadFromPath(path));
    }

    static void DetailedDiagnosticsAreExplicitAndRedacted()
    {
        using var scope = new TemporaryDirectory();
        var path = Path.Combine(scope.Path, "diagnostic.json");
        using var trace = new PrivateMatchDiagnosticTrace(new PrivateMatchDiagnosticTraceOptions
        {
            Capacity = 128,
            MaximumSerializedBytes = 64 * 1024,
            ApplicationVersion = "0.6.0-preview.25",
        });
        const string sessionId = "0123456789abcdef0123456789abcdef";
        const string matchId = "match-private-test";
        trace.SetSessionContext("host", sessionId, matchId);

        trace.RecordTransport(
            PrivateMatchDiagnosticDirection.Sent,
            ProtocolMessageType.Telemetry,
            sequence: 1,
            timestampMicroseconds: 42,
            accepted: true);

        Equal(false, File.Exists(path));
        DiagnosticTraceExportService.WriteToPath(trace, path);
        Equal(true, File.Exists(path));

        var json = File.ReadAllText(path);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Equal(3, root.GetProperty("schemaVersion").GetInt32());
        Equal(false, root.GetProperty("publicShareSafe").GetBoolean());
        Equal(true, root.GetProperty("directIdentifiersRedacted").GetBoolean());
        Equal(true, root.GetProperty("containsExactTrajectory").GetBoolean());
        Equal(1, root.GetProperty("retainedEntries").GetInt32());
        Equal("0.6.0-preview.25", root.GetProperty("applicationVersion").GetString());
        Equal("host", root.GetProperty("sessionSide").GetString());
        Equal(24, root.GetProperty("correlationId").GetString()?.Length ?? 0);
        Equal(1, root.GetProperty("entries").GetArrayLength());
        Equal(false, json.Contains("SkyRider", StringComparison.Ordinal));
        Equal(false, json.Contains("Player A", StringComparison.Ordinal));
        Equal(false, json.Contains("203.0.113.42", StringComparison.Ordinal));
        Equal(false, json.Contains("FPVCT-MATCH1", StringComparison.Ordinal));
        Equal(false, json.Contains(sessionId, StringComparison.Ordinal));
        Equal(false, json.Contains(matchId, StringComparison.Ordinal));
        Equal(false, json.Contains(scope.Path, StringComparison.OrdinalIgnoreCase));

        var compressedPath = Path.Combine(scope.Path, "diagnostic.json.gz");
        DiagnosticTraceExportService.WriteToPath(trace, compressedPath);
        Equal(true, File.Exists(compressedPath));
        Equal(true, new FileInfo(compressedPath).Length < new FileInfo(path).Length);
        using var compressedStream = File.OpenRead(compressedPath);
        using var gzip = new GZipStream(compressedStream, CompressionMode.Decompress);
        using var compressedDocument = JsonDocument.Parse(gzip);
        Equal(3, compressedDocument.RootElement.GetProperty("schemaVersion").GetInt32());
        Equal(1, compressedDocument.RootElement.GetProperty("entries").GetArrayLength());
    }

    static void DiagnosticExportSupportsPreviewProgressAndCancellation()
    {
        using var scope = new TemporaryDirectory();
        using var trace = new PrivateMatchDiagnosticTrace(new PrivateMatchDiagnosticTraceOptions
        {
            Capacity = 128,
            MaximumSerializedBytes = 64 * 1024,
        });
        trace.RecordTransport(
            PrivateMatchDiagnosticDirection.Sent,
            ProtocolMessageType.Telemetry,
            sequence: 1,
            timestampMicroseconds: 42,
            accepted: true);

        var preview = DiagnosticTraceExportService.CreatePreview(trace);
        Equal(1, preview.SessionCount);
        Equal(1, preview.RetainedEntries);
        Equal(true, preview.ContainsExactTrajectory);
        Equal(true, preview.DirectIdentifiersRedacted);
        Equal(64L * 1024, preview.MaximumPossibleBytes);

        var cancelledPath = Path.Combine(scope.Path, "cancelled.json.gz");
        using (var cancellation = new CancellationTokenSource())
        {
            cancellation.Cancel();
            Throws<OperationCanceledException>(() => DiagnosticTraceExportService.WriteToPathAsync(
                trace,
                cancelledPath,
                cancellationToken: cancellation.Token).GetAwaiter().GetResult());
        }
        Equal(false, File.Exists(cancelledPath));

        var exportedPath = Path.Combine(scope.Path, "completed.json.gz");
        var progress = new RecordingProgress<DiagnosticTraceExportProgress>();
        DiagnosticTraceExportService.WriteToPathAsync(trace, exportedPath, progress).GetAwaiter().GetResult();
        Equal(true, File.Exists(exportedPath));
        Equal(100, progress.Values.Last().Percentage);
        Equal(0, Directory.EnumerateFiles(scope.Path, ".completed.json.gz.*.tmp").Count());
    }

    static void DiagnosticSessionsAreIsolated()
    {
        using var scope = new TemporaryDirectory();
        using var first = MainViewModel.CreateDiagnosticTrace(scope.Path);
        using var second = MainViewModel.CreateDiagnosticTrace(scope.Path);
        Equal(false, ReferenceEquals(first, second));

        first.SetSessionContext("host", "0123456789abcdef0123456789abcdef", "match-first");
        second.SetSessionContext("client", "fedcba9876543210fedcba9876543210", "match-second");
        first.RecordTransport(
            PrivateMatchDiagnosticDirection.Sent,
            ProtocolMessageType.Telemetry,
            sequence: 1,
            timestampMicroseconds: 1,
            accepted: true);

        Equal(1, first.Count);
        Equal(0, second.Count);
        using var secondJson = JsonDocument.Parse(second.ToJson());
        Equal(4, secondJson.RootElement.GetProperty("schemaVersion").GetInt32());
        Equal(ApplicationUpdateService.CurrentApplicationVersion, secondJson.RootElement.GetProperty("applicationVersion").GetString());
        Equal("client", secondJson.RootElement.GetProperty("sessionSide").GetString());
        first.DeleteTemporaryJournal();
        second.DeleteTemporaryJournal();
    }

    static void DiagnosticBundleGroupsMultipleTemporarySessions()
    {
        using var scope = new TemporaryDirectory();
        using var first = MainViewModel.CreateDiagnosticTrace(scope.Path);
        using var second = MainViewModel.CreateDiagnosticTrace(scope.Path);
        first.SetSessionContext("host", "0123456789abcdef0123456789abcdef", "match-first");
        second.SetSessionContext("host", "fedcba9876543210fedcba9876543210", "match-second");
        first.RecordTransport(
            PrivateMatchDiagnosticDirection.Sent,
            ProtocolMessageType.Telemetry,
            sequence: 1,
            timestampMicroseconds: 1,
            accepted: true);
        second.RecordTransport(
            PrivateMatchDiagnosticDirection.Received,
            ProtocolMessageType.Telemetry,
            sequence: 2,
            timestampMicroseconds: 2,
            accepted: true);
        first.Complete();
        second.Complete();

        var traces = new[] { first, second };
        var preview = DiagnosticTraceExportService.CreatePreview(traces);
        Equal(2, preview.SessionCount);
        Equal(2L, preview.RetainedEntries);
        Equal(0UL, preview.DroppedEntries);

        var path = Path.Combine(scope.Path, "bundle.json.gz");
        DiagnosticTraceExportService.WriteToPathAsync(traces, path).GetAwaiter().GetResult();
        using var stream = File.OpenRead(path);
        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        using var document = JsonDocument.Parse(gzip);
        var root = document.RootElement;
        Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Equal("fpv-chase-and-tag-diagnostic-bundle", root.GetProperty("documentType").GetString());
        Equal(2, root.GetProperty("sessionCount").GetInt32());
        Equal(2, root.GetProperty("sessions").GetArrayLength());
        Equal(4, root.GetProperty("sessions")[0].GetProperty("schemaVersion").GetInt32());
        Equal(1, root.GetProperty("sessions")[0].GetProperty("entries").GetArrayLength());
        Equal(1, root.GetProperty("sessions")[1].GetProperty("entries").GetArrayLength());

        first.DeleteTemporaryJournal();
        second.DeleteTemporaryJournal();
    }

    static void DiagnosticTemporaryStoragePurgesOnlyAbandonedOwnedTrees()
    {
        using var scope = new TemporaryDirectory();
        var abandoned = Path.Combine(scope.Path, $"process-{int.MaxValue - 17:x}-{Guid.NewGuid():N}");
        var abandonedTrace = Path.Combine(abandoned, $"trace-{Guid.NewGuid():N}");
        Directory.CreateDirectory(abandonedTrace);
        File.WriteAllText(Path.Combine(abandonedTrace, "segment-000000.jsonl"), "owned");

        var live = Path.Combine(scope.Path, $"process-{Environment.ProcessId:x}-{Guid.NewGuid():N}");
        var liveTrace = Path.Combine(live, $"trace-{Guid.NewGuid():N}");
        Directory.CreateDirectory(liveTrace);
        File.WriteAllText(Path.Combine(liveTrace, "segment-000000.jsonl"), "live");

        var hostile = Path.Combine(scope.Path, $"process-{int.MaxValue - 19:x}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(hostile);
        var sentinel = Path.Combine(hostile, "preserve.txt");
        File.WriteAllText(sentinel, "not owned");

        DiagnosticTemporaryStorage.PurgeAbandonedProcessRoots(scope.Path, Environment.ProcessId);

        Equal(false, Directory.Exists(abandoned));
        Equal(true, Directory.Exists(live));
        Equal(true, File.Exists(sentinel));
    }

    static void DiagnosticRetentionKeepsFourCompletedSessions()
    {
        RunOnSta(() =>
        {
            using var viewModel = new MainViewModel(persistSettings: false, enableNetwork: false);
            viewModel.DiagnosticCaptureEnabled = true;
            var getTrace = typeof(MainViewModel).GetMethod(
                "GetDiagnosticTraceForSession",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var complete = typeof(MainViewModel).GetMethod(
                "CompleteActiveDiagnosticTrace",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var completedField = typeof(MainViewModel).GetField(
                "_completedDiagnosticTraces",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

            for (var index = 0; index < 4; index++)
            {
                var trace = (PrivateMatchDiagnosticTrace)getTrace.Invoke(viewModel, null)!;
                trace.RecordConnection(PrivateMatchConnectionState.Starting, index + 1);
                complete.Invoke(viewModel, null);
            }

            var completed = (System.Collections.ICollection)completedField.GetValue(viewModel)!;
            Equal(4, completed.Count);

            var fifth = (PrivateMatchDiagnosticTrace)getTrace.Invoke(viewModel, null)!;
            completed = (System.Collections.ICollection)completedField.GetValue(viewModel)!;
            Equal(3, completed.Count);
            fifth.RecordConnection(PrivateMatchConnectionState.Starting, 5);
            complete.Invoke(viewModel, null);
            completed = (System.Collections.ICollection)completedField.GetValue(viewModel)!;
            Equal(4, completed.Count);
        });
    }

    static void AnimationPreferenceRefreshesWithoutRestart()
    {
        RunOnSta(() =>
        {
            using var viewModel = new MainViewModel(persistSettings: false, enableNetwork: false);
            var changed = false;
            viewModel.PropertyChanged += (_, args) =>
                changed |= string.Equals(args.PropertyName, nameof(MainViewModel.AnimationsEnabled), StringComparison.Ordinal);
            var next = !viewModel.AnimationsEnabled;

            viewModel.RefreshAnimationPreference(next);

            Equal(next, viewModel.AnimationsEnabled);
            Equal(true, changed);
        });
    }

}
