using System.IO;
using SkiaSharp;

namespace Piqsel.Core;

public enum OutputFormat { Png, Jpeg, Webp }

/// <summary>Platform-neutral decoding and encoding (shared by the Windows and Mac apps).</summary>
public static class ImageIO
{
    public static readonly string[] SupportedExtensions =
        { ".png", ".jpg", ".jpeg", ".jfif", ".webp", ".bmp", ".gif", ".ico", ".heic", ".avif", ".tif", ".tiff" };

    public static bool IsSupported(string path) =>
        SupportedExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>Decodes an image file and bakes in its EXIF orientation.</summary>
    public static SKBitmap Load(string path, out OutputFormat sourceFormat)
    {
        var data = File.ReadAllBytes(path);
        using var codec = SKCodec.Create(new MemoryStream(data));
        if (codec != null)
        {
            sourceFormat = codec.EncodedFormat switch
            {
                SKEncodedImageFormat.Jpeg => OutputFormat.Jpeg,
                SKEncodedImageFormat.Webp => OutputFormat.Webp,
                _ => OutputFormat.Png,
            };
            var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            var bmp = new SKBitmap(info);
            var result = codec.GetPixels(info, bmp.GetPixels());
            if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
            {
                bmp.Dispose();
                throw new InvalidDataException($"Couldn't read this image ({result}).");
            }
            return ApplyOrigin(bmp, codec.EncodedOrigin);
        }

        // Formats Skia can't open (TIFF, HEIC, ...) go to the platform's own decoder, if the app provides one.
        sourceFormat = OutputFormat.Png;
        return FallbackDecoder?.Invoke(data) ?? throw new InvalidDataException("This image format isn't supported.");
    }

    /// <summary>Platform decoder for formats Skia doesn't handle (WIC on Windows).</summary>
    public static Func<byte[], SKBitmap>? FallbackDecoder { get; set; }

    /// <summary>Returns the bitmap itself when it is already BGRA premultiplied, otherwise a converted copy.</summary>
    public static SKBitmap AsBgraPremul(SKBitmap bmp)
    {
        if (bmp.ColorType == SKColorType.Bgra8888 && bmp.AlphaType == SKAlphaType.Premul) return bmp;
        var copy = new SKBitmap(new SKImageInfo(bmp.Width, bmp.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(copy);
        canvas.Clear(SKColors.Transparent);
        canvas.DrawBitmap(bmp, 0, 0);
        return copy;
    }
    static SKBitmap ApplyOrigin(SKBitmap bmp, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default) return bmp;

        bool swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        int w = swap ? bmp.Height : bmp.Width, h = swap ? bmp.Width : bmp.Height;
        var rotated = new SKBitmap(new SKImageInfo(w, h, bmp.ColorType, bmp.AlphaType));
        using (var c = new SKCanvas(rotated))
        {
            c.Clear(SKColors.Transparent);
            switch (origin)
            {
                case SKEncodedOrigin.TopRight: c.Translate(w, 0); c.Scale(-1, 1); break;
                case SKEncodedOrigin.BottomRight: c.Translate(w, h); c.RotateDegrees(180); break;
                case SKEncodedOrigin.BottomLeft: c.Translate(0, h); c.Scale(1, -1); break;
                case SKEncodedOrigin.LeftTop: c.RotateDegrees(90); c.Scale(1, -1); break;
                case SKEncodedOrigin.RightTop: c.Translate(w, 0); c.RotateDegrees(90); break;
                case SKEncodedOrigin.RightBottom: c.Translate(w, h); c.RotateDegrees(90); c.Scale(-1, 1); break;
                case SKEncodedOrigin.LeftBottom: c.Translate(0, h); c.RotateDegrees(-90); break;
            }
            c.DrawBitmap(bmp, 0, 0);
        }
        bmp.Dispose();
        return rotated;
    }

    public static byte[] Encode(SKBitmap bmp, OutputFormat format, int quality)
    {
        SKBitmap? flattened = null;
        try
        {
            var src = bmp;
            if (format == OutputFormat.Jpeg)
            {
                // JPEG has no alpha: flatten transparent areas onto white.
                flattened = new SKBitmap(new SKImageInfo(bmp.Width, bmp.Height, SKColorType.Bgra8888, SKAlphaType.Opaque));
                using var c = new SKCanvas(flattened);
                c.Clear(SKColors.White);
                c.DrawBitmap(bmp, 0, 0);
                src = flattened;
            }
            using var image = SKImage.FromBitmap(src);
            var skFormat = format switch
            {
                OutputFormat.Jpeg => SKEncodedImageFormat.Jpeg,
                OutputFormat.Webp => SKEncodedImageFormat.Webp,
                _ => SKEncodedImageFormat.Png,
            };
            using var data = image.Encode(skFormat, format == OutputFormat.Png ? 100 : quality)
                ?? throw new InvalidOperationException("Encoding failed.");
            return data.ToArray();
        }
        finally
        {
            flattened?.Dispose();
        }
    }

    public static string Extension(OutputFormat f) => f switch
    {
        OutputFormat.Jpeg => ".jpg",
        OutputFormat.Webp => ".webp",
        _ => ".png",
    };

    public static string Label(OutputFormat f) => f switch
    {
        OutputFormat.Jpeg => "JPG",
        OutputFormat.Webp => "WebP",
        _ => "PNG",
    };

    public static string FormatBytes(double bytes)
    {
        if (bytes < 1024) return $"{bytes:0} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024:0} KB";
        if (bytes < 1024d * 1024 * 1024) return $"{bytes / 1024 / 1024:0.0} MB";
        return $"{bytes / 1024 / 1024 / 1024:0.00} GB";
    }
}
