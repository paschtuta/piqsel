using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Piqsel.Core;
using Piqsel.Core.Cloud;
using Piqsel.Services;
using SkiaSharp;

namespace Piqsel.Views;

/// <summary>Account (profile picture, name, bio, username, sign out) and app settings.</summary>
public partial class SettingsView : UserControl
{
    readonly DispatcherTimer _usernameTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    bool _usernameFree;

    public event EventHandler<bool>? SignInRequested;
    public event EventHandler<(string Glyph, string Text)>? Notify;

    public SettingsView()
    {
        InitializeComponent();
        ThemeSeg.SetItems("Dark", "Light");
        ThemeSeg.SelectedIndex = Theme.IsDark ? 0 : 1;
        ThemeSeg.SelectionChanged += (_, _) =>
        {
            if ((ThemeSeg.SelectedIndex == 0) != Theme.IsDark) ((MainWindow)Window.GetWindow(this)).SetTheme(ThemeSeg.SelectedIndex == 0);
        };
        Theme.Changed += (_, _) => ThemeSeg.SelectedIndex = Theme.IsDark ? 0 : 1;

        var version = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = $"Piqsel {version?.ToString(3)} · free AI image upscaler";

        SignInButton.Click += (_, _) => SignInRequested?.Invoke(this, false);
        RegisterButton.Click += (_, _) => SignInRequested?.Invoke(this, true);
        SignOutButton.Click += async (_, _) =>
        {
            await AppServices.Cloud.SignOutAsync();
            Notify?.Invoke(this, ("", "Signed out."));
        };
        AvatarButton.Click += async (_, _) => await ChangeAvatarAsync();
        SaveProfileButton.Click += async (_, _) => await SaveProfileAsync();
        UsernameButton.Click += async (_, _) => await ChangeUsernameAsync();
        UsernameBox.TextChanged += (_, _) => OnUsernameChanged();
        _usernameTimer.Tick += async (_, _) => await CheckUsernameAsync();
        BioBox.TextChanged += (_, _) => BioCount.Text = $"{BioBox.Text.Length}/160";
        ProfileButton.Click += (_, _) => Open($"/@{AppServices.Cloud.Profile?.Username}");
        ManageButton.Click += (_, _) => Open("/settings");
        WebsiteLink.Click += (_, _) => Open("/");
        TermsLink.Click += (_, _) => Open("/terms");
        PrivacyLink.Click += (_, _) => Open("/privacy");
        GitHubLink.Click += (_, _) => Process.Start(new ProcessStartInfo("https://github.com/paschtuta/piqsel") { UseShellExecute = true });
        UpdateCheckButton.Click += async (_, _) => await CheckUpdatesAsync();
    }

    UpdateInfo? _update;

    async Task CheckUpdatesAsync()
    {
        var main = (MainWindow)Window.GetWindow(this);
        if (_update != null)
        {
            main.OpenUpdate();
            return;
        }
        UpdateCheckButton.IsEnabled = false;
        UpdateStatus.Text = "Checking…";
        try
        {
            _update = await main.CheckForUpdatesAsync();
            UpdateStatus.Text = _update == null ? "You're on the latest version." : $"Piqsel {_update.Version.ToString(3)} is available.";
            if (_update != null)
            {
                UpdateCheckButton.Content = "Update now";
                main.OpenUpdate();
            }
        }
        catch (Exception)
        {
            UpdateStatus.Text = "Couldn't check right now. Are you online?";
        }
        finally
        {
            UpdateCheckButton.IsEnabled = true;
        }
    }

    /// <summary>Fills the page from the current account.</summary>
    public void Refresh()
    {
        if (Window.GetWindow(this) is MainWindow { AvailableUpdate: { } update })
        {
            _update = update;
            UpdateStatus.Text = $"Piqsel {update.Version.ToString(3)} is available.";
            UpdateCheckButton.Content = "Update now";
        }

        var cloud = AppServices.Cloud;
        var profile = cloud.Profile;
        GuestCard.Visibility = cloud.SignedIn ? Visibility.Collapsed : Visibility.Visible;
        AccountPanel.Visibility = cloud.SignedIn ? Visibility.Visible : Visibility.Collapsed;
        if (profile == null) return;
        AvatarView.Show(profile);
        NameText.Text = profile.Name;
        HandleText.Text = $"@{profile.Username}";
        RarityView.Show(profile.Username);
        DisplayNameBox.Text = profile.DisplayName ?? "";
        BioBox.Text = profile.Bio ?? "";
        EmailText.Text = $"Signed in as {cloud.Session?.User.Email}";
        UsernameBox.Text = profile.Username;
        OnUsernameChanged();
    }

