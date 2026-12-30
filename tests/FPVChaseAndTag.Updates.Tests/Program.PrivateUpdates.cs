using System.Net;
using System.Text;
using FPVChaseAndTag.Updates;

partial class Program
{
    static async Task GitHubAppDeviceFlowIsBounded()
    {
        var access = "ghu_" + new string('a', 40);
        var refresh = "ghr_" + new string('b', 40);
        var requests = new List<string>();
        var handler = new StubHandler(request =>
        {
            requests.Add(request.RequestUri!.AbsolutePath);
            True(request.RequestUri.Scheme == "https" && request.RequestUri.Host == "github.com");
            True(request.Headers.Authorization is null);
            var response = request.RequestUri.AbsolutePath switch
            {
                "/login/device/code" => "{\"device_code\":\"device-secret\",\"user_code\":\"ABCD-1234\",\"verification_uri\":\"https://github.com/login/device\",\"expires_in\":900,\"interval\":5}",
                "/login/oauth/access_token" => $"{{\"access_token\":\"{access}\",\"refresh_token\":\"{refresh}\",\"token_type\":\"bearer\",\"expires_in\":28800,\"refresh_token_expires_in\":15897600}}",
                _ => throw new InvalidOperationException("Unexpected GitHub endpoint."),
            };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(response) };
        });
        var client = new GitHubAppDeviceClient(new HttpClient(handler), "Iv1.abcdef123456");
        var challenge = await client.StartAsync();
        Equal("ABCD-1234", challenge?.UserCode);
        var tokens = await client.RefreshAsync(refresh);
        Equal(access, tokens?.AccessToken);
        Equal(2, requests.Count);
        False(GitHubAppDeviceClient.IsToken("ghp_" + new string('a', 40), "ghu_"));
        False(new GitHubAppDeviceClient(new HttpClient(handler), "invalid client id").IsConfigured);
    }

    static async Task GitHubAppPollingWaitsForAuthorization()
    {
        var polls = 0;
        var handler = new StubHandler(request =>
        {
            Equal("/login/oauth/access_token", request.RequestUri?.AbsolutePath);
            polls++;
            var json = polls == 1
                ? "{\"error\":\"authorization_pending\"}"
                : $"{{\"access_token\":\"ghu_{new string('a', 40)}\",\"refresh_token\":\"ghr_{new string('b', 40)}\",\"token_type\":\"bearer\",\"expires_in\":28800,\"refresh_token_expires_in\":15897600}}";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) };
        });
        var client = new GitHubAppDeviceClient(new HttpClient(handler), "Iv1.abcdef123456");
        var challenge = new GitHubDeviceChallenge(
            "test-device-code",
            "ABCD-1234",
            new Uri("https://github.com/login/device"),
            DateTimeOffset.UtcNow.AddSeconds(5),
            TimeSpan.FromMilliseconds(1));
        var tokens = await client.CompleteAsync(challenge);
        Equal(2, polls);
        Equal("ghu_" + new string('a', 40), tokens?.AccessToken);
    }

    static async Task PrivateReleaseRequiresAuthentication()
    {
        var unauthorized = new GitHubReleaseClient(
            new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound))),
            ApplicationUpdateConfiguration.FromRepository("owner/repo"));
        var missing = await unauthorized.CheckLatestAsync(new ApplicationVersion(0, 7, 0));
        Equal(ApplicationUpdateState.AuthenticationRequired, missing.State);

        var payload = Encoding.UTF8.GetBytes("installer");
        var handler = new StubHandler(request =>
        {
            Equal("Bearer", request.Headers.Authorization?.Scheme);
            Equal("test_token_with_read_access_12345", request.Headers.Authorization?.Parameter);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(ReleaseResponse("v0.7.1", payload)),
            };
        });
        var client = new GitHubReleaseClient(
            new HttpClient(handler),
            ApplicationUpdateConfiguration.FromRepository("owner/repo"));
        var found = await client.CheckLatestAsync(
            new ApplicationVersion(0, 7, 0),
            "test_token_with_read_access_12345");
        Equal(ApplicationUpdateState.Available, found.State);
        True(found.Release!.RequiresAuthentication);
        Equal(123L, found.Release.AssetId);
    }

    static async Task PrivateAssetDownloadDoesNotForwardToken()
    {
        var payload = Encoding.UTF8.GetBytes("verified private release");
        var release = CreateReleaseInfo(payload) with { AssetId = 123, RequiresAuthentication = true };
        var handler = new StubHandler(request =>
        {
            if (request.RequestUri!.Host == "api.github.com")
            {
                Equal("Bearer", request.Headers.Authorization?.Scheme);
                Equal("test_token_with_read_access_12345", request.Headers.Authorization?.Parameter);
                Equal("application/octet-stream", request.Headers.Accept.Single().MediaType);
                Equal("/repos/owner/repo/releases/assets/123", request.RequestUri.AbsolutePath);
                var redirect = new HttpResponseMessage(HttpStatusCode.Redirect);
                redirect.Headers.Location = new Uri("https://release-assets.githubusercontent.com/verified.zip");
                return redirect;
            }

            Equal("release-assets.githubusercontent.com", request.RequestUri.Host);
            True(request.Headers.Authorization is null);
            return BinaryResponse(payload);
        });
        var client = new GitHubReleaseClient(
            new HttpClient(handler),
            ApplicationUpdateConfiguration.FromRepository("owner/repo"));
        var root = NewTemporaryDirectory();
        try
        {
            var result = await client.DownloadInstallerAsync(
                release,
                root,
                accessToken: "test_token_with_read_access_12345");
            True(result.Succeeded);
            EqualBytes(payload, await File.ReadAllBytesAsync(result.InstallerPath!));
            Equal(2, handler.RequestCount);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
