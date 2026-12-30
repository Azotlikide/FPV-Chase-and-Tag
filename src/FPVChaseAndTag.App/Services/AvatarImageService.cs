using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FPVChaseAndTag.Networking.Protocol;

namespace FPVChaseAndTag.App.Services;

internal static class AvatarImageService
{
    private const int MaximumSourceBytes = 1 * 1024 * 1024;
    private const int MaximumSourceDimension = 4096;
    private const long MaximumSourcePixels = 16L * 1024 * 1024;
    private const int MaximumJpegMetadataBytes = 64 * 1024;
    private const int MaximumNetworkJpegMetadataBytes = 1024;
    private const int NormalizedPixels = 48;

    public static string? TryCreateNetworkPayload(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length is <= 0 or > MaximumSourceBytes ||
                info.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                info.Attributes.HasFlag(FileAttributes.Directory))
            {
                return null;
            }

            using var stream = new FileStream(
                info.FullName,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 16 * 1024,
                FileOptions.SequentialScan);
            if (stream.Length is <= 0 or > MaximumSourceBytes)
            {
                return null;
            }
            var bytes = new byte[checked((int)stream.Length)];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1)
            {
                return null;
            }
            return TryCreateNetworkPayload(bytes);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException or
                                           ArgumentException or InvalidOperationException or NotSupportedException)
        {
        }
        return null;
    }

    public static string? TryCreateBundledPreviewPayload()
    {
        try
        {
            var resource = Application.GetResourceStream(
                new Uri("/FPVChaseAndTag;component/Assets/AppMarkWhite.png", UriKind.Relative));
            if (resource?.Stream is null)
            {
                return null;
            }

            using var stream = resource.Stream;
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            if (bytes.Length is <= 0 or > MaximumSourceBytes)
            {
                return null;
            }
            return TryCreateNetworkPayload(bytes.ToArray());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException or
                                           ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    public static ImageSource? TryDecodeNetworkPayload(string? payload)
    {
        if (payload is null || !AvatarPayload.IsValidOptional(payload))
        {
            return null;
        }

        try
        {
            var bytes = Convert.FromBase64String(payload);
            if (!TryValidateJpeg(
                    bytes,
                    expectedWidth: NormalizedPixels,
                    expectedHeight: NormalizedPixels,
                    MaximumNetworkJpegMetadataBytes,
                    out _,
                    out _))
            {
                return null;
            }

            var source = Decode(bytes, decodePixelWidth: NormalizedPixels);
            if (source is null || source.PixelWidth != NormalizedPixels || source.PixelHeight != NormalizedPixels)
            {
                return null;
            }
            return source;
        }
        catch (Exception exception) when (exception is FormatException or IOException or ArgumentException or
                                           InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    private static BitmapImage? Decode(byte[] bytes, int decodePixelWidth)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
        image.DecodePixelWidth = decodePixelWidth;
        image.StreamSource = stream;
        image.EndInit();
        if (image.PixelWidth <= 0 || image.PixelHeight <= 0)
        {
            return null;
        }
        image.Freeze();
        return image;
    }

    private static string? TryCreateNetworkPayload(byte[] sourceBytes)
    {
        if (!TryValidateSourceImage(sourceBytes, out var sourceWidth, out var sourceHeight) ||
            sourceWidth > MaximumSourceDimension || sourceHeight > MaximumSourceDimension ||
            (long)sourceWidth * sourceHeight > MaximumSourcePixels)
        {
            return null;
        }

        var source = Decode(sourceBytes, decodePixelWidth: 96);
        if (source is null)
        {
            return null;
        }

        var normalized = RenderSquare(source);
        foreach (var quality in new[] { 72, 60, 48, 36 })
        {
            var encoder = new JpegBitmapEncoder { QualityLevel = quality };
            encoder.Frames.Add(BitmapFrame.Create(normalized));
            using var encoded = new MemoryStream();
            encoder.Save(encoded);
            if (encoded.Length > AvatarPayload.MaximumDecodedBytes)
            {
                continue;
            }

            if (!TryValidateJpeg(
                    encoded.GetBuffer().AsSpan(0, checked((int)encoded.Length)),
                    expectedWidth: NormalizedPixels,
                    expectedHeight: NormalizedPixels,
                    MaximumNetworkJpegMetadataBytes,
                    out _,
                    out _))
            {
                continue;
            }

            var payload = Convert.ToBase64String(encoded.GetBuffer(), 0, checked((int)encoded.Length));
            if (AvatarPayload.IsValidOptional(payload))
            {
                return payload;
            }
        }
        return null;
    }

    internal static bool IsValidNetworkJpegForTest(ReadOnlySpan<byte> bytes) =>
        TryValidateJpeg(
            bytes,
            NormalizedPixels,
            NormalizedPixels,
            MaximumNetworkJpegMetadataBytes,
            out _,
            out _);

    private static bool TryValidateSourceImage(ReadOnlySpan<byte> bytes, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (bytes.Length is <= 0 or > MaximumSourceBytes)
        {
            return false;
        }

        if (bytes.Length >= 24 &&
            bytes[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) &&
            bytes[12] == (byte)'I' && bytes[13] == (byte)'H' &&
            bytes[14] == (byte)'D' && bytes[15] == (byte)'R')
        {
            width = ReadBigEndianInt32(bytes[16..20]);
            height = ReadBigEndianInt32(bytes[20..24]);
            return width > 0 && height > 0;
        }

        return TryValidateJpeg(
            bytes,
            expectedWidth: null,
            expectedHeight: null,
            MaximumJpegMetadataBytes,
            out width,
            out height);
    }

    private static bool TryValidateJpeg(
        ReadOnlySpan<byte> bytes,
        int? expectedWidth,
        int? expectedHeight,
        int maximumMetadataBytes,
        out int width,
        out int height)
    {
        width = 0;
        height = 0;
        if (bytes.Length < 16 || bytes[0] != 0xFF || bytes[1] != 0xD8 ||
            bytes[^2] != 0xFF || bytes[^1] != 0xD9)
        {
            return false;
        }

        var offset = 2;
        var segmentCount = 0;
        var metadataBytes = 0;
        var sawFrame = false;
        var sawScan = false;
        while (offset < bytes.Length - 2 && segmentCount++ < 128)
        {
            if (bytes[offset++] != 0xFF)
            {
                return false;
            }
            while (offset < bytes.Length && bytes[offset] == 0xFF)
            {
                offset++;
            }
            if (offset >= bytes.Length)
            {
                return false;
            }

            var marker = bytes[offset++];
            if (marker is 0x00 or 0xD8 or 0xD9 || marker is >= 0xD0 and <= 0xD7)
            {
                return false;
            }
            if (offset + 2 > bytes.Length)
            {
                return false;
            }
            var segmentLength = (bytes[offset] << 8) | bytes[offset + 1];
            if (segmentLength < 2 || offset + segmentLength > bytes.Length)
            {
                return false;
            }

            if (marker is >= 0xE0 and <= 0xEF or 0xFE)
            {
                metadataBytes += segmentLength - 2;
                if (metadataBytes > maximumMetadataBytes)
                {
                    return false;
                }
            }

            if (marker is 0xC0 or 0xC2)
            {
                if (sawFrame || segmentLength < 8 || bytes[offset + 2] != 8)
                {
                    return false;
                }
                height = (bytes[offset + 3] << 8) | bytes[offset + 4];
                width = (bytes[offset + 5] << 8) | bytes[offset + 6];
                var components = bytes[offset + 7];
                if (width <= 0 || height <= 0 || components is < 1 or > 4 ||
                    segmentLength != 8 + components * 3)
                {
                    return false;
                }
                sawFrame = true;
            }
            else if (marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC))
            {
                // Limit the decoder surface to baseline or progressive DCT.
                return false;
            }

            if (marker == 0xDA)
            {
                if (!sawFrame || sawScan)
                {
                    return false;
                }
                sawScan = true;
                offset += segmentLength;
                // Entropy-coded bytes are still bounded by the 4 KiB network
                // envelope and validated by the WPF decoder. Parsing them here
                // as markers would misclassify legal byte stuffing and encoder
                // fill bytes. Require a non-empty scan and the exact terminal
                // EOI already checked above.
                return offset < bytes.Length - 2 &&
                       (!expectedWidth.HasValue || width == expectedWidth.Value) &&
                       (!expectedHeight.HasValue || height == expectedHeight.Value);
            }

            offset += segmentLength;
        }

        return false;
    }

    private static int ReadBigEndianInt32(ReadOnlySpan<byte> bytes) =>
        bytes.Length == 4
            ? (bytes[0] << 24) | (bytes[1] << 16) | (bytes[2] << 8) | bytes[3]
            : 0;

    private static RenderTargetBitmap RenderSquare(BitmapSource source)
    {
        var side = NormalizedPixels;
        var scale = Math.Max(side / (double)source.PixelWidth, side / (double)source.PixelHeight);
        var width = source.PixelWidth * scale;
        var height = source.PixelHeight * scale;
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(31, 33, 39)), null, new Rect(0, 0, side, side));
            drawing.DrawImage(source, new Rect((side - width) / 2d, (side - height) / 2d, width, height));
        }

        var rendered = new RenderTargetBitmap(side, side, 96, 96, PixelFormats.Pbgra32);
        rendered.Render(visual);
        rendered.Freeze();
        return rendered;
    }
}
