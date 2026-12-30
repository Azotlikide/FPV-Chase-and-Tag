using System.IO;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace FPVChaseAndTag.App.Services;

internal sealed record SteamLocalProfile(string DisplayName, string? AvatarPath);

internal static class SteamDisplayNameProvider
{
    private const long MaximumLoginUsersBytes = 1_048_576;
    private const string FallbackDisplayName = "Pilot";
    private static readonly TimeSpan s_regexTimeout = TimeSpan.FromMilliseconds(100);
    private static readonly Regex s_userBlock = new(
        "\\\"(?<id>[0-9]{10,20})\\\"\\s*\\{(?<body>[^{}]{0,16384})\\}",
        RegexOptions.CultureInvariant,
        s_regexTimeout);
    private static readonly Regex s_personaName = new(
        "\\\"PersonaName\\\"\\s+\\\"(?<value>(?:\\\\.|[^\\\"\\\\]){1,256})\\\"",
        RegexOptions.CultureInvariant,
        s_regexTimeout);
    private static readonly Regex s_mostRecent = new(
        "\\\"MostRecent\\\"\\s+\\\"1\\\"",
        RegexOptions.CultureInvariant,
        s_regexTimeout);
    private static readonly Regex s_timestamp = new(
        "\\\"Timestamp\\\"\\s+\\\"(?<value>[0-9]{1,20})\\\"",
        RegexOptions.CultureInvariant,
        s_regexTimeout);

    public static SteamLocalProfile GetProfile() => TryGetProfile(out var profile)
        ? profile
        : new SteamLocalProfile(FallbackDisplayName, null);

    public static string GetDisplayName() => GetProfile().DisplayName;

    public static bool TryGetDisplayName(out string displayName)
    {
        if (TryGetProfile(out var profile))
        {
            displayName = profile.DisplayName;
            return true;
        }

        displayName = string.Empty;
        return false;
    }

    public static bool TryGetProfile(out SteamLocalProfile profile)
    {
        foreach (var root in DiscoverSteamRoots())
        {
            if (TryGetProfileFromLoginUsers(Path.Combine(root, "config", "loginusers.vdf"), out profile))
            {
                return true;
            }
        }

        profile = new SteamLocalProfile(string.Empty, null);
        return false;
    }

    internal static bool TryGetDisplayNameFromLoginUsers(string path, out string displayName)
    {
        if (TryGetProfileFromLoginUsers(path, out var profile))
        {
            displayName = profile.DisplayName;
            return true;
        }

        displayName = string.Empty;
        return false;
    }

    internal static bool TryGetProfileFromLoginUsers(string path, out SteamLocalProfile profile)
    {
        profile = new SteamLocalProfile(string.Empty, null);
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length is <= 0 or > MaximumLoginUsersBytes ||
                info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return false;
            }

            var candidates = new List<(string AccountId, string Name, bool MostRecent, long Timestamp, int Order)>();
            var content = File.ReadAllText(info.FullName);
            var order = 0;
            foreach (Match block in s_userBlock.Matches(content))
            {
                var accountId = block.Groups["id"].Value;
                var body = block.Groups["body"].Value;
                var nameMatch = s_personaName.Match(body);
                var name = nameMatch.Success ? Unescape(nameMatch.Groups["value"].Value) : null;
                if (!IsValid(name))
                {
                    order++;
                    continue;
                }

                var timestamp = 0L;
                var timestampMatch = s_timestamp.Match(body);
                if (timestampMatch.Success)
                {
                    _ = long.TryParse(
                        timestampMatch.Groups["value"].Value,
                        System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out timestamp);
                }
                candidates.Add((accountId, name!, s_mostRecent.IsMatch(body), timestamp, order++));
            }

            var selected = candidates
                .OrderByDescending(candidate => candidate.MostRecent)
                .ThenByDescending(candidate => candidate.Timestamp)
                .ThenBy(candidate => candidate.Order)
                .FirstOrDefault();
            if (!IsValid(selected.Name))
            {
                return false;
            }

            profile = new SteamLocalProfile(selected.Name, FindAvatarPath(info, selected.AccountId));
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           RegexMatchTimeoutException or ArgumentException)
        {
            return false;
        }
    }

    private static string? FindAvatarPath(FileInfo loginUsersFile, string accountId)
    {
        var configDirectory = loginUsersFile.Directory;
        if (configDirectory is null)
        {
            return null;
        }

        var cacheDirectory = Path.Combine(configDirectory.FullName, "avatarcache");
        foreach (var extension in new[] { ".png", ".jpg", ".jpeg" })
        {
            var candidate = new FileInfo(Path.Combine(cacheDirectory, accountId + extension));
            if (candidate.Exists && !candidate.Attributes.HasFlag(FileAttributes.ReparsePoint) &&
                !candidate.Attributes.HasFlag(FileAttributes.Directory))
            {
                return candidate.FullName;
            }
        }
        return null;
    }

    private static IEnumerable<string> DiscoverSteamRoots()
    {
        var roots = new List<string>();
        ReadRegistryPath(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath", roots);
        ReadRegistryPath(Registry.CurrentUser, @"Software\Valve\Steam", "InstallPath", roots);
        ReadRegistryPath(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", roots);
        ReadRegistryPath(Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath", roots);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrWhiteSpace(programFiles))
        {
            roots.Add(Path.Combine(programFiles, "Steam"));
        }

        return roots
            .Where(Path.IsPathFullyQualified)
            .Select(Path.GetFullPath)
            .Where(Directory.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static void ReadRegistryPath(RegistryKey hive, string keyName, string valueName, List<string> output)
    {
        try
        {
            using var key = hive.OpenSubKey(keyName, writable: false);
            if (key?.GetValue(valueName) is string value && !string.IsNullOrWhiteSpace(value))
            {
                output.Add(value.Replace('/', Path.DirectorySeparatorChar));
            }
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or SecurityException)
        {
        }
    }

    private static string? Unescape(string value)
    {
        var output = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (character != '\\')
            {
                output.Append(character);
                continue;
            }

            if (++index >= value.Length || value[index] is not ('\\' or '"'))
            {
                return null;
            }
            output.Append(value[index]);
        }
        return output.ToString().Trim();
    }

    private static bool IsValid(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 64 && !value.Any(char.IsControl);
}
