using System.Text;

namespace FPVChaseAndTag.Persistence;

public static class AtomicFile
{
    public static void WriteAllText(string path, string contents, long maximumBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(contents);
        WriteAllBytes(path, Encoding.UTF8.GetBytes(contents), maximumBytes);
    }

    public static void WriteAllBytes(string path, ReadOnlySpan<byte> contents, long maximumBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (maximumBytes <= 0 || contents.Length > maximumBytes)
        {
            throw new InvalidOperationException("The local state document exceeds its configured bound.");
        }

        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new InvalidOperationException("The local state path has no parent directory.");
        Directory.CreateDirectory(directory);
        RejectReparsePointAncestors(directory);

        var temporaryPath = Path.Combine(
            directory,
            $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(
                       temporaryPath,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None,
                       bufferSize: 16 * 1024,
                       FileOptions.WriteThrough))
            {
                stream.Write(contents);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, fullPath, overwrite: true);
        }
        finally
        {
            try
            {
                File.Delete(temporaryPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Preserve the original persistence failure.
            }
        }
    }

    private static void RejectReparsePointAncestors(string directory)
    {
        var current = new DirectoryInfo(directory);
        while (current is not null)
        {
            if (current.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                throw new IOException("Refusing to persist local state through a reparse point.");
            }
            current = current.Parent;
        }
    }
}
