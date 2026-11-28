using System.Windows;
using Piqsel.Services;

namespace Piqsel;

/// <summary>Switches the active color palette and remembers the choice in the app settings.</summary>
public static class Theme
{
    public static bool IsDark { get; private set; } = true;

    public static event EventHandler? Changed;

    public static bool LoadPreference() => AppServices.Settings.Dark;

    public static void Apply(bool dark, bool save)
    {
        IsDark = dark;
        Application.Current.Resources.MergedDictionaries[0] = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/Themes/{(dark ? "Dark" : "Light")}.xaml"),
        };
        if (save)
        {
            AppServices.Settings.Dark = dark;
            AppServices.Settings.Save();
        }
        Changed?.Invoke(null, EventArgs.Empty);
    }
}
