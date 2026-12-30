using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32.SafeHandles;

namespace FPVChaseAndTag.Persistence;

public sealed record SafeArchiveEntry(
    string FileName,
    DateTime ModifiedAt,
    long SizeBytes,
    string FullPath);

public sealed class SafeArchiveStore
{
    private readonly string _root;
    private readonly string _filePrefix;
    private readonly string _extension;
    private readonly int _maximumFileBytes;

    public SafeArchiveStore(
        string root,
        string filePrefix,
        string extension,
        int maximumFileBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePrefix);
        ArgumentException.ThrowIfNullOrWhiteSpace(extension);
        if (filePrefix.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            filePrefix.Contains(Path.DirectorySeparatorChar) ||
            filePrefix.Contains(Path.AltDirectorySeparatorChar))
        {
            throw new ArgumentException("Archive file prefix must be a leaf-name prefix.", nameof(filePrefix));
        }
        if (extension.Length == 0 || extension[0] != '.' ||
            extension.Length > 16 ||
            extension.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            extension.Contains(Path.DirectorySeparatorChar) ||
            extension.Contains(Path.AltDirectorySeparatorChar))
        {
            throw new ArgumentException("Archive extension is invalid.", nameof(extension));
        }
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumFileBytes, 2);

        _root = Path.GetFullPath(root);
        _filePrefix = filePrefix;
        _extension = extension;
        _maximumFileBytes = maximumFileBytes;
    }

    public string Root => _root;

    public IReadOnlyList<SafeArchiveEntry> List(int maximum = 100)
    {
        try
        {
            EnsureArchiveDirectorySafe(create: false);
            var entries = new List<SafeArchiveEntry>();
            var maximumEntries = Math.Clamp(maximum, 1, 500);
            var inspected = 0;
            foreach (var path in Directory.EnumerateFiles(
                         _root,
                         $"{_filePrefix}*{_extension}",
                         SearchOption.TopDirectoryOnly))
            {
                if (++inspected > 2_000 || entries.Count >= maximumEntries)
                {
                    break;
                }
                try
                {
                    using var stream = OpenVerifiedFile(path);
                    entries.Add(new(
                        Path.GetFileName(stream.Name),
                        File.GetLastWriteTime(stream.Name),
                        stream.Length,
                        Path.GetFullPath(stream.Name)));
                }
                catch (Exception exception) when (IsArchiveException(exception))
                {
                    // Hostile or concurrently replaced entries are omitted.
                }
            }
            return entries
                .OrderByDescending(entry => entry.ModifiedAt)
                .ToArray();
        }
        catch (Exception exception) when (IsArchiveException(exception))
        {
            return [];
        }
    }

    public void Export(string expectedFileName, string sourcePath, string destination)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedFileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        if (!string.Equals(expectedFileName, Path.GetFileName(sourcePath), StringComparison.Ordinal) ||
            !IsValidLeafName(expectedFileName) ||
            !IsContained(sourcePath))
        {
            throw new InvalidOperationException("The selected archive entry is outside the bounded archive.");
        }

        using var source = OpenVerifiedFile(sourcePath);
        var bytes = new byte[checked((int)source.Length)];
        source.ReadExactly(bytes);
        if (source.ReadByte() != -1)
        {
            throw new IOException("The selected archive entry changed while it was being exported.");
        }
        AtomicFile.WriteAllBytes(destination, bytes, _maximumFileBytes);
    }

    public string SaveNew(string fileName, ReadOnlySpan<byte> contents)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        if (!IsValidLeafName(fileName) || !string.Equals(fileName, Path.GetFileName(fileName), StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The archive file name is invalid.");
        }
        if (contents.Length is < 2 || contents.Length > _maximumFileBytes)
        {
            throw new InvalidOperationException("The archive entry exceeds its configured bound.");
        }

        EnsureArchiveDirectorySafe(create: true);
        var path = Path.GetFullPath(Path.Combine(_root, fileName));
        if (!IsContained(path))
        {
            throw new InvalidOperationException("The archive entry escaped its bounded directory.");
        }

        using var stream = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.Read,
            bufferSize: 16 * 1024,
            FileOptions.WriteThrough);
        VerifyOpenedPath(stream.SafeFileHandle, path);
        stream.Write(contents);
        stream.Flush(flushToDisk: true);
        return path;
    }

    public bool IsVerifiedFile(string path)
    {
        try
        {
            using var stream = OpenVerifiedFile(path);
            return true;
        }
        catch (Exception exception) when (IsArchiveException(exception))
        {
            return false;
        }
    }

    private FileStream OpenVerifiedFile(string path)
    {
        EnsureArchiveDirectorySafe(create: false);
        var fullPath = Path.GetFullPath(path);
        if (!IsContained(fullPath) || !IsValidLeafName(Path.GetFileName(fullPath)))
        {
            throw new InvalidOperationException("The selected archive entry is outside the bounded archive.");
        }

        var attributes = File.GetAttributes(fullPath);
        if (attributes.HasFlag(FileAttributes.Directory) || attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            throw new InvalidOperationException("Archive entry reparse points are refused.");
        }

        FileStream? stream = null;
        try
        {
            stream = new FileStream(
                fullPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 16 * 1024,
                FileOptions.SequentialScan);
            VerifyOpenedPath(stream.SafeFileHandle, fullPath);
            if (stream.Length is < 2 || stream.Length > _maximumFileBytes)
            {
                throw new InvalidOperationException("The archive entry has an invalid size.");
            }
            return stream;
        }
        catch
        {
            stream?.Dispose();
            throw;
        }
    }

    private void EnsureArchiveDirectorySafe(bool create)
    {
        RejectReparsePointAncestors(_root);
        if (create)
        {
            Directory.CreateDirectory(_root);
        }
        if (!Directory.Exists(_root))
        {
            throw new DirectoryNotFoundException("The bounded archive does not exist.");
        }

        RejectReparsePointAncestors(_root);
    }

    private static void RejectReparsePointAncestors(string path)
    {
        var current = new DirectoryInfo(path);
        while (current is not null)
        {
            if (current.Exists && current.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                throw new InvalidOperationException("Archive reparse points are refused.");
            }
            current = current.Parent;
        }
    }

    private void VerifyOpenedPath(SafeFileHandle handle, string requestedPath)
    {
        var resolved = GetFinalPath(handle);
        if (!IsContained(resolved) ||
            !string.Equals(Path.GetFullPath(requestedPath), resolved, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The opened path did not match the requested archive entry.");
        }
    }

    private bool IsValidLeafName(string fileName) =>
        fileName.StartsWith(_filePrefix, StringComparison.Ordinal) &&
        fileName.EndsWith(_extension, StringComparison.OrdinalIgnoreCase) &&
        fileName.Length <= 255 &&
        fileName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    private bool IsContained(string path)
    {
        var root = _root + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    private static string GetFinalPath(SafeFileHandle handle)
    {
        var buffer = new char[1024];
        var length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Length, 0);
        if (length == 0)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        if (length >= buffer.Length)
        {
            buffer = new char[checked((int)length + 1)];
            length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Length, 0);
            if (length == 0 || length >= buffer.Length)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }

        var path = new string(buffer, 0, checked((int)length));
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
        {
            path = @"\\" + path[8..];
        }
        else if (path.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase))
        {
            path = path[4..];
        }
        return Path.GetFullPath(path);
    }

    private static bool IsArchiveException(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or SecurityException or
            InvalidOperationException or ArgumentException or NotSupportedException or Win32Exception;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetFinalPathNameByHandle(
        SafeFileHandle file,
        [Out] char[] filePath,
        uint filePathLength,
        uint flags);
}
