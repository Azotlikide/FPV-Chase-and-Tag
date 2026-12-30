using System.Text.Json;
using System.Text.Json.Serialization;

namespace FPVChaseAndTag.Updates;

public enum PortableUpdateResultState
{
    Starting,
    Installed,
    InstallFailed,
    InstalledRelaunchFailed,
}

public sealed record PortableUpdateResult(
    int SchemaVersion,
    PortableUpdateResultState State,
    string TargetVersion,
    string ReasonCode,
    DateTimeOffset RecordedAtUtc,
    bool RelaunchAttempted,
    bool RelaunchSucceeded);

/// <summary>Reads and writes one bounded, path-free portable-update result.</summary>
public static class PortableUpdateResultStore
{
    public const int CurrentSchemaVersion = 1;
    public const string ResultFileName = "portable-update-result.json";

    private const int MaximumBytes = 4096;
    private const int MaximumReasonCodeCharacters = 64;
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    public static PortableUpdateResult Create(
        PortableUpdateResultState state,
        ApplicationVersion targetVersion,
        string reasonCode,
        bool relaunchAttempted = false,
        bool relaunchSucceeded = false) =>
        new(
            CurrentSchemaVersion,
            state,
            targetVersion.ToString(),
            reasonCode,
            DateTimeOffset.UtcNow,
            relaunchAttempted,
            relaunchSucceeded);

    public static bool TryWrite(string path, PortableUpdateResult? result)
    {
        if (result is null ||
            !TryResolvePath(path, out var canonicalPath) ||
            !IsValid(result))
        {
            return false;
        }

        string? temporaryPath = null;
        try
        {
            var directory = Path.GetDirectoryName(canonicalPath)!;
            Directory.CreateDirectory(directory);
            if (IsReparsePoint(directory) ||
                (File.Exists(canonicalPath) && IsReparsePoint(canonicalPath)))
            {
                return false;
            }

            var bytes = JsonSerializer.SerializeToUtf8Bytes(result, SerializerOptions);
            if (bytes.Length is <= 0 or > MaximumBytes)
            {
                return false;
            }

            temporaryPath = Path.Combine(directory, $".{ResultFileName}.{Guid.NewGuid():N}.tmp");
            using (var stream = new FileStream(
                       temporaryPath,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None,
                       bufferSize: 4096,
                       FileOptions.WriteThrough))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, canonicalPath, overwrite: true);
            temporaryPath = null;
            return true;
        }
        catch (Exception exception) when (exception is IOException or
                                           UnauthorizedAccessException or
                                           ArgumentException or
                                           NotSupportedException or
                                           JsonException)
        {
            return false;
        }
        finally
        {
            if (temporaryPath is not null)
            {
                try { File.Delete(temporaryPath); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    public static bool TryConsume(string path, out PortableUpdateResult? result)
    {
        result = null;
        if (!TryResolvePath(path, out var canonicalPath))
        {
            return false;
        }

        string? claimedPath = null;
        try
        {
            if (!File.Exists(canonicalPath) || IsReparsePoint(canonicalPath))
            {
                return false;
            }

            var directory = Path.GetDirectoryName(canonicalPath)!;
            if (IsReparsePoint(directory))
            {
                return false;
            }

            claimedPath = Path.Combine(directory, $".{ResultFileName}.{Guid.NewGuid():N}.read");
            File.Move(canonicalPath, claimedPath);
            var info = new FileInfo(claimedPath);
            if (!info.Exists || info.Length is <= 0 or > MaximumBytes || IsReparsePoint(claimedPath))
            {
                return false;
            }

            var parsed = JsonSerializer.Deserialize<PortableUpdateResult>(
                File.ReadAllBytes(claimedPath),
                SerializerOptions);
            if (parsed is null || !IsValid(parsed))
            {
                return false;
            }

            result = parsed;
            return true;
        }
        catch (Exception exception) when (exception is IOException or
                                           UnauthorizedAccessException or
                                           ArgumentException or
                                           NotSupportedException or
                                           JsonException)
        {
            return false;
        }
        finally
        {
            if (claimedPath is not null)
            {
                try { File.Delete(claimedPath); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    private static bool TryResolvePath(string path, out string canonicalPath)
    {
        canonicalPath = string.Empty;
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            canonicalPath = Path.GetFullPath(path);
            return string.Equals(
                Path.GetFileName(canonicalPath),
                ResultFileName,
                StringComparison.Ordinal);
        }
        catch (Exception exception) when (exception is ArgumentException or
                                           NotSupportedException or
                                           PathTooLongException)
        {
            return false;
        }
    }

    private static bool IsValid(PortableUpdateResult result) =>
        result.SchemaVersion == CurrentSchemaVersion &&
        Enum.IsDefined(result.State) &&
        ApplicationVersion.TryParse(result.TargetVersion, out _) &&
        IsReasonCode(result.ReasonCode) &&
        result.RecordedAtUtc != default &&
        (!result.RelaunchSucceeded || result.RelaunchAttempted);

    private static bool IsReasonCode(string value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= MaximumReasonCodeCharacters &&
        value.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');

    private static bool IsReparsePoint(string path) =>
        (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
}
