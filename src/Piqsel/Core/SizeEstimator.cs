using SkiaSharp;

namespace Piqsel.Core;

/// <summary>
/// Predicts the output file size by upscaling a few sample patches, encoding them in the chosen
/// format and extrapolating the bytes per pixel to the full target size.
/// </summary>
public static class SizeEstimator
{
    const int Patch = 256;

    static readonly (float X, float Y)[] Centers =
        { (0.5f, 0.5f), (0.25f, 0.25f), (0.75f, 0.25f), (0.25f, 0.75f), (0.75f, 0.75f) };

    public static long Estimate(SKBitmap source, int width, int height, OutputFormat format, int quality, bool ai, CancellationToken ct)
    {
        using var image = SKImage.FromBitmap(source);
        var sampling = new SKSamplingOptions(SKCubicResampler.CatmullRom);
        double sx = (double)width / source.Width, sy = (double)height / source.Height;

        // Small outputs: just encode the real thing.
        if ((long)width * height <= 640L * 640)
        {
            using var whole = Resizer.Crop(image, new SKRect(0, 0, source.Width, source.Height), width, height, sampling);
            return ImageIO.Encode(whole, format, quality).Length;
        }

        int pw = Math.Min(Patch, width), ph = Math.Min(Patch, height);
        double srcW = pw / sx, srcH = ph / sy;
        double bytesPerPixel = 0;
        foreach (var (cx, cy) in Centers)
        {
            ct.ThrowIfCancellationRequested();
            double left = Math.Clamp(cx * source.Width - srcW / 2, 0, Math.Max(0, source.Width - srcW));
            double top = Math.Clamp(cy * source.Height - srcH / 2, 0, Math.Max(0, source.Height - srcH));
            var rect = new SKRect((float)left, (float)top, (float)(left + srcW), (float)(top + srcH));
            using var patch = Resizer.Crop(image, rect, pw, ph, sampling);
            int bytes = ImageIO.Encode(patch, format, quality).Length - HeaderBytes(format);
            bytesPerPixel += Math.Max(bytes, 16) / (double)(pw * ph);
        }
        bytesPerPixel /= Centers.Length;

        // AI output carries more fine texture than a plain resample, which costs a little more space.
        double aiFactor = !ai ? 1 : format switch { OutputFormat.Png => 1.32, _ => 1.15 };
        return (long)(bytesPerPixel * width * height * aiFactor) + HeaderBytes(format);
    }

    static int HeaderBytes(OutputFormat f) => f switch
    {
        OutputFormat.Jpeg => 620,
        OutputFormat.Webp => 40,
        _ => 70,
    };
}
