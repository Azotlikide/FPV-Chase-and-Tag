using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Networking.Security;
using FPVChaseAndTag.Networking.Timing;
using FPVChaseAndTag.Networking.Transport;
using FPVChaseAndTag.Telemetry;
using Valve.Sockets;

partial class Program
{
    static void DiagnosticTraceIsBoundedAndRedacted()
    {
        var trace = new PrivateMatchDiagnosticTrace(new PrivateMatchDiagnosticTraceOptions
        {
            Capacity = 128,
            MaximumSerializedBytes = 64 * 1024,
            ApplicationVersion = "0.6.0-preview.25",
        });
        trace.SetSessionContext("host", SessionId, "MATCH");
        for (var sequence = 1u; sequence <= 130; sequence++)
        {
            trace.RecordNormalizedTelemetry(
                PrivateMatchDiagnosticDirection.Local,
                sequence * 1_000L,
                sequence,
                new Vector3(sequence, 2, 3),
                positionValid: true,
                PositionBoundary.None,
                accepted: true);
        }

        Equal(128, trace.Count);
        Equal(2UL, trace.DroppedEntries);
        var json = trace.ToJson();
        True(System.Text.Encoding.UTF8.GetByteCount(json) <= 64 * 1024);
        using var document = JsonDocument.Parse(json);
        Equal(3, document.RootElement.GetProperty("schemaVersion").GetInt32());
        Equal(false, document.RootElement.GetProperty("publicShareSafe").GetBoolean());
        Equal(true, document.RootElement.GetProperty("directIdentifiersRedacted").GetBoolean());
        Equal(true, document.RootElement.GetProperty("containsExactTrajectory").GetBoolean());
        Equal(
            document.RootElement.GetProperty("entries").GetArrayLength(),
            document.RootElement.GetProperty("retainedEntries").GetInt32());
        Equal("host", document.RootElement.GetProperty("sessionSide").GetString());
        Equal("0.6.0-preview.25", document.RootElement.GetProperty("applicationVersion").GetString());
        Equal(24, document.RootElement.GetProperty("correlationId").GetString()!.Length);
        Equal("telemetry", document.RootElement.GetProperty("entries")[0].GetProperty("category").GetString());
        False(document.RootElement.GetProperty("entries")[0].TryGetProperty("protocolSequence", out _));
        True(document.RootElement.GetProperty("droppedEntries").GetUInt64() >= 2);
        False(json.Contains("PrivatePlayerName", StringComparison.Ordinal));
        False(json.Contains("workers.dev", StringComparison.Ordinal));
        False(json.Contains(SessionId, StringComparison.Ordinal));

        var peerTrace = new PrivateMatchDiagnosticTrace();
        peerTrace.SetSessionContext("client", SessionId, "MATCH");
        using var peerDocument = JsonDocument.Parse(peerTrace.ToJson());
        Equal(
            document.RootElement.GetProperty("correlationId").GetString(),
            peerDocument.RootElement.GetProperty("correlationId").GetString());
    }

    static void DiagnosticTraceRecordsCaptureDecisions()
    {
        var trace = new PrivateMatchDiagnosticTrace();
        var runtime = Runtime(out _, trace);
        runtime.ReportClientReady(new ReadyUpdateMessage(SessionId, "CLIENT", true, true, MapId, 1));
        runtime.RequestStart();
        SubmitPair(runtime, 1, 1_000, -5, 5);
        SubmitPair(runtime, 2, 101_000, -4, 4);
        SubmitPair(runtime, 3, 201_000, 5, -5);

        var captures = trace.Snapshot()
            .Where(entry => entry.Category == PrivateMatchDiagnosticCategory.Capture)
            .ToArray();
        True(captures.Any(entry => entry.Decision == PrivateMatchDiagnosticDecision.OutsideRadius &&
                                   entry.ClosestDistanceMeters is > 1));
        True(captures.Any(entry => entry.Decision == PrivateMatchDiagnosticDecision.Accepted &&
                                   entry.ClosestDistanceMeters is <= 0.5f));
    }

