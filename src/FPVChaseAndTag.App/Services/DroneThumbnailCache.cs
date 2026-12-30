using System.Globalization;
using System.IO;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Media.Imaging;
using FPVChaseAndTag.Core.Profiles;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Telemetry;

namespace FPVChaseAndTag.App.Services;

internal sealed record DroneThumbnailCacheEntry(
    string DroneId,
    string DisplayName,
    byte[] PngBytes,
    int PixelWidth,
    int PixelHeight,
    string Sha256,
    byte[]? PreviewPngBytes = null,
    int PreviewPixelWidth = 0,
    int PreviewPixelHeight = 0,
    string? PreviewSha256 = null)
{
    public bool HasLocalPreview => PreviewPngBytes is { Length: > 0 };
}

/// <summary>
/// Local, bounded cache for confirmed drone identities and their optional artwork.
/// </summary>
internal sealed class DroneThumbnailCache
{
    internal const int MaximumEntries = 128;
    internal const int CurrentSchema = 4;
    internal const long MaximumTotalBytes = 32L * 1024 * 1024;
    private const int LegacyWireOnlySchema = 2;
    private const int LegacyPreviewSchema = 3;
    private const int MaximumEnvelopeBytes = 384 * 1024;
    private const int MaximumFilesToInspect = 512;
    private const int MaximumDisplayNameBytes = 64;
    private const int MinimumImageDimension = DroneProfilePayload.MinimumThumbnailPixels;
    private const int MaximumImageDimension = DroneProfilePayload.MaximumThumbnailPixels;
    private const int MaximumLocalPreviewDimension = DroneThumbnailExtractor.MaximumLocalPreviewDimension;
    private const int MaximumLocalPreviewPngBytes = DroneThumbnailExtractor.MaximumLocalPreviewPngBytes;
    private const int MaximumLocalPreviewBase64Characters =
        ((MaximumLocalPreviewPngBytes + 2) / 3) * 4;
    private static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        MaxDepth = 8,
        PropertyNameCaseInsensitive = false,
        WriteIndented = false,
    };

    private readonly string _root;

    public DroneThumbnailCache(string? root = null)
    {
        _root = Path.GetFullPath(root ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FPVChaseAndTag",
            "DroneProfiles"));
    }

    public bool TryStore(TelemetryFrame frame, DroneThumbnailCaptureResult capture)
    {
        return TryReadIdentity(frame, out var droneId, out var displayName) &&
            TryStore(droneId, displayName, capture);
    }

    internal bool TryStore(string droneId, string displayName, DroneThumbnailCaptureResult capture)
    {
        if (!IsValidCanonicalDroneId(droneId) || !IsSafeDisplayName(displayName) ||
            !TryValidateCapture(capture, out var png, out var sha256) ||
            !TryValidateOptionalPreviewCapture(
                capture,
                out var previewPng,
                out var previewSha256))
        {
            return false;
        }

        return TryWriteEnvelope(new CacheEnvelope(
            Schema: CurrentSchema,
            DroneId: droneId,
            DisplayName: displayName,
            ImageBase64: Convert.ToBase64String(png),
            PixelWidth: capture.PixelWidth,
            PixelHeight: capture.PixelHeight,
            Sha256: sha256,
            PreviewImageBase64: previewPng is null ? null : Convert.ToBase64String(previewPng),
            PreviewPixelWidth: previewPng is null ? 0 : capture.PreviewPixelWidth,
            PreviewPixelHeight: previewPng is null ? 0 : capture.PreviewPixelHeight,
            PreviewSha256: previewSha256));
    }

    internal void RememberIdentity(string droneId, string displayName)
    {
        if (!IsValidCanonicalDroneId(droneId) || !IsSafeDisplayName(displayName) ||
            TryReadEnvelope(GetEntryPath(droneId)) is { } existing &&
            existing.DroneId == droneId && existing.DisplayName == displayName)
        {
            return;
        }

        _ = TryWriteEnvelope(new CacheEnvelope(
            CurrentSchema, droneId, displayName, null, 0, 0, null));
    }

    private bool TryWriteEnvelope(CacheEnvelope envelope)
    {
        byte[] serialized;
        try
        {
            serialized = JsonSerializer.SerializeToUtf8Bytes(envelope, JsonOptions);
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            return false;
        }
        if (serialized.Length is <= 0 or > MaximumEnvelopeBytes)
        {
            return false;
        }

        string? temporaryPath = null;
        try
        {
            PrepareRoot(create: true);
            if (!TryPrune())
            {
                return false;
            }
            var targetPath = GetEntryPath(envelope.DroneId);
            temporaryPath = Path.Combine(_root, $".profile-{Guid.NewGuid():N}.tmp");
            using (var stream = new FileStream(
                       temporaryPath,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None,
                       bufferSize: 16 * 1024,
                       FileOptions.WriteThrough))
            {
                stream.Write(serialized);
                stream.Flush(flushToDisk: true);
            }
            PrepareRoot(create: false);
            var existingTarget = new FileInfo(targetPath);
            if (existingTarget.Exists && !IsSafeRegularFile(existingTarget))
            {
                return false;
            }
            File.Move(temporaryPath, targetPath, overwrite: true);
            temporaryPath = null;
            if (!TryPrune(targetPath))
            {
                _ = TryDeleteRegularFile(targetPath);
                return false;
            }
            return true;
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            return false;
        }
        finally
        {
            if (temporaryPath is not null)
            {
                _ = TryDeleteRegularFile(temporaryPath);
            }
        }
    }

    public bool TryLoad(TelemetryFrame frame, out DroneThumbnailCacheEntry? entry)
    {
        entry = null;
        if (!TryReadIdentity(frame, out var droneId, out var displayName))
        {
            return false;
        }

        return TryLoad(droneId, displayName, out entry);
    }

    internal bool TryLoad(string droneId, string displayName, out DroneThumbnailCacheEntry? entry)
    {
        entry = null;
        if (!IsValidCanonicalDroneId(droneId) || !IsSafeDisplayName(displayName))
        {
            return false;
        }

        var path = GetEntryPath(droneId);
        var envelope = TryReadEnvelope(path);
        if (envelope is null || envelope.DroneId != droneId || envelope.DisplayName != displayName)
        {
            return false;
        }

        entry = TryReadImage(envelope);
        if (entry is null)
        {
            return false;
        }
        TouchEntry(path);
        return true;
    }

    internal DroneThumbnailCacheEntry? LoadImageForCurrentDrone(
        string droneId,
        string displayName,
        bool allowsNameOnlyImageReuse)
    {
        if (TryLoad(droneId, displayName, out var exact))
        {
            return exact;
        }
        var existing = allowsNameOnlyImageReuse ? TryLoadUniqueImage(droneId, displayName) : null;
        RememberIdentity(droneId, displayName);
        return existing;
    }

    private DroneThumbnailCacheEntry? TryLoadUniqueImage(string droneId, string displayName)
    {
        if (!IsValidCanonicalDroneId(droneId) || !IsSafeDisplayName(displayName))
        {
            return null;
        }
        try
        {
            PrepareRoot(create: false);
            var paths = Directory.EnumerateFiles(_root, "profile-*.json").Take(MaximumEntries + 1).ToArray();
            if (paths.Length > MaximumEntries)
            {
                return null;
            }
            CacheEnvelope? match = null;
            foreach (var path in paths)
            {
                var envelope = TryReadEnvelope(path);
                if (envelope is null || envelope.DroneId == droneId ||
                    !NamesMatch(envelope.DisplayName, displayName))
                {
                    continue;
                }
                if (match is not null)
                {
                    return null;
                }
                match = envelope;
            }
            return match is null ? null : TryReadImage(match);
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            return null;
        }
    }

    private static bool NamesMatch(string first, string second) =>
        string.Equals(
            string.Join(' ', first.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)),
            string.Join(' ', second.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)),
            StringComparison.OrdinalIgnoreCase);

    private CacheEnvelope? TryReadEnvelope(string path)
    {
        try
        {
            PrepareRoot(create: false);
            var info = new FileInfo(path);
            if (!IsValidEntryFileName(info.Name) ||
                !IsSafeRegularFile(info) || info.Length is <= 0 or > MaximumEnvelopeBytes)
            {
                return null;
            }

            byte[] bytes;
            using (var stream = new FileStream(
                       info.FullName,
                       FileMode.Open,
                       FileAccess.Read,
                       FileShare.Read,
                       bufferSize: 16 * 1024,
                       FileOptions.SequentialScan))
            {
                if (stream.Length is <= 0 or > MaximumEnvelopeBytes)
                {
                    return null;
                }
                bytes = new byte[(int)stream.Length];
                stream.ReadExactly(bytes);
                if (stream.ReadByte() != -1)
                {
                    return null;
                }
            }
            var envelope = JsonSerializer.Deserialize<CacheEnvelope>(bytes, JsonOptions);
            return envelope is not null && IsSupportedSchema(envelope.Schema) &&
                !string.IsNullOrEmpty(envelope.DroneId) && !string.IsNullOrEmpty(envelope.DisplayName) &&
                IsValidCanonicalDroneId(envelope.DroneId) && IsSafeDisplayName(envelope.DisplayName) &&
                string.Equals(path, GetEntryPath(envelope.DroneId), StringComparison.OrdinalIgnoreCase)
                ? envelope
                : null;
        }
        catch (Exception exception) when (IsStorageException(exception) || exception is JsonException)
        {
            return null;
        }
    }

    private static DroneThumbnailCacheEntry? TryReadImage(CacheEnvelope envelope)
    {
        try
        {
            if (envelope.Sha256 is null || envelope.Sha256.Length != 64 ||
                !envelope.Sha256.All(IsUpperHexCharacter) ||
                envelope.ImageBase64 is null || envelope.ImageBase64.Length > MaximumEnvelopeBytes)
            {
                return null;
            }

            var png = Convert.FromBase64String(envelope.ImageBase64);
            if (!TryValidatePng(png, envelope.PixelWidth, envelope.PixelHeight) ||
                !CryptographicOperations.FixedTimeEquals(
                    SHA256.HashData(png),
                    Convert.FromHexString(envelope.Sha256)))
            {
                return null;
            }

            var candidate = new DroneThumbnailCacheEntry(
                envelope.DroneId,
                envelope.DisplayName,
                png,
                envelope.PixelWidth,
                envelope.PixelHeight,
                envelope.Sha256);
            if (TryDecode(candidate) is null)
            {
                return null;
            }

            if (envelope.Schema >= LegacyPreviewSchema &&
                TryReadOptionalPreview(envelope, out var previewPng, out var previewWidth,
                    out var previewHeight, out var previewSha256))
            {
                candidate = candidate with
                {
                    PreviewPngBytes = previewPng,
                    PreviewPixelWidth = previewWidth,
                    PreviewPixelHeight = previewHeight,
                    PreviewSha256 = previewSha256,
                };
            }
            return candidate;
        }
        catch (Exception exception) when (IsStorageException(exception) ||
                                           exception is JsonException or FormatException or CryptographicException)
        {
            return null;
        }
    }

    public static BitmapSource? TryDecode(DroneThumbnailCacheEntry entry)
    {
        if (!TryValidatePng(entry.PngBytes, entry.PixelWidth, entry.PixelHeight))
        {
            return null;
        }
        return TryDecodePng(entry.PngBytes, entry.PixelWidth, entry.PixelHeight);
    }

    public static BitmapSource? TryDecodeLocalPreview(
        DroneThumbnailCacheEntry entry) =>
        TryDecodeLocalPreview(entry.PreviewPngBytes, entry.PreviewSha256);

    public static BitmapSource? TryDecodeLocalPreview(byte[]? pngBytes, string? sha256)
    {
        if (pngBytes is null || sha256 is null || sha256.Length != 64 ||
            !sha256.All(IsUpperHexCharacter) ||
            !TryReadPngDimensions(
                pngBytes,
                MaximumLocalPreviewPngBytes,
                MaximumLocalPreviewDimension,
                out var width,
                out var height))
        {
            return null;
        }
        try
        {
            if (!CryptographicOperations.FixedTimeEquals(
                    SHA256.HashData(pngBytes),
                    Convert.FromHexString(sha256)))
            {
                return null;
            }
        }
        catch (FormatException)
        {
            return null;
        }
        return TryDecodePng(pngBytes, width, height);
    }

    private static BitmapFrame? TryDecodePng(byte[] pngBytes, int pixelWidth, int pixelHeight)
    {
        try
        {
            using var stream = new MemoryStream(pngBytes, writable: false);
            var decoder = new PngBitmapDecoder(
                stream,
                BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count != 1 || decoder.Frames[0].PixelWidth != pixelWidth ||
                decoder.Frames[0].PixelHeight != pixelHeight)
            {
                return null;
            }
            var image = decoder.Frames[0];
            image.Freeze();
            return image;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or
                                           ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    public static BitmapSource? TryDecodeNetworkPayload(byte[]? pngBytes, string? sha256)
    {
        if (pngBytes is null || sha256 is null || sha256.Length != 64 ||
            !sha256.All(IsUpperHexCharacter) ||
            !TryReadPngDimensions(
                pngBytes,
                DroneProfilePayload.MaximumThumbnailBytes,
                MaximumImageDimension,
                out var width,
                out var height))
        {
            return null;
        }
        try
        {
            if (!CryptographicOperations.FixedTimeEquals(
                    SHA256.HashData(pngBytes),
                    Convert.FromHexString(sha256)))
            {
                return null;
            }
        }
        catch (FormatException)
        {
            return null;
        }
        return TryDecode(new DroneThumbnailCacheEntry(
            string.Empty,
            string.Empty,
            pngBytes,
            width,
            height,
            sha256));
    }

    private static bool TryReadIdentity(
        TelemetryFrame frame,
        out string droneId,
        out string displayName)
    {
        droneId = frame.DroneId ?? string.Empty;
        displayName = frame.DroneDisplayName ?? string.Empty;
        return frame.State.HasFlag(TelemetryState.DroneIdentityKnown) &&
            frame.DroneProfileGeneration > 0 && IsValidCanonicalDroneId(droneId) &&
            IsSafeDisplayName(displayName);
    }

    private static bool TryValidateCapture(
        DroneThumbnailCaptureResult capture,
        out byte[] png,
        out string sha256)
    {
        png = capture.PngBytes ?? [];
        sha256 = capture.Sha256 ?? string.Empty;
        if (!capture.Succeeded || !TryValidatePng(png, capture.PixelWidth, capture.PixelHeight) ||
            sha256.Length != 64 || !sha256.All(IsUpperHexCharacter))
        {
            return false;
        }
        try
        {
            return CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(png),
                Convert.FromHexString(sha256));
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static bool TryValidateOptionalPreviewCapture(
        DroneThumbnailCaptureResult capture,
        out byte[]? previewPng,
        out string? previewSha256)
    {
        previewPng = capture.PreviewPngBytes;
        previewSha256 = capture.PreviewSha256;
        if (previewPng is null && previewSha256 is null &&
            capture.PreviewPixelWidth == 0 && capture.PreviewPixelHeight == 0)
        {
            return true;
        }
        if (previewPng is null || previewSha256 is null ||
            !TryValidateLocalPreviewPng(
                previewPng,
                capture.PreviewPixelWidth,
                capture.PreviewPixelHeight) ||
            previewSha256.Length != 64 || !previewSha256.All(IsUpperHexCharacter))
        {
            previewPng = null;
            previewSha256 = null;
            return false;
        }
        try
        {
            if (!CryptographicOperations.FixedTimeEquals(
                    SHA256.HashData(previewPng),
                    Convert.FromHexString(previewSha256)) ||
                TryDecodePng(
                    previewPng,
                    capture.PreviewPixelWidth,
                    capture.PreviewPixelHeight) is null)
            {
                previewPng = null;
                previewSha256 = null;
                return false;
            }
            return true;
        }
        catch (FormatException)
        {
            previewPng = null;
            previewSha256 = null;
            return false;
        }
    }

    private static bool TryReadOptionalPreview(
        CacheEnvelope envelope,
        out byte[]? previewPng,
        out int previewWidth,
        out int previewHeight,
        out string? previewSha256)
    {
        previewPng = null;
        previewWidth = 0;
        previewHeight = 0;
        previewSha256 = null;
        if (envelope.PreviewImageBase64 is null && envelope.PreviewSha256 is null &&
            envelope.PreviewPixelWidth == 0 && envelope.PreviewPixelHeight == 0)
        {
            return false;
        }
        if (envelope.PreviewImageBase64 is null ||
            envelope.PreviewImageBase64.Length > MaximumLocalPreviewBase64Characters ||
            envelope.PreviewSha256 is null || envelope.PreviewSha256.Length != 64 ||
            !envelope.PreviewSha256.All(IsUpperHexCharacter))
        {
            return false;
        }

        byte[] candidate;
        try
        {
            candidate = Convert.FromBase64String(envelope.PreviewImageBase64);
        }
        catch (FormatException)
        {
            return false;
        }
        if (!TryValidateLocalPreviewPng(
                candidate,
                envelope.PreviewPixelWidth,
                envelope.PreviewPixelHeight) ||
            TryDecodeLocalPreview(candidate, envelope.PreviewSha256) is null)
        {
            return false;
        }

        previewPng = candidate;
        previewWidth = envelope.PreviewPixelWidth;
        previewHeight = envelope.PreviewPixelHeight;
        previewSha256 = envelope.PreviewSha256;
        return true;
    }

    private static bool TryValidatePng(byte[] bytes, int expectedWidth, int expectedHeight)
    {
        return TryReadPngDimensions(
                bytes,
                DroneProfilePayload.MaximumThumbnailBytes,
                MaximumImageDimension,
                out var width,
                out var height) &&
            width == expectedWidth && height == expectedHeight;
    }

    private static bool TryValidateLocalPreviewPng(
        byte[] bytes,
        int expectedWidth,
        int expectedHeight) =>
        TryReadPngDimensions(
            bytes,
            MaximumLocalPreviewPngBytes,
            MaximumLocalPreviewDimension,
            out var width,
            out var height) &&
        width == expectedWidth && height == expectedHeight;

    private static bool TryReadPngDimensions(
        byte[] bytes,
        int maximumBytes,
        int maximumDimension,
        out int width,
        out int height)
    {
        width = 0;
        height = 0;
        if (bytes.Length < 64 || bytes.Length > maximumBytes ||
            !bytes.AsSpan(0, PngSignature.Length).SequenceEqual(PngSignature) ||
            bytes[12] != (byte)'I' || bytes[13] != (byte)'H' ||
            bytes[14] != (byte)'D' || bytes[15] != (byte)'R')
        {
            return false;
        }
        width = ReadBigEndianInt32(bytes.AsSpan(16, 4));
        height = ReadBigEndianInt32(bytes.AsSpan(20, 4));
        return width >= MinimumImageDimension && width <= maximumDimension &&
            height >= MinimumImageDimension && height <= maximumDimension;
    }

    private static int ReadBigEndianInt32(ReadOnlySpan<byte> bytes) =>
        bytes.Length == 4
            ? (bytes[0] << 24) | (bytes[1] << 16) | (bytes[2] << 8) | bytes[3]
            : 0;

    private static bool IsValidCanonicalDroneId(string value) =>
        value.Length == 33 &&
        value.StartsWith("drone-v1-", StringComparison.Ordinal) &&
        value.AsSpan(9).ToString().All(
            character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool IsSafeDisplayName(string value)
    {
        try
        {
            if (value.Length == 0 || value != value.Trim() ||
                StrictUtf8.GetByteCount(value) > MaximumDisplayNameBytes)
            {
                return false;
            }
            return DroneProfileDisplayName.IsPlausible(value) &&
                value.EnumerateRunes().All(rune => Rune.GetUnicodeCategory(rune) is not (
                UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate or
                UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned or UnicodeCategory.LineSeparator or
                UnicodeCategory.ParagraphSeparator));
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }

    private static bool IsUpperHexCharacter(char value) =>
        value is >= '0' and <= '9' or >= 'A' and <= 'F';

    private static bool IsSupportedSchema(int schema) =>
        schema is LegacyWireOnlySchema or LegacyPreviewSchema or CurrentSchema;

    private string GetEntryPath(string droneId)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(droneId)));
        return Path.Combine(_root, $"profile-{key}.json");
    }

    private void PrepareRoot(bool create)
    {
        RejectReparseAncestors(_root);
        if (create)
        {
            Directory.CreateDirectory(_root);
        }
        if (!Directory.Exists(_root))
        {
            throw new DirectoryNotFoundException();
        }
        RejectReparseAncestors(_root);
    }

    private bool TryPrune(string? requiredEntryPath = null)
    {
        PrepareRoot(create: false);
        var requiredFullPath = requiredEntryPath is null
            ? null
            : Path.GetFullPath(requiredEntryPath);
        var paths = Directory
            .EnumerateFiles(_root, "profile-*.json", SearchOption.TopDirectoryOnly)
            .Take(MaximumFilesToInspect + 1)
            .ToArray();
        if (paths.Length > MaximumFilesToInspect)
        {
            return false;
        }

        var candidates = new List<FileInfo>(paths.Length);
        FileInfo? requiredCandidate = null;
        foreach (var path in paths)
        {
            var candidate = new FileInfo(path);
            if (!IsValidEntryFileName(candidate.Name) || !IsSafeRegularFile(candidate))
            {
                return false;
            }
            candidates.Add(candidate);
            if (requiredFullPath is not null && string.Equals(
                    candidate.FullName,
                    requiredFullPath,
                    StringComparison.OrdinalIgnoreCase))
            {
                requiredCandidate = candidate;
            }
        }
        if (requiredFullPath is not null && requiredCandidate is null)
        {
            return false;
        }

        var orderedCandidates = candidates
            .OrderByDescending(info => ReferenceEquals(info, requiredCandidate))
            .ThenByDescending(info => info.LastWriteTimeUtc)
            .ThenBy(info => info.Name, StringComparer.Ordinal)
            .ToArray();
        var retainedEntries = 0;
        var retainedBytes = 0L;
        foreach (var candidate in orderedCandidates)
        {
            var withinEntryLimit = retainedEntries < MaximumEntries;
            var withinByteLimit = candidate.Length <= MaximumTotalBytes - retainedBytes;
            if (withinEntryLimit && withinByteLimit)
            {
                retainedEntries++;
                retainedBytes += candidate.Length;
                continue;
            }
            if (!TryDeleteRegularFile(candidate.FullName))
            {
                return false;
            }
        }
        if (requiredCandidate is null)
        {
            return true;
        }
        requiredCandidate.Refresh();
        return IsSafeRegularFile(requiredCandidate);
    }

    private static void TouchEntry(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!IsSafeRegularFile(info))
            {
                return;
            }
            info.LastWriteTimeUtc = DateTime.UtcNow;
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
        }
    }

    private static bool IsValidEntryFileName(string name) =>
        name.Length == 77 && name.StartsWith("profile-", StringComparison.Ordinal) &&
        name.EndsWith(".json", StringComparison.Ordinal) &&
        name.AsSpan(8, 64).ToString().All(IsUpperHexCharacter);

    private static bool IsSafeRegularFile(FileInfo info) =>
        info.Exists && !info.Attributes.HasFlag(FileAttributes.ReparsePoint) &&
        !info.Attributes.HasFlag(FileAttributes.Directory);

    private static bool TryDeleteRegularFile(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return true;
            }
            if (!IsSafeRegularFile(info))
            {
                return false;
            }
            info.Delete();
            info.Refresh();
            return !info.Exists;
        }
        catch (Exception exception) when (IsStorageException(exception))
        {
            return false;
        }
    }

    private static void RejectReparseAncestors(string path)
    {
        var current = new DirectoryInfo(path);
        while (current is not null)
        {
            if (current.Exists && current.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                throw new InvalidOperationException("The drone profile cache cannot traverse a reparse point.");
            }
            current = current.Parent;
        }
    }

    private static bool IsStorageException(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or SecurityException or
            ArgumentException or InvalidOperationException or NotSupportedException;

    private sealed record CacheEnvelope(
        int Schema,
        string DroneId,
        string DisplayName,
        string? ImageBase64,
        int PixelWidth,
        int PixelHeight,
        string? Sha256,
        string? PreviewImageBase64 = null,
        int PreviewPixelWidth = 0,
        int PreviewPixelHeight = 0,
        string? PreviewSha256 = null);
}
