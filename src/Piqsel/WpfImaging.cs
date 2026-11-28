using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Piqsel.Core;
using SkiaSharp;

namespace Piqsel;

/// <summary>Conversion between Skia and WPF bitmaps, plus WIC decoding for formats Skia lacks.</summary>
public static class WpfImaging
{
    public static SKBitmap Decode(byte[] data)
    {
        var frame = BitmapFrame.Create(new MemoryStream(data), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        return FromBitmapSource(frame);
    }

    /// <summary>
    /// Decodes image bytes with Skia into a small frozen BitmapSource. Used instead of WPF's own
    /// decoders for anything that may be WebP: Windows only decodes WebP when the optional Store
    /// codec is installed, which many PCs (and LTSC editions) don't have.
    /// </summary>
    public static BitmapSource? DecodeThumbnail(byte[] data, int maxSide)
    {
        using var decoded = SKBitmap.Decode(data);
        if (decoded == null) return null;
        using var small = Resizer.Fit(decoded, maxSide);
        return ToBitmapSource(small);
    }

    public static SKBitmap FromBitmapSource(BitmapSource source)
    {
        var converted = source.Format == PixelFormats.Pbgra32 ? source : new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);
        var bmp = new SKBitmap(new SKImageInfo(converted.PixelWidth, converted.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul));
        converted.CopyPixels(new System.Windows.Int32Rect(0, 0, converted.PixelWidth, converted.PixelHeight),
            bmp.GetPixels(), bmp.ByteCount, bmp.RowBytes);
        return bmp;
    }

    public static BitmapSource ToBitmapSource(SKBitmap bmp)
    {
        var src = ImageIO.AsBgraPremul(bmp);
        try
        {
            var wb = new WriteableBitmap(src.Width, src.Height, 96, 96, PixelFormats.Pbgra32, null);
            wb.WritePixels(new System.Windows.Int32Rect(0, 0, src.Width, src.Height), src.GetPixels(), src.ByteCount, src.RowBytes);
            wb.Freeze();
            return wb;
        }
        finally
        {
            if (src != bmp) src.Dispose();
        }
    }
}
