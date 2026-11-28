using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Piqsel.Core.Cloud;

namespace Piqsel.Controls;

/// <summary>Round profile picture, or the first letter of the name on the iris gradient.</summary>
public sealed class Avatar : Grid
{
    readonly Border _circle = new() { CornerRadius = new CornerRadius(999), ClipToBounds = true };
    readonly TextBlock _initial = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold };

    public Avatar()
    {
        _circle.Background = (Brush)Application.Current.Resources["IrisBrush"];
        _initial.Foreground = new SolidColorBrush(Color.FromRgb(0x16, 0x17, 0x1C));
        _circle.Child = _initial;
        Children.Add(_circle);
        SizeChanged += (_, _) => _initial.FontSize = Math.Max(10, ActualHeight * 0.42);
    }

    static readonly HttpClient Http = new();
    static readonly Dictionary<string, BitmapSource> Cache = new();
    string? _wanted;

    public void Show(string? name, string? avatarPath)
    {
        _initial.Text = string.IsNullOrEmpty(name) ? "?" : name[..1].ToUpperInvariant();
        _circle.Child = _initial;
        _wanted = avatarPath;
        if (avatarPath != null) _ = LoadAsync(avatarPath);
    }

    /// <summary>Avatars are WebP, so they're decoded with Skia (see WpfImaging.DecodeThumbnail).</summary>
    async Task LoadAsync(string path)
    {
        try
        {
            if (!Cache.TryGetValue(path, out var image))
            {
                var bytes = await Http.GetByteArrayAsync(CloudClient.PublicUrl("avatars", path));
                image = await Task.Run(() => WpfImaging.DecodeThumbnail(bytes, 256));
                if (image == null) return;
                Cache[path] = image;
            }
            if (_wanted == path) _circle.Child = new Image { Source = image, Stretch = Stretch.UniformToFill };
        }
        catch (Exception)
        {
            /* keep the initial */
        }
    }

    public void Show(Profile? profile) => Show(profile?.Name, profile?.AvatarPath);
}

/// <summary>Legendary / Epic / Rare / Uncommon pill for short usernames, same tiers as the website.</summary>
public sealed class RarityBadge : Border
{
    readonly TextBlock _text = new() { FontSize = 11, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };

    public RarityBadge()
    {
        CornerRadius = new CornerRadius(6);
        Padding = new Thickness(7, 2, 7, 3);
        VerticalAlignment = VerticalAlignment.Center;
        Child = _text;
        Visibility = Visibility.Collapsed;
    }

    public void Show(string? username)
    {
        var label = username == null ? null : Rarity.Of(username);
        Visibility = label == null ? Visibility.Collapsed : Visibility.Visible;
        if (label == null) return;
        _text.Text = label;
        (Background, _text.Foreground) = username!.Length switch
        {
            1 => ((Brush)Application.Current.Resources["IrisBrush"], (Brush)new SolidColorBrush(Color.FromRgb(0x16, 0x17, 0x1C))),
            2 => (new SolidColorBrush(Color.FromArgb(0x2E, 0xB8, 0xAE, 0xFF)), new SolidColorBrush(Color.FromRgb(0xA9, 0x9C, 0xFF))),
            3 => (new SolidColorBrush(Color.FromArgb(0x29, 0x78, 0xAA, 0xFF)), new SolidColorBrush(Color.FromRgb(0x6F, 0x9F, 0xF5))),
            _ => ((Brush)Application.Current.Resources["Surface3Brush"], (Brush)Application.Current.Resources["TextSecondaryBrush"]),
        };
    }
}
