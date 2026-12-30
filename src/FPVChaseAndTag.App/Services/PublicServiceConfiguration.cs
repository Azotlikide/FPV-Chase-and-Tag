using System.IO;
using System.Reflection;
using System.Text.Json;
using FPVChaseAndTag.Updates;

namespace FPVChaseAndTag.App.Services;

/// <summary>
/// Resolves public, non-secret service locations without tying a build to a
/// maintainer's personal account. Secrets are deliberately handled elsewhere.
/// </summary>
internal static class PublicServiceConfiguration
{
    private const int MaximumConfigurationBytes = 16 * 1024;
    private const string FileName = "PublicServices.json";

    public static bool TryGetSignalingEndpoint(out Uri endpoint) =>
        TryResolveSignalingEndpoint(
            Environment.GetEnvironmentVariable("FPVCT_SIGNALING_ENDPOINT"),
            CandidatePaths(),
            out endpoint);

    public static bool TryGetGitHubRepository(out string owner, out string repository) =>
        TryResolveGitHubRepository(
            Environment.GetEnvironmentVariable("FPVCT_GITHUB_REPOSITORY"),
            CandidatePaths(),
            out owner,
            out repository);

    public static bool TryGetGitHubAppClientId(out string clientId) =>
        TryResolveGitHubAppClientId(
            Environment.GetEnvironmentVariable("FPVCT_GITHUB_APP_CLIENT_ID"),
            CandidatePaths(),
            out clientId);

    public static bool TryGetUpdateSignerSha256(out string certificateSha256) =>
        TryResolveEmbeddedUpdateSignerSha256(
            typeof(PublicServiceConfiguration).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>(),
            out certificateSha256);

    internal static bool TryResolveSignalingEndpoint(
        string? environmentValue,
        IEnumerable<string> configurationPaths,
        out Uri endpoint)
    {
        endpoint = null!;
        if (!string.IsNullOrWhiteSpace(environmentValue))
        {
            return TryParseSignalingEndpoint(environmentValue, out endpoint);
        }

        if (!TryReadFirstConfiguration(configurationPaths, out var configuration))
        {
            return false;
        }

        return TryParseSignalingEndpoint(configuration.SignalingEndpoint, out endpoint);
    }

    internal static bool TryResolveGitHubRepository(
        string? environmentValue,
        IEnumerable<string> configurationPaths,
        out string owner,
        out string repository)
    {
        owner = string.Empty;
        repository = string.Empty;
        if (!string.IsNullOrWhiteSpace(environmentValue))
        {
            return TryParseGitHubRepository(environmentValue, out owner, out repository);
        }

        if (!TryReadFirstConfiguration(configurationPaths, out var configuration))
        {
            return false;
        }

        return TryParseGitHubRepository(configuration.GitHubRepository, out owner, out repository);
    }

    internal static bool TryResolveEmbeddedUpdateSignerSha256(
        IEnumerable<AssemblyMetadataAttribute> metadata,
        out string certificateSha256)
    {
        certificateSha256 = string.Empty;
        var values = metadata
            .Where(attribute => string.Equals(
                attribute.Key,
                "FPVCTUpdateSignerSha256",
                StringComparison.Ordinal))
            .Select(attribute => attribute.Value)
            .ToArray();
        return values.Length == 1 &&
               FPVChaseAndTag.Updates.InstallerAuthenticodeVerifier.TryNormalizeCertificateSha256(
                   values[0],
                   out certificateSha256);
    }

    internal static bool TryResolveGitHubAppClientId(
        string? environmentValue,
        IEnumerable<string> configurationPaths,
        out string clientId)
    {
        clientId = string.Empty;
        if (!string.IsNullOrWhiteSpace(environmentValue))
            return TryParseGitHubAppClientId(environmentValue, out clientId);
        return TryReadFirstConfiguration(configurationPaths, out var configuration) &&
            TryParseGitHubAppClientId(configuration.GitHubAppClientId, out clientId);
    }

    internal static bool TryParseGitHubAppClientId(string? value, out string clientId)
    {
        clientId = string.Empty;
        if (!GitHubAppDeviceClient.IsValidClientId(value)) return false;
        clientId = value!;
        return true;
    }

