using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FPVChaseAndTag.Core.Profiles;

namespace FPVChaseAndTag.Telemetry;

public sealed record UncrashedSelectedDroneObservation(
    string DroneId,
    string DisplayName,
    byte[]? ThumbnailJpeg);

/// <summary>
/// Observes the game-owned current drone profile without writing to the game,
/// accessing its process or treating previous selections as live data.
/// </summary>
public sealed class UncrashedSelectedDroneReader
{
    private const int MaximumRootEntries = 64;
    private const int MaximumProfileBytes = 64 * 1024;
    private const int MaximumThumbnailBytes = 1024 * 1024;
    private const int MaximumThumbnailDimension = 2048;
    private const int MaximumAppearanceEntries = 16;
    private const int MaximumComponentNameBytes = 128;
    private const string ProfileFileName = "Current.drone";
    private const string ThumbnailFileName = "Thumbnail.jpg";

    private static readonly TimeSpan MaximumPairWriteGap = TimeSpan.FromSeconds(3);
    private static readonly string[] ColorChannels = ["R", "G", "B", "A"];
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private readonly string? _dataDirectory;
    private readonly object _gate = new();
    private ProfileSnapshot? _previousProfile;
    private bool _profileConfirmed;
    private ThumbnailSnapshot? _pendingThumbnail;
    private ThumbnailSnapshot? _verifiedThumbnail;
    private ThumbnailClaim? _lastImageClaim;

    public UncrashedSelectedDroneReader()
    {
        var roamingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (Path.IsPathFullyQualified(roamingDirectory))
        {
            _dataDirectory = Path.Combine(roamingDirectory, "Uncrashed");
        }
    }

    public UncrashedSelectedDroneReader(string uncrashedDataDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(uncrashedDataDirectory);
        _dataDirectory = Path.GetFullPath(uncrashedDataDirectory);
    }

