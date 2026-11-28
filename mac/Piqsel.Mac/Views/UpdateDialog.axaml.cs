using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls.Shapes;
using Piqsel.Core;

namespace Piqsel.Views;

/// <summary>Shows what's new in an update, downloads it and installs it.</summary>
public partial class UpdateDialog : UserControl
{
    UpdateInfo? _update;
    CancellationTokenSource? _cts;
    string? _kept;

    /// <summary>Asked before installing; returns why Piqsel can't close right now, or null.</summary>
    public Func<string?>? BlockedReason { get; set; }

    public UpdateDialog()
    {
        InitializeComponent();
        LaterButton.Click += (_, _) =>
        {
            if (_cts != null) _cts.Cancel();
            else Ui.FadeOut(this);
        };
        UpdateButton.Click += async (_, _) =>
        {
            if (_kept != null) Ui.Reveal(_kept);
            else await InstallAsync();
        };
        NotesLink.Click += (_, _) =>
        {
            if (_update != null) Ui.OpenUrl(_update.PageUrl);
        };
    }

    public void Open(UpdateInfo update)
    {
        if (_cts != null) return;
        _update = update;
        _kept = null;
        TitleText.Text = "Update available";
        VersionText.Text = $"Piqsel {update.Version.ToString(3)}  ·  you have {Updates.Current.ToString(3)}";
        NotesList.Children.Clear();
        foreach (var line in update.Highlights)
        {
            var dot = new Rectangle { Width = 5, Height = 5, RadiusX = 1.5, RadiusY = 1.5, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 7, 0, 0) }
                .Themed(Shape.FillProperty, "TextFaintBrush");
            var text = new TextBlock { Text = line, FontSize = 13, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(text, 1);
            NotesList.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("16,*"), Margin = new Thickness(0, 0, 0, 7), Children = { dot, text } });
        }
        NotesPanel.IsVisible = update.Highlights.Count > 0;
        ProgressPanel.IsVisible = false;
        SetNote($"{ImageIO.FormatBytes(update.AssetSize)} download. Piqsel closes while it updates and reopens by itself.", "TextFaintBrush");
        LaterButton.Content = "Later";
        LaterButton.IsEnabled = true;
        UpdateButton.Content = "Update now";
        UpdateButton.IsEnabled = true;
        Ui.PopIn(this, Card);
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
        ProgressPanel.IsVisible = true;
        ProgressText.Text = "Downloading…";
        PercentText.Text = "0%";
        Bar.Width = 0;
        SetNote("", "TextFaintBrush");

        var progress = new Progress<(long Done, long Total)>(p =>
        {
            double fraction = p.Total > 0 ? (double)p.Done / p.Total : 0;
            Bar.Width = Math.Max(0, ((Control)Bar.Parent!).Bounds.Width * fraction);
            PercentText.Text = $"{fraction * 100:0}%";
            ProgressText.Text = $"Downloading…  {ImageIO.FormatBytes(p.Done)} of {ImageIO.FormatBytes(p.Total)}";
        });
        string? download = null;
        try
        {
            download = await Updates.DownloadAsync(_update, progress, _cts.Token);
            ProgressText.Text = "Verified. Installing…";
            PercentText.Text = "100%";
            TitleText.Text = "Installing update";
            SetNote("Piqsel will reopen in a moment.", "TextFaintBrush");
            LaterButton.IsEnabled = false;
            if (OperatingSystem.IsMacOS()) await MacUpdater.InstallAsync(download);
            else
            {
                // Testing the Mac app on Windows: hand over to the Windows installer like the Windows app does.
                await Task.Delay(600);
                Process.Start(new ProcessStartInfo(download, "/SILENT /SUPPRESSMSGBOXES /NORESTART /update=1") { UseShellExecute = true });
            }
            (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
        }
        catch (OperationCanceledException)
        {
            ProgressPanel.IsVisible = false;
            SetNote("Update cancelled.", "TextFaintBrush");
            Reset();
        }
        catch (MacUpdater.CantReplaceException e)
        {
            // Piqsel isn't somewhere it can update itself (e.g. still running from Downloads).
            _kept = MacUpdater.KeepInDownloads(download!);
            SetNote(e.Message + " The new version is in your Downloads folder: unzip it and drag Piqsel into Applications.", "TextSecondaryBrush");
            Reset();
            UpdateButton.Content = Ui.RevealLabel;
        }
        catch (Win32Exception)
        {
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

    void SetNote(string text, string tone)
    {
        NoteText.Text = text;
        NoteText.SetTone(tone);
        NoteText.IsVisible = text.Length > 0;
    }
}
