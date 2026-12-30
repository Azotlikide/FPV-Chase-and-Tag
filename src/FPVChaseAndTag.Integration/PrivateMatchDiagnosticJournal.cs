using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FPVChaseAndTag.Integration;

internal sealed record PrivateMatchDiagnosticJournalSegment(
    string Path,
    long Length,
    long EntryCount,
    ulong FirstIndex,
    ulong LastIndex,
    string Sha256);

internal sealed record PrivateMatchDiagnosticJournalSnapshot(
    IReadOnlyList<PrivateMatchDiagnosticJournalSegment> Segments,
    long RetainedEntries,
    ulong DroppedEntries);

/// <summary>
/// Append-only, bounded temporary storage for already-sanitized diagnostic
/// entries. Each segment is newline-delimited JSON and flushes priority events
/// immediately plus routine events in bounded batches. A process interruption
/// can therefore lose at most the current routine batch and final partial line,
/// rather than the complete trace.
/// </summary>
internal sealed class PrivateMatchDiagnosticJournal : IDisposable
{
    internal const int MaximumEntryBytes = 16 * 1024;
    private const int MaximumUnflushedRoutineEntries = 64;
    private static readonly byte[] s_newLine = [(byte)'\n'];

    private readonly string _directory;
    private readonly long _maximumBytes;
    private readonly int _segmentBytes;
    private readonly List<string> _segmentPaths = [];
    private readonly List<PrivateMatchDiagnosticJournalSegment> _sealedSegments = [];
    private FileStream? _activeStream;
    private IncrementalHash? _activeHash;
    private string? _activePath;
    private long _activeEntryCount;
    private ulong _activeFirstIndex;
    private ulong _activeLastIndex;
    private int _unflushedRoutineEntries;
    private int _nextSegment;
    private long _writtenBytes;
    private long _retainedEntries;
    private ulong _droppedEntries;
    private bool _completed;
    private bool _storageFailed;

