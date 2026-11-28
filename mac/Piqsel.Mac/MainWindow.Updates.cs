using Avalonia.Controls;
using Avalonia.Threading;
using Piqsel.Controls;
using Piqsel.Core;

namespace Piqsel;

/// <summary>Checks GitHub for new versions after launch and every few hours, and offers to install them.</summary>
public partial class MainWindow
{
    static readonly TimeSpan UpdateInterval = TimeSpan.FromHours(6);

    UpdateInfo? _update;
    Version? _announced;
    DispatcherTimer? _updateTimer;

    public UpdateInfo? AvailableUpdate => _update;

    void InitUpdates()
    {
        UpdatePill.Click += (_, _) => OpenUpdate();
        UpdateOverlay.BlockedReason = () => _busy ? "Wait for the upscale to finish, then update." : null;
    }

    async Task StartUpdateChecksAsync()
    {
        // Let the app settle (and the saved login restore) before going online for this.
        await Task.Delay(TimeSpan.FromSeconds(4));
        await CheckQuietlyAsync();
        _updateTimer = new DispatcherTimer { Interval = UpdateInterval };
        _updateTimer.Tick += async (_, _) => await CheckQuietlyAsync();
        _updateTimer.Start();
    }

    async Task CheckQuietlyAsync()
    {
        try
        {
            await CheckForUpdatesAsync();
        }
        catch
        {
            // Offline or GitHub unavailable: try again on the next round.
        }
    }

    /// <summary>Checks now (also used by Settings). Throws when GitHub can't be reached.</summary>
    public async Task<UpdateInfo?> CheckForUpdatesAsync()
    {
        var update = await Updates.CheckAsync();
        _update = update;
        if (update == null)
        {
            UpdatePill.IsVisible = false;
            return null;
        }
        if (!UpdatePill.IsVisible)
        {
            UpdatePill.IsVisible = true;
            UpdatePill.Opacity = 0;
            Anim.Fade(UpdatePill, 1, 320);
        }
        ToolTip.SetTip(UpdatePill, $"Piqsel {update.Version.ToString(3)} is available");
        if (_announced != update.Version)
        {
            _announced = update.Version;
            ShowToast(GlyphKind.Download, $"Piqsel {update.Version.ToString(3)} is available.", "Update", OpenUpdate);
        }
        return update;
    }

    public void OpenUpdate()
    {
        if (_update != null) UpdateOverlay.Open(_update);
    }
}
