using System.Windows.Media;
using System.Windows.Media.Imaging;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.Tests.Fixtures;

partial class Program
{
    static void SavedDroneThumbnailCropPreservesTheSubject()
    {
        RunOnSta(() =>
        {
            var cropped = DroneThumbnailExtractor.TryNormalizeJpeg(SavedDroneThumbnailFixture.Create());
            Equal(true, cropped is { Succeeded: true, HasLocalPreview: true });
            var (left, right) = MeasureColoredWidth(cropped!.PreviewPngBytes!);
            var side = cropped.PreviewPixelWidth;
            Equal(true, right - left + 1 >= side * 0.80 && right - left + 1 <= side * 0.92);
            Equal(true, left >= side * 0.035 && side - right - 1 >= side * 0.035);
            Equal(true, Math.Abs(left - (side - right - 1)) <= 3);

            var (wireLeft, wireRight) = MeasureColoredWidth(cropped.PngBytes!);
            Equal(true, wireRight - wireLeft + 1 >= cropped.PixelWidth * 0.78);
            Equal(true, wireLeft > 1 && cropped.PixelWidth - wireRight > 2);

            var edgeToEdge = DroneThumbnailExtractor.TryNormalizeJpeg(SavedDroneThumbnailFixture.Create(reachesEdges: true));
            Equal(true, edgeToEdge is { Succeeded: true, HasLocalPreview: true });
            var (fullLeft, fullRight) = MeasureColoredWidth(edgeToEdge!.PreviewPngBytes!);
            Equal(0, fullLeft);
            Equal(edgeToEdge.PreviewPixelWidth - 1, fullRight);

            var blank = DroneThumbnailExtractor.TryNormalizeJpeg(SavedDroneThumbnailFixture.Create(blank: true));
            Equal(true, blank is { Succeeded: true, HasLocalPreview: true });
            Equal((-1, -1), MeasureColoredWidth(blank!.PreviewPngBytes!));
        });
    }

    private static (int Left, int Right) MeasureColoredWidth(byte[] png)
    {
        using var stream = new MemoryStream(png, writable: false);
        var (bitmap, pixels, stride) = ReadCropPixels(stream);
        var columns = new int[bitmap.PixelWidth];
        for (var y = 0; y < bitmap.PixelHeight; y++)
        {
            for (var x = 0; x < bitmap.PixelWidth; x++)
            {
                var offset = y * stride + x * 4;
                var minimum = Math.Min(pixels[offset], Math.Min(pixels[offset + 1], pixels[offset + 2]));
                var maximum = Math.Max(pixels[offset], Math.Max(pixels[offset + 1], pixels[offset + 2]));
                if (maximum - minimum >= 8)
                {
                    columns[x]++;
                }
            }
        }

        return (Array.FindIndex(columns, count => count >= 2), Array.FindLastIndex(columns, count => count >= 2));
    }

    private static DroneThumbnailFrame CreateBadgeAdjacentDroneCardFrame()
    {
        const int width = 1280;
        const int height = 720;
        const int stride = width * 4;
        const int left = 160;
        const int top = 48;
        const int size = 96;
        var pixels = new byte[stride * height];
        FillRectangle(pixels, stride, 0, 0, width, height, 24, 24, 27);
        FillRectangle(pixels, stride, left, top, size, size, 31, 34, 40);
        DrawBorder(pixels, stride, left, top, size, 2, 250, 250, 250);
        FillRectangle(pixels, stride, left + 8, top + 8, 9, 9, 238, 181, 35);
        DrawCropFixtureLine(pixels, stride, left + 28, top + 28, left + 68, top + 68, 5, 20, 130, 245);
        DrawCropFixtureLine(pixels, stride, left + 68, top + 28, left + 28, top + 68, 5, 45, 195, 255);
        foreach (var (motorX, motorY) in new[]
                 {
                     (left + 22, top + 22),
                     (left + 62, top + 22),
                     (left + 22, top + 62),
                     (left + 62, top + 62),
                 })
        {
            FillRectangle(pixels, stride, motorX, motorY, 12, 12, 20, 130, 245);
            FillRectangle(pixels, stride, motorX + 3, motorY + 3, 6, 6, 31, 34, 40);
        }
        FillRectangle(pixels, stride, left + 39, top + 42, 18, 12, 45, 195, 255);
        return new DroneThumbnailFrame(width, height, stride, pixels);
    }

    private static void DrawCropFixtureLine(
        byte[] pixels,
        int stride,
        int startX,
        int startY,
        int endX,
        int endY,
        int thickness,
        byte red,
        byte green,
        byte blue)
    {
        var steps = Math.Max(Math.Abs(endX - startX), Math.Abs(endY - startY));
        for (var step = 0; step <= steps; step++)
        {
            var fraction = steps == 0 ? 0d : (double)step / steps;
            var x = (int)Math.Round(startX + (endX - startX) * fraction);
            var y = (int)Math.Round(startY + (endY - startY) * fraction);
            FillRectangle(
                pixels,
                stride,
                x - thickness / 2,
                y - thickness / 2,
                thickness,
                thickness,
                red,
                green,
                blue);
        }
    }

    private static int CountGoldPixels(byte[] pngBytes)
    {
        using var stream = new MemoryStream(pngBytes, writable: false);
        var (_, pixels, _) = ReadCropPixels(stream);
        var count = 0;
        for (var offset = 0; offset < pixels.Length; offset += 4)
        {
            var blue = pixels[offset];
            var green = pixels[offset + 1];
            var red = pixels[offset + 2];
            if (red >= 220 && green is >= 140 and <= 220 && blue <= 80)
            {
                count++;
            }
        }
        return count;
    }

    private static (BitmapSource Bitmap, byte[] Pixels, int Stride) ReadCropPixels(Stream stream)
    {
        var decoder = BitmapDecoder.Create(
            stream,
            BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.OnLoad);
        var bitmap = new FormatConvertedBitmap(decoder.Frames[0], PixelFormats.Bgra32, null, 0);
        bitmap.Freeze();
        var stride = checked(bitmap.PixelWidth * 4);
        var pixels = new byte[checked(stride * bitmap.PixelHeight)];
        bitmap.CopyPixels(pixels, stride, 0);
        return (bitmap, pixels, stride);
    }
}
