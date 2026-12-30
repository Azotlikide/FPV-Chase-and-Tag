using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security;

namespace FPVChaseAndTag.App.Services;

internal static class DiagnosticTemporaryStorage
{
    private const int MaximumRootsToInspect = 256;
    private const int MaximumEntriesPerRoot = 512;

    public static string? TryCreateProcessRoot()
    {
        try
        {
            return CreateProcessRoot();
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            return null;
        }
    }

    public static string CreateProcessRoot(
        string? baseDirectory = null,
        int? currentProcessId = null)
    {
        var processId = currentProcessId ?? Environment.ProcessId;
        var root = Path.GetFullPath(baseDirectory ?? Path.Combine(
            Path.GetTempPath(),
            "FPVChaseAndTag",
            "Diagnostics"));
        RejectUnsafeAncestors(root);
        Directory.CreateDirectory(root);
        RejectUnsafeAncestors(root);
        PurgeAbandonedProcessRoots(root, processId);

        var processRoot = Path.Combine(root, $"process-{processId:x}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(processRoot);
        RejectUnsafeAncestors(processRoot);
        return processRoot;
    }

    public static void TryDeleteEmptyProcessRoot(string processRoot)
    {
        try
        {
            var fullPath = Path.GetFullPath(processRoot);
            if (!IsValidProcessRootName(Path.GetFileName(fullPath), out _) ||
                !HasSafeAncestors(fullPath) ||
                !Directory.Exists(fullPath) ||
                Directory.EnumerateFileSystemEntries(fullPath).Any())
            {
                return;
            }

            Directory.Delete(fullPath, recursive: false);
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
        }
    }

    internal static void PurgeAbandonedProcessRoots(string baseDirectory, int currentProcessId)
    {
        var baseRoot = Path.GetFullPath(baseDirectory);
        if (!Directory.Exists(baseRoot) || !HasSafeAncestors(baseRoot))
        {
            return;
        }

        IEnumerable<string> candidates;
        try
        {
            candidates = Directory
                .EnumerateDirectories(baseRoot, "process-*", SearchOption.TopDirectoryOnly)
                .Take(MaximumRootsToInspect)
                .ToArray();
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            return;
        }

        foreach (var candidate in candidates)
        {
            try
            {
                if (!IsContained(baseRoot, candidate) || !HasSafeAncestors(candidate) ||
                    !IsValidProcessRootName(Path.GetFileName(candidate), out var ownerProcessId) ||
                    ownerProcessId == currentProcessId || IsProcessAlive(ownerProcessId))
                {
                    continue;
                }

                TryDeleteOwnedTree(candidate);
            }
            catch (Exception exception) when (IsStorageException(exception))
            {
            }
        }
    }

    private static void TryDeleteOwnedTree(string processRoot)
    {
        var processInfo = new DirectoryInfo(processRoot);
        if (!processInfo.Exists || processInfo.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return;
        }

        var traceDirectories = new List<string>();
        var segmentFiles = new List<string>();
        var entryCount = 0;
        foreach (var entry in Directory.EnumerateFileSystemEntries(processRoot))
        {
            if (++entryCount > MaximumEntriesPerRoot || !Directory.Exists(entry) ||
                !IsValidTraceDirectoryName(Path.GetFileName(entry)) || !HasSafeAncestors(entry) ||
                new DirectoryInfo(entry).Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return;
            }

            traceDirectories.Add(entry);
            foreach (var segment in Directory.EnumerateFileSystemEntries(entry))
            {
                if (++entryCount > MaximumEntriesPerRoot || !File.Exists(segment) ||
                    !IsValidSegmentName(Path.GetFileName(segment)) || !HasSafeAncestors(segment) ||
                    new FileInfo(segment).Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    return;
                }
                segmentFiles.Add(segment);
            }
        }

        foreach (var segment in segmentFiles)
        {
            File.Delete(segment);
        }
        foreach (var traceDirectory in traceDirectories)
        {
            if (!Directory.EnumerateFileSystemEntries(traceDirectory).Any())
            {
                Directory.Delete(traceDirectory, recursive: false);
            }
        }
        if (!Directory.EnumerateFileSystemEntries(processRoot).Any())
        {
            Directory.Delete(processRoot, recursive: false);
        }
    }

    private static bool IsProcessAlive(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (Exception exception) when (exception is InvalidOperationException or
                                          NotSupportedException or System.ComponentModel.Win32Exception)
        {
            return true;
        }
    }

    private static bool IsValidProcessRootName(string name, out int processId)
    {
        processId = 0;
        var parts = name.Split('-', 3, StringSplitOptions.None);
        return parts.Length == 3 && parts[0] == "process" &&
            int.TryParse(parts[1], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out processId) &&
            processId > 0 && parts[2].Length == 32 && Guid.TryParseExact(parts[2], "N", out _);
    }

    private static bool IsValidTraceDirectoryName(string name) =>
        name.Length == 38 && name.StartsWith("trace-", StringComparison.Ordinal) &&
        Guid.TryParseExact(name.AsSpan(6), "N", out _);

    private static bool IsValidSegmentName(string name) =>
        name.Length == 20 && name.StartsWith("segment-", StringComparison.Ordinal) &&
        name.EndsWith(".jsonl", StringComparison.Ordinal) &&
        name.AsSpan(8, 6).IndexOfAnyExceptInRange('0', '9') < 0;

    private static bool IsContained(string root, string path)
    {
        var prefix = Path.GetFullPath(root) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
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

    private static bool IsStorageException(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or SecurityException or
            ArgumentException or InvalidOperationException or NotSupportedException;
}
