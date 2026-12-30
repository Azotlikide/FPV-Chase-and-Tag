using System.Net;
using System.Security.Cryptography;
using System.Text;
using FPVChaseAndTag.Updates;

partial class Program
{
    static Task VersionComparisonIsDeterministic()
    {
        True(ApplicationVersion.TryParse("v1.2.3", out var stable));
        True(ApplicationVersion.TryParse("1.2.3-beta.2", out var preview));
        True(ApplicationVersion.TryParse("1.2.4", out var next));
        True(stable.CompareTo(preview) > 0);
        True(next.CompareTo(stable) > 0);
        False(ApplicationVersion.TryParse("1.2", out _));
        False(ApplicationVersion.TryParse("9999.0.0", out _));
        return Task.CompletedTask;
    }

    static Task ConfigurationRejectsHostileValues()
    {
        False(ApplicationUpdateConfiguration.FromRepository("owner/repo/extra").IsConfigured);
        False(ApplicationUpdateConfiguration.FromRepository("../owner/repo").IsConfigured);
        False(new ApplicationUpdateConfiguration("owner", "repo", "../setup.exe").IsConfigured);
        True(ApplicationUpdateConfiguration.FromRepository("owner/repo").IsConfigured);
        return Task.CompletedTask;
    }

    static async Task DisabledUpdaterDoesNotConnect()
    {
        var handler = new StubHandler(_ => throw new InvalidOperationException("Network must not be used."));
        var client = new GitHubReleaseClient(new HttpClient(handler), ApplicationUpdateConfiguration.Disabled);
        var result = await client.CheckLatestAsync(new ApplicationVersion(1, 0, 0));
        Equal(ApplicationUpdateState.NotConfigured, result.State);
        Equal(0, handler.RequestCount);
    }

    static async Task NewerStableReleaseIsSelected()
    {
        var payload = Encoding.UTF8.GetBytes("installer");
        var client = CreateClient(ReleaseResponse("v1.2.0", payload));
        var result = await client.CheckLatestAsync(new ApplicationVersion(1, 1, 9));
        Equal(ApplicationUpdateState.Available, result.State);
        Equal("1.2.0", result.Release?.Version.ToString());
        Equal(Convert.ToHexString(SHA256.HashData(payload)), result.Release?.AssetSha256);
    }

    static async Task PreviewReleaseIsRejected()
    {
        var payload = Encoding.UTF8.GetBytes("installer");
        var client = CreateClient(ReleaseResponse("v1.2.0-beta.1", payload, prerelease: true));
        var result = await client.CheckLatestAsync(new ApplicationVersion(1, 1, 0));
        Equal(ApplicationUpdateState.InvalidRelease, result.State);
    }

    static async Task ReleaseRequiresDigest()
    {
        var payload = Encoding.UTF8.GetBytes("installer");
        var json = ReleaseResponse("v1.2.0", payload).Replace(
            $"\"digest\":\"sha256:{Convert.ToHexString(SHA256.HashData(payload))}\",",
            string.Empty,
            StringComparison.Ordinal);
        var client = CreateClient(json);
        var result = await client.CheckLatestAsync(new ApplicationVersion(1, 1, 0));
        Equal(ApplicationUpdateState.InvalidRelease, result.State);
    }

    static async Task CurrentReleaseIsUpToDate()
    {
        var client = CreateClient(ReleaseResponse("v1.0.0", Encoding.UTF8.GetBytes("installer")));
        var result = await client.CheckLatestAsync(new ApplicationVersion(1, 0, 0));
        Equal(ApplicationUpdateState.UpToDate, result.State);
        Equal("1.0.0", result.Release?.Version.ToString());
    }

    static async Task PortableReleaseIsSelected()
    {
        var payload = Encoding.UTF8.GetBytes("portable archive");
        var assetName = "FPVChaseAndTag-1.2.0-win-x64.zip";
        var client = new GitHubReleaseClient(
            new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(ReleaseResponse("v1.2.0", payload, assetName: assetName)),
            })),
            ApplicationUpdateConfiguration.FromRepository(
                "owner/repo",
                ApplicationUpdateConfiguration.PortableAssetTemplate));
        var result = await client.CheckLatestAsync(new ApplicationVersion(1, 1, 0));
        Equal(ApplicationUpdateState.Available, result.State);
        Equal(assetName, result.Release?.AssetName);
    }

    static async Task OlderBetaReleaseDoesNotDowngrade()
    {
        var payload = Encoding.UTF8.GetBytes("portable archive");
        var client = new GitHubReleaseClient(
            new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(ReleaseResponse(
                    "v0.6.0-beta.2",
                    payload,
                    assetName: "FPVChaseAndTag-0.6.0-beta.2-win-x64.zip")),
            })),
            ApplicationUpdateConfiguration.FromRepository(
                "owner/repo",
                ApplicationUpdateConfiguration.PortableAssetTemplate));
        var result = await client.CheckLatestAsync(new ApplicationVersion(0, 6, 0));
        Equal(ApplicationUpdateState.UpToDate, result.State);
        Equal("0.6.0-beta.2", result.Release?.Version.ToString());
    }

    static async Task RateLimitIsBounded()
    {
        var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromMinutes(1));
        var client = new GitHubReleaseClient(
            new HttpClient(new StubHandler(_ => response)),
            ApplicationUpdateConfiguration.FromRepository("owner/repo"));
        var result = await client.CheckLatestAsync(new ApplicationVersion(1, 0, 0));
        Equal(ApplicationUpdateState.RateLimited, result.State);
        True(result.RetryAfterUtc.HasValue);
    }

}
