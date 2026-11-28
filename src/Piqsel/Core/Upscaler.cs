using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace Piqsel.Core;

public enum AiModel { Photo, Art }

public sealed record UpscaleRequest(int Width, int Height, bool UseAi, AiModel Model);

public sealed record UpscaleProgress(double Fraction, string Stage);

public sealed class UpscaleResult(SKBitmap bitmap, bool usedAi, string? notice)
{
    public SKBitmap Bitmap { get; } = bitmap;
    public bool UsedAi { get; } = usedAi;
    public string? Notice { get; } = notice;
}

public sealed class AiEngineException(string message) : Exception(message);

public static partial class Upscaler
{
    static string EngineDir => Path.Combine(AppContext.BaseDirectory, "engine");
    static string EngineExe => Path.Combine(EngineDir, OperatingSystem.IsWindows() ? "realesrgan-ncnn-vulkan.exe" : "realesrgan-ncnn-vulkan");

    /// <summary>
    /// Models sit next to the engine on Windows. In the macOS app bundle only code may live in
    /// Contents/MacOS, so the models are in Contents/Resources/models instead.
    /// </summary>
    static string ModelsDir
    {
        get
        {
            var local = Path.Combine(EngineDir, "models");
            return Directory.Exists(local) ? local : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Resources", "models"));
        }
    }

    public static bool AiAvailable => File.Exists(EngineExe);

    public static Task<UpscaleResult> RunAsync(SKBitmap source, UpscaleRequest request, IProgress<UpscaleProgress> progress, CancellationToken ct) =>
        Task.Run(async () =>
        {
            if (request.UseAi && AiAvailable)
            {
                try
                {
                    var bmp = await RunAiAsync(source, request, progress, ct);
                    return new UpscaleResult(bmp, true, null);
                }
                catch (AiEngineException)
                {
                    ct.ThrowIfCancellationRequested();
                    progress.Report(new(0.1, "Switching to Fast mode…"));
                    var fallback = RunFast(source, request, progress);
                    return new UpscaleResult(fallback, false,
                        "AI Enhance couldn't start on this PC (it needs a Vulkan-capable GPU), so Fast mode was used.");
                }
            }
            return new UpscaleResult(RunFast(source, request, progress), false, null);
        }, ct);

    static SKBitmap RunFast(SKBitmap source, UpscaleRequest request, IProgress<UpscaleProgress> progress)
    {
        progress.Report(new(0.35, "Resampling pixels…"));
        var result = Resizer.Resize(source, request.Width, request.Height);
        progress.Report(new(1, "Finishing…"));
        return result;
    }

    static async Task<SKBitmap> RunAiAsync(SKBitmap source, UpscaleRequest request, IProgress<UpscaleProgress> progress, CancellationToken ct)
    {
        var work = Path.Combine(Path.GetTempPath(), "Piqsel", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        var owned = new List<SKBitmap>();
        try
        {
            double scale = Math.Max((double)request.Width / source.Width, (double)request.Height / source.Height);
            // One pass covers up to 4x; a little extra is cheaper and cleaner to finish with resampling.
            int passes = scale > 6 ? 2 : 1;
            var current = source;

            // Each AI pass multiplies by 4. Keep the intermediate image inside the memory budget by
            // shrinking the input first when that still leaves enough pixels for the target.
            for (int pass = 0; pass < passes; pass++)
            {
                ct.ThrowIfCancellationRequested();
                double neededScale = pass == passes - 1
                    ? Math.Max((double)request.Width / current.Width, (double)request.Height / current.Height)
                    : 4;
                double budget = Math.Sqrt(Limits.MaxPixels / (current.Width * (double)current.Height * 16));
                double shrink = Math.Min(1, Math.Max(budget, neededScale / 4));
                if (shrink < 0.999)
                {
                    var smaller = Resizer.Resize(current, Math.Max(1, (int)(current.Width * shrink)), Math.Max(1, (int)(current.Height * shrink)));
                    owned.Add(smaller);
                    current = smaller;
                }

                double baseFraction = (double)pass / passes, span = 0.9 / passes;
                progress.Report(new(baseFraction * 0.9, passes > 1 ? $"Enhancing details · pass {pass + 1} of {passes}…" : "Enhancing details…"));

                var input = Path.Combine(work, $"in{pass}.png");
                var output = Path.Combine(work, $"out{pass}.png");
                await File.WriteAllBytesAsync(input, ImageIO.Encode(current, OutputFormat.Png, 100), ct);
                await RunEngineAsync(input, output, request.Model,
                    p => progress.Report(new(baseFraction * 0.9 + span * p, passes > 1 ? $"Enhancing details · pass {pass + 1} of {passes}…" : "Enhancing details…")), ct);

                var upscaled = ImageIO.Load(output, out _);
                owned.Add(upscaled);
                current = upscaled;
            }

            progress.Report(new(0.93, "Fitting to exact size…"));
            var final = Resizer.Resize(current, request.Width, request.Height);
            progress.Report(new(1, "Finishing…"));
            return final;
        }
        finally
        {
            foreach (var b in owned) b.Dispose();
            try { Directory.Delete(work, true); } catch { /* temp cleanup is best effort */ }
        }
    }

    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)%")]
    private static partial Regex PercentRegex();

    static async Task RunEngineAsync(string input, string output, AiModel model, Action<double> onProgress, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(EngineExe)
        {
            WorkingDirectory = EngineDir,
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        foreach (var a in new[] { "-i", input, "-o", output, "-m", ModelsDir,
                     "-n", model == AiModel.Art ? "realesrgan-x4plus-anime" : "realesrgan-x4plus", "-s", "4", "-f", "png" })
            psi.ArgumentList.Add(a);

        // Zips made on Windows can lose the execute bit; make sure the engine is runnable on macOS.
        if (!OperatingSystem.IsWindows())
        {
            try { File.SetUnixFileMode(EngineExe, File.GetUnixFileMode(EngineExe) | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute); }
            catch { /* read-only install location: the packaged permissions have to do */ }
        }

        using var process = new Process { StartInfo = psi };
        var log = new Queue<string>();
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (log) { log.Enqueue(e.Data); if (log.Count > 12) log.Dequeue(); }
            var m = PercentRegex().Match(e.Data);
            if (m.Success && double.TryParse(m.Groups[1].Value.Replace(',', '.'), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var pct))
                onProgress(Math.Clamp(pct / 100, 0, 1));
        };
        process.OutputDataReceived += (_, _) => { };

        try { process.Start(); }
        catch (Exception ex) { throw new AiEngineException(ex.Message); }

        try { process.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { /* process may already have exited */ }
        process.BeginErrorReadLine();
        process.BeginOutputReadLine();

        try
        {
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(true); } catch { }
            throw;
        }

        if (process.ExitCode != 0 || !File.Exists(output) || new FileInfo(output).Length == 0)
        {
            string tail;
            lock (log) tail = string.Join("\n", log);
            throw new AiEngineException(tail);
        }
    }
}
