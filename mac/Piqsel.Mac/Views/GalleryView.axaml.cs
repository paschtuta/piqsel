using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Piqsel.Controls;
using Piqsel.Core;
using Piqsel.Core.Cloud;
using Piqsel.Services;

namespace Piqsel.Views;

/// <summary>The signed-in user's gallery (local files) and synced upscale history.</summary>
public partial class GalleryView : UserControl
{
    Action? _emptyAction;

    public event EventHandler<string>? OpenImage;
    public event EventHandler? SignInRequested;
    public event EventHandler? UpscaleRequested;

    public GalleryView()
    {
        InitializeComponent();
        TabSeg.SetItems("My images", "History");
        TabSeg.SelectionChanged += async (_, _) => await RefreshAsync();
        FolderButton.Click += (_, _) => Ui.OpenFolder(AppServices.Gallery.Folder);
        EmptyAction.Click += (_, _) => _emptyAction?.Invoke();
    }

    public async Task RefreshAsync()
    {
        if (!AppServices.Cloud.SignedIn)
        {
            ShowEmpty(GlyphKind.Lock, "Your gallery lives in your account",
                "Sign in to keep every upscale in your gallery, edit them with filters and adjustments, and see your history on any device.",
                "Sign in", () => SignInRequested?.Invoke(this, EventArgs.Empty));
            ImagesScroll.IsVisible = HistoryScroll.IsVisible = false;
            TabSeg.IsVisible = FolderButton.IsVisible = false;
            Subtitle.Text = "";
            return;
        }
        TabSeg.IsVisible = FolderButton.IsVisible = true;
        if (TabSeg.SelectedIndex == 0) ShowImages();
        else await ShowHistoryAsync();
    }

    void ShowImages()
    {
        HistoryScroll.IsVisible = false;
        ImagesPanel.Children.Clear();
        var files = AppServices.Gallery.Images();
        Subtitle.Text = $"{files.Count} image{(files.Count == 1 ? "" : "s")} in {AppServices.Gallery.Folder}";
        if (files.Count == 0)
        {
            ImagesScroll.IsVisible = false;
            ShowEmpty(GlyphKind.Image, "No images yet", "Everything you upscale while signed in lands here automatically.",
                "Upscale an image", () => UpscaleRequested?.Invoke(this, EventArgs.Empty));
            return;
        }
        EmptyCard.IsVisible = false;
        ImagesScroll.IsVisible = true;
        foreach (var file in files) ImagesPanel.Children.Add(Tile(file));
    }

