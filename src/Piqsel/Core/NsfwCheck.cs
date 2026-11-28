using System.IO;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

namespace Piqsel.Core;

/// <summary>
/// Offline NSFW classifier: Marqo/nsfw-image-detection-384 (ViT-tiny, Apache-2.0) exported to
/// ONNX by tools/export-nsfw-model.py. Returns the probability that an image is NSFW.
/// </summary>
public static class NsfwCheck
{
    /// <summary>Same cut-off the database enforces on posts.nsfw_score.</summary>
    public const float Threshold = 0.5f;

    const int Size = 384;
    const string FileName = "nsfw-vit-tiny-384.onnx";
    static readonly object Gate = new();
    static InferenceSession? _session;

    /// <summary>Next to the app on Windows; in Contents/Resources/models inside the macOS bundle.</summary>
    static string ModelPath
    {
        get
        {
            var local = Path.Combine(AppContext.BaseDirectory, "models", FileName);
            return File.Exists(local) ? local : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Resources", "models", FileName));
        }
    }

    public static bool Available => File.Exists(ModelPath);

    public static float Score(SKBitmap bitmap)
    {
        // Same preprocessing as timm: shorter side to 384 (bicubic), center crop, scale to [-1, 1].
        double scale = (double)Size / Math.Min(bitmap.Width, bitmap.Height);
        int rw = Math.Max(Size, (int)Math.Round(bitmap.Width * scale));
        int rh = Math.Max(Size, (int)Math.Round(bitmap.Height * scale));
        using var resized = Resizer.Resize(bitmap, rw, rh);
        int ox = (rw - Size) / 2, oy = (rh - Size) / 2;

        var tensor = new DenseTensor<float>(new[] { 1, 3, Size, Size });
        var pixels = resized.GetPixelSpan();
        int rowBytes = resized.RowBytes;
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                int i = (y + oy) * rowBytes + (x + ox) * 4;
                // BGRA premultiplied: transparent areas are composited onto white.
                int white = 255 - pixels[i + 3];
                tensor[0, 0, y, x] = (pixels[i + 2] + white) / 127.5f - 1f;
                tensor[0, 1, y, x] = (pixels[i + 1] + white) / 127.5f - 1f;
                tensor[0, 2, y, x] = (pixels[i] + white) / 127.5f - 1f;
            }
        }

        lock (Gate)
        {
            _session ??= new InferenceSession(ModelPath);
            using var results = _session.Run(new[] { NamedOnnxValue.CreateFromTensor("pixels", tensor) });
            // Output is [NSFW, SFW] probabilities.
            return results[0].AsEnumerable<float>().First();
        }
    }
}
