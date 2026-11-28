using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Piqsel.Core;
using SkiaSharp;

namespace Piqsel;

/// <summary>
/// The render screen: a panel floating over a blurred snapshot of the app. The picture resolves
/// in passes, from chunky blocks to the real upscaled result, each pass swept in by a scan beam.
/// Mosaic passes follow the actual progress; the final pass is the finished image.
/// </summary>
public partial class MainWindow
{
    /// <summary>Blocks across the long side for each mosaic pass. The pass after these is the result.</summary>
    static readonly int[] PassBlocks = { 6, 12, 24, 48, 96 };

    static readonly Color[] ParticleColors =
    {
        Color.FromRgb(0xB8, 0xAE, 0xFF), Color.FromRgb(0xFF, 0xC2, 0xB0), Color.FromRgb(0xA9, 0xE8, 0xD6), Colors.White,
    };

    readonly List<BitmapSource> _passes = new();
    readonly RotateTransform _irisSpin = new(0, 0.5, 0.5);
    readonly Stopwatch _renderClock = new();
    readonly Random _random = new();
    DispatcherTimer? _renderTimer;
    TaskCompletionSource? _revealDone;
    int _shownPass, _targetPass;
    bool _wiping;
    double _realProgress, _creep;

    public static readonly DependencyProperty DisplayProgressProperty = DependencyProperty.Register(
        nameof(DisplayProgress), typeof(double), typeof(MainWindow),
        new PropertyMetadata(0.0, (d, e) => ((MainWindow)d).OnDisplayProgress((double)e.NewValue)));

    public double DisplayProgress
    {
        get => (double)GetValue(DisplayProgressProperty);
        set => SetValue(DisplayProgressProperty, value);
    }

    void ShowRenderScreen(UpscaleRequest request)
    {
        var source = _source!;

        // Freeze the app behind frosted glass.
        var dpi = VisualTreeHelper.GetDpi(this);
        int w = (int)(Shell.ActualWidth * dpi.DpiScaleX), h = (int)(Shell.ActualHeight * dpi.DpiScaleY);
        if (w > 0 && h > 0)
        {
            var snapshot = new RenderTargetBitmap(w, h, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
            snapshot.Render(Shell);
            RenderBackdrop.Source = snapshot;
        }

        // Pre-render the mosaic passes from a screen-sized copy.
        _passes.Clear();
        using (var preview = Resizer.Fit(source, 900))
        {
            foreach (var blocks in PassBlocks)
            {
                using var mosaic = Resizer.Fit(preview, blocks);
                _passes.Add(WpfImaging.ToBitmapSource(mosaic));
            }
        }

        // Fit the picture into the stage (panel width minus padding and border).
        const double stageW = 580 - 44 - 3, stageH = 330;
        double aspect = (double)source.Width / source.Height;
        double pw = Math.Min(stageW, stageH * aspect);
        RenderPicture.Width = pw;
        RenderPicture.Height = pw / aspect;

        _shownPass = _targetPass = 0;
        _wiping = false;
        _revealDone = null;
        RenderBase.Source = _passes[0];
        RenderOptions.SetBitmapScalingMode(RenderBase, BitmapScalingMode.NearestNeighbor);
        RenderNext.Source = null;
        RenderWipe.BeginAnimation(RectangleGeometry.RectProperty, null);
        RenderWipe.Rect = Rect.Empty;
        RenderBeam.Opacity = 0;
        UpdatePassUi(0);

        RenderEngine.Text = request.UseAi ? $"AI ENHANCE  ·  {(request.Model == AiModel.Art ? "ART" : "PHOTO")}" : "FAST RESAMPLE";
        RenderDims.Text = $"{source.Width} × {source.Height}   →   {request.Width} × {request.Height}";
        RenderStageText.Text = "Preparing…";
        RenderTime.Text = "0.0s";
        CancelButton.IsEnabled = true;
        _realProgress = _creep = 0;
        BeginAnimation(DisplayProgressProperty, null);
        DisplayProgress = 0;
        OnDisplayProgress(0);

        // Iridescent frame that slowly rotates, with a breathing glow behind it.
        var ring = ((LinearGradientBrush)FindResource("IrisBrush")).CloneCurrentValue();
        ring.RelativeTransform = _irisSpin;
        RenderFrame.BorderBrush = ring;
        RenderGlow.BorderBrush = ring;
        var spin = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(4)) { RepeatBehavior = RepeatBehavior.Forever };
        Timeline.SetDesiredFrameRate(spin, 30);
        _irisSpin.BeginAnimation(RotateTransform.AngleProperty, spin);
        var breathe = new DoubleAnimation(0.25, 0.6, TimeSpan.FromSeconds(1.8)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = EaseInOut };
        Timeline.SetDesiredFrameRate(breathe, 30);
        RenderGlow.BeginAnimation(OpacityProperty, breathe);

        SpawnParticles();

        RenderOverlay.Visibility = Visibility.Visible;
        Animate(RenderOverlay, OpacityProperty, 0, 1, 260);
        var spring = new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseOut };
        Animate(RenderWindowScale, ScaleTransform.ScaleXProperty, 0.9, 1, 560, 0, spring);
        Animate(RenderWindowScale, ScaleTransform.ScaleYProperty, 0.9, 1, 560, 0, spring);
        Animate(RenderWindowMove, TranslateTransform.YProperty, 34, 0, 560, 0, EaseOut);

