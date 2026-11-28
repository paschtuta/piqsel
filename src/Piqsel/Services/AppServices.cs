using System.IO;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using Piqsel.Core;
using Piqsel.Core.Cloud;
using SkiaSharp;

namespace Piqsel.Services;

/// <summary>App-wide services: the cloud account, settings and the local gallery. Shared by the Windows and Mac apps.</summary>
public static class AppServices
{
    public static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Piqsel");

    public static readonly CloudClient Cloud = new(OperatingSystem.IsWindows()
        ? new DpapiSessionStore(Path.Combine(DataDir, "session.bin"))
        : new PrivateFileSessionStore(Path.Combine(DataDir, "session.json")));

    public static AppSettings Settings { get; } = AppSettings.Load();

    public static readonly GalleryStore Gallery = new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Piqsel"),
        Path.Combine(DataDir, "gallery.json"));
}

/// <summary>Small preferences file (%APPDATA%\Piqsel\settings.json).</summary>
public sealed class AppSettings
{
    static readonly string FilePath = Path.Combine(AppServices.DataDir, "settings.json");

    public bool Dark { get; set; } = true;

    /// <summary>The first-launch welcome (log in / register / guest) has been answered.</summary>
    public bool WelcomeSeen { get; set; }

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath)) return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { /* a broken settings file just means defaults */ }
        return new();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(AppServices.DataDir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch { /* not being able to remember preferences is harmless */ }
    }
}

/// <summary>Keeps the login encrypted with Windows DPAPI, readable only by this Windows user.</summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiSessionStore(string path) : ISessionStore
{
    static readonly byte[] Entropy = "piqsel-session-v1"u8.ToArray();

    public Session? Load()
    {
        try
        {
            if (!File.Exists(path)) return null;
            var json = ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy, DataProtectionScope.CurrentUser);
            return JsonSerializer.Deserialize<Session>(json);
        }
        catch
        {
            return null;
        }
    }

    public void Save(Session? session)
    {
        try
        {
            if (session == null)
            {
                File.Delete(path);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(session), Entropy, DataProtectionScope.CurrentUser));
        }
        catch { /* the login just won't be remembered */ }
    }
}

/// <summary>
/// macOS: keeps the login in a file only this user can read (mode 600), inside a folder only
/// they can open (mode 700), the same protection ssh and most CLI tools use for their tokens.
/// </summary>
[UnsupportedOSPlatform("windows")]
public sealed class PrivateFileSessionStore(string path) : ISessionStore
{
    public Session? Load()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<Session>(File.ReadAllBytes(path)) : null;
        }
        catch
        {
            return null;
        }
    }

    public void Save(Session? session)
    {
        try
        {
            if (session == null)
            {
                File.Delete(path);
                return;
            }
            var folder = Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(folder);
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            using var file = new FileStream(path, new FileStreamOptions
            {
                Mode = FileMode.Create,
                Access = FileAccess.Write,
                UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
            });
            JsonSerializer.Serialize(file, session);
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch { /* the login just won't be remembered */ }
    }
}

/// <summary>
/// Full-size images live on this PC (Pictures\Piqsel); the cloud only keeps history entries with
/// small thumbnails. gallery.json maps cloud history ids to the local files.
/// </summary>
public sealed class GalleryStore(string folder, string indexPath)
{
    static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".webp" };

    public string Folder { get; } = folder;

    public IReadOnlyList<FileInfo> Images()
    {
        if (!Directory.Exists(Folder)) return Array.Empty<FileInfo>();
        return new DirectoryInfo(Folder).EnumerateFiles()
            .Where(f => Extensions.Contains(f.Extension.ToLowerInvariant()))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .ToList();
    }

    /// <summary>Writes bytes into the gallery under a free file name and returns the path.</summary>
    public string Save(string baseName, string extension, byte[] bytes)
    {
        Directory.CreateDirectory(Folder);
        var safe = string.Concat(baseName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
        if (safe.Length == 0) safe = "image";
        var path = Path.Combine(Folder, safe + extension);
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(Folder, $"{safe} ({i}){extension}");
        File.WriteAllBytes(path, bytes);
        return path;
    }

    public void Link(string historyId, string path)
    {
        var map = LoadIndex();
        map[historyId] = path;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(indexPath)!);
            File.WriteAllText(indexPath, JsonSerializer.Serialize(map));
        }
        catch { /* history still works, just without the local link */ }
    }

    public string? LocalFileFor(string historyId) =>
        LoadIndex().TryGetValue(historyId, out var path) && File.Exists(path) ? path : null;

    Dictionary<string, string> LoadIndex()
    {
        try
        {
            if (File.Exists(indexPath)) return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(indexPath)) ?? new();
        }
        catch { }
        return new();
    }

    /// <summary>Small square-ish WebP used for history thumbnails.</summary>
    public static byte[] Thumbnail(SKBitmap bitmap, int maxSide = 320)
    {
        using var small = Resizer.Fit(bitmap, maxSide);
        return ImageIO.Encode(small, OutputFormat.Webp, 80);
    }
}