    static void DiagnosticTracePreservesAcceptedCaptures()
    {
        var trace = new PrivateMatchDiagnosticTrace(new PrivateMatchDiagnosticTraceOptions
        {
            Capacity = 128,
            MaximumSerializedBytes = 64 * 1024,
        });
        trace.Record(new CaptureDecision(
            new PlayerId("HOST"),
            new PlayerId("CLIENT"),
            1_000,
            2_000,
            TimeSpan.FromMilliseconds(1),
            0.25f,
            0.5f,
            CaptureDecisionReason.Accepted));
        for (var sequence = 1u; sequence <= 256; sequence++)
        {
            trace.RecordNormalizedTelemetry(
                PrivateMatchDiagnosticDirection.Local,
                2_000 + sequence,
                sequence,
                new Vector3(sequence, 0, 0),
                positionValid: true,
                PositionBoundary.None,
                accepted: true);
        }

        Equal(128, trace.Count);
        True(trace.DroppedEntries > 0);
        True(trace.Snapshot().Any(entry =>
            entry.Category == PrivateMatchDiagnosticCategory.Capture &&
            entry.Decision == PrivateMatchDiagnosticDecision.Accepted));
    }

    static void DiagnosticTraceCoalescesIdleSynchronizationPolling()
    {
        var trace = new PrivateMatchDiagnosticTrace();
        trace.RecordSynchronizedFrame(1_000, null, SynchronizedFrameStatus.NoNewCommonTime, null);
        trace.RecordSynchronizedFrame(2_000, null, SynchronizedFrameStatus.NoNewCommonTime, null);
        trace.RecordSynchronizedFrame(1_002_000, null, SynchronizedFrameStatus.NoNewCommonTime, null);
        trace.RecordSynchronizedFrame(1_003_000, 1_003_000, SynchronizedFrameStatus.Ready, []);

        var synchronization = trace.Snapshot()
            .Where(entry => entry.Category == PrivateMatchDiagnosticCategory.Synchronization)
            .ToArray();
        Equal(3, synchronization.Length);
        Equal(PrivateMatchDiagnosticDecision.NoNewCommonTime, synchronization[0].Decision);
        Equal(PrivateMatchDiagnosticDecision.NoNewCommonTime, synchronization[1].Decision);
        Equal(PrivateMatchDiagnosticDecision.Accepted, synchronization[2].Decision);
    }

    static void DiagnosticTraceRecordsConnectionLifecycle()
    {
        var trace = new PrivateMatchDiagnosticTrace();
        trace.RecordConnection(PrivateMatchConnectionState.Starting, 10);
        trace.RecordConnection(PrivateMatchConnectionState.SecureConnected, 20);
        trace.RecordConnection(
            PrivateMatchConnectionState.Failed,
            30,
            "room-expired from C:\\Users\\Private\\secret.txt",
            5003);
        trace.RecordAuthoritativeState(
            PrivateMatchDiagnosticDirection.Received,
            40,
            new AuthoritativeState(
                "PRIVATE-MATCH-ID",
                10,
                MatchPhase.Running,
                PrivateMatchOptions.HostParticipantId,
                0,
                TimeSpan.FromSeconds(12).Ticks,
                TimeSpan.FromSeconds(48).Ticks,
                "PRIVATE-MAP-ID",
                [
                    new AuthoritativePlayerState(
                        PrivateMatchOptions.HostParticipantId,
                        "Private Host Name",
                        PlayerRole.Hunter,
                        0,
                        0,
                        0,
                        1,
                        0),
                    new AuthoritativePlayerState(
                        PrivateMatchOptions.ClientParticipantId,
                        "Private Client Name",
                        PlayerRole.Evader,
                        0,
                        0,
                        0,
                        0,
                        1),
                ],
                new AuthoritativeEvent(
                    "PRIVATE-EVENT-ID",
                    10,
                    GameEventKind.Capture,
                    PrivateMatchOptions.HostParticipantId,
                    PrivateMatchOptions.ClientParticipantId),
                40));

        var entries = trace.Snapshot();
        Equal(4, entries.Count);
        Equal(PrivateMatchDiagnosticCategory.Connection, entries[0].Category);
        Equal(PrivateMatchConnectionState.SecureConnected, entries[1].ConnectionState);
        Equal("connection-failed", entries[2].DiagnosticCode);
        Equal(5003, entries[2].NativeEndReason);
        Equal(PrivateMatchDiagnosticCategory.Match, entries[3].Category);
        Equal(MatchPhase.Running, entries[3].MatchPhase);
        Equal(GameEventKind.Capture, entries[3].GameEventKind);
        Equal(PrivateMatchParticipantSlot.Host, entries[3].Actor);
        Equal(PrivateMatchParticipantSlot.Client, entries[3].Target);
        var json = trace.ToJson();
        False(json.Contains("secret.txt", StringComparison.OrdinalIgnoreCase));
        False(json.Contains("PRIVATE-MATCH-ID", StringComparison.Ordinal));
        False(json.Contains("PRIVATE-MAP-ID", StringComparison.Ordinal));
        False(json.Contains("Private Host Name", StringComparison.Ordinal));
        False(json.Contains("PRIVATE-EVENT-ID", StringComparison.Ordinal));
    }

