using System.Text.Json;

namespace FPVChaseAndTag.Persistence;

public enum BoundedJsonFileStatus
{
    Missing = 0,
    Loaded,
    Invalid,
    Unreadable,
}

public sealed record BoundedJsonFileResult(
    BoundedJsonFileStatus Status,
    byte[]? Utf8Json = null,
    string? Reason = null,
    string? QuarantinePath = null);

public static class BoundedJsonFile
{
    public static BoundedJsonFileResult Read(
        string path,
        int maximumBytes,
        int maximumDepth,
        bool quarantineInvalid)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumBytes);
        if (maximumDepth is < 1 or > 64)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumDepth));
        }

        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                return new(BoundedJsonFileStatus.Missing);
            }
            if (file.Attributes.HasFlag(FileAttributes.Directory) ||
                file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return Invalid(path, "file-unsafe", quarantineInvalid);
            }
            if (file.Length is <= 0 || file.Length > maximumBytes)
            {
                return Invalid(path, "size-invalid", quarantineInvalid);
            }

            byte[] json;
            using (var stream = new FileStream(
                       file.FullName,
                       FileMode.Open,
                       FileAccess.Read,
                       FileShare.Read,
                       bufferSize: 16 * 1024,
                       FileOptions.SequentialScan))
            {
                if (stream.Length is <= 0 || stream.Length > maximumBytes)
                {
                    return Invalid(path, "size-invalid", quarantineInvalid);
                }
                json = new byte[checked((int)stream.Length)];
                stream.ReadExactly(json);
                if (stream.ReadByte() != -1)
                {
                    return Invalid(path, "size-changed", quarantineInvalid);
                }
            }

            using var document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                MaxDepth = maximumDepth,
            });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Invalid(path, "json-invalid", quarantineInvalid);
            }
            return new(BoundedJsonFileStatus.Loaded, json);
        }
        catch (JsonException)
        {
            return Invalid(path, "json-invalid", quarantineInvalid);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new(BoundedJsonFileStatus.Unreadable, Reason: "unreadable");
        }
    }

    public static bool IsNewPath(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath);
        if (directory is null || Path.Exists(fullPath))
        {
            return false;
        }
        try
        {
            var pattern = $"{Path.GetFileNameWithoutExtension(fullPath)}.corrupt-*{Path.GetExtension(fullPath)}";
            return !Directory.EnumerateFiles(directory, pattern, SearchOption.TopDirectoryOnly).Any();
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static string? Quarantine(string path)
    {
        try
        {
            var fullPath = Path.GetFullPath(path);
            var directory = Path.GetDirectoryName(fullPath)
                ?? throw new InvalidOperationException("JSON state path has no parent directory.");
            var quarantinePath = Path.Combine(
                directory,
                $"{Path.GetFileNameWithoutExtension(fullPath)}.corrupt-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}{Path.GetExtension(fullPath)}");
            File.Move(fullPath, quarantinePath);
            return quarantinePath;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    private static BoundedJsonFileResult Invalid(string path, string reason, bool quarantineInvalid) =>
        new(
            BoundedJsonFileStatus.Invalid,
            Reason: reason,
            QuarantinePath: quarantineInvalid ? Quarantine(path) : null);
}
