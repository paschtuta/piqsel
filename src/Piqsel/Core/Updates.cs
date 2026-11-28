using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Piqsel.Core;

/// <summary>A newer release on GitHub that has a download for this platform.</summary>
public sealed record UpdateInfo(Version Version, IReadOnlyList<string> Highlights, string PageUrl, string AssetUrl, long AssetSize, string? Sha256);

/// <summary>
/// Checks GitHub for the latest Piqsel release and downloads its installer for this platform.
/// Downloads are checked against the size and SHA-256 digest GitHub reports for the file.
/// </summary>
public static class Updates
{
    public const string Repo = "paschtuta/piqsel";

    // Declared before Http: static initializers run in order and the client's User-Agent uses it.
    public static Version Current { get; } = Assembly.GetEntryAssembly()?.GetName().Version is { } v
        ? new Version(v.Major, v.Minor, Math.Max(0, v.Build))
        : new Version(0, 0, 0);

    static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        // GitHub's API rejects requests without a User-Agent.
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"Piqsel/{Current}");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return http;
    }

    /// <summary>The release file this copy of Piqsel updates itself with.</summary>
    public static string AssetName => OperatingSystem.IsMacOS()
        ? RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "Piqsel_mac_AppleSilicon.zip" : "Piqsel_mac_Intel.zip"
        : "Piqsel_Setup_x64.exe";

    /// <summary>Returns the latest release when it's newer than this app, otherwise null.</summary>
    public static async Task<UpdateInfo?> CheckAsync(CancellationToken ct = default)
    {
        using var response = await Http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest", ct);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        var release = json.RootElement;

        var tag = release.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latest)) return null;
        latest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build));
        if (latest <= Current) return null;

        foreach (var asset in release.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != AssetName) continue;
            string? digest = asset.TryGetProperty("digest", out var d) ? d.GetString() : null;
            return new UpdateInfo(
                latest,
                Highlights(release.TryGetProperty("body", out var body) ? body.GetString() : null),
                release.GetProperty("html_url").GetString() ?? $"https://github.com/{Repo}/releases/latest",
                asset.GetProperty("browser_download_url").GetString()!,
                asset.GetProperty("size").GetInt64(),
                digest is { } s && s.StartsWith("sha256:") ? s["sha256:".Length..] : null);
        }
        return null; // this release has no build for this platform
    }

    /// <summary>The first few bullet points of the release notes, without Markdown.</summary>
    static List<string> Highlights(string? notes)
    {
        var lines = new List<string>();
        foreach (var raw in (notes ?? "").Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith("- ")) continue;
            line = Regex.Replace(line[2..], @"\[([^\]]+)\]\([^)]*\)", "$1").Replace("**", "").Replace("`", "");
            lines.Add(line);
            if (lines.Count == 6) break;
        }
        return lines;
    }

    /// <summary>Downloads the update into a temp folder and returns the file's path.</summary>
    public static async Task<string> DownloadAsync(UpdateInfo update, IProgress<(long Done, long Total)> progress, CancellationToken ct)
    {
        var folder = Path.Combine(Path.GetTempPath(), "Piqsel", "update");
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, AssetName);

        using var response = await Http.GetAsync(update.AssetUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long done = 0;
        await using (var input = await response.Content.ReadAsStreamAsync(ct))
        await using (var output = File.Create(path))
        {
            var buffer = new byte[1 << 16];
            int read;
            long lastReport = 0;
            while ((read = await input.ReadAsync(buffer, ct)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), ct);
                sha.AppendData(buffer, 0, read);
                done += read;
                if (done - lastReport > 256 * 1024 || done == update.AssetSize)
                {
                    lastReport = done;
                    progress.Report((done, update.AssetSize));
                }
            }
        }

        bool sizeOk = done == update.AssetSize;
        bool hashOk = update.Sha256 == null || Convert.ToHexString(sha.GetHashAndReset()).Equals(update.Sha256, StringComparison.OrdinalIgnoreCase);
        if (!sizeOk || !hashOk)
        {
            File.Delete(path);
            throw new InvalidDataException("The download was damaged. Please try again.");
        }
        return path;
    }
}
