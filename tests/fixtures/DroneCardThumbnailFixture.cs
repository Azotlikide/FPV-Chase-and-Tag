using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FPVChaseAndTag.Networking.Protocol;

namespace FPVChaseAndTag.App.Services;

internal readonly record struct DroneThumbnailFrame(
    int Width,
    int Height,
    int Stride,
    byte[] Pixels);

internal static class DroneCardThumbnailFixture
{
    private const int MaximumSourceWidth = 7_680;
    private const int MaximumSourceHeight = 4_320;
    private const long MaximumSourcePixels = 33_177_600;
    private const int WhiteThreshold = 205;
    private const int WhiteChromaTolerance = 38;

    private static void ValidateDimensions(int width, int height)
    {
        if (width < 640 || height < 360 || width > MaximumSourceWidth ||
            height > MaximumSourceHeight || checked((long)width * height) > MaximumSourcePixels)
        {
            throw new InvalidDataException("The source dimensions are outside the allowed range.");
        }
    }

    internal static DroneThumbnailCaptureResult Extract(DroneThumbnailFrame frame)
    {
        ValidateDimensions(frame.Width, frame.Height);
        if (frame.Stride != checked(frame.Width * 4) ||
            frame.Pixels.Length != checked(frame.Stride * frame.Height))
        {
            throw new InvalidDataException("The source pixel buffer is invalid.");
        }

        var source = new PixelBuffer(frame);
        var candidate = FindCandidate(source);
        var inset = Math.Max(2, (int)Math.Round(candidate.Size * 0.018));
        var cardCrop = new Int32Rect(
            candidate.Left + inset,
            candidate.Top + inset,
            candidate.Size - inset * 2,
            candidate.Size - inset * 2);
        if (cardCrop.Width < 32 || cardCrop.Height < 32 || cardCrop.X < 0 || cardCrop.Y < 0 ||
            cardCrop.X + cardCrop.Width > source.Width || cardCrop.Y + cardCrop.Height > source.Height)
        {
            throw new InvalidDataException("The detected thumbnail crop is invalid.");
        }
        var foregroundFraction = MeasureForeground(source, cardCrop);
        if (foregroundFraction is < 0.0015 or > 0.80)
        {
            throw new InvalidDataException("The detected card is not a plausible drone thumbnail.");
        }
        var crop = SelectContentCrop(source, cardCrop);

        var pixels = source.Copy(crop);
        var bitmap = BitmapSource.Create(
            crop.Width,
            crop.Height,
            96,
            96,
            PixelFormats.Bgra32,
            null,
            pixels,
            checked(crop.Width * 4));
        bitmap.Freeze();
        return DroneThumbnailExtractor.Normalize(bitmap);
    }

    internal static DroneThumbnailCaptureResult ExtractAndClear(DroneThumbnailFrame frame)
    {
        try
        {
            return Extract(frame);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(frame.Pixels);
        }
    }

    internal static Int32Rect SelectContentCropForTest(DroneThumbnailFrame frame)
    {
        ValidateDimensions(frame.Width, frame.Height);
        if (frame.Stride != checked(frame.Width * 4) ||
            frame.Pixels.Length != checked(frame.Stride * frame.Height))
        {
            throw new InvalidDataException("The source pixel buffer is invalid.");
        }
        var source = new PixelBuffer(frame);
        var candidate = FindCandidate(source);
        var inset = Math.Max(2, (int)Math.Round(candidate.Size * 0.018));
        var cardCrop = new Int32Rect(
            candidate.Left + inset,
            candidate.Top + inset,
            candidate.Size - inset * 2,
            candidate.Size - inset * 2);
        return SelectContentCrop(source, cardCrop);
    }

