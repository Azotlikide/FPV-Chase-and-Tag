using System.Net;
using System.Security.Cryptography;
using System.Text;
using FPVChaseAndTag.Updates;

partial class Program
{
    static async Task InstallerDownloadVerifiesIntegrity()
    {
        var payload = Encoding.UTF8.GetBytes(new string('A', 4096));
        var release = CreateReleaseInfo(payload);
        var client = new GitHubReleaseClient(
            new HttpClient(new StubHandler(_ => BinaryResponse(payload))),
            ApplicationUpdateConfiguration.FromRepository("owner/repo"));
        var root = NewTemporaryDirectory();
        try
        {
            var predictablePartial = Path.Combine(root, "FPVChaseAndTag-Setup.exe.partial");
            await File.WriteAllTextAsync(predictablePartial, "unrelated-existing-file");
            var result = await client.DownloadInstallerAsync(release, root);
            if (!result.Succeeded)
                throw new InvalidOperationException($"Expected verified installer download: {result.TechnicalReason}");
            EqualBytes(payload, await File.ReadAllBytesAsync(result.InstallerPath!));
            Equal("unrelated-existing-file", await File.ReadAllTextAsync(predictablePartial));
            Equal(0, Directory.EnumerateFiles(root, "*.partial-*").Count());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    static async Task InstallerRedirectsAreAllowlisted()
    {
        var payload = Encoding.UTF8.GetBytes(new string('R', 4096));
        var release = CreateReleaseInfo(payload);
        var allowedHandler = new StubHandler(request =>
        {
            if (request.RequestUri!.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
            {
                var redirect = new HttpResponseMessage(HttpStatusCode.Found);
                redirect.Headers.Location = new Uri(
                    "https://release-assets.githubusercontent.com/github-production-release-asset/setup.exe");
                return redirect;
            }
            return BinaryResponse(payload);
        });
        var allowedClient = new GitHubReleaseClient(
            new HttpClient(allowedHandler),
            ApplicationUpdateConfiguration.FromRepository("owner/repo"));
        var allowedRoot = NewTemporaryDirectory();
        try
        {
            var result = await allowedClient.DownloadInstallerAsync(release, allowedRoot);
            True(result.Succeeded);
            Equal(2, allowedHandler.RequestCount);
        }
        finally
        {
            Directory.Delete(allowedRoot, recursive: true);
        }

        var refusedHandler = new StubHandler(_ =>
        {
            var redirect = new HttpResponseMessage(HttpStatusCode.Found);
            redirect.Headers.Location = new Uri("https://updates.example.invalid/setup.exe");
            return redirect;
        });
        var refusedClient = new GitHubReleaseClient(
            new HttpClient(refusedHandler),
            ApplicationUpdateConfiguration.FromRepository("owner/repo"));
        var refusedRoot = NewTemporaryDirectory();
        try
        {
            var result = await refusedClient.DownloadInstallerAsync(release, refusedRoot);
            False(result.Succeeded);
            Equal(1, refusedHandler.RequestCount);
            Equal(0, Directory.EnumerateFiles(refusedRoot).Count());
        }
        finally
        {
            Directory.Delete(refusedRoot, recursive: true);
        }
    }

    static async Task InvalidInstallerHashIsRejected()
    {
        var payload = Encoding.UTF8.GetBytes(new string('B', 4096));
        var release = CreateReleaseInfo(payload) with { AssetSha256 = new string('0', 64) };
        var client = new GitHubReleaseClient(
            new HttpClient(new StubHandler(_ => BinaryResponse(payload))),
            ApplicationUpdateConfiguration.FromRepository("owner/repo"));
        var root = NewTemporaryDirectory();
        try
        {
            var result = await client.DownloadInstallerAsync(release, root);
            False(result.Succeeded);
            Equal(0, Directory.EnumerateFiles(root, "*.partial-*").Count());
            False(File.Exists(Path.Combine(root, "FPVChaseAndTag-Setup.exe")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    static Task UnsignedInstallerIsRejected()
    {
        var root = NewTemporaryDirectory();
        try
        {
            var path = Path.Combine(root, "unsigned.exe");
            File.WriteAllBytes(path, Encoding.UTF8.GetBytes("not-an-authenticode-image"));
            False(InstallerAuthenticodeVerifier.IsTrusted(path));
            False(InstallerAuthenticodeVerifier.IsTrusted(Path.Combine(root, "missing.exe")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
        return Task.CompletedTask;
    }

    static Task SignerCertificatePinsAreStrict()
    {
        True(InstallerAuthenticodeVerifier.TryNormalizeCertificateSha256(new string('a', 64), out var normalized));
        Equal(new string('A', 64), normalized);
        False(InstallerAuthenticodeVerifier.TryNormalizeCertificateSha256(new string('G', 64), out _));
        False(InstallerAuthenticodeVerifier.TryNormalizeCertificateSha256(new string('A', 63), out _));
        False(InstallerAuthenticodeVerifier.IsTrusted("missing.exe", new string('A', 64)));
        return Task.CompletedTask;
    }

    static Task AuthenticodeRevocationPolicyIsFailClosed()
    {
        var policy = InstallerAuthenticodeVerifier.GetWinTrustPolicyForTest();
        Equal(1U, policy.RevocationChecks);
        True((policy.ProviderFlags & 0x00000080U) != 0);
        True((policy.ProviderFlags & 0x00000100U) != 0);
        False((policy.ProviderFlags & 0x00000010U) != 0);
        return Task.CompletedTask;
    }

}
