using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FPVChaseAndTag.Networking.Protocol;

namespace FPVChaseAndTag.App.Services;

internal sealed record DroneThumbnailCaptureResult(
    byte[]? PngBytes,
    int PixelWidth,
    int PixelHeight,
    string? Sha256,
    byte[]? PreviewPngBytes,
    int PreviewPixelWidth,
    int PreviewPixelHeight,
    string? PreviewSha256)
{
    public bool Succeeded => PngBytes is { Length: > 0 };

    public bool HasLocalPreview => PreviewPngBytes is { Length: > 0 };
}

internal static partial class DroneThumbnailExtractor
{
    internal const int MaximumThumbnailDimension = DroneProfilePayload.MaximumThumbnailPixels;
    internal const int MaximumPngBytes = DroneProfilePayload.MaximumThumbnailBytes;
    internal const int MaximumLocalPreviewDimension = 256;
    internal const int MaximumLocalPreviewPngBytes = 192 * 1024;
    private static readonly int[] SmallerThumbnailDimensions = [112, 96, 80, 64, 48, 32];
    private static readonly int[] LocalPreviewDimensions = [256, 224, 192, 160, 128];

    internal static DroneThumbnailCaptureResult? TryNormalizeJpeg(byte[] jpeg)
    {
        if (!TryReadJpegSize(jpeg, out var width, out var height))
        {
            return null;
        }
        try
        {
            using var stream = new MemoryStream(jpeg, writable: false);
            var decoder = new JpegBitmapDecoder(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            var bitmap = decoder.Frames.SingleOrDefault();
            return bitmap?.PixelWidth == width && bitmap.PixelHeight == height
                ? Normalize(CropSavedDrone(bitmap))
                : null;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or
                                           ArgumentException or NotSupportedException or ExternalException)
        {
            return null;
        }
    }

    private static bool TryReadJpegSize(ReadOnlySpan<byte> jpeg, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (jpeg.Length is < 16 or > 1024 * 1024 ||
            jpeg[0] != 0xff || jpeg[1] != 0xd8 || jpeg[^2] != 0xff || jpeg[^1] != 0xd9)
        {
            return false;
        }

        for (var offset = 2; offset <= jpeg.Length - 4;)
        {
            if (jpeg[offset++] != 0xff)
            {
                return false;
            }
            while (offset < jpeg.Length && jpeg[offset] == 0xff)
            {
                offset++;
            }
            if (offset > jpeg.Length - 3 || jpeg[offset] is 0xda or 0xd9)
            {
                return false;
            }
            var marker = jpeg[offset++];
            var length = (jpeg[offset] << 8) | jpeg[offset + 1];
            if (length < 2 || length > jpeg.Length - offset)
            {
                return false;
            }
            if (marker is 0xc0 or 0xc1 or 0xc2 && length >= 8)
            {
                height = (jpeg[offset + 3] << 8) | jpeg[offset + 4];
                width = (jpeg[offset + 5] << 8) | jpeg[offset + 6];
                return width is >= 16 and <= 2048 && height is >= 16 and <= 2048;
            }
            offset += length;
        }
        return false;
    }

    internal static DroneThumbnailCaptureResult Normalize(BitmapSource bitmap)
    {
        var preview = EncodeBoundedPng(
            bitmap,
            LocalPreviewDimensions,
            MaximumLocalPreviewPngBytes,
            "The local preview encoding is outside the allowed range.");
        var thumbnail = EncodeBoundedPng(
            bitmap,
            ThumbnailDimensions(),
            MaximumPngBytes,
            "The thumbnail encoding is outside the allowed range.");
        return new(
            thumbnail.PngBytes,
            thumbnail.PixelWidth,
            thumbnail.PixelHeight,
            thumbnail.Sha256,
            preview.PngBytes,
            preview.PixelWidth,
            preview.PixelHeight,
            preview.Sha256);
    }

    private static IEnumerable<int> ThumbnailDimensions()
    {
        yield return MaximumThumbnailDimension;
        foreach (var candidate in SmallerThumbnailDimensions)
        {
            if (candidate < MaximumThumbnailDimension)
            {
                yield return candidate;
            }
        }
    }

    private static EncodedPng EncodeBoundedPng(
        BitmapSource bitmap,
        IEnumerable<int> targetDimensions,
        int maximumBytes,
        string failureMessage)
    {
        foreach (var targetDimension in targetDimensions)
        {
            BitmapSource normalized = bitmap;
            var longestSide = Math.Max(bitmap.PixelWidth, bitmap.PixelHeight);
            if (targetDimension != longestSide)
            {
                var scale = targetDimension / (double)longestSide;
                normalized = new TransformedBitmap(
                    bitmap,
                    new ScaleTransform(scale, scale));
                normalized.Freeze();
            }
            if (normalized.PixelWidth < DroneProfilePayload.MinimumThumbnailPixels ||
                normalized.PixelHeight < DroneProfilePayload.MinimumThumbnailPixels)
            {
                continue;
            }
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(normalized));
            using var output = new MemoryStream();
            encoder.Save(output);
            if (output.Length is < 64 || output.Length > maximumBytes)
            {
                continue;
            }
            var png = output.ToArray();
            return new(
                png,
                normalized.PixelWidth,
                normalized.PixelHeight,
                Convert.ToHexString(SHA256.HashData(png)));
        }
        throw new InvalidDataException(failureMessage);
    }

    private sealed record EncodedPng(
        byte[] PngBytes,
        int PixelWidth,
        int PixelHeight,
        string Sha256);
}
