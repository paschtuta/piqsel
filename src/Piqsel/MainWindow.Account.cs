using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Piqsel.Core;
using Piqsel.Core.Cloud;
using Piqsel.Services;

namespace Piqsel;

/// <summary>Sidebar navigation, the account (welcome, sign in, guest) and the gallery/publish hooks.</summary>
public partial class MainWindow
{
    enum Page { Home, Gallery, Editor, Settings }

    Page _page = Page.Home;
    Task<bool>? _restore;
    string? _lastGalleryPath;

    void InitAccount()
    {
        // Start restoring the saved login right away so it's ready when the intro ends.
        _restore = AppServices.Cloud.RestoreAsync();

        NavHome.Checked += (_, _) => ShowPage(Page.Home);
        NavGallery.Checked += (_, _) => ShowPage(Page.Gallery);
        NavSettings.Checked += (_, _) => ShowPage(Page.Settings);
        AccountButton.Click += (_, _) =>
        {
            if (AppServices.Cloud.SignedIn) NavSettings.IsChecked = true;
            else OpenWelcome(register: false);
        };

        WelcomeOverlay.Finished += (_, signedIn) => CloseWelcome(signedIn);
        GalleryPage.OpenImage += async (_, path) => await OpenEditorAsync(path);
        GalleryPage.SignInRequested += (_, _) => OpenWelcome(register: false);
        GalleryPage.UpscaleRequested += (_, _) => NavHome.IsChecked = true;
        PhotoEditorPage.Back += (_, _) => ShowPage(Page.Gallery);
        PhotoEditorPage.Saved += (_, path) => ShowToast("", $"Saved {Path.GetFileName(path)} to your gallery.", "Show in folder",
            () => Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }));
        PhotoEditorPage.PublishRequested += (_, e) =>
        {
            PublishOverlay.Open(e.Image, e.OriginalWidth, e.OriginalHeight, e.Title);
            e.Image.Dispose();
        };
        SettingsPage.SignInRequested += (_, register) => OpenWelcome(register);
        SettingsPage.Notify += (_, n) => ShowToast(n.Glyph, n.Text);

        EditResultButton.Click += async (_, _) =>
        {
            if (_lastGalleryPath != null) await OpenEditorAsync(_lastGalleryPath);
            else ShowToast("", "Still saving to your gallery. Try again in a moment.");
        };
        PublishResultButton.Click += (_, _) =>
        {
            if (_result == null || _source == null) return;
            PublishOverlay.Open(_result, _source.Width, _source.Height, Path.GetFileNameWithoutExtension(_sourceName));
        };

        AppServices.Cloud.Changed += (_, _) => Dispatcher.BeginInvoke(UpdateAccountUi);
        UpdateAccountUi();
    }

    async Task AfterIntroAsync()
    {
        bool signedIn = _restore != null && await _restore;
        UpdateAccountUi();
        if (!signedIn && !AppServices.Settings.WelcomeSeen) OpenWelcome(register: false);
    }

    /// <summary>Called by the Settings page; flips the title-bar switch, which animates the change.</summary>
    public void SetTheme(bool dark) => ThemeToggle.IsChecked = dark;

    void UpdateAccountUi()
    {
        var cloud = AppServices.Cloud;
        bool signedIn = cloud.SignedIn;
        SidebarAvatar.Visibility = signedIn ? Visibility.Visible : Visibility.Collapsed;
        SidebarSignIn.Visibility = signedIn ? Visibility.Collapsed : Visibility.Visible;
        if (signedIn) SidebarAvatar.Show(cloud.Profile);
        AccountButton.ToolTip = signedIn ? $"@{cloud.Profile?.Username}" : "Sign in or create an account";
        GalleryLock.Visibility = signedIn ? Visibility.Collapsed : Visibility.Visible;
        CommunityRow.Visibility = signedIn ? Visibility.Visible : Visibility.Collapsed;

        if (!signedIn && _page == Page.Editor) NavHome.IsChecked = true;
        if (_page == Page.Settings) SettingsPage.Refresh();
        if (_page == Page.Gallery) _ = GalleryPage.RefreshAsync();
    }

    void ShowPage(Page page)
    {
        _page = page;
        FrameworkElement target = page switch
        {
            Page.Gallery => GalleryPage,
            Page.Editor => PhotoEditorPage,
            Page.Settings => SettingsPage,
            _ => HomePage,
        };
        foreach (FrameworkElement p in new FrameworkElement[] { HomePage, GalleryPage, PhotoEditorPage, SettingsPage })
            if (p != target) p.Visibility = Visibility.Collapsed;
        target.Visibility = Visibility.Visible;
        Animate(target, OpacityProperty, 0, 1, 260);
        Animate(Translate(target), TranslateTransform.YProperty, 10, 0, 380, 0, EaseOut);

        if (page == Page.Gallery) _ = GalleryPage.RefreshAsync();
        if (page == Page.Settings) SettingsPage.Refresh();
    }

    async Task OpenEditorAsync(string path)
    {
        if (!AppServices.Cloud.SignedIn)
        {
            OpenWelcome(register: false);
            return;
        }
        NavGallery.IsChecked = true;
        ShowPage(Page.Editor);
        try
        {
            await PhotoEditorPage.LoadAsync(path);
        }
        catch (Exception e)
        {
            ShowToast("", "Couldn't open that image. " + e.Message);
            ShowPage(Page.Gallery);
        }
    }

    void OpenWelcome(bool register)
    {
        WelcomeOverlay.Visibility = Visibility.Visible;
        Animate(WelcomeOverlay, OpacityProperty, 0, 1, 260);
        WelcomeOverlay.Present(register);
    }

    void CloseWelcome(bool signedIn)
    {
        AppServices.Settings.WelcomeSeen = true;
        AppServices.Settings.Save();
        Animate(WelcomeOverlay, OpacityProperty, null, 0, 220, 0, null, () => WelcomeOverlay.Visibility = Visibility.Collapsed);
        UpdateAccountUi();
        if (signedIn) ShowToast("", $"Welcome, @{AppServices.Cloud.Profile?.Username}!");
    }

    /// <summary>
    /// Signed-in upscales land in the local gallery automatically and are logged to the synced
    /// history (sizes, settings and a small thumbnail; the full image stays on this PC).
    /// </summary>
    async Task RecordUpscaleAsync(byte[] bytes, OutputFormat format, string tag, bool usedAi, AiModel model, TimeSpan elapsed)
    {
        var result = _result;
        var source = _source;
        if (result == null || source == null) return;
        string baseName = (_sourceFolder == null ? "pasted-image" : Path.GetFileNameWithoutExtension(_sourceName)) + "_piqsel_" + tag;
        var entry = new HistoryEntry
        {
            FileName = _sourceName,
            SrcWidth = source.Width,
            SrcHeight = source.Height,
            OutWidth = result.Width,
            OutHeight = result.Height,
            Engine = usedAi ? "ai" : "fast",
            Model = usedAi ? (model == AiModel.Art ? "art" : "photo") : null,
            Format = format switch { OutputFormat.Jpeg => "jpg", OutputFormat.Webp => "webp", _ => "png" },
            Bytes = bytes.Length,
            Seconds = (float)elapsed.TotalSeconds,
        };
        try
        {
            var (path, thumb) = await Task.Run(() =>
            {
                var saved = AppServices.Gallery.Save(baseName, ImageIO.Extension(format), bytes);
                // The result can be released by "Adjust settings" meanwhile; ReleaseLater disposes under this lock.
                lock (result)
                {
                    return (saved, result.Handle == IntPtr.Zero ? null : GalleryStore.Thumbnail(result));
                }
            });
            _lastGalleryPath = path;
            var id = await AppServices.Cloud.AddHistoryAsync(entry, thumb);
            AppServices.Gallery.Link(id, path);
        }
        catch (Exception e)
        {
            ShowToast("", e is CloudException ce ? $"Saved to your gallery, but history didn't sync: {ce.Message}" : "Saved to your gallery, but history didn't sync (offline?).");
        }
    }
}
