using System.Text.Json;

namespace FPVChaseAndTag.Telemetry;

public static class TelemetryPaths
{
    internal const string TelemetryFileName = "uncrashed-v2.bin";
    internal const string LegacyTelemetryFileName = "uncrashed-v1.bin";
    private const int MaximumManifestBytes = 1_048_576;

    public static string GetDataDirectory(string? localApplicationData = null) => Path.Combine(
        localApplicationData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FPVChaseAndTag",
        "Telemetry");

    public static string GetUncrashedTelemetryFile(string? localApplicationData = null)
    {
        var localRoot = localApplicationData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var fallback = Path.Combine(GetDataDirectory(localRoot), TelemetryFileName);
        var manifestPath = Path.Combine(localRoot, "FPVChaseAndTag", "Install", "install-manifest.json");

        try
        {
            if (!IsSafeDirectoryPath(Path.GetDirectoryName(manifestPath)!) ||
                (File.GetAttributes(manifestPath) & FileAttributes.ReparsePoint) != 0)
            {
                return fallback;
            }
            using var stream = new FileStream(manifestPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var length = stream.Length;
            if (length is <= 0 or > MaximumManifestBytes)
            {
                return fallback;
            }
            var bytes = new byte[(int)length];
            stream.ReadExactly(bytes);
            if (stream.Length != length)
            {
                return fallback;
            }
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions
            {
                AllowDuplicateProperties = false,
                MaxDepth = 16,
            });
            var root = document.RootElement;
            if (!root.TryGetProperty("schemaVersion", out var schema) || !schema.TryGetInt32(out var version) || version != 1 ||
                !root.TryGetProperty("application", out var application) || application.GetString() != "FPV Chase & Tag" ||
                !root.TryGetProperty("game", out var game) || !game.TryGetProperty("binaryDirectory", out var directory) ||
                !root.TryGetProperty("telemetry", out var telemetry) || !telemetry.TryGetProperty("outputPath", out var output) ||
                directory.GetString() is not { } binaryDirectory || !IsCanonicalLocalPath(binaryDirectory) ||
                output.GetString() is not { } recordedOutput || !IsCanonicalLocalPath(recordedOutput))
            {
                return fallback;
            }

            var scripts = Path.Combine(binaryDirectory, "Mods", "FPVChaseAndTagTelemetry", "Scripts");
            var legacy = string.Equals(recordedOutput, Path.Combine(scripts, LegacyTelemetryFileName), StringComparison.OrdinalIgnoreCase);
            if (!legacy && !string.Equals(recordedOutput, Path.Combine(scripts, TelemetryFileName), StringComparison.OrdinalIgnoreCase))
            {
                return fallback;
            }
            var protocol = legacy ? TelemetryFrameCodec.LegacyProtocolVersion : TelemetryFrameCodec.CurrentProtocolVersion;
            var fileSize = legacy ? TelemetryFrameCodec.LegacyFileSize : TelemetryFrameCodec.FileSize;
            return MatchesInteger(telemetry, "protocol", protocol, optional: legacy) &&
                MatchesInteger(telemetry, "fileSize", fileSize, optional: legacy) &&
                IsSafeDirectoryPath(scripts) ? recordedOutput : fallback;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or
                                          InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return fallback;
        }
    }

    private static bool MatchesInteger(JsonElement element, string key, int expected, bool optional) =>
        element.TryGetProperty(key, out var value) ? value.TryGetInt32(out var number) && number == expected : optional;

    private static bool IsCanonicalLocalPath(string path) =>
        Path.IsPathFullyQualified(path) &&
        (!OperatingSystem.IsWindows() || char.IsAsciiLetter(path[0]) && !path.AsSpan(2).Contains(':')) &&
        string.Equals(path, Path.GetFullPath(path), StringComparison.Ordinal);

    internal static bool IsSafeDirectoryPath(string path)
    {
        if (!IsCanonicalLocalPath(path))
        {
            return false;
        }

        // Inspect parents first. Looking up the leaf before checking its parent
        // could already have followed a junction into a different library.
        var root = Path.GetPathRoot(path)!;
        if (OperatingSystem.IsWindows() && new DriveInfo(root).DriveType is not (DriveType.Fixed or DriveType.Removable))
        {
            return false;
        }
        var start = root.Length;
        while (start < path.Length)
        {
            var separator = path.IndexOf(Path.DirectorySeparatorChar, start);
            var directory = separator < 0 ? path : path[..separator];
            var attributes = File.GetAttributes(directory);
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
            {
                return false;
            }
            start = directory.Length + 1;
        }
        return true;
    }
}