    async Task SaveProfileAsync()
    {
        SaveProfileButton.IsEnabled = false;
        try
        {
            await AppServices.Cloud.UpdateProfileAsync(NullIfEmpty(DisplayNameBox.Text), NullIfEmpty(BioBox.Text));
            Notify?.Invoke(this, ("", "Profile saved."));
        }
        catch (Exception e)
        {
            Notify?.Invoke(this, ("", Message(e)));
        }
        finally
        {
            SaveProfileButton.IsEnabled = true;
        }
    }

    async Task ChangeAvatarAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose a profile picture",
            Filter = "Images|" + string.Join(";", ImageIO.SupportedExtensions.Select(e => "*" + e)),
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        AvatarButton.IsEnabled = false;
        AvatarButton.Content = "Checking…";
        try
        {
            var (webp, score) = await Task.Run(() =>
            {
                using var source = ImageIO.Load(dialog.FileName, out _);
                int side = Math.Min(source.Width, source.Height);
                using var square = new SKBitmap(new SKImageInfo(256, 256, SKColorType.Bgra8888, SKAlphaType.Premul));
                using (var canvas = new SKCanvas(square))
                using (var image = SKImage.FromBitmap(source))
                {
                    var crop = SKRect.Create((source.Width - side) / 2f, (source.Height - side) / 2f, side, side);
                    canvas.DrawImage(image, crop, new SKRect(0, 0, 256, 256), new SKSamplingOptions(SKCubicResampler.Mitchell));
                }
                return (ImageIO.Encode(square, OutputFormat.Webp, 90), NsfwCheck.Score(square));
            });
            if (score >= NsfwCheck.Threshold)
            {
                Notify?.Invoke(this, ("", "That picture looks NSFW, so it can't be used as a profile picture."));
                return;
            }
            await AppServices.Cloud.SetAvatarAsync(webp);
            AvatarView.Show(AppServices.Cloud.Profile);
            Notify?.Invoke(this, ("", "Profile picture updated."));
        }
        catch (Exception e)
        {
            Notify?.Invoke(this, ("", Message(e)));
        }
        finally
        {
            AvatarButton.IsEnabled = true;
            AvatarButton.Content = "Change picture";
        }
    }

    void OnUsernameChanged()
    {
        var lower = UsernameBox.Text.ToLowerInvariant().Replace(" ", "");
        if (lower != UsernameBox.Text)
        {
            int caret = UsernameBox.CaretIndex;
            UsernameBox.Text = lower;
            UsernameBox.CaretIndex = Math.Min(caret, lower.Length);
            return;
        }
        _usernameFree = false;
        _usernameTimer.Stop();
        NewRarity.Show(null);
        var profile = AppServices.Cloud.Profile;
        if (profile == null) return;
        bool cooldown = profile.NextUsernameChange > DateTimeOffset.Now;
        UsernameBox.IsEnabled = !cooldown;
        if (cooldown) SetStatus($"You can change it again on {profile.NextUsernameChange.LocalDateTime:d MMMM}.", "TextFaintBrush");
        else if (lower == profile.Username) SetStatus("You can change your username once every 7 days.", "TextFaintBrush");
        else if (Rarity.Problem(lower) is string problem) SetStatus(problem, "ErrorBrush");
        else
        {
            SetStatus("Checking…", "TextFaintBrush");
            _usernameTimer.Start();
        }
        UsernameButton.IsEnabled = false;
    }

    async Task CheckUsernameAsync()
    {
        _usernameTimer.Stop();
        var name = UsernameBox.Text;
        try
        {
            bool free = await AppServices.Cloud.UsernameAvailableAsync(name);
            if (name != UsernameBox.Text) return;
            _usernameFree = free;
            SetStatus(free ? $"@{name} is available" : $"@{name} is taken", free ? "Success" : "ErrorBrush");
            NewRarity.Show(free ? name : null);
        }
        catch (Exception)
        {
            SetStatus("Couldn't check right now. Are you online?", "ErrorBrush");
        }
        UsernameButton.IsEnabled = _usernameFree;
    }

    async Task ChangeUsernameAsync()
    {
        UsernameButton.IsEnabled = false;
        try
        {
            await AppServices.Cloud.ChangeUsernameAsync(UsernameBox.Text);
            Notify?.Invoke(this, ("", $"You're now @{UsernameBox.Text}."));
            Refresh();
        }
        catch (Exception e)
        {
            Notify?.Invoke(this, ("", Message(e)));
        }
    }

    void SetStatus(string text, string brush)
    {
        UsernameStatus.Text = text;
        UsernameStatus.Foreground = brush == "Success" ? new SolidColorBrush(Color.FromRgb(0x5F, 0xD3, 0xA8)) : (Brush)FindResource(brush);
    }

    static string? NullIfEmpty(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    static string Message(Exception e) => e is CloudException ? e.Message : "Couldn't reach Piqsel. Check your internet connection.";

    static void Open(string path) => Process.Start(new ProcessStartInfo(CloudConfig.WebsiteUrl + path) { UseShellExecute = true });
}
