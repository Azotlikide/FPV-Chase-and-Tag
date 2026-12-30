using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace FPVChaseAndTag.Updates;

/// <summary>Replaces an extracted portable package after the running application exits.</summary>
public static class PortableUpdateInstaller
{
    private const string PackageRoot = "FPV Chase & Tag/";
    private const int MaximumFiles = 4096;
    private const long MaximumUncompressedBytes = 2L * 1024 * 1024 * 1024;
    private const long MaximumManifestBytes = 2L * 1024 * 1024;
    private const int MaximumDirectoryMoveAttempts = 12;
    private const int InitialDirectoryMoveRetryMilliseconds = 50;
    private const int MaximumDirectoryMoveRetryMilliseconds = 1_000;

    private static readonly IPortableUpdateDirectoryMover SystemDirectoryMover =
        new SystemPortableUpdateDirectoryMover();

    public static void Apply(
        string archivePath,
        string expectedSha256,
        ApplicationVersion expectedVersion,
        string installationDirectory,
        int applicationProcessId) =>
        Apply(
            archivePath,
            expectedSha256,
            expectedVersion,
            installationDirectory,
            applicationProcessId,
            SystemDirectoryMover);

    internal static void Apply(
        string archivePath,
        string expectedSha256,
        ApplicationVersion expectedVersion,
        string installationDirectory,
        int applicationProcessId,
        IPortableUpdateDirectoryMover directoryMover)
    {
        ArgumentNullException.ThrowIfNull(directoryMover);
        if (expectedSha256.Length != 64 || !expectedSha256.All(Uri.IsHexDigit))
            throw new InvalidDataException("Invalid release digest.");

        var target = Path.GetFullPath(installationDirectory).TrimEnd(Path.DirectorySeparatorChar);
        var parent = Directory.GetParent(target)?.FullName
            ?? throw new InvalidDataException("Invalid installation directory.");
        if (!Directory.Exists(target) || IsReparsePoint(target) ||
            !File.Exists(Path.Combine(target, "FPVChaseAndTag.exe")))
            throw new InvalidDataException("The portable installation is missing or redirected.");
        if (Directory.EnumerateFileSystemEntries(target, "*", SearchOption.AllDirectories)
            .Any(IsReparsePoint))
            throw new InvalidDataException("The installation contains a redirected path.");

        var archive = Path.GetFullPath(archivePath);
        using var archiveStream = File.OpenRead(archive);
        var actualDigest = SHA256.HashData(archiveStream);
        if (!CryptographicOperations.FixedTimeEquals(
                actualDigest, Convert.FromHexString(expectedSha256)))
            throw new InvalidDataException("The downloaded release digest does not match.");

        var suffix = Guid.NewGuid().ToString("N");
        var stage = Path.Combine(parent, $".fpvct-update-{suffix}");
        var backup = Path.Combine(parent, $".fpvct-backup-{suffix}");
        try
        {
            Directory.CreateDirectory(stage);
            archiveStream.Position = 0;
            ExtractPackage(archiveStream, stage);
            var newFiles = ValidateManifest(stage, expectedVersion, requireExactFiles: true);
            // Establish ownership before moving anything. Defer hashing the
            // installed files until transient handles have released the tree.
            var ownership = ValidateManifest(target, null, requireExactFiles: false, verifyContents: false);

            if (applicationProcessId > 0)
            {
                try
                {
                    using var process = Process.GetProcessById(applicationProcessId);
                    if (!process.WaitForExit(TimeSpan.FromMinutes(2)))
                        throw new IOException("The application did not close before the update.");
                }
                catch (ArgumentException)
                {
                    // The process has already exited.
                }
            }

            MoveDirectoryWithRetry(target, backup, directoryMover);
            try
            {
                // Take ownership and local data from the directory actually moved.
                // A copy made before the move can lose changes made during a retry.
                if (IsReparsePoint(backup) ||
                    Directory.EnumerateFileSystemEntries(backup, "*", SearchOption.AllDirectories).Any(IsReparsePoint))
                    throw new InvalidDataException("The installation contains a redirected path.");
                var oldFiles = ValidateManifest(backup, null, requireExactFiles: false);
                if (!ownership.SetEquals(oldFiles))
                    throw new InvalidDataException("The installed file list changed during replacement.");
                CopyUnmanagedFiles(backup, stage, oldFiles, newFiles);
                File.SetAttributes(stage, File.GetAttributes(stage) |
                    (File.GetAttributes(backup) & (FileAttributes.System | FileAttributes.ReadOnly | FileAttributes.Hidden)));
                ValidateManifest(stage, expectedVersion, requireExactFiles: false);
                MoveDirectoryWithRetry(stage, target, directoryMover);
            }
            catch
            {
                MoveDirectoryWithRetry(backup, target, directoryMover);
                throw;
            }

            try { Directory.Delete(backup, recursive: true); }
            catch (IOException) { /* The old package can be removed later. */ }
            catch (UnauthorizedAccessException) { /* Keep a recoverable backup. */ }
        }
        finally
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true);
        }
    }

    private static void MoveDirectoryWithRetry(
        string source,
        string destination,
        IPortableUpdateDirectoryMover directoryMover)
    {
        var delayMilliseconds = InitialDirectoryMoveRetryMilliseconds;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                directoryMover.Move(source, destination);
                return;
            }
            catch (Exception exception) when (
                attempt < MaximumDirectoryMoveAttempts &&
                exception is IOException or UnauthorizedAccessException)
            {
                directoryMover.Delay(TimeSpan.FromMilliseconds(delayMilliseconds));
                delayMilliseconds = Math.Min(
                    checked(delayMilliseconds * 2),
                    MaximumDirectoryMoveRetryMilliseconds);
            }
        }
    }

    /// <summary>
    /// Resolves one manifest-owned file only after validating the complete
    /// installed package. The updater launcher uses this before copying its
    /// dedicated helper outside the directory that will be replaced.
    /// </summary>
    public static bool TryGetValidatedPackageFile(
        string installationDirectory,
        string relativePath,
        out string validatedPath)
    {
        validatedPath = string.Empty;
        if (string.IsNullOrWhiteSpace(installationDirectory) ||
            !IsSafeRelativePath(relativePath))
        {
            return false;
        }

        try
        {
            var target = Path.GetFullPath(installationDirectory)
                .TrimEnd(Path.DirectorySeparatorChar);
            if (!Directory.Exists(target) || IsReparsePoint(target) ||
                Directory.EnumerateFileSystemEntries(target, "*", SearchOption.AllDirectories)
                    .Any(IsReparsePoint))
            {
                return false;
            }

            var files = ValidateManifest(
                target,
                expectedVersion: null,
                requireExactFiles: false);
            if (!files.Contains(relativePath))
            {
                return false;
            }

            var path = Destination(target, relativePath);
            var info = new FileInfo(path);
            if (!info.Exists || info.Length <= 0 ||
                info.Attributes.HasFlag(FileAttributes.Directory) ||
                info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return false;
            }

            validatedPath = path;
            return true;
        }
        catch (Exception exception) when (exception is IOException or
                                           UnauthorizedAccessException or
                                           ArgumentException or
                                           NotSupportedException or
                                           InvalidDataException or
                                           InvalidOperationException or
                                           System.Text.Json.JsonException or
                                           KeyNotFoundException or
                                           FormatException or
                                           OverflowException)
        {
            return false;
        }
    }

    private static void ExtractPackage(Stream archiveStream, string stage)
    {
        using var zip = new ZipArchive(archiveStream, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count is <= 1 or > MaximumFiles + 1)
            throw new InvalidDataException("Invalid portable package file count.");

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long totalBytes = 0;
        foreach (var entry in zip.Entries)
        {
            if (entry.FullName == PackageRoot) continue;
            if (!entry.FullName.StartsWith(PackageRoot, StringComparison.Ordinal) ||
                entry.FullName.EndsWith('/'))
                throw new InvalidDataException("Unexpected package entry.");

            var relative = entry.FullName[PackageRoot.Length..];
            if (!IsSafeRelativePath(relative) || !names.Add(relative))
                throw new InvalidDataException("Unsafe or duplicate package entry.");
            totalBytes = checked(totalBytes + entry.Length);
            if (totalBytes > MaximumUncompressedBytes)
                throw new InvalidDataException("The portable package is too large.");

            var destination = Destination(stage, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            using var input = entry.Open();
            using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write);
            var buffer = new byte[64 * 1024];
            long copied = 0;
            while (true)
            {
                var read = input.Read(buffer);
                if (read == 0) break;
                copied += read;
                if (copied > entry.Length || copied > MaximumUncompressedBytes)
                    throw new InvalidDataException("A package entry exceeded its declared size.");
                output.Write(buffer, 0, read);
            }
            if (copied != entry.Length)
                throw new InvalidDataException("A package entry was incomplete.");
            var packageAttributes = (FileAttributes)(entry.ExternalAttributes & 0xFF) &
                (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System | FileAttributes.Archive);
            if (packageAttributes != 0)
                File.SetAttributes(destination, packageAttributes);
        }
    }

    private static HashSet<string> ValidateManifest(
        string directory,
        ApplicationVersion? expectedVersion,
        bool requireExactFiles,
        bool verifyContents = true)
    {
        var manifestPath = Path.Combine(directory, "MANIFEST.json");
        var manifestInfo = new FileInfo(manifestPath);
        if (!manifestInfo.Exists || manifestInfo.Length is <= 0 or > MaximumManifestBytes ||
            IsReparsePoint(manifestPath))
            throw new InvalidDataException("The portable package manifest is missing or invalid.");

        using var document = JsonDocument.Parse(File.ReadAllBytes(manifestPath),
            new JsonDocumentOptions { MaxDepth = 8 });
        var root = document.RootElement;
        if (!root.TryGetProperty("schemaVersion", out var schema) || schema.GetInt32() != 1 ||
            !root.TryGetProperty("version", out var versionElement) ||
            !ApplicationVersion.TryParse(versionElement.GetString(), out var version) ||
            (expectedVersion.HasValue && version != expectedVersion.Value) ||
            !root.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Array ||
            files.GetArrayLength() is <= 0 or > MaximumFiles)
            throw new InvalidDataException("The portable package manifest has invalid metadata.");

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files.EnumerateArray())
        {
            var relative = file.GetProperty("name").GetString() ?? string.Empty;
            var size = file.GetProperty("bytes").GetInt64();
            var digest = file.GetProperty("sha256").GetString() ?? string.Empty;
            if (!IsSafeRelativePath(relative) ||
                string.Equals(relative, "MANIFEST.json", StringComparison.OrdinalIgnoreCase) ||
                !names.Add(relative) || size < 0 || size > MaximumUncompressedBytes ||
                digest.Length != 64 || !digest.All(Uri.IsHexDigit))
                throw new InvalidDataException("The portable package manifest contains an unsafe file.");
            var path = Destination(directory, relative);
            if (verifyContents && (!File.Exists(path) || IsReparsePoint(path) ||
                new FileInfo(path).Length != size || !MatchesDigest(path, digest)))
                throw new InvalidDataException($"A portable package file is missing or altered: {relative}");
        }
        if (!names.Contains("FPVChaseAndTag.exe"))
            throw new InvalidDataException("The package has no application executable.");
        if (requireExactFiles)
        {
            var actual = Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(directory, path).Replace('\\', '/'))
                .Where(path => !string.Equals(path, "MANIFEST.json", StringComparison.OrdinalIgnoreCase));
            if (!new HashSet<string>(actual, StringComparer.OrdinalIgnoreCase).SetEquals(names))
                throw new InvalidDataException("The archive contains files outside its manifest.");
        }
        return names;
    }

    private static void CopyUnmanagedFiles(
        string target,
        string stage,
        HashSet<string> oldFiles,
        HashSet<string> newFiles)
    {
        foreach (var source in Directory.EnumerateFileSystemEntries(target, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(target, source).Replace('\\', '/');
            if (!IsSafeRelativePath(relative) || IsReparsePoint(source))
                throw new InvalidDataException("The installation contains an unsafe local file.");
            if (Directory.Exists(source))
            {
                // Do not turn an empty user directory into a managed file.
                if (newFiles.Contains(relative))
                    throw new InvalidDataException("A local directory conflicts with the new package.");
                if (!Directory.EnumerateFileSystemEntries(source).Any())
                    Directory.CreateDirectory(Destination(stage, relative));
                continue;
            }
            if (relative.Equals("MANIFEST.json", StringComparison.OrdinalIgnoreCase) || oldFiles.Contains(relative))
                continue;
            if (newFiles.Contains(relative))
                throw new InvalidDataException("A local file conflicts with the new package.");
            var destination = Destination(stage, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(source, destination, overwrite: false);
        }
    }

    private static string Destination(string root, string relative)
    {
        var destination = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!destination.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("A package path escaped the installation directory.");
        return destination;
    }

    internal static bool IsSafeRelativePath(string path) =>
        !string.IsNullOrWhiteSpace(path) && path.Length <= 512 &&
        !path.Contains('\\') && !path.Contains(':') && !path.Any(char.IsControl) &&
        path.Split('/').All(segment =>
            segment.Length is > 0 and <= 128 && segment is not ("." or "..") &&
            !segment.EndsWith('.') && !segment.EndsWith(' ') &&
            segment.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
            !IsWindowsDeviceName(segment));

    private static bool IsWindowsDeviceName(string segment)
    {
        var stem = segment.Split('.', 2)[0].TrimEnd(' ').ToUpperInvariant();
        return stem is "NUL" or "AUX" or "CON" or "PRN" or "CONIN$" or "CONOUT$" ||
            (stem.Length == 4 && stem[..3] is "COM" or "LPT" && stem[3] is >= '1' and <= '9' or '¹' or '²' or '³');
    }

    private static bool IsReparsePoint(string path) =>
        (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    private static bool MatchesDigest(string path, string expected)
    {
        using var stream = File.OpenRead(path);
        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(stream), Convert.FromHexString(expected));
    }
}

internal interface IPortableUpdateDirectoryMover
{
    void Move(string source, string destination);

    void Delay(TimeSpan delay);
}

internal sealed class SystemPortableUpdateDirectoryMover : IPortableUpdateDirectoryMover
{
    public void Move(string source, string destination) => Directory.Move(source, destination);

    public void Delay(TimeSpan delay) => Thread.Sleep(delay);
}
