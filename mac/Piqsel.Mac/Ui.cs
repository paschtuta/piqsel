using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Piqsel;

/// <summary>The transparency checkerboard behind images, in the current theme's colors.</summary>
public static class Checker
{
    public static IBrush Make(Control owner)
    {
        Color a = Colors.White, b = Colors.LightGray;
        if (owner.TryFindResource("CheckerA", owner.ActualThemeVariant, out var ca) && ca is Color c1) a = c1;
        if (owner.TryFindResource("CheckerB", owner.ActualThemeVariant, out var cb) && cb is Color c2) b = c2;
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing { Brush = new SolidColorBrush(a), Geometry = new RectangleGeometry(new Rect(0, 0, 16, 16)) });
        group.Children.Add(new GeometryDrawing { Brush = new SolidColorBrush(b), Geometry = Geometry.Parse("M0,0 H8 V8 H0 Z M8,8 H16 V16 H8 Z") });
        return new DrawingBrush(group)
        {
            TileMode = TileMode.Tile,
            DestinationRect = new RelativeRect(0, 0, 16, 16, RelativeUnit.Absolute),
            SourceRect = new RelativeRect(0, 0, 16, 16, RelativeUnit.Absolute),
        };
    }
}

/// <summary>Small helpers shared by the views.</summary>
public static class Ui
{
    /// <summary>Binds a property to a theme resource, so it follows light/dark switches.</summary>
    public static T Themed<T>(this T control, AvaloniaProperty property, string key) where T : Control
    {
        control.Bind(property, control.GetResourceObservable(key));
        return control;
    }

    /// <summary>Gives a text block one of the palette's text brushes, or the success green.</summary>
    public static void SetTone(this TextBlock text, string key)
    {
        if (key == "Success") text.Foreground = new SolidColorBrush(Color.FromRgb(0x5F, 0xD3, 0xA8));
        else text.Themed(TextBlock.ForegroundProperty, key);
    }

    public static void OpenUrl(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    /// <summary>Shows a file selected in Finder (or Explorer when testing on Windows).</summary>
    public static void Reveal(string path)
    {
        if (OperatingSystem.IsMacOS()) Process.Start("open", new[] { "-R", path });
        else if (OperatingSystem.IsWindows()) Process.Start("explorer.exe", $"/select,\"{path}\"");
    }

    public static void OpenFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        if (OperatingSystem.IsMacOS()) Process.Start("open", new[] { folder });
        else if (OperatingSystem.IsWindows()) Process.Start("explorer.exe", $"\"{folder}\"");
    }

    public static string RevealLabel => OperatingSystem.IsMacOS() ? "Show in Finder" : "Show in folder";

    /// <summary>The card's pop-in used by dialogs.</summary>
    public static void PopIn(Control overlay, Control card)
    {
        overlay.IsVisible = true;
        overlay.Opacity = 0;
        Anim.Fade(overlay, 1, 220);
        var scale = new ScaleTransform(0.94, 0.94);
        card.RenderTransform = scale;
        Anim.To(scale, "s", 0.94, 1, 420, v => { scale.ScaleX = v; scale.ScaleY = v; }, Anim.Back(0.35));
    }

    public static void FadeOut(Control overlay, Action? done = null) =>
        Anim.Fade(overlay, 0, 180, 0, () =>
        {
            overlay.IsVisible = false;
            done?.Invoke();
        });
}
