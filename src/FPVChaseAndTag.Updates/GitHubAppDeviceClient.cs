using System.Net.Http.Headers;
using System.Text.Json;

namespace FPVChaseAndTag.Updates;

public sealed record GitHubDeviceChallenge(
    string DeviceCode,
    string UserCode,
    Uri VerificationUri,
    DateTimeOffset ExpiresUtc,
    TimeSpan PollInterval);

public sealed record GitHubAppTokens(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset AccessExpiresUtc,
    DateTimeOffset RefreshExpiresUtc);

public sealed class GitHubAppDeviceClient(HttpClient httpClient, string clientId)
{
    private static readonly Uri DeviceCodeUri = new("https://github.com/login/device/code");
    private static readonly Uri AccessTokenUri = new("https://github.com/login/oauth/access_token");
    private const int MaximumResponseBytes = 16 * 1024;

    public bool IsConfigured => IsValidClientId(clientId);

    public static bool IsValidClientId(string? value) =>
        value is { Length: >= 5 and <= 128 } &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-');

    public async Task<GitHubDeviceChallenge?> StartAsync(CancellationToken cancellationToken = default)
    {
        if (!IsConfigured) return null;
        using var document = await PostAsync(DeviceCodeUri, new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["scope"] = "offline_access",
        }, cancellationToken).ConfigureAwait(false);
        var root = document.RootElement;
        if (!ReadString(root, "device_code", 256, out var deviceCode) ||
            !ReadString(root, "user_code", 32, out var userCode) ||
            !ReadString(root, "verification_uri", 256, out var verificationUrl) ||
            !Uri.TryCreate(verificationUrl, UriKind.Absolute, out var verificationUri) ||
            verificationUri != new Uri("https://github.com/login/device") ||
            !ReadSeconds(root, "expires_in", 60, 1200, out var expires) ||
            !ReadSeconds(root, "interval", 1, 60, out var interval))
            return null;
        return new(deviceCode, userCode, verificationUri,
            DateTimeOffset.UtcNow.AddSeconds(expires), TimeSpan.FromSeconds(interval));
    }

    public async Task<GitHubAppTokens?> CompleteAsync(
        GitHubDeviceChallenge challenge,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        var interval = challenge.PollInterval;
        while (DateTimeOffset.UtcNow < challenge.ExpiresUtc)
        {
            await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
            using var document = await PostAsync(AccessTokenUri, new Dictionary<string, string>
            {
                ["client_id"] = clientId,
                ["device_code"] = challenge.DeviceCode,
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
            }, cancellationToken).ConfigureAwait(false);
            if (TryReadTokens(document.RootElement, out var tokens)) return tokens;
            if (!ReadString(document.RootElement, "error", 64, out var error)) return null;
            if (error == "authorization_pending") continue;
            if (error == "slow_down")
            {
                interval += TimeSpan.FromSeconds(5);
                continue;
            }
            return null;
        }
        return null;
    }

    public async Task<GitHubAppTokens?> RefreshAsync(
        string refreshToken,
        CancellationToken cancellationToken = default)
    {
        if (!IsConfigured || !IsToken(refreshToken, "ghr_")) return null;
        using var document = await PostAsync(AccessTokenUri, new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
        }, cancellationToken).ConfigureAwait(false);
        return TryReadTokens(document.RootElement, out var tokens) ? tokens : null;
    }

    private async Task<JsonDocument> PostAsync(
        Uri uri,
        Dictionary<string, string> form,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var request = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = new FormUrlEncodedContent(form),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.UserAgent.ParseAdd("FPVChaseAndTag-Updater/1.0");
        using var response = await httpClient.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is > MaximumResponseBytes)
            throw new InvalidDataException("GitHub authentication response is too large.");
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        await using var bounded = new BoundedResponseStream(stream, MaximumResponseBytes);
        return await JsonDocument.ParseAsync(bounded,
            new JsonDocumentOptions { MaxDepth = 8 }, timeout.Token).ConfigureAwait(false);
    }

    private static bool TryReadTokens(JsonElement root, out GitHubAppTokens tokens)
    {
        tokens = null!;
        if (!ReadString(root, "access_token", 256, out var access) || !IsToken(access, "ghu_") ||
            !ReadString(root, "refresh_token", 256, out var refresh) || !IsToken(refresh, "ghr_") ||
            !ReadString(root, "token_type", 16, out var type) || type != "bearer" ||
            !ReadSeconds(root, "expires_in", 60, 86400, out var accessSeconds) ||
            !ReadSeconds(root, "refresh_token_expires_in", 60, 20000000, out var refreshSeconds))
            return false;
        var now = DateTimeOffset.UtcNow;
        tokens = new(access, refresh, now.AddSeconds(accessSeconds), now.AddSeconds(refreshSeconds));
        return true;
    }

    public static bool IsToken(string? token, string prefix) =>
        token is { Length: >= 20 and <= 256 } &&
        token.StartsWith(prefix, StringComparison.Ordinal) &&
        token.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    private static bool ReadString(JsonElement root, string name, int limit, out string value)
    {
        value = string.Empty;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(name, out var field) ||
            field.ValueKind != JsonValueKind.String) return false;
        value = field.GetString() ?? string.Empty;
        return value.Length is > 0 && value.Length <= limit && !value.Any(char.IsControl);
    }

    private static bool ReadSeconds(JsonElement root, string name, int min, int max, out int seconds)
    {
        seconds = 0;
        return root.TryGetProperty(name, out var field) && field.TryGetInt32(out seconds) &&
            seconds >= min && seconds <= max;
    }

    private sealed class BoundedResponseStream(Stream inner, long limit) : Stream
    {
        private long _read;
        public override bool CanRead => true;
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
        private void Track(int count)
        {
            _read += count;
            if (_read > limit) throw new InvalidDataException("GitHub authentication response is too large.");
        }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