    private static Int32Rect SelectContentCrop(PixelBuffer pixels, Int32Rect cardCrop)
    {
        var width = cardCrop.Width;
        var height = cardCrop.Height;
        var integralStride = width + 1;
        var integralRed = new long[integralStride * (height + 1)];
        var integralGreen = new long[integralRed.Length];
        var integralBlue = new long[integralRed.Length];
        for (var y = 1; y <= height; y++)
        {
            long rowRed = 0;
            long rowGreen = 0;
            long rowBlue = 0;
            for (var x = 1; x <= width; x++)
            {
                var color = pixels.GetColor(cardCrop.X + x - 1, cardCrop.Y + y - 1);
                rowRed += color.Red;
                rowGreen += color.Green;
                rowBlue += color.Blue;
                var offset = y * integralStride + x;
                integralRed[offset] = integralRed[offset - integralStride] + rowRed;
                integralGreen[offset] = integralGreen[offset - integralStride] + rowGreen;
                integralBlue[offset] = integralBlue[offset - integralStride] + rowBlue;
            }
        }

        var radius = Math.Max(4, Math.Min(width, height) / 10);
        var edgeMargin = Math.Max(2, Math.Min(width, height) / 32);
        var logoLimitX = (int)Math.Round(width * 0.32);
        var logoLimitY = (int)Math.Round(height * 0.32);
        var minimumX = width;
        var minimumY = height;
        var maximumX = -1;
        var maximumY = -1;
        var foreground = 0;
        for (var y = edgeMargin; y < height - edgeMargin; y++)
        {
            for (var x = edgeMargin; x < width - edgeMargin; x++)
            {
                // Uncrashed cards can contain a small brand badge in this
                // corner. It is not part of the selected drone and must not
                // pull the automatic crop away from the centered model.
                if (x < logoLimitX && y < logoLimitY)
                {
                    continue;
                }

                var left = Math.Max(0, x - radius);
                var top = Math.Max(0, y - radius);
                var right = Math.Min(width, x + radius + 1);
                var bottom = Math.Min(height, y + radius + 1);
                var sampleCount = checked((right - left) * (bottom - top));
                var referenceRed = AreaSum(integralRed, integralStride, left, top, right, bottom) /
                    (double)sampleCount;
                var referenceGreen = AreaSum(integralGreen, integralStride, left, top, right, bottom) /
                    (double)sampleCount;
                var referenceBlue = AreaSum(integralBlue, integralStride, left, top, right, bottom) /
                    (double)sampleCount;
                var color = pixels.GetColor(cardCrop.X + x, cardCrop.Y + y);
                var red = color.Red - referenceRed;
                var green = color.Green - referenceGreen;
                var blue = color.Blue - referenceBlue;
                if (red * red + green * green + blue * blue < 625d)
                {
                    continue;
                }

                foreground++;
                minimumX = Math.Min(minimumX, x);
                minimumY = Math.Min(minimumY, y);
                maximumX = Math.Max(maximumX, x);
                maximumY = Math.Max(maximumY, y);
            }
        }

        var minimumForeground = Math.Max(6, width * height / 1_500);
        if (foreground < minimumForeground || maximumX < minimumX || maximumY < minimumY)
        {
            return cardCrop;
        }
        var contentWidth = maximumX - minimumX + 1;
        var contentHeight = maximumY - minimumY + 1;
        var contentCenterX = (minimumX + maximumX) / 2d;
        var contentCenterY = (minimumY + maximumY) / 2d;
        if (Math.Abs(contentCenterX - (width - 1) / 2d) > width * 0.28 ||
            Math.Abs(contentCenterY - (height - 1) / 2d) > height * 0.28 ||
            contentWidth > width * 0.84 || contentHeight > height * 0.84)
        {
            return cardCrop;
        }

        var minimumDimension = Math.Min(width, height);
        var largestContentDimension = Math.Max(contentWidth, contentHeight);
        var maximumContentCrop = Math.Max(
            DroneProfilePayload.MinimumThumbnailPixels,
            (int)Math.Floor(minimumDimension * 0.84));
        var squareSize = Math.Max(
            DroneProfilePayload.MinimumThumbnailPixels,
            (int)Math.Ceiling(largestContentDimension * 1.5));
        squareSize = Math.Min(maximumContentCrop, squareSize);
        if (squareSize < largestContentDimension)
        {
            return cardCrop;
        }
        var localX = Math.Clamp(
            (int)Math.Round(contentCenterX - squareSize / 2d),
            0,
            width - squareSize);
        var localY = Math.Clamp(
            (int)Math.Round(contentCenterY - squareSize / 2d),
            0,
            height - squareSize);

        // The ignored badge is confined to the top-left corner. If the safety
        // margin still overlaps that corner, move one crop edge just past the
        // bounded badge zone while retaining every detected model pixel.
        var badgeSafeEdge = (int)Math.Ceiling(minimumDimension * 0.17);
        if (localX < badgeSafeEdge && localY < badgeSafeEdge)
        {
            var shiftedY = Math.Min(badgeSafeEdge, height - squareSize);
            if (shiftedY <= minimumY + edgeMargin && shiftedY + squareSize > maximumY)
            {
                localY = shiftedY;
            }
            else
            {
                var shiftedX = Math.Min(badgeSafeEdge, width - squareSize);
                if (shiftedX <= minimumX + edgeMargin && shiftedX + squareSize > maximumX)
                {
                    localX = shiftedX;
                }
            }
        }
        return new Int32Rect(
            cardCrop.X + localX,
            cardCrop.Y + localY,
            squareSize,
            squareSize);
    }

