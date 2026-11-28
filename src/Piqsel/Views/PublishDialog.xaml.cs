using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Piqsel.Core;
using Piqsel.Core.Cloud;
using Piqsel.Services;
using SkiaSharp;

namespace Piqsel.Views;

/// <summary>Publish an image to the website: NSFW check first, then a web-sized copy and thumbnail are uploaded.</summary>
public partial class PublishDialog : UserControl
{
    const int WebSide = 2048;
    const int ThumbWidth = 600;

    SKBitmap? _image;
    int _originalWidth, _originalHeight;
    float _score = 1;
    string? _postId;
    CancellationTokenSource? _cts;

    public event EventHandler? Closed;

    public PublishDialog()
    {
        InitializeComponent();
        CancelButton.Click += (_, _) => Close();
        PublishButton.Click += async (_, _) => await PublishAsync();
        ViewButton.Click += (_, _) =>
        {
            if (_postId != null) Process.Start(new ProcessStartInfo($"{CloudConfig.WebsiteUrl}/p/{_postId}") { UseShellExecute = true });
            Close();
        };
        TitleBox.TextChanged += (_, _) => UpdateButton();
    }

    /// <summary>Opens the dialog for <paramref name="image"/>; the dialog takes its own copy.</summary>
    public void Open(SKBitmap image, int originalWidth, int originalHeight, string title)
    {
        _image?.Dispose();
        _image = image.Copy();
        _originalWidth = originalWidth;
        _originalHeight = originalHeight;
        _postId = null;
        _score = 1;
        TitleBox.Text = title.Length > 80 ? title[..80] : title;
        DescriptionBox.Text = "";
        Form.Visibility = Visibility.Visible;
        Success.Visibility = Visibility.Collapsed;
        CancelButton.Content = "Cancel";
        PublishButton.Visibility = Visibility.Visible;
        PublishButton.Content = "Publish";
        using (var preview = Resizer.Fit(_image, 900)) Preview.Source = WpfImaging.ToBitmapSource(preview);
        int side = Math.Max(_image.Width, _image.Height);
        SizeNote.Text = side > WebSide
            ? $"Shared at {WebSide} px on the long side as WebP. Your full {_image.Width} × {_image.Height} file stays on your PC."
            : $"Shared at {_image.Width} × {_image.Height} as WebP.";

        Visibility = Visibility.Visible;
        var spring = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut };
        CardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(420)) { EasingFunction = spring });
        CardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(420)) { EasingFunction = spring });
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        TitleBox.Focus();
        TitleBox.SelectAll();
        _ = CheckAsync();
    }

    async Task CheckAsync()
    {
        SetCheck("", "Running safety check…", "TextSecondaryBrush");
        UpdateButton();
        var image = _image!;
        try
        {
            _score = await Task.Run(() => NsfwCheck.Score(image));
            if (_score < NsfwCheck.Threshold) SetCheck("", "Passed the safety check.", "TextBrush");
            else SetCheck("", "This image looks NSFW, so it can't be published. Piqsel doesn't allow nudity or sexual content.", "ErrorBrush");
        }
        catch (Exception)
        {
            _score = 1;
            SetCheck("", "The safety check couldn't run, so publishing is disabled.", "ErrorBrush");
        }
        UpdateButton();
    }

    void SetCheck(string glyph, string text, string brush)
    {
        CheckIcon.Text = glyph;
        CheckText.Text = text;
        CheckIcon.Foreground = CheckText.Foreground = (Brush)FindResource(brush);
    }

    void UpdateButton() =>
        PublishButton.IsEnabled = _score < NsfwCheck.Threshold && TitleBox.Text.Trim().Length > 0 && _cts == null;

    async Task PublishAsync()
    {
        if (_image == null) return;
        _cts = new CancellationTokenSource();
        UpdateButton();
        PublishButton.Content = "Publishing…";
        var image = _image;
        var title = TitleBox.Text.Trim();
        var description = DescriptionBox.Text.Trim();
        try
        {
            var post = await Task.Run(() =>
            {
                using var web = Resizer.Fit(image, WebSide);
                double thumbScale = Math.Min(1.0, (double)ThumbWidth / web.Width);
                using var thumb = Resizer.Resize(web, Math.Max(1, (int)(web.Width * thumbScale)), Math.Max(1, (int)(web.Height * thumbScale)));
                return new CloudClient.NewPost(title, description, ImageIO.Encode(web, OutputFormat.Webp, 90), web.Width, web.Height,
                    ImageIO.Encode(thumb, OutputFormat.Webp, 82), _originalWidth, _originalHeight, _score);
            });
            _postId = await AppServices.Cloud.PublishAsync(post);
            Form.Visibility = Visibility.Collapsed;
            Success.Visibility = Visibility.Visible;
            PublishButton.Visibility = Visibility.Collapsed;
            CancelButton.Content = "Close";
        }
        catch (Exception e)
        {
            SetCheck("", e is CloudException ? e.Message : "Couldn't reach Piqsel. Check your internet connection.", "ErrorBrush");
            PublishButton.Content = "Try again";
        }
        finally
        {
            _cts = null;
            UpdateButton();
        }
    }

    void Close()
    {
        if (_cts != null) return;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180));
        fade.Completed += (_, _) =>
        {
            Visibility = Visibility.Collapsed;
            Preview.Source = null;
            _image?.Dispose();
            _image = null;
            Closed?.Invoke(this, EventArgs.Empty);
        };
        BeginAnimation(OpacityProperty, fade);
    }
}
