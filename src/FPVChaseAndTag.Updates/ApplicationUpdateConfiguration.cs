using System.Text.RegularExpressions;

namespace FPVChaseAndTag.Updates;

public sealed record ApplicationUpdateConfiguration(
    string RepositoryOwner,
    string RepositoryName,
    string InstallerAssetName)
{
    public const string PortableAssetTemplate = "FPVChaseAndTag-{version}-win-x64.zip";
    private static readonly Regex SegmentPattern = new(
        "^[A-Za-z0-9](?:[A-Za-z0-9._-]{0,98}[A-Za-z0-9])?$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled,
        TimeSpan.FromMilliseconds(100));

    public bool IsConfigured =>
        IsValidSegment(RepositoryOwner) &&
        IsValidSegment(RepositoryName) &&
        InstallerAssetName is { Length: > 4 and <= 128 } &&
        (InstallerAssetName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
         InstallerAssetName == PortableAssetTemplate) &&
        InstallerAssetName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        !InstallerAssetName.Contains("..", StringComparison.Ordinal);

    public Uri LatestReleaseUri => IsConfigured
        ? new Uri($"https://api.github.com/repos/{Uri.EscapeDataString(RepositoryOwner)}/{Uri.EscapeDataString(RepositoryName)}/releases/latest")
        : throw new InvalidOperationException("Application updates are not configured.");

    public static ApplicationUpdateConfiguration Disabled { get; } = new("", "", "FPVChaseAndTag-Setup.exe");

    public string AssetNameFor(ApplicationVersion version) =>
        InstallerAssetName == PortableAssetTemplate
            ? InstallerAssetName.Replace("{version}", version.ToString(), StringComparison.Ordinal)
            : InstallerAssetName;

    public static ApplicationUpdateConfiguration FromRepository(string? repository, string? installerAssetName = null)
    {
        var parts = repository?.Trim().Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts is { Length: 2 }
            ? new ApplicationUpdateConfiguration(parts[0], parts[1], installerAssetName?.Trim() ?? "FPVChaseAndTag-Setup.exe")
            : Disabled;
    }

    private static bool IsValidSegment(string value) =>
        value.Length is > 0 and <= 100 && SegmentPattern.IsMatch(value);
}