    private static long AreaSum(
        long[] integral,
        int stride,
        int left,
        int top,
        int right,
        int bottom) =>
        integral[bottom * stride + right] -
        integral[top * stride + right] -
        integral[bottom * stride + left] +
        integral[top * stride + left];

    private static Candidate FindCandidate(PixelBuffer pixels)
    {
        var minimumDimension = Math.Min(pixels.Width, pixels.Height);
        var minimumSize = Math.Max(48, (int)Math.Round(minimumDimension * 0.025));
        var maximumSize = Math.Min(512, (int)Math.Round(minimumDimension * 0.20));
        var minimumX = (int)Math.Round(pixels.Width * 0.08);
        var maximumX = (int)Math.Round(pixels.Width * 0.72);
        var minimumY = (int)Math.Round(pixels.Height * 0.015);
        var maximumY = (int)Math.Round(pixels.Height * 0.32);
        var candidates = new List<Candidate>();

        for (var y = minimumY; y < maximumY; y++)
        {
            var x = minimumX;
            while (x < maximumX)
            {
                if (!pixels.IsNearWhite(x, y))
                {
                    x++;
                    continue;
                }
                var start = x;
                while (x < maximumX && pixels.IsNearWhite(x, y))
                {
                    x++;
                }
                var size = x - start;
                if (size < minimumSize || size > maximumSize)
                {
                    continue;
                }

                var band = Math.Max(2, size / 70);
                var bottom = y + size - 1;
                var right = start + size - 1;
                if (bottom >= pixels.Height || right >= pixels.Width)
                {
                    continue;
                }
                var top = HorizontalCoverage(pixels, y, start, right, band);
                var bottomCoverage = HorizontalCoverage(pixels, bottom, start, right, band + 1);
                var left = VerticalCoverage(pixels, start, y, bottom, band + 1);
                var rightCoverage = VerticalCoverage(pixels, right, y, bottom, band + 1);
                var average = (top + bottomCoverage + left + rightCoverage) / 4d;
                if (top < 0.82 || bottomCoverage < 0.68 || left < 0.68 ||
                    rightCoverage < 0.68 || average < 0.76)
                {
                    continue;
                }
                var candidate = new Candidate(start, y, size, average);
                var near = candidates.FindIndex(existing => candidate.IsNear(existing));
                if (near < 0)
                {
                    candidates.Add(candidate);
                }
                else if (candidate.EdgeCoverage > candidates[near].EdgeCoverage)
                {
                    candidates[near] = candidate;
                }
            }
        }
        candidates.Sort((left, right) => right.EdgeCoverage.CompareTo(left.EdgeCoverage));
        if (candidates.Count == 0 ||
            candidates.Count > 1 && candidates[1].EdgeCoverage >= candidates[0].EdgeCoverage - 0.025)
        {
            throw new InvalidDataException("The Current settings thumbnail is absent or ambiguous.");
        }
        return candidates[0];
    }

    private static double HorizontalCoverage(
        PixelBuffer pixels,
        int y,
        int left,
        int right,
        int band)
    {
        var matched = 0;
        for (var x = left; x <= right; x++)
        {
            for (var offset = -band; offset <= band; offset++)
            {
                var sampleY = y + offset;
                if (sampleY >= 0 && sampleY < pixels.Height && pixels.IsNearWhite(x, sampleY))
                {
                    matched++;
                    break;
                }
            }
        }
        return matched / (double)(right - left + 1);
    }

