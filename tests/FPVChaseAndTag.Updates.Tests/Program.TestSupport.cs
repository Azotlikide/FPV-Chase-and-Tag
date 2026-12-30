using System.Net;
using System.Security.Cryptography;
using System.Text;
using FPVChaseAndTag.Updates;

partial class Program
{
    static GitHubReleaseClient CreateClient(string json) => new(
        new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        })),
        ApplicationUpdateConfiguration.FromRepository("owner/repo"));

    static string ReleaseResponse(
        string tag,
        byte[] payload,
        bool prerelease = false,
        string assetName = "FPVChaseAndTag-Setup.exe")
    {
        var hash = Convert.ToHexString(SHA256.HashData(payload));
        return $$"""
            {
              "tag_name":"{{tag}}",
              "name":"FPV Chase & Tag {{tag}}",
              "body":"A bounded release summary.",
              "draft":false,
              "prerelease":{{prerelease.ToString().ToLowerInvariant()}},
              "html_url":"https://github.com/owner/repo/releases/tag/{{tag}}",
              "assets":[{
                "id":123,
                "name":"{{assetName}}",
                "size":{{payload.Length}},
                "digest":"sha256:{{hash}}",
                "browser_download_url":"https://github.com/owner/repo/releases/download/{{tag}}/{{assetName}}"
              }]
            }
            """;
    }

    static ApplicationReleaseInfo CreateReleaseInfo(byte[] payload) => new(
        new ApplicationVersion(1, 1, 0),
        "v1.1.0",
        "FPV Chase & Tag v1.1.0",
        "Update",
        new Uri("https://github.com/owner/repo/releases/tag/v1.1.0"),
        new Uri("https://github.com/owner/repo/releases/download/v1.1.0/FPVChaseAndTag-Setup.exe"),
        "FPVChaseAndTag-Setup.exe",
        payload.LongLength,
        Convert.ToHexString(SHA256.HashData(payload)));

    static HttpResponseMessage BinaryResponse(byte[] payload) => new(HttpStatusCode.OK)
    {
        Content = new ByteArrayContent(payload),
    };

    static string NewTemporaryDirectory()
    {
        var root = Path.Combine(
            Directory.GetCurrentDirectory(),
            "artifacts",
            "tests",
            "application-update",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    static void True(bool condition)
    {
        if (!condition) throw new InvalidOperationException("Expected true.");
    }

    static void False(bool condition)
    {
        if (condition) throw new InvalidOperationException("Expected false.");
    }

    static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }

    static void EqualBytes(byte[] expected, byte[] actual)
    {
        if (!expected.AsSpan().SequenceEqual(actual))
            throw new InvalidOperationException("Byte arrays differ.");
    }

}
