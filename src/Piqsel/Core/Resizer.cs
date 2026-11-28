using SkiaSharp;

namespace Piqsel.Core;

public static class Resizer
{
    static readonly SKPaint CopyPaint = new() { BlendMode = SKBlendMode.Src, IsAntialias = false };

    /// <summary>
    /// High quality resize. Upscaling uses Catmull-Rom; large downscales halve with a box filter
    /// first so the final cubic pass never aliases.
    /// </summary>
    public static SKBitmap Resize(SKBitmap source, int width, int height)
    {
        var current = source;
        while (current.Width / 2 >= width && current.Height / 2 >= height)
        {
            var half = Draw(current, current.Width / 2, current.Height / 2, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None));
            if (current != source) current.Dispose();
            current = half;
        }

        if (current.Width == width && current.Height == height)
            return current == source ? current.Copy() : current;

        bool upscaling = width > current.Width || height > current.Height;
        var sampling = new SKSamplingOptions(upscaling ? SKCubicResampler.CatmullRom : SKCubicResampler.Mitchell);
        var result = Draw(current, width, height, sampling);
        if (current != source) current.Dispose();
        return result;
    }

    static SKBitmap Draw(SKBitmap source, int width, int height, SKSamplingOptions sampling)
    {
        var result = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(result);
        using var image = SKImage.FromBitmap(source);
        canvas.DrawImage(image, new SKRect(0, 0, source.Width, source.Height), new SKRect(0, 0, width, height), sampling, CopyPaint);
        return result;
    }

    /// <summary>Draws <paramref name="sourceRect"/> of an image into a new bitmap of the given size.</summary>
    public static SKBitmap Crop(SKImage image, SKRect sourceRect, int width, int height, SKSamplingOptions sampling)
    {
        var result = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.Transparent);
        canvas.DrawImage(image, sourceRect, new SKRect(0, 0, width, height), sampling, CopyPaint);
        return result;
    }

    public static SKBitmap Fit(SKBitmap source, int maxSide)
    {
        double s = Math.Min(1.0, (double)maxSide / Math.Max(source.Width, source.Height));
        return Resize(source, Math.Max(1, (int)Math.Round(source.Width * s)), Math.Max(1, (int)Math.Round(source.Height * s)));
    }
}
