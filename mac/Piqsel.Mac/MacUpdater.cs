using System.Diagnostics;

namespace Piqsel;

/// <summary>
/// macOS self-update. The downloaded zip (already checked against GitHub's SHA-256) is unpacked
/// with ditto, which keeps permissions and the signature intact; then a small shell script waits
/// for Piqsel to quit, swaps the .app bundle for the new one and opens it again.
/// </summary>
public static class MacUpdater
{
    /// <summary>Piqsel can't replace itself where it is; the message says why.</summary>
    public sealed class CantReplaceException(string message) : Exception(message);

    const string SwapScript = """
        #!/bin/sh
        # Waits for Piqsel to quit, swaps in the new version (restoring the old one if that fails) and reopens it.
        pid="$1"; app="$2"; new="$3"
        while kill -0 "$pid" 2>/dev/null; do sleep 0.2; done
        rm -rf "$app.old"
        if mv "$app" "$app.old"; then
          if mv "$new" "$app"; then rm -rf "$app.old"; else mv "$app.old" "$app"; fi
        fi
        open "$app"
        """;

    /// <summary>The running Piqsel.app (the executable lives in Piqsel.app/Contents/MacOS).</summary>
    static string? CurrentBundle()
    {
        var bundle = new DirectoryInfo(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)).Parent?.Parent;
        return bundle != null && bundle.Extension == ".app" ? bundle.FullName : null;
    }

    /// <summary>Unpacks the update and starts the swap; the caller then quits Piqsel.</summary>
    public static async Task InstallAsync(string zip)
    {
        var bundle = CurrentBundle() ?? throw new CantReplaceException("Piqsel isn't running from an app bundle.");
        if (bundle.Contains("/AppTranslocation/"))
            throw new CantReplaceException("macOS is running Piqsel from a temporary copy, so it can't update itself.");
        var parent = Path.GetDirectoryName(bundle)!;
        if (!CanWrite(parent)) throw new CantReplaceException($"Piqsel isn't allowed to change {parent}.");

        var work = Path.GetDirectoryName(zip)!;
        var unpacked = Path.Combine(work, "unpacked");
        if (Directory.Exists(unpacked)) Directory.Delete(unpacked, recursive: true);
        Directory.CreateDirectory(unpacked);
        await RunAsync("/usr/bin/ditto", "-x", "-k", zip, unpacked);
        var newApp = Directory.GetDirectories(unpacked, "*.app", SearchOption.AllDirectories).FirstOrDefault()
            ?? throw new InvalidDataException("The download didn't contain Piqsel.app. Please try again.");

        var script = Path.Combine(work, "swap.sh");
        await File.WriteAllTextAsync(script, SwapScript.Replace("\r\n", "\n") + "\n");
        var swap = new ProcessStartInfo("/bin/sh") { UseShellExecute = false };
        foreach (var arg in new[] { script, Environment.ProcessId.ToString(), bundle, newApp }) swap.ArgumentList.Add(arg);
        Process.Start(swap);
    }

    /// <summary>Moves the downloaded zip to ~/Downloads for a manual install and returns its new path.</summary>
    public static string KeepInDownloads(string zip)
    {
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        Directory.CreateDirectory(downloads);
        var name = Path.GetFileNameWithoutExtension(zip);
        var target = Path.Combine(downloads, Path.GetFileName(zip));
        for (int i = 2; File.Exists(target); i++) target = Path.Combine(downloads, $"{name} ({i}).zip");
        File.Move(zip, target);
        return target;
    }

    static bool CanWrite(string folder)
    {
        try
        {
            var probe = Path.Combine(folder, $".piqsel-update-{Environment.ProcessId}");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    static async Task RunAsync(string file, params string[] args)
    {
        var start = new ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardError = true };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new InvalidDataException("Couldn't unpack the update.");
        await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0) throw new InvalidDataException("Couldn't unpack the update. Please try again.");
    }
}