    static void DiagnosticJournalRetainsCompleteBoundedStream()
    {
        using var scope = new TemporaryDiagnosticDirectory();
        using var trace = new PrivateMatchDiagnosticTrace(new PrivateMatchDiagnosticTraceOptions
        {
            Capacity = 128,
            MaximumSerializedBytes = 64 * 1024,
            JournalDirectory = scope.Path,
            MaximumJournalBytes = 2 * 1024 * 1024,
            JournalSegmentBytes = 64 * 1024,
        });
        for (var sequence = 1u; sequence <= 600; sequence++)
        {
            trace.RecordNormalizedTelemetry(
                PrivateMatchDiagnosticDirection.Local,
                sequence * 1_000L,
                sequence,
                new Vector3(sequence, 2, 3),
                positionValid: true,
                PositionBoundary.None,
                accepted: true);
        }

        Equal(128, trace.Count);
        True(trace.DroppedEntries > 0);
        Equal(600L, trace.ExportEntryCount);
        Equal(0UL, trace.ExportDroppedEntries);
        True(Directory.EnumerateFiles(scope.Path, "*.jsonl", SearchOption.AllDirectories).Any());

        using var document = JsonDocument.Parse(trace.ToJson());
        var root = document.RootElement;
        Equal(4, root.GetProperty("schemaVersion").GetInt32());
        Equal(true, root.GetProperty("temporaryJournal").GetBoolean());
        True(root.GetProperty("runtimeAtStart").GetProperty("logicalProcessorCount").GetInt32() > 0);
        True(root.GetProperty("runtimeAtStart").GetProperty("frameworkDescription").GetString()!.Length > 0);
        True(root.GetProperty("runtimeAtExport").GetProperty("processWorkingSetBytes").GetInt64() >= 0);
        Equal(600, root.GetProperty("entries").GetArrayLength());
        Equal(600L, root.GetProperty("retainedEntries").GetInt64());
        Equal(0UL, root.GetProperty("droppedEntries").GetUInt64());
        True(root.GetProperty("memoryWindowDroppedEntries").GetUInt64() > 0);

        var segments = Directory
            .EnumerateFiles(scope.Path, "*.jsonl", SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();
        var originalSegment = File.ReadAllBytes(segments[0]);
        var originalText = System.Text.Encoding.UTF8.GetString(originalSegment);
        var replacedText = originalText.Replace("\"x\":1,", "\"x\":9,", StringComparison.Ordinal);
        True(!string.Equals(originalText, replacedText, StringComparison.Ordinal));
        Equal(originalSegment.Length, System.Text.Encoding.UTF8.GetByteCount(replacedText));
        File.WriteAllText(segments[0], replacedText, new System.Text.UTF8Encoding(false));
        using var tamperedDocument = JsonDocument.Parse(trace.ToJson());
        var tamperedRetained = tamperedDocument.RootElement.GetProperty("retainedEntries").GetInt64();
        var tamperedDropped = tamperedDocument.RootElement.GetProperty("droppedEntries").GetUInt64();
        True(tamperedRetained < 600);
        Equal(600UL, checked((ulong)tamperedRetained) + tamperedDropped);

        File.WriteAllBytes(segments[0], originalSegment);
        File.Delete(segments[^1]);
        using var missingDocument = JsonDocument.Parse(trace.ToJson());
        var missingRetained = missingDocument.RootElement.GetProperty("retainedEntries").GetInt64();
        var missingDropped = missingDocument.RootElement.GetProperty("droppedEntries").GetUInt64();
        True(missingRetained < 600);
        Equal(600UL, checked((ulong)missingRetained) + missingDropped);

        trace.DeleteTemporaryJournal();
        Equal(false, Directory.EnumerateFiles(scope.Path, "*.jsonl", SearchOption.AllDirectories).Any());

        using var leased = new PrivateMatchDiagnosticTrace(new PrivateMatchDiagnosticTraceOptions
        {
            Capacity = 128,
            MaximumSerializedBytes = 64 * 1024,
            JournalDirectory = scope.Path,
            MaximumJournalBytes = 2 * 1024 * 1024,
            JournalSegmentBytes = 64 * 1024,
        });
        leased.RecordConnection(PrivateMatchConnectionState.Starting, 1);
        leased.Complete();
        var lease = leased.AcquireExportLease();
        leased.DeleteTemporaryJournal();
        True(Directory.EnumerateFiles(scope.Path, "*.jsonl", SearchOption.AllDirectories).Any());
        using (var leasedDocument = JsonDocument.Parse(leased.ToJson()))
        {
            Equal(1, leasedDocument.RootElement.GetProperty("entries").GetArrayLength());
        }
        lease.Dispose();
        Equal(false, Directory.EnumerateFiles(scope.Path, "*.jsonl", SearchOption.AllDirectories).Any());

        using var cancellable = new PrivateMatchDiagnosticTrace(new PrivateMatchDiagnosticTraceOptions
        {
            Capacity = 128,
            MaximumSerializedBytes = 64 * 1024,
            JournalDirectory = scope.Path,
            MaximumJournalBytes = 2 * 1024 * 1024,
            JournalSegmentBytes = 64 * 1024,
        });
        for (var sequence = 1u; sequence <= 2_000; sequence++)
        {
            cancellable.RecordNormalizedTelemetry(
                PrivateMatchDiagnosticDirection.Local,
                sequence * 1_000L,
                sequence,
                new Vector3(sequence, 2, 3),
                positionValid: true,
                PositionBoundary.None,
                accepted: true);
        }
        cancellable.Complete();
        using (var cancellation = new CancellationTokenSource())
        using (var destination = new CancellingWriteStream(cancellation, 4 * 1024))
        {
            Throws<OperationCanceledException>(() => cancellable.WriteJson(destination, cancellation.Token));
        }
        cancellable.DeleteTemporaryJournal();

        using var bounded = new PrivateMatchDiagnosticTrace(new PrivateMatchDiagnosticTraceOptions
        {
            Capacity = 128,
            MaximumSerializedBytes = 64 * 1024,
            JournalDirectory = scope.Path,
            MaximumJournalBytes = 64 * 1024,
            JournalSegmentBytes = 64 * 1024,
        });
        for (var sequence = 1u; sequence <= 1_000; sequence++)
        {
            bounded.RecordNormalizedTelemetry(
                PrivateMatchDiagnosticDirection.Local,
                sequence * 1_000L,
                sequence,
                new Vector3(sequence, 2, 3),
                positionValid: true,
                PositionBoundary.None,
                accepted: true);
        }
        True(bounded.ExportEntryCount < 1_000);
        True(bounded.ExportDroppedEntries > 0);
        bounded.DeleteTemporaryJournal();
    }

    private sealed class TemporaryDiagnosticDirectory : IDisposable
    {
        public TemporaryDiagnosticDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"fpvct-diagnostic-journal-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (!Directory.Exists(Path))
            {
                return;
            }

            Directory.Delete(Path, recursive: true);
        }
    }

    private sealed class CancellingWriteStream(
        CancellationTokenSource cancellation,
        long cancellationThreshold) : Stream
    {
        private readonly MemoryStream _inner = new();

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => _inner.Length;
        public override long Position
        {
            get => _inner.Position;
            set => throw new NotSupportedException();
        }

        public override void Flush() => _inner.Flush();

        public override void Write(byte[] buffer, int offset, int count)
        {
            _inner.Write(buffer, offset, count);
            CancelAtThreshold();
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            _inner.Write(buffer);
            CancelAtThreshold();
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }
            base.Dispose(disposing);
        }

        private void CancelAtThreshold()
        {
            if (_inner.Length >= cancellationThreshold)
            {
                cancellation.Cancel();
            }
        }
    }

}
