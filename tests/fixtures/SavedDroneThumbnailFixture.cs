using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FPVChaseAndTag.Tests.Fixtures;

internal static class SavedDroneThumbnailFixture
{
    internal static byte[] Create(bool reachesEdges = false, bool blank = false)
    {
        const int side = 640;
        const int stride = side * 3;
        var pixels = new byte[stride * side];
        var centerX = reachesEdges ? side / 2 : 301;
        var centerY = reachesEdges ? side / 2 : 374;
        var halfWidth = reachesEdges ? side / 2d : 94d;
        for (var y = 0; y < side; y++)
        {
            for (var x = 0; x < side; x++)
            {
                var gx = (x - side / 2d) / (side / 2d);
                var gy = (y - side / 2d) / (side / 2d);
                var gray = (byte)(29 + 14 * Math.Max(0d, 1d - gx * gx - gy * gy));
                var offset = y * stride + x * 3;
                pixels[offset] = pixels[offset + 1] = pixels[offset + 2] = gray;
                var dx = Math.Abs((x + 0.5 - centerX) / halfWidth);
                var dy = Math.Abs((y + 0.5 - centerY) / (halfWidth * 0.6));
                if (blank || dx > 1 || dy > 1)
                {
                    continue;
                }

                var propellerX = (dx - 0.72) / 0.28;
                var propellerY = (dy - 0.76) / 0.16;
                if (propellerX * propellerX + propellerY * propellerY <= 1.02)
                {
                    (pixels[offset], pixels[offset + 1], pixels[offset + 2]) = (56, 36, 17);
                }
                if (dx <= 0.75 && Math.Abs(dx - dy) <= 0.09 || dx <= 0.28 && dy <= 0.35)
                {
                    (pixels[offset], pixels[offset + 1], pixels[offset + 2]) = (218, 121, 36);
                }
                if (Math.Abs(dx - 0.72) <= 0.07 && Math.Abs(dy - 0.76) <= 0.10)
                {
                    (pixels[offset], pixels[offset + 1], pixels[offset + 2]) = (48, 169, 244);
                }
            }
        }

        var image = BitmapSource.Create(side, side, 96, 96, PixelFormats.Bgr24, null, pixels, stride);
        var encoder = new JpegBitmapEncoder { QualityLevel = 90 };
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }
}
