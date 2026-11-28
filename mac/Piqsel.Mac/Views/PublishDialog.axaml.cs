using Avalonia.Controls;
using Piqsel.Controls;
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
    bool _publishing;

    public PublishDialog()
    {
        InitializeComponent();
        CancelButton.Click += (_, _) => Close();
        PublishButton.Click += async (_, _) => await PublishAsync();
        ViewButton.Click += (_, _) =>
        {
            if (_postId != null) Ui.OpenUrl($"{CloudConfig.WebsiteUrl}/p/{_postId}");
            Close();
        };
        TitleBox.TextChanged += (_, _) => UpdateButton();
        PreviewFrame.Background = Checker.Make(this);
        ActualThemeVariantChanged += (_, _) => PreviewFrame.Background = Checker.Make(this);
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
        Form.IsVisible = true;
        Success.IsVisible = false;
        CancelButton.Content = "Cancel";
        PublishButton.IsVisible = true;
        PublishButton.Content = "Publish";
        using (var preview = Resizer.Fit(_image, 900)) Preview.Source = SkiaBridge.ToAvalonia(preview);
        int side = Math.Max(_image.Width, _image.Height);
        SizeNote.Text = side > WebSide
            ? $"Shared at {WebSide} px on the long side as WebP. Your full {_image.Width} × {_image.Height} file stays on this device."
            : $"Shared at {_image.Width} × {_image.Height} as WebP.";

        Ui.PopIn(this, Card);
        TitleBox.Focus();
        TitleBox.SelectAll();
        _ = CheckAsync();
    }

    async Task CheckAsync()
    {
        SetCheck(GlyphKind.Refresh, "Running safety check…", "TextSecondaryBrush");
        UpdateButton();
        var image = _image!;
        try
        {
            _score = await Task.Run(() => NsfwCheck.Score(image));
            if (_score < NsfwCheck.Threshold) SetCheck(GlyphKind.Check, "Passed the safety check.", "TextBrush");
            else SetCheck(GlyphKind.Warning, "This image looks NSFW, so it can't be published. Piqsel doesn't allow nudity or sexual content.", "ErrorBrush");
        }
        catch (Exception)
        {
            _score = 1;
            SetCheck(GlyphKind.Warning, "The safety check couldn't run, so publishing is disabled.", "ErrorBrush");
        }
        UpdateButton();
    }

    void SetCheck(GlyphKind glyph, string text, string tone)
    {
        CheckIcon.Kind = glyph;
        CheckText.Text = text;
        CheckText.SetTone(tone);
        CheckIcon.Themed(Glyph.ForegroundProperty, tone);
    }

    void UpdateButton() =>
        PublishButton.IsEnabled = _score < NsfwCheck.Threshold && (TitleBox.Text ?? "").Trim().Length > 0 && !_publishing;

    async Task PublishAsync()
    {
        if (_image == null || _publishing) return;
        _publishing = true;
        UpdateButton();
        PublishButton.Content = "Publishing…";
        var image = _image;
        var title = (TitleBox.Text ?? "").Trim();
        var description = (DescriptionBox.Text ?? "").Trim();
        var score = _score;
        try
        {
            var post = await Task.Run(() =>
            {
                using var web = Resizer.Fit(image, WebSide);
                double thumbScale = Math.Min(1.0, (double)ThumbWidth / web.Width);
                using var thumb = Resizer.Resize(web, Math.Max(1, (int)(web.Width * thumbScale)), Math.Max(1, (int)(web.Height * thumbScale)));
                return new CloudClient.NewPost(title, description, ImageIO.Encode(web, OutputFormat.Webp, 90), web.Width, web.Height,
                    ImageIO.Encode(thumb, OutputFormat.Webp, 82), _originalWidth, _originalHeight, score);
            });
            _postId = await AppServices.Cloud.PublishAsync(post);
            Form.IsVisible = false;
            Success.IsVisible = true;
            PublishButton.IsVisible = false;
            CancelButton.Content = "Close";
        }
        catch (Exception e)
        {
            SetCheck(GlyphKind.Warning, e is CloudException ? e.Message : "Couldn't reach Piqsel. Check your internet connection.", "ErrorBrush");
            PublishButton.Content = "Try again";
        }
        finally
        {
            _publishing = false;
            UpdateButton();
        }
    }

    void Close()
    {
        if (_publishing) return;
        Ui.FadeOut(this, () =>
        {
            Preview.Source = null;
            _image?.Dispose();
            _image = null;
        });
    }
}
