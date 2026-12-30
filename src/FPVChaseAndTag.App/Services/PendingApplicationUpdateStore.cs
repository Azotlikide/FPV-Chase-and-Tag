using System.IO;
using System.Text.Json;
using FPVChaseAndTag.Persistence;
using FPVChaseAndTag.Updates;

namespace FPVChaseAndTag.App.Services;

internal sealed record PendingApplicationUpdateDetails(
    int SchemaVersion,
    string TargetVersion,
    string Title,
    string Summary,
    DateTimeOffset RecordedAtUtc);

/// <summary>
/// Keeps the bounded, path-free release summary selected before the portable
/// updater closes the application. The new application consumes it once.
/// </summary>
internal static class PendingApplicationUpdateStore
{
    internal const int CurrentSchemaVersion = 1;
    internal const string FileName = "pending-application-update.json";
    private const int MaximumBytes = 4096;
    private const int MaximumTitleCharacters = 256;
    private const int MaximumSummaryCharacters = 601;
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static bool Save(ApplicationReleaseInfo release) =>
        Save(GetDefaultPath(), release, DateTimeOffset.UtcNow);

    internal static bool Save(
        string path,
        ApplicationReleaseInfo release,
        DateTimeOffset recordedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(release);
        var details = new PendingApplicationUpdateDetails(
            CurrentSchemaVersion,
            release.Version.ToString(),
            release.Title,
            release.Summary,
            recordedAtUtc);
        if (!IsValid(details, expectedVersion: release.Version.ToString(), recordedAtUtc))
        {
            return false;
        }

        try
        {
            AtomicFile.WriteAllBytes(
                path,
                JsonSerializer.SerializeToUtf8Bytes(details, SerializerOptions),
                MaximumBytes);
            return true;
        }
        catch (Exception exception) when (exception is IOException or
                                           UnauthorizedAccessException or
                                           ArgumentException or
                                           InvalidOperationException or
                                           NotSupportedException or
                                           JsonException)
        {
            return false;
        }
    }

    public static bool TryConsume(
        string targetVersion,
        out PendingApplicationUpdateDetails? details) =>
        TryConsume(GetDefaultPath(), targetVersion, DateTimeOffset.UtcNow, out details);

    internal static bool TryConsume(
        string path,
        string targetVersion,
        DateTimeOffset nowUtc,
        out PendingApplicationUpdateDetails? details)
    {
        details = null;
        if (!ApplicationVersion.TryParse(targetVersion, out _))
        {
            return false;
        }

        string? claimedPath = null;
        try
        {
            var canonicalPath = Path.GetFullPath(path);
            if (!File.Exists(canonicalPath))
            {
                return false;
            }
            var source = new FileInfo(canonicalPath);
            if (source.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return false;
            }
            var directory = source.Directory ?? throw new IOException("pending-update-parent-missing");
            if (directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return false;
            }

            claimedPath = Path.Combine(directory.FullName, $".{FileName}.{Guid.NewGuid():N}.read");
            File.Move(canonicalPath, claimedPath);
            var read = BoundedJsonFile.Read(
                claimedPath,
                MaximumBytes,
                maximumDepth: 8,
                quarantineInvalid: false);
            if (read.Status != BoundedJsonFileStatus.Loaded || read.Utf8Json is null)
            {
                return false;
            }

            var parsed = JsonSerializer.Deserialize<PendingApplicationUpdateDetails>(
                read.Utf8Json,
                SerializerOptions);
            if (parsed is null || !IsValid(parsed, targetVersion, nowUtc))
            {
                return false;
            }

            details = parsed;
            return true;
        }
        catch (Exception exception) when (exception is IOException or
                                           UnauthorizedAccessException or
                                           ArgumentException or
                                           InvalidOperationException or
                                           NotSupportedException or
                                           JsonException)
        {
            return false;
        }
        finally
        {
            if (claimedPath is not null)
            {
                try
                {
                    File.Delete(claimedPath);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
    }

    private static bool IsValid(
        PendingApplicationUpdateDetails details,
        string expectedVersion,
        DateTimeOffset nowUtc) =>
        details.SchemaVersion == CurrentSchemaVersion &&
        ApplicationVersion.TryParse(details.TargetVersion, out _) &&
        string.Equals(details.TargetVersion, expectedVersion, StringComparison.Ordinal) &&
        IsDisplayText(details.Title, MaximumTitleCharacters, allowEmpty: false) &&
        IsDisplayText(details.Summary, MaximumSummaryCharacters, allowEmpty: true) &&
        details.RecordedAtUtc >= nowUtc.AddDays(-30) &&
        details.RecordedAtUtc <= nowUtc.AddMinutes(5);

    private static bool IsDisplayText(string? value, int maximumCharacters, bool allowEmpty) =>
        value is not null &&
        value.Length <= maximumCharacters &&
        (allowEmpty || !string.IsNullOrWhiteSpace(value)) &&
        !value.Any(char.IsControl);

    private static string GetDefaultPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FPVChaseAndTag",
        FileName);
}
