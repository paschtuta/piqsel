// End-to-end check of the image pipeline without the UI:
// load -> upscale (Fast and AI) -> encode in every format -> write -> decode again.
// Usage: Piqsel.Check <input image> <output folder> [big | core]
using System.IO;
using Piqsel.Core;

if (args.Length < 2) { Console.WriteLine("usage: Piqsel.Check <image> <outdir> [big | core]"); return 2; }
Directory.CreateDirectory(args[1]);
if (args.Length > 2 && args[2] == "core") return await CoreCheck.RunAsync(args[0], args[1]) == 0 ? 0 : 1;
int failures = 0;

using var source = ImageIO.Load(args[0], out var sourceFormat);
Console.WriteLine($"loaded {source.Width}x{source.Height} ({ImageIO.Label(sourceFormat)})");

var progress = new Progress<UpscaleProgress>(_ => { });
// "big" exercises sizes far past the old 16384 px / 120 MP cap; only JPG is written to keep it quick.
bool big = args.Length > 2 && args[2] == "big";
Console.WriteLine($"limits: {Limits.MaxSide} px per side, {Limits.MaxPixels / 1_000_000} MP budget");
var cases = big
    ? new[] { (true, 4320, 4320), (false, 23000, 23000) }
    : new[] { (false, 1080, 1080), (false, 2000, 1500), (true, 880, 880), (true, 2160, 2160) };
foreach (var (useAi, width, height) in cases)
{
    var clock = System.Diagnostics.Stopwatch.StartNew();
    var result = await Upscaler.RunAsync(source, new UpscaleRequest(width, height, useAi, AiModel.Photo), progress, CancellationToken.None);
    using var bitmap = result.Bitmap;
    string mode = useAi ? (result.UsedAi ? "AI" : "AI->Fast fallback") : "Fast";
    bool sizeOk = bitmap.Width == width && bitmap.Height == height;
    Console.WriteLine($"{mode,-17} {width}x{height}: got {bitmap.Width}x{bitmap.Height} in {clock.Elapsed.TotalSeconds:0.0}s {(sizeOk ? "OK" : "WRONG SIZE")}");
    if (!sizeOk || (useAi && !result.UsedAi)) failures++;

    foreach (var format in big ? new[] { OutputFormat.Jpeg } : new[] { OutputFormat.Png, OutputFormat.Jpeg, OutputFormat.Webp })
    {
        if (Limits.Problem(width, height, format) is string problem) { Console.WriteLine($"    {ImageIO.Label(format)}: {problem}"); continue; }
        long estimate = SizeEstimator.Estimate(source, width, height, format, 92, result.UsedAi, CancellationToken.None);
        var bytes = ImageIO.Encode(bitmap, format, 92);
        var path = Path.Combine(args[1], $"{mode.Split('-')[0]}_{width}x{height}{ImageIO.Extension(format)}");
        File.WriteAllBytes(path, bytes);
        using var reread = ImageIO.Load(path, out var rereadFormat);
        bool ok = reread.Width == width && reread.Height == height && rereadFormat == format;
        double error = (double)estimate / bytes.Length - 1;
        Console.WriteLine($"    {ImageIO.Label(format),-4} {ImageIO.FormatBytes(bytes.Length),9}  estimate {ImageIO.FormatBytes(estimate),9} ({error,6:+0%;-0%})  reread {(ok ? "OK" : "FAILED")}");
        if (!ok) failures++;
    }
}

Console.WriteLine(failures == 0 ? "ALL CHECKS PASSED" : $"{failures} CHECK(S) FAILED");
return failures == 0 ? 0 : 1;
