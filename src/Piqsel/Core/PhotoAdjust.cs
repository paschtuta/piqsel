using SkiaSharp;

namespace Piqsel.Core;

/// <summary>Editor settings. Every slider is -100..100 with 0 meaning "unchanged" (vignette, grain and sharpness 0..100).</summary>
public sealed record Adjustments
{
    public float Exposure { get; init; }
    public float Brightness { get; init; }
    public float Contrast { get; init; }
    public float Highlights { get; init; }
    public float Shadows { get; init; }
    public float Saturation { get; init; }
    public float Vibrance { get; init; }
    public float Temperature { get; init; }
    public float Tint { get; init; }
    public float Fade { get; init; }
    public float Sharpness { get; init; }
    public float Vignette { get; init; }
    public float Grain { get; init; }

    public static readonly Adjustments None = new();
    public bool IsNone => this == None;
}

public enum Rotation { None = 0, Right = 90, Half = 180, Left = 270 }

/// <summary>Geometry edits applied before the color adjustments.</summary>
public sealed record Transform(Rotation Rotation = Rotation.None, bool FlipX = false, bool FlipY = false, double? CropAspect = null)
{
    public static readonly Transform None = new();
}

/// <summary>Named starting points for the editor, like filters in a photo app.</summary>
public sealed record FilterPreset(string Name, Adjustments Values)
{
    public static readonly FilterPreset[] All =
    {
        new("Original", Adjustments.None),
        new("Vivid", new Adjustments { Contrast = 18, Saturation = 22, Vibrance = 25, Highlights = -10 }),
        new("Soft", new Adjustments { Contrast = -18, Fade = 22, Highlights = -15, Shadows = 15 }),
        new("Matte", new Adjustments { Contrast = -12, Fade = 40, Saturation = -12, Shadows = 10 }),
        new("Noir", new Adjustments { Saturation = -100, Contrast = 30, Vignette = 35, Grain = 18 }),
        new("Warm", new Adjustments { Temperature = 35, Tint = 6, Vibrance = 10 }),
        new("Cool", new Adjustments { Temperature = -32, Tint = -4, Contrast = 8 }),
        new("Cinema", new Adjustments { Contrast = 20, Temperature = -10, Tint = 8, Fade = 12, Vignette = 40, Saturation = -10 }),
        new("Pastel", new Adjustments { Brightness = 10, Contrast = -22, Saturation = -18, Fade = 25, Tint = 10 }),
        new("Punch", new Adjustments { Contrast = 32, Shadows = -12, Highlights = 10, Saturation = 12, Sharpness = 35 }),
    };
}

/// <summary>
/// Non-destructive photo adjustments as one GPU-style SkSL shader (runs on the CPU in Skia's
/// raster backend). Shared by the Windows and Mac apps.
/// </summary>
public static class PhotoAdjust
{
    const string Sksl = """
        uniform shader image;
        uniform float2 size;
        uniform float exposure, brightness, contrast, highlights, shadows;
        uniform float saturation, vibrance, temperature, tint, fade;
        uniform float sharpness, vignette, grain, seed;

        float luma(half3 c) { return dot(float3(c), float3(0.2126, 0.7152, 0.0722)); }

        float hash(float2 p) { return fract(sin(dot(p, float2(12.9898, 78.233)) + seed) * 43758.5453); }

        half4 main(float2 p) {
            half4 src = image.eval(p);
            float a = src.a;
            float3 c = a > 0.0 ? float3(src.rgb) / a : float3(0.0);

            // Sharpness: unsharp mask against the 4 direct neighbours.
            if (sharpness > 0.0) {
                float3 n = float3(image.eval(p + float2(1, 0)).rgb + image.eval(p - float2(1, 0)).rgb
                                + image.eval(p + float2(0, 1)).rgb + image.eval(p - float2(0, 1)).rgb) * 0.25;
                c += (c - n / max(a, 0.001)) * sharpness * 1.5;
            }

            c *= exp2(exposure * 2.0);                                    // stops
            c += brightness * 0.25;

            float l = luma(half3(c));
            float hi = smoothstep(0.45, 1.0, l), lo = 1.0 - smoothstep(0.0, 0.55, l);
            c += c * highlights * 0.45 * hi;
            c += (1.0 - c) * shadows * 0.45 * lo * step(0.0, shadows) + c * shadows * 0.45 * lo * step(shadows, 0.0);

            c = (c - 0.5) * (1.0 + contrast) + 0.5;

            c.r += temperature * 0.10 + tint * 0.03;
            c.g -= tint * 0.08;
            c.b -= temperature * 0.10 - tint * 0.03;

            l = luma(half3(c));
            float sat = max(max(c.r, c.g), c.b) - min(min(c.r, c.g), c.b);
            c = mix(float3(l), c, 1.0 + saturation + vibrance * (1.0 - sat) * 1.2);

            c = mix(c, c * 0.85 + 0.12, fade);

            if (vignette > 0.0) {
                float2 uv = p / size - 0.5;
                float d = length(uv * float2(size.x / max(size.x, size.y), size.y / max(size.x, size.y))) * 1.35;
                c *= 1.0 - vignette * smoothstep(0.35, 1.1, d);
            }

            if (grain > 0.0) c += (hash(floor(p)) - 0.5) * grain * 0.22;

            c = clamp(c, 0.0, 1.0);
            return half4(half3(c * a), half(a));
        }
        """;

