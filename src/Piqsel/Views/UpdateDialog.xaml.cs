using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Piqsel.Core;

namespace Piqsel.Views;

/// <summary>Shows what's new in an update, downloads its installer and hands over to it.</summary>
public partial class UpdateDialog : UserControl
{
    UpdateInfo? _update;
    CancellationTokenSource? _cts;

    /// <summary>Asked before installing; returns why Piqsel can't close right now, or null.</summary>
    public Func<string?>? BlockedReason { get; set; }

    public UpdateDialog()
    {
        InitializeComponent();
        LaterButton.Click += (_, _) =>
        {
            if (_cts != null) _cts.Cancel();
            else Close();
        };
        UpdateButton.Click += async (_, _) => await InstallAsync();
        NotesLink.Click += (_, _) =>
        {
            if (_update != null) Process.Start(new ProcessStartInfo(_update.PageUrl) { UseShellExecute = true });
        };
    }

    public void Open(UpdateInfo update)
    {
        if (_cts != null) return;
        _update = update;
        TitleText.Text = "Update available";
        VersionText.Text = $"Piqsel {update.Version.ToString(3)}  ·  you have {Updates.Current.ToString(3)}";
        NotesList.ItemsSource = update.Highlights;
        NotesPanel.Visibility = update.Highlights.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ProgressPanel.Visibility = Visibility.Collapsed;
        SetNote($"{ImageIO.FormatBytes(update.AssetSize)} download. Piqsel closes while it updates and reopens by itself.", "TextFaintBrush");
        LaterButton.Content = "Later";
        UpdateButton.Content = "Update now";
        UpdateButton.IsEnabled = true;

        Visibility = Visibility.Visible;
        var spring = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut };
        CardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(420)) { EasingFunction = spring });
        CardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(420)) { EasingFunction = spring });
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
    }

    async Task InstallAsync()
    {
        if (_update == null || _cts != null) return;
        if (BlockedReason?.Invoke() is string reason)
        {
            SetNote(reason, "ErrorBrush");
            return;
        }

        _cts = new CancellationTokenSource();
        UpdateButton.IsEnabled = false;
        UpdateButton.Content = "Downloading…";
        LaterButton.Content = "Cancel";
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressText.Text = "Downloading…";
        PercentText.Text = "0%";
        BarScale.ScaleX = 0;
        SetNote("", "TextFaintBrush");

        var progress = new Progress<(long Done, long Total)>(p =>
        {
            double fraction = p.Total > 0 ? (double)p.Done / p.Total : 0;
            BarScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(fraction, TimeSpan.FromMilliseconds(160)));
            PercentText.Text = $"{fraction * 100:0}%";
            ProgressText.Text = $"Downloading…  {ImageIO.FormatBytes(p.Done)} of {ImageIO.FormatBytes(p.Total)}";
        });
        try
        {
            var installer = await Updates.DownloadAsync(_update, progress, _cts.Token);
            ProgressText.Text = "Verified. Installing…";
            PercentText.Text = "100%";
            TitleText.Text = "Installing update";
            SetNote("Piqsel will reopen in a moment.", "TextFaintBrush");
            LaterButton.IsEnabled = false;
            await Task.Delay(600);
            Process.Start(new ProcessStartInfo(installer, "/SILENT /SUPPRESSMSGBOXES /NORESTART /update=1") { UseShellExecute = true });
            Application.Current.Shutdown();
        }
        catch (OperationCanceledException)
        {
            ProgressPanel.Visibility = Visibility.Collapsed;
            SetNote("Update cancelled.", "TextFaintBrush");
            Reset();
        }
        catch (Win32Exception)
        {
            // The installer was refused (for example the admin prompt was declined).
            SetNote("The installer didn't start. Try again, or download it from the release page.", "ErrorBrush");
            Reset();
        }
        catch (Exception e)
        {
            SetNote(e is InvalidDataException ? e.Message : "Couldn't download the update. Check your internet connection.", "ErrorBrush");
            Reset();
        }
    }

    void Reset()
    {
        _cts?.Dispose();
        _cts = null;
        TitleText.Text = "Update available";
        LaterButton.IsEnabled = true;
        LaterButton.Content = "Later";
        UpdateButton.IsEnabled = true;
        UpdateButton.Content = "Try again";
    }

    void SetNote(string text, string brush)
    {
        NoteText.Text = text;
        NoteText.Foreground = (Brush)FindResource(brush);
        NoteText.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    void Close()
    {
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180));
        fade.Completed += (_, _) => Visibility = Visibility.Collapsed;
        BeginAnimation(OpacityProperty, fade);
    }
}
