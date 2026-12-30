using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FPVChaseAndTag.App.Services;

internal static partial class DroneThumbnailExtractor
{
    private const int MaximumCropAnalysisSide = 512;
    private const int SavedDroneChromaThreshold = 8;
    private const int SavedDroneLightnessThreshold = 12;

    private static BitmapSource CropSavedDrone(BitmapSource bitmap)
    {
        BitmapSource analysis = bitmap;
        var longestImageSide = Math.Max(bitmap.PixelWidth, bitmap.PixelHeight);
        if (longestImageSide > MaximumCropAnalysisSide)
        {
            var scale = (double)MaximumCropAnalysisSide / longestImageSide;
            analysis = new TransformedBitmap(bitmap, new ScaleTransform(scale, scale));
        }

        var converted = new FormatConvertedBitmap(analysis, PixelFormats.Bgra32, null, 0);
        var width = converted.PixelWidth;
        var height = converted.PixelHeight;
        var stride = checked(width * 4);
        var buffer = new byte[checked(stride * height)];
        converted.CopyPixels(buffer, stride, 0);
        var pixels = new PixelBuffer(width, height, stride, buffer);
        if (FindSavedDroneBounds(pixels) is not { } bounds)
        {
            return bitmap;
        }

        var scaleX = (double)bitmap.PixelWidth / width;
        var scaleY = (double)bitmap.PixelHeight / height;
        var left = (int)Math.Floor(bounds.X * scaleX);
        var top = (int)Math.Floor(bounds.Y * scaleY);
        var right = (int)Math.Ceiling((bounds.X + bounds.Width) * scaleX);
        var bottom = (int)Math.Ceiling((bounds.Y + bounds.Height) * scaleY);
        var side = PaddedDroneSide(Math.Max(right - left, bottom - top));
        if (side >= Math.Min(bitmap.PixelWidth, bitmap.PixelHeight))
        {
            return bitmap;
        }

        var x = Math.Clamp((left + right - side) / 2, 0, bitmap.PixelWidth - side);
        var y = Math.Clamp((top + bottom - side) / 2, 0, bitmap.PixelHeight - side);
        var cropped = new CroppedBitmap(bitmap, new Int32Rect(x, y, side, side));
        cropped.Freeze();
        return cropped;
    }

    private static Int32Rect? FindSavedDroneBounds(PixelBuffer pixels)
    {
        var columns = new int[pixels.Width];
        var rows = new int[pixels.Height];
        var radius = Math.Max(3, Math.Min(pixels.Width, pixels.Height) / 12);
        for (var y = 0; y < pixels.Height; y++)
        {
            for (var x = 0; x < pixels.Width; x++)
            {
                if (IsSavedDronePixel(pixels, x, y, radius))
                {
                    columns[x]++;
                    rows[y]++;
                }
            }
        }

        // A projection needs neighboring support to ignore isolated JPEG noise.
        var left = Array.FindIndex(columns, count => count >= 2);
        var top = Array.FindIndex(rows, count => count >= 2);
        var right = Array.FindLastIndex(columns, count => count >= 2);
        var bottom = Array.FindLastIndex(rows, count => count >= 2);
        return left >= 0 && top >= 0 && right - left >= 3 && bottom - top >= 3
            ? new Int32Rect(left, top, right - left + 1, bottom - top + 1)
            : null;
    }

    private static bool IsSavedDronePixel(PixelBuffer pixels, int x, int y, int radius)
    {
        var color = pixels.GetColor(x, y);
        var minimum = Math.Min(color.Red, Math.Min(color.Green, color.Blue));
        var maximum = Math.Max(color.Red, Math.Max(color.Green, color.Blue));
        // The saved render has a neutral vignette. Chroma retains dark colored
        // propeller tips even when their brightness matches that background.
        if (maximum - minimum >= SavedDroneChromaThreshold)
        {
            return true;
        }

        var left = Lightness(pixels.GetColor(Math.Max(0, x - radius), y));
        var right = Lightness(pixels.GetColor(Math.Min(pixels.Width - 1, x + radius), y));
        var above = Lightness(pixels.GetColor(x, Math.Max(0, y - radius)));
        var below = Lightness(pixels.GetColor(x, Math.Min(pixels.Height - 1, y + radius)));
        var lowerReference = Math.Min(Math.Min(left, right), Math.Min(above, below));
        var upperReference = Math.Max(Math.Max(left, right), Math.Max(above, below));
        var lightness = Lightness(color);
        return lightness <= lowerReference - SavedDroneLightnessThreshold ||
            lightness >= upperReference + SavedDroneLightnessThreshold;
    }

    private static int Lightness(Rgb color) => (color.Red + 2 * color.Green + color.Blue) / 4;

    private static int PaddedDroneSide(int subjectSide) =>
        subjectSide + 2 * Math.Max(2, (int)Math.Ceiling(subjectSide * 0.07));

    private readonly record struct Rgb(byte Red, byte Green, byte Blue);

    private sealed class PixelBuffer(int width, int height, int stride, byte[] bytes)
    {
        public int Width => width;
        public int Height => height;

        public Rgb GetColor(int x, int y)
        {
            var offset = checked(y * stride + x * 4);
            return new(bytes[offset + 2], bytes[offset + 1], bytes[offset]);
        }
    }
}