        _renderClock.Restart();
        _renderTimer?.Stop();
        _renderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _renderTimer.Tick += (_, _) => UpdateRenderTime();
        _renderTimer.Start();
    }

    void HideRenderScreen()
    {
        _renderTimer?.Stop();
        Animate(RenderWindowScale, ScaleTransform.ScaleXProperty, null, 1.04, 320, 0, EaseOut);
        Animate(RenderWindowScale, ScaleTransform.ScaleYProperty, null, 1.04, 320, 0, EaseOut);
        Animate(RenderOverlay, OpacityProperty, null, 0, 300, 0, null, () =>
        {
            RenderOverlay.Visibility = Visibility.Collapsed;
            _irisSpin.BeginAnimation(RotateTransform.AngleProperty, null);
            RenderGlow.BeginAnimation(OpacityProperty, null);
            RenderParticles.Children.Clear();
            RenderBackdrop.Source = null;
            RenderBase.Source = RenderNext.Source = null;
            _passes.Clear();
        });
    }

    void SetRenderProgress(double fraction, string stage)
    {
        _realProgress = Math.Max(_realProgress, fraction);
        RenderStageText.Text = stage;
        BeginAnimation(DisplayProgressProperty, new DoubleAnimation(Math.Max(fraction, DisplayProgress), TimeSpan.FromMilliseconds(400)) { EasingFunction = EaseOut });
    }

    void OnDisplayProgress(double value)
    {
        RenderPercent.Text = ((int)Math.Round(value * 100)).ToString();
        RenderBarScale.ScaleX = value;
        // Mosaic passes are spread over the work; the last one waits for the real result.
        RequestPass(Math.Min(PassBlocks.Length - 1, (int)(value / 0.9 * PassBlocks.Length)));
    }

    void UpdateRenderTime()
    {
        double s = _renderClock.Elapsed.TotalSeconds;
        string text = $"{s:0.0}s elapsed";
        if (_realProgress > 0.06 && _realProgress < 0.9)
        {
            double left = s * (1 - _realProgress) / _realProgress;
            text += left < 1.5 ? "  ·  almost done" : $"  ·  ~{Math.Ceiling(left):0}s left";
        }
        RenderTime.Text = text;

        // The AI engine reports per tile, so a small image sits at 0% until it is done. Ease
        // towards 86% meanwhile so the passes keep resolving; real progress overrides it.
        if (_realProgress < 0.88)
        {
            _creep += (0.86 - _creep) * 0.035;
            if (_creep > DisplayProgress + 0.004)
                BeginAnimation(DisplayProgressProperty, new DoubleAnimation(_creep, TimeSpan.FromMilliseconds(200)));
        }
    }

    /// <summary>Adds the finished image as the final pass and waits until it has swept in.</summary>
    async Task RevealResultAsync(SKBitmap result)
    {
        CancelButton.IsEnabled = false;
        using (var fit = Resizer.Fit(result, 900))
            _passes.Add(WpfImaging.ToBitmapSource(fit));
        _revealDone = new TaskCompletionSource();
        RequestPass(PassBlocks.Length);
        await _revealDone.Task;
        RenderStageText.Text = "Done";
        await Task.Delay(500);
    }

    void RequestPass(int pass)
    {
        if (pass <= _targetPass) return;
        _targetPass = pass;
        if (!_wiping) WipeToNext();
    }

    void WipeToNext()
    {
        if (_shownPass >= _targetPass || _shownPass + 1 >= _passes.Count)
        {
            _wiping = false;
            RenderBeam.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(200)));
            if (_shownPass == PassBlocks.Length) _revealDone?.TrySetResult();
            return;
        }

        _wiping = true;
        int next = _shownPass + 1;
        bool final = next == PassBlocks.Length;
        var scaling = final ? BitmapScalingMode.HighQuality : BitmapScalingMode.NearestNeighbor;
        RenderNext.Source = _passes[next];
        RenderOptions.SetBitmapScalingMode(RenderNext, scaling);

        // Catch up quickly when several passes are queued (Fast mode finishes almost instantly).
        var duration = TimeSpan.FromMilliseconds(final ? 950 : _targetPass - _shownPass > 1 ? 300 : 650);
        double w = RenderPicture.Width, h = RenderPicture.Height;
        var wipe = new RectAnimation(new Rect(0, 0, w, 0), new Rect(0, 0, w, h), duration) { EasingFunction = EaseInOut };
        wipe.Completed += (_, _) =>
        {
            RenderBase.Source = _passes[next];
            RenderOptions.SetBitmapScalingMode(RenderBase, scaling);
            RenderWipe.BeginAnimation(RectangleGeometry.RectProperty, null);
            RenderWipe.Rect = Rect.Empty;
            _shownPass = next;
            UpdatePassUi(next);
            WipeToNext();
        };
        RenderWipe.BeginAnimation(RectangleGeometry.RectProperty, wipe);

        RenderBeam.BeginAnimation(OpacityProperty, null);
        RenderBeam.Opacity = 1;
        RenderBeamMove.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, h - 1, duration) { EasingFunction = EaseInOut });
    }

    void UpdatePassUi(int pass)
    {
        int total = PassBlocks.Length + 1;
        RenderPass.Text = pass >= PassBlocks.Length ? "FINAL" : $"PASS {pass + 1} / {total}  ·  {_passes[pass].PixelWidth}×{_passes[pass].PixelHeight}";

        // A faint pixel grid over the mosaic passes, fading as the blocks get smaller.
        double cell = pass < PassBlocks.Length ? RenderPicture.Width / _passes[pass].PixelWidth : 0;
        if (cell < 5)
        {
            RenderGrid.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(300)));
            return;
        }
        var line = new Pen(new SolidColorBrush(Color.FromArgb(0x90, 0xFF, 0xFF, 0xFF)), 1);
        var brush = new DrawingBrush(new GeometryDrawing(null, line, Geometry.Parse($"M0,0 H{cell:0.###} M0,0 V{cell:0.###}")))
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, cell, cell),
            ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, cell, cell),
            ViewboxUnits = BrushMappingMode.Absolute,
        };
        RenderGrid.Fill = brush;
        RenderGrid.BeginAnimation(OpacityProperty, new DoubleAnimation(Math.Clamp(cell / 220, 0.06, 0.3), TimeSpan.FromMilliseconds(300)));
    }

    /// <summary>Little iridescent pixels drifting up behind the panel.</summary>
    void SpawnParticles()
    {
        RenderParticles.Children.Clear();
        double width = Root.ActualWidth, height = Root.ActualHeight;
        for (int i = 0; i < 22; i++)
        {
            double size = 3 + _random.NextDouble() * 6;
            var color = ParticleColors[_random.Next(ParticleColors.Length)];
            var move = new TranslateTransform();
            var pixel = new Rectangle
            {
                Width = size,
                Height = size,
                RadiusX = size / 4,
                RadiusY = size / 4,
                Fill = new SolidColorBrush(color),
                Opacity = 0,
                RenderTransform = move,
            };
            Canvas.SetLeft(pixel, _random.NextDouble() * width);
            Canvas.SetTop(pixel, height * (0.35 + _random.NextDouble() * 0.65));
            RenderParticles.Children.Add(pixel);

            var seconds = 3.5 + _random.NextDouble() * 3.5;
            var begin = TimeSpan.FromSeconds(_random.NextDouble() * 3);
            var rise = new DoubleAnimation(0, -(90 + _random.NextDouble() * 160), TimeSpan.FromSeconds(seconds))
            {
                BeginTime = begin,
                RepeatBehavior = RepeatBehavior.Forever,
            };
            var fade = new DoubleAnimationUsingKeyFrames { BeginTime = begin, RepeatBehavior = RepeatBehavior.Forever, Duration = TimeSpan.FromSeconds(seconds) };
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.75, KeyTime.FromPercent(0.3)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
            Timeline.SetDesiredFrameRate(rise, 30);
            Timeline.SetDesiredFrameRate(fade, 30);
            move.BeginAnimation(TranslateTransform.YProperty, rise);
            pixel.BeginAnimation(OpacityProperty, fade);
        }
    }
}
