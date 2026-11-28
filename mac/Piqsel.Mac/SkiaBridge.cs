using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Piqsel.Core;
using SkiaSharp;

namespace Piqsel;

/// <summary>Copies Skia bitmaps into Avalonia bitmaps for display.</summary>
public static class SkiaBridge
{
    public static unsafe WriteableBitmap ToAvalonia(SKBitmap bitmap)
    {
        var src = ImageIO.AsBgraPremul(bitmap);
        try
        {
            var wb = new WriteableBitmap(new PixelSize(src.Width, src.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            using var fb = wb.Lock();
            int rowBytes = Math.Min(src.RowBytes, fb.RowBytes);
            byte* from = (byte*)src.GetPixels();
            byte* to = (byte*)fb.Address;
            for (int y = 0; y < src.Height; y++)
                Buffer.MemoryCopy(from + (long)y * src.RowBytes, to + (long)y * fb.RowBytes, fb.RowBytes, rowBytes);
            return wb;
        }
        finally
        {
            if (src != bitmap) src.Dispose();
        }
    }
}
