using System.Net.Http;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Piqsel.Core.Cloud;

namespace Piqsel.Controls;

/// <summary>Round profile picture, or the first letter of the name on the iris gradient.</summary>
public sealed class Avatar : Panel
{
    static readonly HttpClient Http = new();
    static readonly Dictionary<string, Bitmap> Cache = new();

    readonly Border _circle = new() { CornerRadius = new CornerRadius(999), ClipToBounds = true };
    readonly TextBlock _initial = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        FontWeight = FontWeight.SemiBold,
        Foreground = new SolidColorBrush(Color.FromRgb(0x16, 0x17, 0x1C)),
    };
    string? _wanted;

    public Avatar()
    {
        _circle.Bind(Border.BackgroundProperty, _circle.GetResourceObservable("IrisBrush"));
        _circle.Child = _initial;
        Children.Add(_circle);
        SizeChanged += (_, e) => _initial.FontSize = Math.Max(10, e.NewSize.Height * 0.42);
    }

    public void Show(Profile? profile) => Show(profile?.Name, profile?.AvatarPath);

    public void Show(string? name, string? avatarPath)
    {
        _initial.Text = string.IsNullOrEmpty(name) ? "?" : name[..1].ToUpperInvariant();
        _circle.Child = _initial;
        _wanted = avatarPath;
        if (avatarPath != null) _ = LoadAsync(avatarPath);
    }

    async Task LoadAsync(string path)
    {
        try
        {
            if (!Cache.TryGetValue(path, out var image))
            {
                var bytes = await Http.GetByteArrayAsync(CloudClient.PublicUrl("avatars", path));
                var decoded = await Task.Run(() => SkiaBridge.DecodeThumbnail(bytes, 256));
                if (decoded == null) return;
                Cache[path] = image = decoded;
            }
            if (_wanted == path) _circle.Child = new Image { Source = image, Stretch = Stretch.UniformToFill };
        }
        catch (Exception)
        {
            /* keep the initial */
        }
    }
}

/// <summary>Legendary / Epic / Rare / Uncommon pill for short usernames, same tiers as the website.</summary>
public sealed class RarityBadge : Border
{
    readonly TextBlock _text = new() { FontSize = 11, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };

    public RarityBadge()
    {
        CornerRadius = new CornerRadius(6);
        Padding = new Thickness(7, 2, 7, 3);
        VerticalAlignment = VerticalAlignment.Center;
        Child = _text;
        IsVisible = false;
    }

    public void Show(string? username)
    {
        var label = username == null ? null : Rarity.Of(username);
        IsVisible = label != null;
        if (label == null) return;
        _text.Text = label;
        switch (username!.Length)
        {
            case 1:
                Bind(BackgroundProperty, this.GetResourceObservable("IrisBrush"));
                _text.Foreground = new SolidColorBrush(Color.FromRgb(0x16, 0x17, 0x1C));
                break;
            case 2:
                Background = new SolidColorBrush(Color.FromArgb(0x2E, 0xB8, 0xAE, 0xFF));
                _text.Foreground = new SolidColorBrush(Color.FromRgb(0xA9, 0x9C, 0xFF));
                break;
            case 3:
                Background = new SolidColorBrush(Color.FromArgb(0x29, 0x78, 0xAA, 0xFF));
                _text.Foreground = new SolidColorBrush(Color.FromRgb(0x6F, 0x9F, 0xF5));
                break;
            default:
                Bind(BackgroundProperty, this.GetResourceObservable("Surface3Brush"));
                _text.Bind(TextBlock.ForegroundProperty, _text.GetResourceObservable("TextSecondaryBrush"));
                break;
        }
    }
}
