namespace FPVChaseAndTag.Updates;

public enum ApplicationUpdateState
{
    NotConfigured,
    UpToDate,
    Available,
    Offline,
    RateLimited,
    InvalidRelease,
    AuthenticationRequired,
}

public sealed record ApplicationReleaseNotes(
    IReadOnlyList<string> Changes,
    IReadOnlyList<string> CurrentStatus)
{
    public static ApplicationReleaseNotes Empty { get; } = new([], []);

    public bool HasContent => Changes.Count > 0 || CurrentStatus.Count > 0;
}

public sealed record ApplicationReleaseInfo(
    ApplicationVersion Version,
    string Tag,
    string Title,
    string Summary,
    Uri ReleasePage,
    Uri DownloadUri,
    string AssetName,
    long AssetBytes,
    string AssetSha256,
    long AssetId = 0,
    bool RequiresAuthentication = false,
    ApplicationReleaseNotes? ReleaseNotes = null);

public sealed record ApplicationUpdateCheckResult(
    ApplicationUpdateState State,
    ApplicationReleaseInfo? Release = null,
    DateTimeOffset? RetryAfterUtc = null,
    string? TechnicalReason = null);

public sealed record ApplicationUpdateDownloadResult(
    bool Succeeded,
    string? InstallerPath = null,
    string? TechnicalReason = null);
