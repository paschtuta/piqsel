using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Piqsel.Core.Cloud;
using Piqsel.Services;

namespace Piqsel.Views;

/// <summary>First-launch screen (and the "Sign in" screen later): log in, create an account, or continue as guest.</summary>
public partial class WelcomeView : UserControl
{
    readonly DispatcherTimer _usernameTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    bool _usernameFree;

    /// <summary>Raised when the user signed in, registered, or chose to continue as a guest.</summary>
    public event EventHandler<bool>? Finished;

    public WelcomeView()
    {
        InitializeComponent();
        ModeSeg.SetItems("Log in", "Create account");
        ModeSeg.SelectionChanged += (_, _) => UpdateMode();
        UsernameBox.TextChanged += (_, _) => OnUsernameChanged();
        _usernameTimer.Tick += async (_, _) => await CheckUsernameAsync();
        SubmitButton.Click += async (_, _) => await SubmitAsync();
        ForgotButton.Click += async (_, _) => await ForgotAsync();
        GuestButton.Click += (_, _) => Finished?.Invoke(this, false);
        TermsLink.Click += (_, _) => Open("/terms");
        PrivacyLink.Click += (_, _) => Open("/privacy");
        AgeCheck.Checked += (_, _) => UpdateSubmit();
        AgeCheck.Unchecked += (_, _) => UpdateSubmit();
        UpdateMode();
    }

    /// <summary>Plays the entrance and focuses the first field.</summary>
    public void Present(bool register = false)
    {
        ModeSeg.SelectedIndex = register ? 1 : 0;
        ErrorText.Visibility = Visibility.Collapsed;
        PasswordBox.Clear();
        var spring = new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseOut };
        CardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(480)) { EasingFunction = spring });
        CardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(480)) { EasingFunction = spring });
        CardMove.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(20, 0, TimeSpan.FromMilliseconds(480)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        Dispatcher.BeginInvoke(() => (register ? UsernameBox : EmailBox).Focus(), DispatcherPriority.Input);
    }

    bool Registering => ModeSeg.SelectedIndex == 1;

    void UpdateMode()
    {
        var reg = Registering ? Visibility.Visible : Visibility.Collapsed;
        RegisterFields.Visibility = reg;
        AgeCheck.Visibility = reg;
        PasswordHint.Visibility = reg;
        ForgotButton.Visibility = Registering ? Visibility.Collapsed : Visibility.Visible;
        Heading.Text = Registering ? "Join Piqsel" : "Welcome to Piqsel";
        Subheading.Text = Registering
            ? "Claim your username before someone else does. Short ones are rare."
            : "Sign in to keep your gallery, history and profile, and publish to piqsel.pages.dev.";
        SubmitButton.Content = Registering ? "Create account" : "Log in";
        ErrorText.Visibility = Visibility.Collapsed;
        UpdateSubmit();
    }

    void UpdateSubmit() =>
        SubmitButton.IsEnabled = !Registering || (AgeCheck.IsChecked == true && _usernameFree);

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
        UsernameRarity.Show(null);
        _usernameTimer.Stop();
        var problem = lower.Length == 0 ? null : Rarity.Problem(lower);
        if (lower.Length == 0) SetStatus("1–4 letter names are rare. Letters, numbers, _ and . only.", "TextFaintBrush");
        else if (problem != null) SetStatus(problem, "ErrorBrush");
        else
        {
            SetStatus("Checking…", "TextFaintBrush");
            _usernameTimer.Start();
        }
        UpdateSubmit();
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
            SetStatus(free ? $"@{name} is available" : $"@{name} is taken", free ? "SuccessBrush" : "ErrorBrush");
            UsernameRarity.Show(free ? name : null);
        }
        catch (Exception)
        {
            SetStatus("Couldn't check right now. Are you online?", "ErrorBrush");
        }
        UpdateSubmit();
    }

    void SetStatus(string text, string brush)
    {
        UsernameStatus.Text = text;
        UsernameStatus.Foreground = brush == "SuccessBrush"
            ? new SolidColorBrush(Color.FromRgb(0x5F, 0xD3, 0xA8))
            : (Brush)FindResource(brush);
    }

    async Task SubmitAsync()
    {
        ErrorText.Visibility = Visibility.Collapsed;
        var email = EmailBox.Text.Trim();
        var password = PasswordBox.Password;
        if (email.Length == 0 || password.Length == 0)
        {
            ShowError("Enter your email and password.");
            return;
        }
        SubmitButton.IsEnabled = false;
        SubmitButton.Content = "One moment…";
        try
        {
            if (Registering)
            {
                if (password.Length < 8) throw new CloudException("Your password needs at least 8 characters.");
                bool signedIn = await AppServices.Cloud.SignUpAsync(email, password, UsernameBox.Text, DisplayNameBox.Text.Trim());
                if (!signedIn)
                {
                    ShowError($"Check your inbox to confirm {email}, then log in here. @{UsernameBox.Text} is reserved for you.");
                    ModeSeg.SelectedIndex = 0;
                    return;
                }
            }
            else
            {
                await AppServices.Cloud.SignInAsync(email, password);
            }
            PasswordBox.Clear();
            Finished?.Invoke(this, true);
        }
        catch (CloudException e)
        {
            ShowError(e.Message);
        }
        catch (Exception)
        {
            ShowError("Couldn't reach Piqsel. Check your internet connection.");
        }
        finally
        {
            SubmitButton.Content = Registering ? "Create account" : "Log in";
            UpdateSubmit();
        }
    }

    async Task ForgotAsync()
    {
        var email = EmailBox.Text.Trim();
        if (email.Length == 0)
        {
            ShowError("Enter your email above first.");
            return;
        }
        try
        {
            await AppServices.Cloud.SendPasswordResetAsync(email);
            ShowError("If that email has an account, a reset link is on its way.", isError: false);
        }
        catch (Exception e)
        {
            ShowError(e is CloudException ? e.Message : "Couldn't reach Piqsel. Check your internet connection.");
        }
    }

    void ShowError(string text, bool isError = true)
    {
        ErrorText.Text = text;
        ErrorText.Foreground = (Brush)FindResource(isError ? "ErrorBrush" : "TextSecondaryBrush");
        ErrorText.Visibility = Visibility.Visible;
    }

    static void Open(string path) =>
        Process.Start(new ProcessStartInfo(CloudConfig.WebsiteUrl + path) { UseShellExecute = true });
}
