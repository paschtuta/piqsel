using System.IO;
using System.Text.Json;
using System.Windows;

namespace Piqsel;

/// <summary>Switches the active color palette and remembers the choice in %APPDATA%\Piqsel.</summary>
public static class Theme
{
    static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Piqsel", "settings.json");

    sealed record Settings(bool Dark);

    public static bool IsDark { get; private set; } = true;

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
        IsDark = dark;
        Application.Current.Resources.MergedDictionaries[0] = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/Themes/{(dark ? "Dark" : "Light")}.xaml"),
        };
        if (!save) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new Settings(dark)));
        }
        catch { /* not being able to remember the theme is harmless */ }
    }
}
