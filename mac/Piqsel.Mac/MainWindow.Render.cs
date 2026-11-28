using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Piqsel.Core;
using SkiaSharp;

namespace Piqsel;

/// <summary>
/// The render screen: a panel floating over a blurred snapshot of the app. The picture resolves
/// in passes, from chunky blocks to the real upscaled result, each pass swept in by a scan beam.
/// Port of the Windows MainWindow.Render.cs.
/// </summary>
public partial class MainWindow
{
    static readonly int[] PassBlocks = { 6, 12, 24, 48, 96 };

    static readonly Color[] ParticleColors =
    {
        Color.FromRgb(0xB8, 0xAE, 0xFF), Color.FromRgb(0xFF, 0xC2, 0xB0), Color.FromRgb(0xA9, 0xE8, 0xD6), Colors.White,
    };

    sealed record Particle(Rectangle Shape, TranslateTransform Move, double Rise, double Seconds, double Phase);

    readonly List<Bitmap> _passes = new();
    readonly List<Particle> _particles = new();
    readonly RotateTransform _irisSpin = new();
    readonly ScaleTransform _renderWindowScale = new(1, 1);
    readonly TranslateTransform _renderWindowMove = new();
    readonly TranslateTransform _beamMove = new();
    readonly RectangleGeometry _wipe = new(new Rect());
    readonly Stopwatch _renderClock = new();
    readonly Random _random = new();
    DispatcherTimer? _renderLoop;
    TaskCompletionSource? _revealDone;
    int _shownPass, _targetPass;
    bool _wiping;
    double _realProgress, _creep, _display, _lastTimeUpdate;

