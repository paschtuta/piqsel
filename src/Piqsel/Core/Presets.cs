namespace Piqsel.Core;

public sealed record Preset(string Key, string Title, string Caption, int ShortSide, double Factor, string FileTag)
{
    public static readonly Preset[] All =
    {
        new("1080", "1080p", "Full HD", 1080, 0, "1080p"),
        new("1440", "2K", "1440p", 1440, 0, "2K"),
        new("2160", "4K", "Ultra HD", 2160, 0, "4K"),
        new("4320", "8K", "4320p", 4320, 0, "8K"),
        new("x2", "2×", "Double", 0, 2, "2x"),
        new("x4", "4×", "Quadruple", 0, 4, "4x"),
    };

    /// <summary>Resolution presets match the image's short side, so portrait photos scale the same way as landscape ones.</summary>
    public (int Width, int Height) TargetFor(int width, int height)
    {
        double scale = ShortSide > 0 ? (double)ShortSide / Math.Min(width, height) : Factor;
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }
}

/// <summary>
/// No arbitrary cap: only what the hardware and file formats can physically do.
/// </summary>
public static class Limits
{
    /// <summary>Skia's rasterizer works in 16.16 fixed point, so it can't draw past 32767 px per side.</summary>
    public const int MaxSide = 32767;

    /// <summary>The WebP format itself stores dimensions in 14 bits.</summary>
    public const int MaxWebpSide = 16383;

    /// <summary>Skia allocates a bitmap as one block of at most 2 GB, i.e. ~536 MP at 4 bytes per pixel.</summary>
    public const long BufferMaxPixels = int.MaxValue / 4;

    /// <summary>
    /// Pixel budget from installed RAM: at 4 bytes per pixel the result, one working copy and
    /// the encoder's buffers have to fit in about half of memory (16 GB RAM → ~500 MP).
    /// </summary>
    public static readonly long MemoryMaxPixels =
        Math.Max(100_000_000, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 2 / 16);

    public static readonly long MaxPixels = Math.Min(BufferMaxPixels, MemoryMaxPixels);

    public static int MaxSideFor(OutputFormat format) => format == OutputFormat.Webp ? MaxWebpSide : MaxSide;

    public static bool Allowed(int width, int height, OutputFormat format) =>
        width >= 1 && height >= 1 && width <= MaxSideFor(format) && height <= MaxSideFor(format)
        && (long)width * height <= MaxPixels;

    /// <summary>Why a size isn't possible, for tooltips and hints. Null when it is.</summary>
    public static string? Problem(int width, int height, OutputFormat format)
    {
        if (width < 1 || height < 1) return "Enter a width and height.";
        if (format == OutputFormat.Webp && Math.Max(width, height) > MaxWebpSide)
            return $"WebP can't go past {MaxWebpSide:N0} px per side. Pick PNG or JPG for bigger images.";
        if (Math.Max(width, height) > MaxSide) return $"Images can be at most {MaxSide:N0} px per side.";
        if ((long)width * height > MaxPixels)
            return MaxPixels == BufferMaxPixels
                ? $"One image can hold at most about {MaxPixels / 1_000_000:N0} MP (2 GB of pixels)."
                : $"That's more than this PC's memory can hold (about {MaxPixels / 1_000_000:N0} MP).";
        return null;
    }
}
