using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FPVChaseAndTag.Updates;

namespace FPVChaseAndTag.App.Services;

internal static class GitHubUpdateCredentials
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("FPVChaseAndTag.GitHubAppUserAccess.v1");

    public static GitHubAppTokens? Load()
    {
        try
        {
            var path = GetPath();
            var info = new FileInfo(path);
            if (!info.Exists || info.Length is <= 0 or > 4096) return null;
            var encrypted = File.ReadAllBytes(path);
            var plain = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
            try
            {
                var tokens = JsonSerializer.Deserialize<GitHubAppTokens>(plain);
                return IsValid(tokens) ? tokens : null;
            }
            finally { CryptographicOperations.ZeroMemory(plain); }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           CryptographicException or JsonException)
        {
            return null;
        }
    }

    public static bool Save(GitHubAppTokens tokens)
    {
        if (!IsValid(tokens)) return false;
        try
        {
            var path = GetPath();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var plain = JsonSerializer.SerializeToUtf8Bytes(tokens);
            byte[] encrypted;
            try { encrypted = ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser); }
            finally { CryptographicOperations.ZeroMemory(plain); }
            var temporary = path + ".tmp";
            File.WriteAllBytes(temporary, encrypted);
            File.Move(temporary, path, overwrite: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return false;
        }
    }

    public static void Delete()
    {
        try { File.Delete(GetPath()); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
    }

    private static bool IsValid(GitHubAppTokens? tokens) =>
        tokens is not null &&
        GitHubAppDeviceClient.IsToken(tokens.AccessToken, "ghu_") &&
        GitHubAppDeviceClient.IsToken(tokens.RefreshToken, "ghr_") &&
        tokens.AccessExpiresUtc < tokens.RefreshExpiresUtc;

    private static string GetPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FPVChaseAndTag", "github-update-credential.dat");
}