    Control Tile(FileInfo file)
    {
        var image = new Image { Stretch = Stretch.UniformToFill };
        var frame = new Border { Height = 190, CornerRadius = new CornerRadius(14), ClipToBounds = true, Child = image }
            .Themed(Border.BackgroundProperty, "Surface2Brush");
        var meta = new TextBlock { Text = $"{file.LastWriteTime:d MMM yyyy} · {ImageIO.FormatBytes(file.Length)}", FontSize = 12, Margin = new Thickness(2, 1, 2, 0) }
            .Themed(TextBlock.ForegroundProperty, "TextFaintBrush");
        var card = new Button
        {
            Classes = { "plain" },
            Width = 220,
            Margin = new Thickness(6, 0, 6, 16),
            Content = new StackPanel
            {
                Children =
                {
                    frame,
                    new TextBlock { Text = file.Name, FontSize = 13, FontWeight = FontWeight.Medium, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 8, 2, 0) },
                    meta,
                },
            },
        };
        ToolTip.SetTip(card, "Open in the editor");
        AutomationProperties.SetName(card, file.Name);
        card.PointerEntered += (_, _) => frame.Opacity = 0.85;
        card.PointerExited += (_, _) => frame.Opacity = 1;
        card.Click += (_, _) => OpenImage?.Invoke(this, file.FullName);
        _ = LoadThumbAsync(image, file.FullName);
        return card;
    }

    static async Task LoadThumbAsync(Image target, string path)
    {
        try
        {
            target.Source = await Task.Run(() => SkiaBridge.LoadThumbnail(path, 440));
        }
        catch (Exception) { /* unreadable files just stay blank */ }
    }

    async Task ShowHistoryAsync()
    {
        ImagesScroll.IsVisible = false;
        EmptyCard.IsVisible = false;
        HistoryScroll.IsVisible = true;
        HistoryPanel.Children.Clear();
        Subtitle.Text = "Loading your history…";
        List<HistoryEntry> entries;
        try
        {
            entries = await AppServices.Cloud.ListHistoryAsync();
        }
        catch (Exception e)
        {
            Subtitle.Text = e is CloudException ? e.Message : "Couldn't reach Piqsel. Check your internet connection.";
            return;
        }
        Subtitle.Text = $"{entries.Count} upscale{(entries.Count == 1 ? "" : "s")}, synced across your devices";
        if (entries.Count == 0)
        {
            HistoryScroll.IsVisible = false;
            ShowEmpty(GlyphKind.History, "No history yet", "Each upscale you do while signed in is recorded here, on every device you use.",
                "Upscale an image", () => UpscaleRequested?.Invoke(this, EventArgs.Empty));
            return;
        }
        foreach (var entry in entries) HistoryPanel.Children.Add(Row(entry));
    }

    Control Row(HistoryEntry entry)
    {
        var thumb = new Image { Stretch = Stretch.UniformToFill };
        var local = AppServices.Gallery.LocalFileFor(entry.Id);
        var engine = entry.Engine == "ai" ? $"AI{(entry.Model == "art" ? " · Art" : "")}" : "Fast";
        var details = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
        details.Children.Add(new TextBlock { Text = entry.FileName ?? "Image", FontSize = 14, FontWeight = FontWeight.Medium, TextTrimming = TextTrimming.CharacterEllipsis });
        details.Children.Add(new TextBlock
        {
            Text = $"{entry.SrcWidth} × {entry.SrcHeight}  →  {entry.OutWidth} × {entry.OutHeight}   ·   {engine}   ·   {entry.Format?.ToUpperInvariant()}   ·   {entry.Seconds:0.0}s",
            FontSize = 12.5,
            Margin = new Thickness(0, 2, 0, 0),
        }.Themed(TextBlock.ForegroundProperty, "TextSecondaryBrush"));
        details.Children.Add(new TextBlock
        {
            Text = entry.CreatedAt.LocalDateTime.ToString("d MMM yyyy, HH:mm") + (local == null ? "   ·   not on this device" : ""),
            FontSize = 12,
            Margin = new Thickness(0, 2, 0, 0),
        }.Themed(TextBlock.ForegroundProperty, "TextFaintBrush"));

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (local != null)
        {
            var open = new Button { Classes = { "secondary" }, Content = "Open", Height = 32, Margin = new Thickness(0, 0, 8, 0) };
            open.Click += (_, _) => OpenImage?.Invoke(this, local);
            actions.Children.Add(open);
        }
        var delete = new Button
        {
            Classes = { "secondary" },
            Height = 32,
            Width = 32,
            Padding = new Thickness(0),
            Content = new Glyph { Kind = GlyphKind.Trash, Width = 15, Height = 15 },
        };
        ToolTip.SetTip(delete, "Remove from history");
        AutomationProperties.SetName(delete, "Remove from history");
        var row = new Border { Classes = { "card" }, Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 10) };
        delete.Click += async (_, _) =>
        {
            try
            {
                await AppServices.Cloud.DeleteHistoryAsync(entry);
                HistoryPanel.Children.Remove(row);
            }
            catch (Exception) { /* stays in the list */ }
        };
        actions.Children.Add(delete);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        var thumbFrame = new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = thumb }
            .Themed(Border.BackgroundProperty, "Surface2Brush");
        grid.Children.Add(thumbFrame);
        Grid.SetColumn(details, 1);
        grid.Children.Add(details);
        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);
        row.Child = grid;
        if (entry.ThumbPath != null) _ = LoadCloudThumbAsync(thumb, entry.ThumbPath);
        return row;
    }

    static async Task LoadCloudThumbAsync(Image target, string path)
    {
        try
        {
            var bytes = await AppServices.Cloud.DownloadPrivateAsync("history", path);
            target.Source = await Task.Run(() => SkiaBridge.DecodeThumbnail(bytes, 160));
        }
        catch (Exception) { /* thumbnail stays blank */ }
    }

    void ShowEmpty(GlyphKind glyph, string title, string text, string action, Action onAction)
    {
        EmptyIcon.Kind = glyph;
        EmptyTitle.Text = title;
        EmptyText.Text = text;
        EmptyAction.Content = action;
        _emptyAction = onAction;
        EmptyCard.IsVisible = true;
    }
}
