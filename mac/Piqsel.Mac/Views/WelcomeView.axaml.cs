using Avalonia.Controls;
using Avalonia.Threading;
using Piqsel.Core.Cloud;
using Piqsel.Services;

namespace Piqsel.Views;

/// <summary>First-launch screen (and the "Sign in" screen later): log in, create an account, or continue as guest.</summary>
public partial class WelcomeView : UserControl
{
    const string UsernameHint = "1–4 letter names are rare. Letters, numbers, _ and . only.";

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
        TermsLink.Click += (_, _) => Ui.OpenUrl(CloudConfig.WebsiteUrl + "/terms");
        PrivacyLink.Click += (_, _) => Ui.OpenUrl(CloudConfig.WebsiteUrl + "/privacy");
        AgeCheck.IsCheckedChanged += (_, _) => UpdateSubmit();
        UsernameStatus.Text = UsernameHint;
        UpdateMode();
    }

    /// <summary>Plays the entrance and focuses the first field.</summary>
    public void Present(bool register = false)
    {
        ModeSeg.SelectedIndex = register ? 1 : 0;
        UpdateMode();
        PasswordBox.Text = "";
        Ui.PopIn(this, Card);
        Dispatcher.UIThread.Post(() => (register ? UsernameBox : EmailBox).Focus(), DispatcherPriority.Input);
    }

    bool Registering => ModeSeg.SelectedIndex == 1;

    void UpdateMode()
    {
        RegisterFields.IsVisible = Registering;
        AgePanel.IsVisible = Registering;
        PasswordHint.IsVisible = Registering;
        ForgotButton.IsVisible = !Registering;
        Heading.Text = Registering ? "Join Piqsel" : "Welcome to Piqsel";
        Subheading.Text = Registering
            ? "Claim your username before someone else does. Short ones are rare."
            : "Sign in to keep your gallery, history and profile, and publish to piqsel.pages.dev.";
        SubmitButton.Content = Registering ? "Create account" : "Log in";
        ErrorText.IsVisible = false;
        UpdateSubmit();
    }

    void UpdateSubmit() =>
        SubmitButton.IsEnabled = !Registering || (AgeCheck.IsChecked == true && _usernameFree);

    void OnUsernameChanged()
    {
        var text = UsernameBox.Text ?? "";
        var lower = text.ToLowerInvariant().Replace(" ", "");
        if (lower != text)
        {
            int caret = UsernameBox.CaretIndex;
            UsernameBox.Text = lower;
            UsernameBox.CaretIndex = Math.Min(caret, lower.Length);
            return;
        }
        _usernameFree = false;
        UsernameRarity.Show(null);
        _usernameTimer.Stop();
        if (lower.Length == 0) SetStatus(UsernameHint, "TextFaintBrush");
        else if (Rarity.Problem(lower) is string problem) SetStatus(problem, "ErrorBrush");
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
        var name = UsernameBox.Text ?? "";
        try
        {
            bool free = await AppServices.Cloud.UsernameAvailableAsync(name);
            if (name != UsernameBox.Text) return;
            _usernameFree = free;
            SetStatus(free ? $"@{name} is available" : $"@{name} is taken", free ? "Success" : "ErrorBrush");
            UsernameRarity.Show(free ? name : null);
        }
        catch (Exception)
        {
            SetStatus("Couldn't check right now. Are you online?", "ErrorBrush");
        }
        UpdateSubmit();
    }

    void SetStatus(string text, string tone)
    {
        UsernameStatus.Text = text;
        UsernameStatus.SetTone(tone);
    }

    async Task SubmitAsync()
    {
        if (!SubmitButton.IsEnabled) return;
        ErrorText.IsVisible = false;
        var email = (EmailBox.Text ?? "").Trim();
        var password = PasswordBox.Text ?? "";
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
                var username = UsernameBox.Text ?? "";
                bool signedIn = await AppServices.Cloud.SignUpAsync(email, password, username, (DisplayNameBox.Text ?? "").Trim());
                if (!signedIn)
                {
                    ModeSeg.SelectedIndex = 0;
                    ShowError($"Check your inbox to confirm {email}, then log in here. @{username} is reserved for you.");
                    return;
                }
            }
            else
            {
                await AppServices.Cloud.SignInAsync(email, password);
            }
            PasswordBox.Text = "";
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
        var email = (EmailBox.Text ?? "").Trim();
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
        ErrorText.SetTone(isError ? "ErrorBrush" : "TextSecondaryBrush");
        ErrorText.IsVisible = true;
    }
}
