using System.IO;
using Piqsel.Core;
using Piqsel.Core.Cloud;
using SkiaSharp;

/// <summary>Checks for the community features: NSFW model, photo editor engine, cloud client.</summary>
static class CoreCheck
{
    sealed class NoStore : ISessionStore
    {
        public Session? Load() => null;
        public void Save(Session? session) { }
    }

    public static async Task<int> RunAsync(string image, string outDir)
    {
        int failures = 0;
        using var source = ImageIO.Load(image, out _);

        Console.WriteLine($"NSFW model available: {NsfwCheck.Available}");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        float score = NsfwCheck.Score(source);
        Console.WriteLine($"  {Path.GetFileName(image)}: nsfw={score:0.000} in {clock.ElapsedMilliseconds} ms {(score < NsfwCheck.Threshold ? "OK (safe)" : "FLAGGED")}");
        if (score >= NsfwCheck.Threshold) failures++;
        // A plain gradient must also be safe.
        using (var gradient = new SKBitmap(500, 300))
        {
            using var c = new SKCanvas(gradient);
            using var p = new SKPaint { Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(500, 300), new[] { SKColors.SkyBlue, SKColors.Orange }, SKShaderTileMode.Clamp) };
            c.DrawRect(0, 0, 500, 300, p);
            float g = NsfwCheck.Score(gradient);
            Console.WriteLine($"  gradient: nsfw={g:0.000} {(g < NsfwCheck.Threshold ? "OK (safe)" : "FLAGGED")}");
            if (g >= NsfwCheck.Threshold) failures++;
        }

        Console.WriteLine("Photo editor:");
        Directory.CreateDirectory(outDir);
        foreach (var preset in FilterPreset.All)
        {
            clock.Restart();
            using var edited = PhotoAdjust.Apply(source, Transform.None, preset.Values);
            bool same = preset.Values.IsNone == Same(source, edited);
            File.WriteAllBytes(Path.Combine(outDir, $"filter_{preset.Name}.jpg"), ImageIO.Encode(edited, OutputFormat.Jpeg, 90));
            Console.WriteLine($"  {preset.Name,-9} {edited.Width}x{edited.Height} in {clock.ElapsedMilliseconds,4} ms {(same ? "OK" : "UNEXPECTED")}");
            if (!same) failures++;
        }
        using (var rotated = PhotoAdjust.Apply(source, new Transform(Rotation.Right, CropAspect: 16.0 / 9), Adjustments.None))
        {
            bool ok = rotated.Width > rotated.Height && Math.Abs((double)rotated.Width / rotated.Height - 16.0 / 9) < 0.02;
            Console.WriteLine($"  rotate + 16:9 crop -> {rotated.Width}x{rotated.Height} {(ok ? "OK" : "WRONG")}");
            if (!ok) failures++;
        }

        Console.WriteLine("Cloud (no sign-in):");
        var cloud = new CloudClient(new NoStore());
        foreach (var (name, expected) in new[] { ("x", false), ("admin", false), ("zz-not-valid", false), ($"check{Random.Shared.Next(100000)}", true) })
        {
            bool free = await cloud.UsernameAvailableAsync(name);
            Console.WriteLine($"  username_available('{name}') = {free} {(free == expected ? "OK" : "WRONG")}");
            if (free != expected) failures++;
        }
        try
        {
            await cloud.SignInAsync("nobody@example.invalid", "wrong-password-123");
            Console.WriteLine("  bad login accepted: WRONG");
            failures++;
        }
        catch (CloudException e)
        {
            Console.WriteLine($"  bad login -> \"{e.Message}\" OK");
        }

        Console.WriteLine(failures == 0 ? "ALL CORE CHECKS PASSED" : $"{failures} CORE CHECK(S) FAILED");
        return failures;
    }

    static bool Same(SKBitmap a, SKBitmap b) =>
        a.Width == b.Width && a.Height == b.Height && a.GetPixelSpan().SequenceEqual(ImageIO.AsBgraPremul(b).GetPixelSpan());
}