    private static double VerticalCoverage(
        PixelBuffer pixels,
        int x,
        int top,
        int bottom,
        int band)
    {
        var matched = 0;
        for (var y = top; y <= bottom; y++)
        {
            for (var offset = -band; offset <= band; offset++)
            {
                var sampleX = x + offset;
                if (sampleX >= 0 && sampleX < pixels.Width && pixels.IsNearWhite(sampleX, y))
                {
                    matched++;
                    break;
                }
            }
        }
        return matched / (double)(bottom - top + 1);
    }

    private static double MeasureForeground(PixelBuffer pixels, Int32Rect crop)
    {
        var sample = Math.Max(3, Math.Min(crop.Width, crop.Height) / 24);
        long backgroundRed = 0;
        long backgroundGreen = 0;
        long backgroundBlue = 0;
        var backgroundCount = 0;
        foreach (var startY in new[] { crop.Y, crop.Y + crop.Height - sample })
        {
            foreach (var startX in new[] { crop.X, crop.X + crop.Width - sample })
            {
                for (var y = startY; y < startY + sample; y++)
                {
                    for (var x = startX; x < startX + sample; x++)
                    {
                        var color = pixels.GetColor(x, y);
                        backgroundRed += color.Red;
                        backgroundGreen += color.Green;
                        backgroundBlue += color.Blue;
                        backgroundCount++;
                    }
                }
            }
        }
        var referenceRed = backgroundRed / (double)backgroundCount;
        var referenceGreen = backgroundGreen / (double)backgroundCount;
        var referenceBlue = backgroundBlue / (double)backgroundCount;
        var margin = Math.Max(2, crop.Width / 32);
        var foreground = 0;
        var total = 0;
        for (var y = crop.Y + margin; y < crop.Y + crop.Height - margin; y++)
        {
            for (var x = crop.X + margin; x < crop.X + crop.Width - margin; x++)
            {
                var color = pixels.GetColor(x, y);
                var red = color.Red - referenceRed;
                var green = color.Green - referenceGreen;
                var blue = color.Blue - referenceBlue;
                if (red * red + green * green + blue * blue >= 576d)
                {
                    foreground++;
                }
                total++;
            }
        }
        return total == 0 ? 0 : foreground / (double)total;
    }

    private readonly record struct Rgb(byte Red, byte Green, byte Blue);

    private sealed class PixelBuffer(DroneThumbnailFrame frame)
    {
        public int Width => frame.Width;
        public int Height => frame.Height;

        public Rgb GetColor(int x, int y)
        {
            var offset = checked(y * frame.Stride + x * 4);
            return new Rgb(
                frame.Pixels[offset + 2],
                frame.Pixels[offset + 1],
                frame.Pixels[offset]);
        }

        public bool IsNearWhite(int x, int y)
        {
            var color = GetColor(x, y);
            var maximum = Math.Max(color.Red, Math.Max(color.Green, color.Blue));
            var minimum = Math.Min(color.Red, Math.Min(color.Green, color.Blue));
            return minimum >= WhiteThreshold && maximum - minimum <= WhiteChromaTolerance;
        }

        public byte[] Copy(Int32Rect rectangle)
        {
            var destinationStride = checked(rectangle.Width * 4);
            var result = new byte[checked(destinationStride * rectangle.Height)];
            for (var row = 0; row < rectangle.Height; row++)
            {
                Buffer.BlockCopy(
                    frame.Pixels,
                    checked((rectangle.Y + row) * frame.Stride + rectangle.X * 4),
                    result,
                    row * destinationStride,
                    destinationStride);
            }
            return result;
        }
    }

    private sealed record Candidate(int Left, int Top, int Size, double EdgeCoverage)
    {
        public bool IsNear(Candidate other)
        {
            var tolerance = Math.Max(4, Size / 20);
            return Math.Abs(Left - other.Left) <= tolerance &&
                Math.Abs(Top - other.Top) <= tolerance &&
                Math.Abs(Size - other.Size) <= tolerance;
        }
    }
}