    /// <summary>
    /// Returns a stable current selection. A thumbnail, when present, is a
    /// bounded JPEG with verified frame dimensions. Treat the bytes as read-only.
    /// </summary>
    public UncrashedSelectedDroneObservation? Read()
    {
        lock (_gate)
        {
            try
            {
                var directory = FindCurrentProfileDirectory();
                if (directory is null ||
                    ReadConfiguration(Path.Combine(directory, ProfileFileName)) is not { } profile)
                {
                    return ResetObservation();
                }

                if (_previousProfile != profile)
                {
                    _profileConfirmed = _profileConfirmed && _previousProfile is { } previous &&
                        string.Equals(previous.Path, profile.Path, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(previous.DroneId, profile.DroneId, StringComparison.Ordinal);
                    _previousProfile = profile;
                    _pendingThumbnail = null;
                    _verifiedThumbnail = null;
                    return _profileConfirmed ? new(profile.DroneId, profile.DisplayName, null) : null;
                }

                _profileConfirmed = true;
                var thumbnail = ObserveThumbnail(profile);
                return _previousProfile is not null ? new(profile.DroneId, profile.DisplayName, thumbnail) : null;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                               JsonException or ArgumentException or InvalidOperationException or
                                               NotSupportedException)
            {
                return ResetObservation();
            }
        }
    }

    private string? FindCurrentProfileDirectory()
    {
        if (_dataDirectory is null || !TelemetryPaths.IsSafeDirectoryPath(_dataDirectory))
        {
            return null;
        }

        string? accountDirectory = null;
        var entries = 0;
        foreach (var entry in Directory.EnumerateFileSystemEntries(_dataDirectory))
        {
            if (++entries > MaximumRootEntries)
            {
                return null;
            }

            var name = Path.GetFileName(entry);
            if (name.Length != 17 || !name.All(char.IsAsciiDigit) ||
                (File.GetAttributes(entry) & FileAttributes.Directory) == 0)
            {
                continue;
            }
            if (accountDirectory is not null)
            {
                return null;
            }
            accountDirectory = entry;
        }

        if (accountDirectory is null)
        {
            return null;
        }

        var directory = Path.Combine(accountDirectory, "Drone", "Current", "Current");
        return TelemetryPaths.IsSafeDirectoryPath(directory) ? directory : null;
    }

    private byte[]? ObserveThumbnail(ProfileSnapshot profile)
    {
        var directory = Path.GetDirectoryName(profile.Path)!;
        var thumbnailPath = Path.Combine(directory, ThumbnailFileName);
        var thumbnailStamp = GetSafeStamp(thumbnailPath, MaximumThumbnailBytes);
        // The game writes the thumbnail before the corresponding configuration.
        // A configuration-only change also must not relabel the last paired image.
        if (thumbnailStamp is null || thumbnailStamp.Value.LastWriteUtc > profile.Stamp.LastWriteUtc ||
            profile.Stamp.LastWriteUtc - thumbnailStamp.Value.LastWriteUtc > MaximumPairWriteGap ||
            (_lastImageClaim is { } claim &&
             string.Equals(claim.Path, thumbnailPath, StringComparison.OrdinalIgnoreCase) &&
             claim.Stamp == thumbnailStamp &&
             !string.Equals(claim.DroneId, profile.DroneId, StringComparison.Ordinal)))
        {
            _pendingThumbnail = null;
            _verifiedThumbnail = null;
            return null;
        }
        if (_verifiedThumbnail is { } verified && verified.Stamp == thumbnailStamp)
        {
            return verified.Bytes;
        }

        var bytes = ReadStableFile(thumbnailPath, thumbnailStamp.Value, MaximumThumbnailBytes);
        if (bytes is null || !HasBoundedJpegDimensions(bytes))
        {
            _pendingThumbnail = null;
            _verifiedThumbnail = null;
            return null;
        }
        if (ReadConfiguration(profile.Path) != profile)
        {
            ResetObservation();
            return null;
        }

        var observed = new ThumbnailSnapshot(thumbnailStamp.Value, bytes);
        if (_pendingThumbnail is not { } previous || previous.Stamp != observed.Stamp ||
            !previous.Bytes.AsSpan().SequenceEqual(observed.Bytes))
        {
            // A selection can change before the second matching read. Reserve this
            // image for its first observed model even while display is pending.
            _lastImageClaim = new(thumbnailPath, thumbnailStamp.Value, profile.DroneId);
            _pendingThumbnail = observed;
            return null;
        }
        _pendingThumbnail = null;
        _verifiedThumbnail = observed;
        return observed.Bytes;
    }

    private static ProfileSnapshot? ReadConfiguration(string path)
    {
        var stamp = GetSafeStamp(path, MaximumProfileBytes);
        if (stamp is null || ReadStableFile(path, stamp.Value, MaximumProfileBytes) is not { } bytes)
        {
            return null;
        }

        ReadOnlyMemory<byte> json = bytes;
        if (json.Span.StartsWith(Encoding.UTF8.Preamble))
        {
            json = json[Encoding.UTF8.Preamble.Length..];
        }
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            MaxDepth = 12,
            AllowDuplicateProperties = false,
        });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !TryGetInteger(root, "SaveVersion", out var version) || version != 1 ||
            !TryGetInteger(root, "Type", out var type) || type < 0 ||
            !root.TryGetProperty("Name", out var name) || name.ValueKind != JsonValueKind.String ||
            name.GetString()?.Trim().Normalize() is not { } displayName ||
            !DroneProfileDisplayName.IsPlausible(displayName) ||
            !IsSafeText(displayName, TelemetryFrameCodec.MaximumDroneDisplayNameBytes))
        {
            return null;
        }

        var identity = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(identity))
        {
            writer.WriteStartArray();
            writer.WriteStringValue("uncrashed-saved-drone");
            writer.WriteStringValue(displayName);
            writer.WriteNumberValue(type);
            if (!TryWriteComponents(root, writer) || !TryWriteColors(root, writer))
            {
                return null;
            }
            writer.WriteEndArray();
        }

        var droneId = "drone-v1-" + Convert.ToHexStringLower(SHA256.HashData(identity.WrittenSpan).AsSpan(0, 12));
        return new(path, stamp.Value, Convert.ToHexString(SHA256.HashData(bytes)), droneId, displayName);
    }

    private static bool TryWriteComponents(JsonElement root, Utf8JsonWriter writer)
    {
        if (!root.TryGetProperty("BSC_Name", out var components))
        {
            writer.WriteNullValue();
            return true;
        }
        if (components.ValueKind != JsonValueKind.Array || components.GetArrayLength() > MaximumAppearanceEntries)
        {
            return false;
        }

        writer.WriteStartArray();
        foreach (var value in components.EnumerateArray())
        {
            if (value.ValueKind != JsonValueKind.String || value.GetString() is not { } component ||
                !IsSafeText(component, MaximumComponentNameBytes))
            {
                return false;
            }
            writer.WriteStringValue(component);
        }
        writer.WriteEndArray();
        return true;
    }

    private static bool TryWriteColors(JsonElement root, Utf8JsonWriter writer)
    {
        if (!root.TryGetProperty("Colors", out var colors))
        {
            writer.WriteNullValue();
            return true;
        }
        if (colors.ValueKind != JsonValueKind.Array || colors.GetArrayLength() > MaximumAppearanceEntries)
        {
            return false;
        }

        writer.WriteStartArray();
        foreach (var color in colors.EnumerateArray())
        {
            if (color.ValueKind != JsonValueKind.Object)
            {
                return false;
            }
            foreach (var channel in ColorChannels)
            {
                if (!color.TryGetProperty(channel, out var value) || value.ValueKind != JsonValueKind.Number ||
                    !value.TryGetDouble(out var number) || !double.IsFinite(number))
                {
                    return false;
                }
                writer.WriteNumberValue(number == 0 ? 0 : number);
            }
        }
        writer.WriteEndArray();
        return true;
    }

    private static bool TryGetInteger(JsonElement root, string key, out int value)
    {
        value = 0;
        return root.TryGetProperty(key, out var element) && element.ValueKind == JsonValueKind.Number &&
            element.TryGetInt32(out value);
    }

    private static bool IsSafeText(string value, int maximumBytes) =>
        value.EnumerateRunes().All(TelemetryFrameCodec.IsSafeTextRune) &&
        StrictUtf8.GetByteCount(value) <= maximumBytes;

    private static FileStamp? GetSafeStamp(string path, int maximumBytes)
    {
        var file = new FileInfo(path);
        if (!file.Exists || (file.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0 ||
            file.Length is <= 0 || file.Length > maximumBytes)
        {
            return null;
        }
        return new((int)file.Length, file.LastWriteTimeUtc, file.CreationTimeUtc);
    }

    private static byte[]? ReadStableFile(string path, FileStamp expected, int maximumBytes)
    {
        try
        {
            var directory = Path.GetDirectoryName(path)!;
            if (!TelemetryPaths.IsSafeDirectoryPath(directory) || GetSafeStamp(path, maximumBytes) != expected)
            {
                return null;
            }
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length != expected.Size)
            {
                return null;
            }
            var bytes = new byte[expected.Size];
            stream.ReadExactly(bytes);
            return stream.ReadByte() == -1 && GetSafeStamp(path, maximumBytes) == expected &&
                TelemetryPaths.IsSafeDirectoryPath(directory) ? bytes : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool HasBoundedJpegDimensions(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 4 || bytes[0] != 0xff || bytes[1] != 0xd8 || bytes[^2] != 0xff || bytes[^1] != 0xd9)
        {
            return false;
        }

        var frameFound = false;
        var offset = 2;
        while (offset + 4 < bytes.Length && bytes[offset++] == 0xff)
        {
            while (offset < bytes.Length && bytes[offset] == 0xff)
            {
                offset++;
            }
            if (offset + 3 >= bytes.Length)
            {
                return false;
            }
            var marker = bytes[offset++];
            var length = BinaryPrimitives.ReadUInt16BigEndian(bytes[offset..]);
            if (length < 2 || offset + length > bytes.Length - 2)
            {
                return false;
            }
            if (marker == 0xda)
            {
                return frameFound && length >= 8 && offset + length < bytes.Length - 2;
            }
            if (marker is 0xc0 or 0xc1 or 0xc2)
            {
                if (frameFound || length < 8 || bytes[offset + 2] != 8)
                {
                    return false;
                }
                var height = BinaryPrimitives.ReadUInt16BigEndian(bytes[(offset + 3)..]);
                var width = BinaryPrimitives.ReadUInt16BigEndian(bytes[(offset + 5)..]);
                var components = bytes[offset + 7];
                if (width is < 32 or > MaximumThumbnailDimension || width != height ||
                    components is not (1 or 3) || length != 8 + components * 3)
                {
                    return false;
                }
                frameFound = true;
            }
            else if (marker is >= 0xc3 and <= 0xcf and not (0xc4 or 0xcc))
            {
                return false;
            }
            offset += length;
        }
        return false;
    }

    private UncrashedSelectedDroneObservation? ResetObservation()
    {
        _previousProfile = null;
        _profileConfirmed = false;
        _pendingThumbnail = null;
        _verifiedThumbnail = null;
        return null;
    }

    private readonly record struct FileStamp(int Size, DateTime LastWriteUtc, DateTime CreatedUtc);
    private sealed record ProfileSnapshot(
        string Path, FileStamp Stamp, string ContentDigest, string DroneId, string DisplayName);
    private sealed record ThumbnailSnapshot(FileStamp Stamp, byte[] Bytes);
    private sealed record ThumbnailClaim(string Path, FileStamp Stamp, string DroneId);
}
