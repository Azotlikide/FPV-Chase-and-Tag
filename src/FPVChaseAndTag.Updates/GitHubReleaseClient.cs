using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace FPVChaseAndTag.Updates;

public sealed class GitHubReleaseClient
{
    internal const string LauncherNotesStartMarker = "<!-- FPVCT-LAUNCHER-NOTES-V1:START -->";
    internal const string LauncherNotesEndMarker = "<!-- FPVCT-LAUNCHER-NOTES-V1:END -->";
    public const long MaximumReleaseResponseBytes = 1024 * 1024;
    public const long MaximumInstallerBytes = 512L * 1024 * 1024;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(15);
    private const int MaximumRedirects = 5;
    private readonly HttpClient _httpClient;
    private readonly ApplicationUpdateConfiguration _configuration;

    public GitHubReleaseClient(HttpClient httpClient, ApplicationUpdateConfiguration configuration)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
    }

    public async Task<ApplicationUpdateCheckResult> CheckLatestAsync(
        ApplicationVersion currentVersion,
        string? accessToken = null,
        CancellationToken cancellationToken = default)
    {
        if (!_configuration.IsConfigured)
        {
            return new(ApplicationUpdateState.NotConfigured);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RequestTimeout);
        try
        {
            using var response = await SendWithAllowedRedirectsAsync(
                _configuration.LatestReleaseUri,
                metadataRequest: true,
                authenticatedAssetRequest: false,
                accessToken: accessToken,
                cancellationToken: timeout.Token).ConfigureAwait(false);

            var exhausted = response.Headers.TryGetValues("X-RateLimit-Remaining", out var remaining) &&
                remaining.Any(value => string.Equals(value, "0", StringComparison.Ordinal));
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.NotFound ||
                (response.StatusCode == HttpStatusCode.Forbidden && !string.IsNullOrEmpty(accessToken) && !exhausted))
                return new(ApplicationUpdateState.AuthenticationRequired);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            {
                return new(
                    ApplicationUpdateState.RateLimited,
                    RetryAfterUtc: ReadRetryAfter(response));
            }
            if (!response.IsSuccessStatusCode)
            {
                return new(ApplicationUpdateState.Offline, TechnicalReason: $"github-http-{(int)response.StatusCode}");
            }
            if (response.Content.Headers.ContentLength is > MaximumReleaseResponseBytes)
            {
                return new(ApplicationUpdateState.InvalidRelease, TechnicalReason: "release-response-too-large");
            }

            await using var rawStream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            await using var boundedStream = new BoundedReadStream(rawStream, MaximumReleaseResponseBytes);
            using var document = await JsonDocument.ParseAsync(
                boundedStream,
                new JsonDocumentOptions { MaxDepth = 24 },
                timeout.Token).ConfigureAwait(false);
            var release = ParseRelease(document.RootElement, !string.IsNullOrEmpty(accessToken));
            if (release is null)
            {
                return new(ApplicationUpdateState.InvalidRelease, TechnicalReason: "release-metadata-invalid");
            }
            return release.Version.CompareTo(currentVersion) > 0
                ? new(ApplicationUpdateState.Available, release)
                : new(ApplicationUpdateState.UpToDate, release);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(ApplicationUpdateState.Offline, TechnicalReason: "github-timeout");
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException)
        {
            return new(ApplicationUpdateState.Offline, TechnicalReason: "github-unavailable");
        }
    }

    public async Task<ApplicationUpdateDownloadResult> DownloadInstallerAsync(
        ApplicationReleaseInfo release,
        string destinationDirectory,
        IProgress<double>? progress = null,
        string? accessToken = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(release);
        if (!IsAllowedDownloadUri(release.DownloadUri) ||
            release.AssetBytes is <= 0 or > MaximumInstallerBytes ||
            !IsSha256(release.AssetSha256) ||
            !string.Equals(release.AssetName, _configuration.AssetNameFor(release.Version), StringComparison.Ordinal) ||
            !IsReleaseDownloadUri(release) ||
            (release.RequiresAuthentication && (release.AssetId <= 0 || string.IsNullOrEmpty(accessToken))))
        {
            return new(false, TechnicalReason: "installer-metadata-invalid");
        }

        var root = Path.GetFullPath(destinationDirectory);
        Directory.CreateDirectory(root);
        var finalPath = Path.GetFullPath(Path.Combine(root, release.AssetName));
        if (!finalPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return new(false, TechnicalReason: "installer-path-invalid");
        }
        var partialPath = finalPath + $".partial-{Guid.NewGuid():N}";

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(DownloadTimeout);
            using var response = await GetAssetResponseAsync(release, accessToken, timeout.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is long contentLength && contentLength != release.AssetBytes)
            {
                return new(false, TechnicalReason: "installer-size-header-mismatch");
            }

            await using var input = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            await using var output = new FileStream(
                partialPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                64 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan | FileOptions.WriteThrough);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[64 * 1024];
            long total = 0;
            while (true)
            {
                var count = await input.ReadAsync(buffer, timeout.Token).ConfigureAwait(false);
                if (count == 0) break;
                total += count;
                if (total > release.AssetBytes || total > MaximumInstallerBytes)
                {
                    return new(false, TechnicalReason: "installer-download-too-large");
                }
                hash.AppendData(buffer, 0, count);
                await output.WriteAsync(buffer.AsMemory(0, count), timeout.Token).ConfigureAwait(false);
                progress?.Report(Math.Clamp((double)total / release.AssetBytes, 0d, 1d));
            }
            await output.FlushAsync(timeout.Token).ConfigureAwait(false);
            await output.DisposeAsync().ConfigureAwait(false);
            if (total != release.AssetBytes)
            {
                return new(false, TechnicalReason: "installer-size-mismatch");
            }
            var actualHash = Convert.ToHexString(hash.GetHashAndReset());
            if (!CryptographicOperations.FixedTimeEquals(
                    Convert.FromHexString(actualHash),
                    Convert.FromHexString(release.AssetSha256)))
            {
                return new(false, TechnicalReason: "installer-hash-mismatch");
            }

            File.Move(partialPath, finalPath, overwrite: true);
            progress?.Report(1d);
            return new(true, finalPath);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new(false, TechnicalReason: "installer-download-timeout");
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or UnauthorizedAccessException)
        {
            return new(false, TechnicalReason: $"installer-download-failed:{exception.GetType().Name}");
        }
        finally
        {
            try
            {
                if (File.Exists(partialPath)) File.Delete(partialPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A stale bounded partial file is harmless and can be cleaned on the next run.
            }
        }
    }

    private async Task<HttpResponseMessage> SendWithAllowedRedirectsAsync(
        Uri initialUri,
        bool metadataRequest,
        bool authenticatedAssetRequest,
        string? accessToken,
        CancellationToken cancellationToken)
    {
        var currentUri = initialUri;
        for (var redirect = 0; redirect <= MaximumRedirects; redirect++)
        {
            var isAuthenticatedAssetEntry = authenticatedAssetRequest && redirect == 0;
            if (!IsAllowedRequestUri(currentUri, metadataRequest, isAuthenticatedAssetEntry))
            {
                throw new HttpRequestException("The updater refused a non-allowlisted redirect target.");
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, currentUri);
            request.Headers.UserAgent.ParseAdd("FPVChaseAndTag-Updater/1.0");
            if (metadataRequest)
            {
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
                request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
            }
            else if (isAuthenticatedAssetEntry)
            {
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/octet-stream"));
                request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
            }
            if (redirect == 0 && !string.IsNullOrEmpty(accessToken) &&
                (metadataRequest || isAuthenticatedAssetEntry))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            }

            var response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);
            if (!IsRedirect(response.StatusCode))
            {
                return response;
            }

            var location = response.Headers.Location;
            response.Dispose();
            if (location is null || redirect == MaximumRedirects)
            {
                throw new HttpRequestException("The updater received an invalid redirect chain.");
            }
            currentUri = location.IsAbsoluteUri ? location : new Uri(currentUri, location);
        }

        throw new HttpRequestException("The updater redirect limit was exceeded.");
    }

    private ApplicationReleaseInfo? ParseRelease(JsonElement root, bool authenticated)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !TryReadBoolean(root, "draft", out var draft) || draft ||
            !TryReadBoolean(root, "prerelease", out var prerelease) || prerelease ||
            !TryReadString(root, "tag_name", 96, out var tag) ||
            !ApplicationVersion.TryParse(tag, out var version) ||
            !TryReadHttpsUri(root, "html_url", "github.com", out var releasePage) ||
            !string.Equals(
                releasePage.AbsolutePath,
                $"/{_configuration.RepositoryOwner}/{_configuration.RepositoryName}/releases/tag/{Uri.EscapeDataString(tag)}",
                StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrEmpty(releasePage.Query) ||
            !string.IsNullOrEmpty(releasePage.Fragment) ||
            !root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array ||
            assets.GetArrayLength() > 128)
        {
            return null;
        }

        var expectedAssetName = _configuration.AssetNameFor(version);
        foreach (var asset in assets.EnumerateArray())
        {
            if (!TryReadString(asset, "name", 128, out var name) ||
                !string.Equals(name, expectedAssetName, StringComparison.Ordinal) ||
                !asset.TryGetProperty("size", out var sizeElement) ||
                !sizeElement.TryGetInt64(out var size) || size is <= 0 or > MaximumInstallerBytes ||
                !asset.TryGetProperty("id", out var idElement) ||
                !idElement.TryGetInt64(out var assetId) || assetId <= 0 ||
                !TryReadString(asset, "digest", 80, out var digest) ||
                !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ||
                !IsSha256(digest[7..]) ||
                !TryReadHttpsUri(asset, "browser_download_url", "github.com", out var downloadUri) ||
                !IsAllowedDownloadUri(downloadUri) ||
                !string.Equals(
                    downloadUri.AbsolutePath,
                    $"/{_configuration.RepositoryOwner}/{_configuration.RepositoryName}/releases/download/{Uri.EscapeDataString(tag)}/{Uri.EscapeDataString(name)}",
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            _ = TryReadString(root, "name", 256, out var title);
            _ = TryReadMultilineString(root, "body", 16_384, out var body);
            var releaseNotes = ParseReleaseNotes(body);
            return new ApplicationReleaseInfo(
                version,
                tag,
                string.IsNullOrWhiteSpace(title) ? tag : title,
                CreateCompactSummary(releaseNotes),
                releasePage,
                downloadUri,
                name,
                size,
                digest[7..].ToUpperInvariant(),
                assetId,
                authenticated,
                releaseNotes);
        }
        return null;
    }

    internal static ApplicationReleaseNotes? ParseReleaseNotes(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        var start = value.IndexOf(LauncherNotesStartMarker, StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }
        start += LauncherNotesStartMarker.Length;
        var end = value.IndexOf(LauncherNotesEndMarker, start, StringComparison.Ordinal);
        if (end < 0 || value.IndexOf(LauncherNotesStartMarker, start, StringComparison.Ordinal) >= 0 ||
            value.IndexOf(LauncherNotesEndMarker, end + LauncherNotesEndMarker.Length, StringComparison.Ordinal) >= 0)
        {
            return null;
        }

        var changes = new List<string>();
        var currentStatus = new List<string>();
        List<string>? active = null;
        foreach (var rawLine in value[start..end].Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
            {
                continue;
            }
            if (string.Equals(line, "## What changed", StringComparison.Ordinal))
            {
                active = changes;
                continue;
            }
            if (string.Equals(line, "## Current status", StringComparison.Ordinal))
            {
                active = currentStatus;
                continue;
            }
            if (active is null || !line.StartsWith("- ", StringComparison.Ordinal))
            {
                return null;
            }

            var item = NormalizeDisplayLine(line[2..]);
            if (item.Length is 0 or > 1_000 || active.Count >= 16)
            {
                return null;
            }
            active.Add(item);
        }

        if (changes.Count == 0 || currentStatus.Count == 0 ||
            changes.Sum(item => item.Length) + currentStatus.Sum(item => item.Length) > 12_000)
        {
            return null;
        }
        return new ApplicationReleaseNotes(changes.ToArray(), currentStatus.ToArray());
    }

    private static string CreateCompactSummary(ApplicationReleaseNotes? notes)
    {
        if (notes is null || notes.Changes.Count == 0)
        {
            return string.Empty;
        }
        var first = notes.Changes[0];
        return first.Length <= 600 ? first : first[..599] + "…";
    }

    private static string NormalizeDisplayLine(string value) => string.Join(
        ' ',
        value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static bool TryReadBoolean(JsonElement element, string property, out bool value)
    {
        value = false;
        if (!element.TryGetProperty(property, out var child) ||
            child.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return false;
        }
        value = child.GetBoolean();
        return true;
    }

    private static bool TryReadString(JsonElement element, string property, int maximumLength, out string value)
    {
        value = string.Empty;
        if (!element.TryGetProperty(property, out var child) || child.ValueKind != JsonValueKind.String)
        {
            return false;
        }
        value = child.GetString() ?? string.Empty;
        return value.Length <= maximumLength && !value.Any(char.IsControl);
    }

    private static bool TryReadMultilineString(
        JsonElement element,
        string property,
        int maximumLength,
        out string value)
    {
        value = string.Empty;
        if (!element.TryGetProperty(property, out var child) || child.ValueKind != JsonValueKind.String)
        {
            return false;
        }
        value = child.GetString() ?? string.Empty;
        return value.Length <= maximumLength && value.All(character =>
            !char.IsControl(character) || character is '\r' or '\n' or '\t');
    }

    private static bool TryReadHttpsUri(JsonElement element, string property, string expectedHost, out Uri uri)
    {
        uri = null!;
        if (!TryReadString(element, property, 2048, out var value) ||
            !Uri.TryCreate(value, UriKind.Absolute, out var parsedUri) ||
            parsedUri.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(parsedUri.Host, expectedHost, StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrEmpty(parsedUri.UserInfo) ||
            parsedUri.Port != 443)
        {
            return false;
        }

        uri = parsedUri;
        return true;
    }

    private static bool IsAllowedDownloadUri(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps &&
        string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase) &&
        string.IsNullOrEmpty(uri.UserInfo) &&
        string.IsNullOrEmpty(uri.Query) &&
        string.IsNullOrEmpty(uri.Fragment) &&
        uri.Port == 443;

    private Task<HttpResponseMessage> GetAssetResponseAsync(
        ApplicationReleaseInfo release,
        string? accessToken,
        CancellationToken cancellationToken)
    {
        var uri = release.RequiresAuthentication
            ? new Uri($"https://api.github.com/repos/{Uri.EscapeDataString(_configuration.RepositoryOwner)}/{Uri.EscapeDataString(_configuration.RepositoryName)}/releases/assets/{release.AssetId}")
            : release.DownloadUri;
        return SendWithAllowedRedirectsAsync(
            uri,
            metadataRequest: false,
            authenticatedAssetRequest: release.RequiresAuthentication,
            accessToken: accessToken,
            cancellationToken: cancellationToken);
    }

    private bool IsReleaseDownloadUri(ApplicationReleaseInfo release) =>
        IsAllowedDownloadUri(release.DownloadUri) && string.Equals(
            release.DownloadUri.AbsolutePath,
            $"/{_configuration.RepositoryOwner}/{_configuration.RepositoryName}/releases/download/{Uri.EscapeDataString(release.Tag)}/{Uri.EscapeDataString(release.AssetName)}",
            StringComparison.OrdinalIgnoreCase);

    private static bool IsAllowedRequestUri(
        Uri uri,
        bool metadataRequest,
        bool authenticatedAssetEntry)
    {
        if (uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo) || uri.Port != 443)
        {
            return false;
        }
        if (metadataRequest || authenticatedAssetEntry)
        {
            return string.Equals(uri.Host, "api.github.com", StringComparison.OrdinalIgnoreCase);
        }
        return uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
               uri.Host.Equals("objects.githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
               uri.Host.Equals("release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
               uri.Host.Equals("github-releases.githubusercontent.com", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsRedirect(HttpStatusCode statusCode) => statusCode is
        HttpStatusCode.MovedPermanently or
        HttpStatusCode.Found or
        HttpStatusCode.SeeOther or
        HttpStatusCode.TemporaryRedirect or
        HttpStatusCode.PermanentRedirect;

    private static bool IsSha256(string value) =>
        value.Length == 64 && value.All(Uri.IsHexDigit);

    private static DateTimeOffset? ReadRetryAfter(HttpResponseMessage response)
    {
        if (response.Headers.RetryAfter?.Date is DateTimeOffset date) return date;
        if (response.Headers.RetryAfter?.Delta is TimeSpan delta) return DateTimeOffset.UtcNow.Add(delta);
        if (response.Headers.TryGetValues("X-RateLimit-Reset", out var values) &&
            long.TryParse(values.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
        {
            try { return DateTimeOffset.FromUnixTimeSeconds(seconds); }
            catch (ArgumentOutOfRangeException) { return null; }
        }
        return null;
    }

    private sealed class BoundedReadStream(Stream inner, long maximumBytes) : Stream
    {
        private long _read;
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _read; set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = inner.Read(buffer, offset, count);
            Track(read);
            return read;
        }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            Track(read);
            return read;
        }
        private void Track(int read)
        {
            _read += read;
            if (_read > maximumBytes) throw new IOException("The response exceeded its configured bound.");
        }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