    internal static bool TryParseSignalingEndpoint(string? value, out Uri endpoint)
    {
        endpoint = null!;
        if (string.IsNullOrWhiteSpace(value) || value.Length > 512 || value.Any(char.IsControl) ||
            !Uri.TryCreate(value, UriKind.Absolute, out var candidate) ||
            !string.Equals(candidate.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            !candidate.IsDefaultPort ||
            !string.IsNullOrEmpty(candidate.UserInfo) ||
            !string.IsNullOrEmpty(candidate.Query) ||
            !string.IsNullOrEmpty(candidate.Fragment) ||
            candidate.AbsolutePath is not ("" or "/") ||
            !candidate.IdnHost.EndsWith(".workers.dev", StringComparison.OrdinalIgnoreCase) ||
            candidate.IdnHost.Length <= ".workers.dev".Length)
        {
            return false;
        }

        endpoint = new Uri($"https://{candidate.IdnHost.ToLowerInvariant()}", UriKind.Absolute);
        return true;
    }

    internal static bool TryParseGitHubRepository(
        string? value,
        out string owner,
        out string repository)
    {
        owner = string.Empty;
        repository = string.Empty;
        if (string.IsNullOrWhiteSpace(value) || value.Length > 201 || value.Any(char.IsControl))
        {
            return false;
        }

        var parts = value.Split('/', StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || !IsGitHubName(parts[0]) || !IsGitHubName(parts[1]))
        {
            return false;
        }

        owner = parts[0];
        repository = parts[1];
        return true;
    }

    private static IEnumerable<string> CandidatePaths()
    {
        // The per-user file intentionally wins over a package-wide file.
        yield return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FPVChaseAndTag",
            FileName);
        yield return Path.Combine(AppContext.BaseDirectory, FileName);
    }

    private static bool TryReadFirstConfiguration(
        IEnumerable<string> paths,
        out PublicServicesDocument configuration)
    {
        configuration = default;
        foreach (var path in paths)
        {
            FileInfo info;
            try
            {
                info = new FileInfo(path);
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
            {
                continue;
            }

            if (!info.Exists)
            {
                continue;
            }

            if (info.Length is <= 0 or > MaximumConfigurationBytes)
            {
                continue;
            }

            try
            {
                var bytes = File.ReadAllBytes(info.FullName);
                if (bytes.Length is <= 0 or > MaximumConfigurationBytes || !TryParseDocument(bytes, out configuration))
                {
                    continue;
                }
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                continue;
            }
        }

        return false;
    }

    private static bool TryParseDocument(ReadOnlyMemory<byte> bytes, out PublicServicesDocument configuration)
    {
        configuration = default;
        try
        {
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 4,
            });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            int? schemaVersion = null;
            string? signalingEndpoint = null;
            string? githubRepository = null;
            string? githubAppClientId = null;
            string? updateSignerSha256 = null;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!seen.Add(property.Name))
                {
                    return false;
                }

                switch (property.Name)
                {
                    case "schemaVersion" when property.Value.TryGetInt32(out var parsedSchema):
                        schemaVersion = parsedSchema;
                        break;
                    case "signalingEndpoint" when property.Value.ValueKind is JsonValueKind.String or JsonValueKind.Null:
                        signalingEndpoint = property.Value.ValueKind == JsonValueKind.Null ? null : property.Value.GetString();
                        break;
                    case "githubRepository" when property.Value.ValueKind is JsonValueKind.String or JsonValueKind.Null:
                        githubRepository = property.Value.ValueKind == JsonValueKind.Null ? null : property.Value.GetString();
                        break;
                    case "githubAppClientId" when property.Value.ValueKind is JsonValueKind.String or JsonValueKind.Null:
                        githubAppClientId = property.Value.ValueKind == JsonValueKind.Null ? null : property.Value.GetString();
                        break;
                    case "updateSignerSha256" when property.Value.ValueKind is JsonValueKind.String or JsonValueKind.Null:
                        updateSignerSha256 = property.Value.ValueKind == JsonValueKind.Null ? null : property.Value.GetString();
                        break;
                    default:
                        return false;
                }
            }

            if (schemaVersion != 1)
            {
                return false;
            }

            configuration = new PublicServicesDocument(signalingEndpoint, githubRepository, githubAppClientId, updateSignerSha256);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool IsGitHubName(string value) =>
        value.Length is >= 1 and <= 100 &&
        value is not "." and not ".." &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.');

    private readonly record struct PublicServicesDocument(
        string? SignalingEndpoint,
        string? GitHubRepository,
        string? GitHubAppClientId,
        string? UpdateSignerSha256);
}
