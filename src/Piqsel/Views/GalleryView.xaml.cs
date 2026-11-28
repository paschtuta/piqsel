using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Piqsel.Core.Cloud;
using Piqsel.Services;

namespace Piqsel.Views;

/// <summary>The signed-in user's gallery (local files) and synced upscale history.</summary>
public partial class GalleryView : UserControl
{
    public event EventHandler<string>? OpenImage;
    public event EventHandler? SignInRequested;
    public event EventHandler? UpscaleRequested;

    public GalleryView()
    {
        InitializeComponent();
        TabSeg.SetItems("My images", "History");
        TabSeg.SelectionChanged += async (_, _) => await RefreshAsync();
        FolderButton.Click += (_, _) =>
        {
            Directory.CreateDirectory(AppServices.Gallery.Folder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppServices.Gallery.Folder}\"") { UseShellExecute = true });
        };
    }

    public async Task RefreshAsync()
    {
        if (!AppServices.Cloud.SignedIn)
        {
            ShowEmpty("", "Your gallery lives in your account",
                "Sign in to keep every upscale in your gallery, edit them with filters and adjustments, and see your history on any PC.",
                "Sign in", () => SignInRequested?.Invoke(this, EventArgs.Empty));
            ImagesScroll.Visibility = HistoryScroll.Visibility = Visibility.Collapsed;
            TabSeg.Visibility = FolderButton.Visibility = Visibility.Collapsed;
            Subtitle.Text = "";
            return;
        }
        TabSeg.Visibility = FolderButton.Visibility = Visibility.Visible;
        if (TabSeg.SelectedIndex == 0) ShowImages();
        else await ShowHistoryAsync();
    }

    void ShowImages()
    {
        HistoryScroll.Visibility = Visibility.Collapsed;
        ImagesPanel.Children.Clear();
        var files = AppServices.Gallery.Images();
        Subtitle.Text = $"{files.Count} image{(files.Count == 1 ? "" : "s")} in {AppServices.Gallery.Folder}";
        if (files.Count == 0)
        {
            ImagesScroll.Visibility = Visibility.Collapsed;
            ShowEmpty("", "No images yet", "Everything you upscale while signed in lands here automatically.",
                "Upscale an image", () => UpscaleRequested?.Invoke(this, EventArgs.Empty));
            return;
        }
        EmptyCard.Visibility = Visibility.Collapsed;
        ImagesScroll.Visibility = Visibility.Visible;
        foreach (var file in files) ImagesPanel.Children.Add(Tile(file));
    }

    FrameworkElement Tile(FileInfo file)
    {
        var image = new Image { Stretch = Stretch.UniformToFill };
        var frame = new Border
        {
            Height = 190,
            CornerRadius = new CornerRadius(14),
            ClipToBounds = true,
            Background = (Brush)FindResource("Surface2Brush"),
            Child = image,
        };
        var card = new Button
        {
            Template = Controls.Segmented.PlainButton,
            Width = 220,
            Margin = new Thickness(6, 0, 6, 16),
            Cursor = Cursors.Hand,
            FocusVisualStyle = null,
            ToolTip = "Open in the editor",
            Content = new StackPanel
            {
                Children =
                {
                    frame,
                    new TextBlock { Text = file.Name, FontSize = 13, FontWeight = FontWeights.Medium, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 8, 2, 0) },
                    new TextBlock { Text = $"{file.LastWriteTime:d MMM yyyy} · {Core.ImageIO.FormatBytes(file.Length)}", FontSize = 12, Foreground = (Brush)FindResource("TextFaintBrush"), Margin = new Thickness(2, 1, 2, 0) },
                },
            },
        };
        System.Windows.Automation.AutomationProperties.SetName(card, file.Name);
        card.MouseEnter += (_, _) => frame.Opacity = 0.85;
        card.MouseLeave += (_, _) => frame.Opacity = 1;
        card.Click += (_, _) => OpenImage?.Invoke(this, file.FullName);
        _ = LoadThumbAsync(image, file.FullName);
        return card;
    }

    static async Task LoadThumbAsync(Image target, string path)
    {
        try
        {
            target.Source = await Task.Run(() =>
            {
                if (path.EndsWith(".webp", StringComparison.OrdinalIgnoreCase))
                    return WpfImaging.DecodeThumbnail(File.ReadAllBytes(path), 440);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(path);
                bmp.DecodePixelWidth = 440;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            });
        }
        catch (Exception) { /* unreadable files just stay blank */ }
    }

    async Task ShowHistoryAsync()
    {
        ImagesScroll.Visibility = Visibility.Collapsed;
        EmptyCard.Visibility = Visibility.Collapsed;
        HistoryScroll.Visibility = Visibility.Visible;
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
            HistoryScroll.Visibility = Visibility.Collapsed;
            ShowEmpty("", "No history yet", "Each upscale you do while signed in is recorded here, on every PC you use.",
                "Upscale an image", () => UpscaleRequested?.Invoke(this, EventArgs.Empty));
            return;
        }
        foreach (var entry in entries) HistoryPanel.Children.Add(Row(entry));
    }

    FrameworkElement Row(HistoryEntry entry)
    {
        var thumb = new Image { Stretch = Stretch.UniformToFill };
        var local = AppServices.Gallery.LocalFileFor(entry.Id);
        var engine = entry.Engine == "ai" ? $"AI{(entry.Model == "art" ? " · Art" : "")}" : "Fast";
        var details = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
        details.Children.Add(new TextBlock { Text = entry.FileName ?? "Image", FontSize = 14, FontWeight = FontWeights.Medium, TextTrimming = TextTrimming.CharacterEllipsis });
        details.Children.Add(new TextBlock
        {
            Text = $"{entry.SrcWidth} × {entry.SrcHeight}  →  {entry.OutWidth} × {entry.OutHeight}   ·   {engine}   ·   {entry.Format?.ToUpperInvariant()}   ·   {entry.Seconds:0.0}s",
            FontSize = 12.5,
            Foreground = (Brush)FindResource("TextSecondaryBrush"),
            Margin = new Thickness(0, 2, 0, 0),
        });
        details.Children.Add(new TextBlock { Text = entry.CreatedAt.LocalDateTime.ToString("d MMM yyyy, HH:mm") + (local == null ? "   ·   not on this PC" : ""), FontSize = 12, Foreground = (Brush)FindResource("TextFaintBrush"), Margin = new Thickness(0, 2, 0, 0) });

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (local != null)
        {
            var open = new Button { Style = (Style)FindResource("SecondaryButton"), Content = "Open", Height = 32, Margin = new Thickness(0, 0, 8, 0) };
            open.Click += (_, _) => OpenImage?.Invoke(this, local);
            actions.Children.Add(open);
        }
        var delete = new Button
        {
            Style = (Style)FindResource("SecondaryButton"),
            Height = 32,
            Width = 32,
            Padding = new Thickness(0),
            ToolTip = "Remove from history",
            Content = new TextBlock { Text = "", FontFamily = (FontFamily)FindResource("Icons"), FontSize = 13 },
        };
        var row = new Border
        {
            Style = (Style)FindResource("Card"),
            Padding = new Thickness(10),
            Margin = new Thickness(0, 0, 0, 10),
        };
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

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var thumbFrame = new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(10), ClipToBounds = true, Background = (Brush)FindResource("Surface2Brush"), Child = thumb };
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
            target.Source = await Task.Run(() => WpfImaging.DecodeThumbnail(bytes, 160));
        }
        catch (Exception) { /* thumbnail stays blank */ }
    }

    void ShowEmpty(string glyph, string title, string text, string action, Action onAction)
    {
        EmptyIcon.Text = glyph;
        EmptyTitle.Text = title;
        EmptyText.Text = text;
        EmptyAction.Content = action;
        EmptyAction.Click -= EmptyClicked;
        _emptyAction = onAction;
        EmptyAction.Click += EmptyClicked;
        EmptyCard.Visibility = Visibility.Visible;
    }

    Action? _emptyAction;
    void EmptyClicked(object sender, RoutedEventArgs e) => _emptyAction?.Invoke();
}