    static readonly SKRuntimeEffect Effect = SKRuntimeEffect.CreateShader(Sksl, out var errors)
        ?? throw new InvalidOperationException("Photo shader failed to compile: " + errors);

    /// <summary>Applies geometry and color edits, returning a new bitmap. Grain uses a fixed seed so previews match the export.</summary>
    public static SKBitmap Apply(SKBitmap source, Transform transform, Adjustments values)
    {
        using var geometry = ApplyTransform(source, transform);
        var target = geometry ?? source;
        var result = new SKBitmap(new SKImageInfo(target.Width, target.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.Transparent);

        if (values.IsNone)
        {
            canvas.DrawBitmap(target, 0, 0);
            return result;
        }

        using var image = SKImage.FromBitmap(target);
        using var imageShader = image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp);
        var uniforms = new SKRuntimeEffectUniforms(Effect)
        {
            ["size"] = new[] { (float)target.Width, target.Height },
            ["exposure"] = values.Exposure / 100f,
            ["brightness"] = values.Brightness / 100f,
            ["contrast"] = values.Contrast / 100f,
            ["highlights"] = values.Highlights / 100f,
            ["shadows"] = values.Shadows / 100f,
            ["saturation"] = values.Saturation / 100f,
            ["vibrance"] = values.Vibrance / 100f,
            ["temperature"] = values.Temperature / 100f,
            ["tint"] = values.Tint / 100f,
            ["fade"] = values.Fade / 100f,
            ["sharpness"] = values.Sharpness / 100f,
            ["vignette"] = values.Vignette / 100f,
            ["grain"] = values.Grain / 100f,
            ["seed"] = 7.31f,
        };
        var children = new SKRuntimeEffectChildren(Effect) { ["image"] = imageShader };
        using var shader = Effect.ToShader(uniforms, children);
        using var paint = new SKPaint { Shader = shader };
        canvas.DrawRect(0, 0, target.Width, target.Height, paint);
        return result;
    }

    /// <summary>Rotation, flips and centered aspect crop. Returns null when nothing changes.</summary>
    static SKBitmap? ApplyTransform(SKBitmap source, Transform t)
    {
        if (t == Transform.None) return null;
        bool swap = t.Rotation is Rotation.Right or Rotation.Left;
        int w = swap ? source.Height : source.Width, h = swap ? source.Width : source.Height;

        var cropRect = new SKRectI(0, 0, w, h);
        if (t.CropAspect is double aspect && aspect > 0)
        {
            int cw = w, ch = (int)Math.Round(w / aspect);
            if (ch > h) { ch = h; cw = (int)Math.Round(h * aspect); }
            cropRect = SKRectI.Create((w - cw) / 2, (h - ch) / 2, Math.Max(1, cw), Math.Max(1, ch));
        }

        var result = new SKBitmap(new SKImageInfo(cropRect.Width, cropRect.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.Transparent);
        canvas.Translate(-cropRect.Left, -cropRect.Top);
        canvas.Translate(w / 2f, h / 2f);
        canvas.Scale(t.FlipX ? -1 : 1, t.FlipY ? -1 : 1);
        canvas.RotateDegrees((int)t.Rotation);
        canvas.Translate(-source.Width / 2f, -source.Height / 2f);
        canvas.DrawBitmap(source, 0, 0);
        return result;
    }
}
