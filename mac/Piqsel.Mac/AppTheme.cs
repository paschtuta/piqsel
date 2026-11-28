using System.Text.Json;
using Avalonia;
using Avalonia.Styling;

namespace Piqsel;

/// <summary>Light/dark switching (Avalonia theme variants) and remembering the choice.</summary>
public static class AppTheme
{
    static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Piqsel", "settings.json");

    sealed record Settings(bool Dark);

    public static bool IsDark => Application.Current?.ActualThemeVariant == ThemeVariant.Dark;

    public static bool LoadPreference()
    {
        try
        {
            if (File.Exists(SettingsPath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath))?.Dark ?? true;
        }
        catch { /* a broken settings file just means defaults */ }
        return true;
    }

    public static void Apply(bool dark, bool save)
    {
        if (Application.Current is { } app) app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        if (!save) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new Settings(dark)));
        }
        catch { /* not being able to remember the theme is harmless */ }
    }
}