    void ShowRenderScreen(UpscaleRequest request)
    {
        var source = _source!;

        // Freeze the app behind frosted glass.
        double scale = RenderScaling;
        int w = (int)(Shell.Bounds.Width * scale), h = (int)(Shell.Bounds.Height * scale);
        if (w > 0 && h > 0)
        {
            var snapshot = new RenderTargetBitmap(new PixelSize(w, h), new Vector(96 * scale, 96 * scale));
            snapshot.Render(Shell);
            RenderBackdrop.Source = snapshot;
        }

        _passes.Clear();
        using (var preview = Resizer.Fit(source, 900))
        {
            foreach (var blocks in PassBlocks)
            {
                using var mosaic = Resizer.Fit(preview, blocks);
                _passes.Add(SkiaBridge.ToAvalonia(mosaic));
            }
        }

        const double stageW = 580 - 44 - 3, stageH = 330;
        double aspect = (double)source.Width / source.Height;
        double pw = Math.Min(stageW, stageH * aspect);
        RenderPicture.Width = pw;
        RenderPicture.Height = pw / aspect;

        _shownPass = _targetPass = 0;
        _wiping = false;
        _revealDone = null;
        RenderBase.Source = _passes[0];
        RenderOptions.SetBitmapInterpolationMode(RenderBase, BitmapInterpolationMode.None);
        RenderNext.Source = null;
        _wipe.Rect = new Rect();
        RenderNext.Clip = _wipe;
        RenderBeam.RenderTransform = _beamMove;
        RenderBeam.Opacity = 0;
        UpdatePassUi(0);

        RenderEngine.Text = request.UseAi ? $"AI ENHANCE  ·  {(request.Model == AiModel.Art ? "ART" : "PHOTO")}" : "FAST RESAMPLE";
        RenderDims.Text = $"{source.Width} × {source.Height}   →   {request.Width} × {request.Height}";
        RenderStageText.Text = "Preparing…";
        RenderTime.Text = "0.0s";
        CancelButton.IsEnabled = true;
        _realProgress = _creep = 0;
        Anim.Stop(this, "progress");
        SetDisplay(0);

        if (this.TryFindResource("IrisBrush", out var iris) && iris is LinearGradientBrush irisBrush)
        {
            var ring = new LinearGradientBrush
            {
                StartPoint = irisBrush.StartPoint,
                EndPoint = irisBrush.EndPoint,
                GradientStops = new GradientStops(),
                Transform = _irisSpin,
                TransformOrigin = RelativePoint.Center,
            };
            foreach (var stop in irisBrush.GradientStops) ring.GradientStops.Add(new GradientStop(stop.Color, stop.Offset));
            RenderFrame.BorderBrush = ring;
            RenderGlow.BorderBrush = ring;
        }

        SpawnParticles();

        RenderOverlay.IsVisible = true;
        RenderOverlay.Opacity = 0;
        Anim.Fade(RenderOverlay, 1, 260);
        RenderWindow.RenderTransform = new TransformGroup { Children = { _renderWindowScale, _renderWindowMove } };
        Anim.To(_renderWindowScale, "s", 0.9, 1, 560, v => { _renderWindowScale.ScaleX = v; _renderWindowScale.ScaleY = v; }, Anim.Back(0.4));
        Anim.To(_renderWindowMove, "y", 34, 0, 560, v => _renderWindowMove.Y = v);

        _renderClock.Restart();
        _lastTimeUpdate = 0;
        _renderLoop?.Stop();
        _renderLoop = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Render, (_, _) => RenderTick());
        _renderLoop.Start();
    }

    void HideRenderScreen()
    {
        Anim.To(_renderWindowScale, "s", _renderWindowScale.ScaleX, 1.04, 320, v => { _renderWindowScale.ScaleX = v; _renderWindowScale.ScaleY = v; });
        Anim.Fade(RenderOverlay, 0, 300, 0, () =>
        {
            RenderOverlay.IsVisible = false;
            _renderLoop?.Stop();
            _renderLoop = null;
            RenderParticles.Children.Clear();
            _particles.Clear();
            RenderBackdrop.Source = null;
            RenderBase.Source = RenderNext.Source = null;
            _passes.Clear();
        });
    }

    /// <summary>One loop for everything continuous: frame spin, glow, particles, clock and progress creep.</summary>
    void RenderTick()
    {
        double t = _renderClock.Elapsed.TotalSeconds;
        _irisSpin.Angle = t * 90 % 360;
        RenderGlow.Opacity = 0.42 + 0.18 * Math.Sin(t * Math.PI / 1.8);
        RenderFrame.InvalidateVisual();
        RenderGlow.InvalidateVisual();

        foreach (var p in _particles)
        {
            double phase = (t / p.Seconds + p.Phase) % 1;
            p.Move.Y = -p.Rise * phase;
            p.Shape.Opacity = phase < 0.3 ? phase / 0.3 * 0.75 : 0.75 * (1 - (phase - 0.3) / 0.7);
        }

        if (t - _lastTimeUpdate < 0.2) return;
        _lastTimeUpdate = t;

        string text = $"{t:0.0}s elapsed";
        if (_realProgress > 0.06 && _realProgress < 0.9)
        {
            double left = t * (1 - _realProgress) / _realProgress;
            text += left < 1.5 ? "  ·  almost done" : $"  ·  ~{Math.Ceiling(left):0}s left";
        }
        RenderTime.Text = text;

        // The AI engine reports per tile, so a small image sits at 0% until it is done. Ease
        // towards 86% meanwhile so the passes keep resolving; real progress overrides it.
        if (_realProgress < 0.88)
        {
            _creep += (0.86 - _creep) * 0.035;
            if (_creep > _display + 0.004) AnimateDisplay(_creep, 200);
        }
    }

    void SetRenderProgress(double fraction, string stage)
    {
        _realProgress = Math.Max(_realProgress, fraction);
        RenderStageText.Text = stage;
        AnimateDisplay(Math.Max(fraction, _display), 400);
    }

    void AnimateDisplay(double to, double ms) => Anim.To(this, "progress", _display, to, ms, SetDisplay);

    void SetDisplay(double value)
    {
        _display = value;
        RenderPercent.Text = ((int)Math.Round(value * 100)).ToString();
        RenderBar.Width = Math.Max(0, RenderStage.Bounds.Width * value);
        RequestPass(Math.Min(PassBlocks.Length - 1, (int)(value / 0.9 * PassBlocks.Length)));
    }

    async Task RevealResultAsync(SKBitmap result)
    {
        CancelButton.IsEnabled = false;
        using (var fit = Resizer.Fit(result, 900))
            _passes.Add(SkiaBridge.ToAvalonia(fit));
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
            Anim.Fade(RenderBeam, 0, 200);
            if (_shownPass == PassBlocks.Length) _revealDone?.TrySetResult();
            return;
        }

        _wiping = true;
        int next = _shownPass + 1;
        bool final = next == PassBlocks.Length;
        var mode = final ? BitmapInterpolationMode.HighQuality : BitmapInterpolationMode.None;
        RenderNext.Source = _passes[next];
        RenderOptions.SetBitmapInterpolationMode(RenderNext, mode);

        double ms = final ? 950 : _targetPass - _shownPass > 1 ? 300 : 650;
        double w = RenderPicture.Width, h = RenderPicture.Height;
        Anim.Stop(RenderBeam, "opacity");
        RenderBeam.Opacity = 1;
        Anim.To(_wipe, "wipe", 0, h, ms, y =>
        {
            _wipe.Rect = new Rect(0, 0, w, y);
            _beamMove.Y = Math.Min(y, h - 1);
            RenderNext.InvalidateVisual();
        }, Anim.EaseInOut, 0, () =>
        {
            RenderBase.Source = _passes[next];
            RenderOptions.SetBitmapInterpolationMode(RenderBase, mode);
            _wipe.Rect = new Rect();
            _shownPass = next;
            UpdatePassUi(next);
            WipeToNext();
        });
    }

    void UpdatePassUi(int pass)
    {
        int total = PassBlocks.Length + 1;
        RenderPass.Text = pass >= PassBlocks.Length ? "FINAL" : $"PASS {pass + 1} / {total}  ·  {_passes[pass].PixelSize.Width}×{_passes[pass].PixelSize.Height}";

        double cell = pass < PassBlocks.Length ? RenderPicture.Width / _passes[pass].PixelSize.Width : 0;
        if (cell < 5)
        {
            Anim.Fade(RenderGrid, 0, 300);
            return;
        }
        var line = new Pen(new SolidColorBrush(Color.FromArgb(0x90, 0xFF, 0xFF, 0xFF)), 1);
        RenderGrid.Fill = new DrawingBrush(new GeometryDrawing { Pen = line, Geometry = Geometry.Parse(FormattableString.Invariant($"M0,0 H{cell:0.###} M0,0 V{cell:0.###}")) })
        {
            TileMode = TileMode.Tile,
            DestinationRect = new RelativeRect(0, 0, cell, cell, RelativeUnit.Absolute),
            SourceRect = new RelativeRect(0, 0, cell, cell, RelativeUnit.Absolute),
        };
        Anim.Fade(RenderGrid, Math.Clamp(cell / 220, 0.06, 0.3), 300);
    }

    void SpawnParticles()
    {
        RenderParticles.Children.Clear();
        _particles.Clear();
        double width = Root.Bounds.Width, height = Root.Bounds.Height;
        for (int i = 0; i < 22; i++)
        {
            double size = 3 + _random.NextDouble() * 6;
            var move = new TranslateTransform();
            var shape = new Rectangle
            {
                Width = size,
                Height = size,
                RadiusX = size / 4,
                RadiusY = size / 4,
                Fill = new SolidColorBrush(ParticleColors[_random.Next(ParticleColors.Length)]),
                Opacity = 0,
                RenderTransform = move,
            };
            Canvas.SetLeft(shape, _random.NextDouble() * width);
            Canvas.SetTop(shape, height * (0.35 + _random.NextDouble() * 0.65));
            RenderParticles.Children.Add(shape);
            _particles.Add(new Particle(shape, move, 90 + _random.NextDouble() * 160, 3.5 + _random.NextDouble() * 3.5, _random.NextDouble()));
        }
    }
}