    public PrivateMatchDiagnosticJournal(
        string rootDirectory,
        long maximumBytes,
        int segmentBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
        if (maximumBytes is < 64 * 1024 or > 512L * 1024 * 1024)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumBytes));
        }
        if (segmentBytes is < 64 * 1024 or > 32 * 1024 * 1024 || segmentBytes > maximumBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(segmentBytes));
        }

        var root = Path.GetFullPath(rootDirectory);
        RejectUnsafeAncestors(root);
        Directory.CreateDirectory(root);
        RejectUnsafeAncestors(root);

        _directory = Path.Combine(root, $"trace-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
        RejectUnsafeAncestors(_directory);
        _maximumBytes = maximumBytes;
        _segmentBytes = segmentBytes;
    }

    public long RetainedEntries => _retainedEntries;

    public ulong DroppedEntries => _droppedEntries;

    public bool TryAppend(ulong index, ReadOnlySpan<byte> serializedEntry, bool flushImmediately)
    {
        if (_completed || _storageFailed || index == 0 ||
            serializedEntry.Length is 0 or > MaximumEntryBytes)
        {
            AddDroppedEntries(1);
            return false;
        }

        var requiredBytes = checked(serializedEntry.Length + 1L);
        if (_writtenBytes > _maximumBytes - requiredBytes)
        {
            AddDroppedEntries(1);
            return false;
        }

        var entryRecordedInActiveSegment = false;
        try
        {
            EnsureActiveSegment(requiredBytes);
            _activeStream!.Write(serializedEntry);
            _activeStream.WriteByte((byte)'\n');
            _activeHash!.AppendData(serializedEntry);
            _activeHash.AppendData(s_newLine);
            _writtenBytes += requiredBytes;
            _retainedEntries++;
            _activeEntryCount++;
            _activeFirstIndex = _activeEntryCount == 1 ? index : _activeFirstIndex;
            _activeLastIndex = index;
            entryRecordedInActiveSegment = true;
            _unflushedRoutineEntries++;
            if (flushImmediately || _unflushedRoutineEntries >= MaximumUnflushedRoutineEntries)
            {
                _activeStream.Flush(flushToDisk: false);
                _unflushedRoutineEntries = 0;
            }
            return true;
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            FailStorage();
            if (!entryRecordedInActiveSegment)
            {
                AddDroppedEntries(1);
            }
            return false;
        }
    }

    public PrivateMatchDiagnosticJournalSnapshot SealForExport()
    {
        try
        {
            CloseActiveSegment();
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            FailStorage();
        }

        return new(
            _sealedSegments.ToArray(),
            _retainedEntries,
            _droppedEntries);
    }

    public void Complete()
    {
        if (_completed)
        {
            return;
        }

        _completed = true;
        try
        {
            CloseActiveSegment();
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            FailStorage();
        }
    }

    public void Delete()
    {
        Complete();
        foreach (var path in _segmentPaths)
        {
            try
            {
                if (IsContained(path) && HasSafeAncestors(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception exception) when (IsStorageException(exception))
            {
            }
        }

        try
        {
            if (Directory.Exists(_directory) && !Directory.EnumerateFileSystemEntries(_directory).Any())
            {
                Directory.Delete(_directory, recursive: false);
            }
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
        }
    }

    public (long WrittenEntries, ulong RejectedEntries) WriteEntries(
        PrivateMatchDiagnosticJournalSnapshot snapshot,
        Utf8JsonWriter destination,
        JsonSerializerOptions serializerOptions,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(serializerOptions);

        long written = 0;
        ulong rejected = 0;
        ulong lastIndex = 0;
        foreach (var segment in snapshot.Segments)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (!IsContained(segment.Path) || !HasSafeAncestors(segment.Path))
                {
                    rejected = SaturatingAdd(rejected, checked((ulong)segment.EntryCount));
                    continue;
                }

                var file = new FileInfo(segment.Path);
                if (!file.Exists || file.Attributes.HasFlag(FileAttributes.Directory) ||
                    file.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                    file.Length != segment.Length || file.Length is <= 0 ||
                    file.Length > _segmentBytes + MaximumEntryBytes + 1L)
                {
                    rejected = SaturatingAdd(rejected, checked((ulong)segment.EntryCount));
                    continue;
                }

                using var stream = new FileStream(
                    file.FullName,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    bufferSize: 64 * 1024,
                    FileOptions.SequentialScan);
                var actualHash = Convert.ToHexString(SHA256.HashData(stream));
                if (!string.Equals(actualHash, segment.Sha256, StringComparison.Ordinal))
                {
                    rejected = SaturatingAdd(rejected, checked((ulong)segment.EntryCount));
                    continue;
                }

                stream.Position = 0;
                using var reader = new StreamReader(
                    stream,
                    Encoding.UTF8,
                    detectEncodingFromByteOrderMarks: false,
                    bufferSize: 64 * 1024,
                    leaveOpen: true);
                var entries = new List<PrivateMatchDiagnosticEntry>();
                var segmentValid = true;
                ulong segmentLastIndex = 0;
                string? line;
                while ((line = reader.ReadLine()) is not null)
                {
                    if ((entries.Count & 255) == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }
                    if (line.Length == 0 || Encoding.UTF8.GetByteCount(line) > MaximumEntryBytes)
                    {
                        segmentValid = false;
                        break;
                    }

                    PrivateMatchDiagnosticEntry? entry;
                    try
                    {
                        entry = JsonSerializer.Deserialize<PrivateMatchDiagnosticEntry>(line, serializerOptions);
                    }
                    catch (JsonException)
                    {
                        segmentValid = false;
                        break;
                    }

                    if (!PrivateMatchDiagnosticTrace.IsPersistedEntryValid(entry) ||
                        entry!.Index <= segmentLastIndex || entry.Index <= lastIndex)
                    {
                        segmentValid = false;
                        break;
                    }

                    segmentLastIndex = entry.Index;
                    entries.Add(entry);
                    if (entries.Count > segment.EntryCount)
                    {
                        segmentValid = false;
                        break;
                    }
                }

                if (!segmentValid || entries.Count != segment.EntryCount ||
                    entries.Count == 0 || entries[0].Index != segment.FirstIndex ||
                    entries[^1].Index != segment.LastIndex)
                {
                    rejected = SaturatingAdd(rejected, checked((ulong)segment.EntryCount));
                    continue;
                }

                foreach (var entry in entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    JsonSerializer.Serialize(destination, entry, serializerOptions);
                    written++;
                }
                lastIndex = segmentLastIndex;
            }
            catch (Exception exception) when (IsStorageException(exception) || exception is JsonException)
            {
                rejected = SaturatingAdd(rejected, checked((ulong)segment.EntryCount));
            }
        }

        return (written, rejected);
    }

    public void Dispose()
    {
        Complete();
        GC.SuppressFinalize(this);
    }

    private void EnsureActiveSegment(long nextEntryBytes)
    {
        if (_activeStream is not null && _activeStream.Length + nextEntryBytes <= _segmentBytes)
        {
            return;
        }

        CloseActiveSegment();
        var path = Path.Combine(_directory, $"segment-{_nextSegment++:D6}.jsonl");
        if (!IsContained(path) || !HasSafeAncestors(path))
        {
            throw new InvalidOperationException("The diagnostic segment escaped its temporary directory.");
        }

        _activeStream = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.Read,
            bufferSize: 64 * 1024,
            FileOptions.SequentialScan);
        _activeHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        _activePath = path;
        _activeEntryCount = 0;
        _activeFirstIndex = 0;
        _activeLastIndex = 0;
        _unflushedRoutineEntries = 0;
        _segmentPaths.Add(path);
    }

    private void CloseActiveSegment()
    {
        if (_activeStream is null)
        {
            return;
        }

        var stream = _activeStream;
        stream.Flush(flushToDisk: false);
        var length = stream.Length;
        stream.Dispose();
        var hash = Convert.ToHexString(_activeHash!.GetHashAndReset());
        _sealedSegments.Add(new(
            _activePath!,
            length,
            _activeEntryCount,
            _activeFirstIndex,
            _activeLastIndex,
            hash));
        ResetActiveState();
    }

    private void FailStorage()
    {
        _storageFailed = true;
        try
        {
            _activeStream?.Dispose();
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
        }
        finally
        {
            if (_activeEntryCount > 0)
            {
                _retainedEntries -= _activeEntryCount;
                AddDroppedEntries(checked((ulong)_activeEntryCount));
            }
            if (_activePath is { } path)
            {
                try
                {
                    if (IsContained(path) && HasSafeAncestors(path))
                    {
                        File.Delete(path);
                    }
                }
                catch (Exception exception) when (IsStorageException(exception))
                {
                }
            }
            ResetActiveState();
        }
    }

    private void ResetActiveState()
    {
        _activeStream = null;
        _activeHash?.Dispose();
        _activeHash = null;
        _activePath = null;
        _activeEntryCount = 0;
        _activeFirstIndex = 0;
        _activeLastIndex = 0;
        _unflushedRoutineEntries = 0;
    }

    private bool IsContained(string path)
    {
        var root = _directory + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    private static void RejectUnsafeAncestors(string path)
    {
        var current = new DirectoryInfo(path);
        while (current is not null)
        {
            if (current.Exists && current.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                throw new InvalidOperationException("Diagnostic temporary storage cannot traverse a reparse point.");
            }
            current = current.Parent;
        }
    }

    private static bool HasSafeAncestors(string path)
    {
        try
        {
            RejectUnsafeAncestors(path);
            return true;
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            return false;
        }
    }

    private void AddDroppedEntries(ulong count) =>
        _droppedEntries = SaturatingAdd(_droppedEntries, count);

    private static ulong SaturatingAdd(ulong left, ulong right) =>
        left > ulong.MaxValue - right ? ulong.MaxValue : left + right;

    private static bool IsStorageException(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or SecurityException or
            ArgumentException or InvalidOperationException or NotSupportedException;
}
