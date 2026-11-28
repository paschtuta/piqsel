using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Piqsel.Core;
using SkiaSharp;

namespace Piqsel;

/// <summary>Copies Skia bitmaps into Avalonia bitmaps for display.</summary>
public static class SkiaBridge
{
    /// <summary>Decodes image bytes (any format Skia reads, WebP included) into a small display bitmap.</summary>
    public static WriteableBitmap? DecodeThumbnail(byte[] bytes, int maxSide)
    {
        using var decoded = SKBitmap.Decode(bytes);
        if (decoded == null) return null;
        using var small = Resizer.Fit(decoded, maxSide);
        return ToAvalonia(small);
    }

    /// <summary>Loads an image file as a small display bitmap.</summary>
    public static WriteableBitmap? LoadThumbnail(string path, int maxSide)
    {
        using var image = ImageIO.Load(path, out _);
        using var small = Resizer.Fit(image, maxSide);
        return ToAvalonia(small);
    }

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
