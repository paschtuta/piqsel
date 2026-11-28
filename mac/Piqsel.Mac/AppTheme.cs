using Avalonia;
using Avalonia.Styling;
using Piqsel.Services;

namespace Piqsel;

/// <summary>Light/dark switching (Avalonia theme variants), remembered in the shared settings file.</summary>
public static class AppTheme
{
    public static bool IsDark => Application.Current?.ActualThemeVariant == ThemeVariant.Dark;

    public static event EventHandler? Changed;

    public static bool LoadPreference() => AppServices.Settings.Dark;

    public static void Apply(bool dark, bool save)
    {
        if (Application.Current is { } app) app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        Changed?.Invoke(null, EventArgs.Empty);
        if (!save) return;
        AppServices.Settings.Dark = dark;
        AppServices.Settings.Save();
    }
}
