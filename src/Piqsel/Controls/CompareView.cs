using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Piqsel.Core;
using SkiaSharp;

namespace Piqsel.Controls;

/// <summary>
/// Before/after slider. "Fit" shows the whole picture; "100%" shows real output pixels next to
/// the original stretched to the same size, which is where the difference actually shows.
/// Drag to pan, drag the handle to compare, double-click or scroll to switch zoom.
/// </summary>
public sealed class CompareView : Grid
{
    readonly Grid _stage = new() { ClipToBounds = true, Background = Brushes.Transparent };
    readonly Image _beforeView = new();
    readonly Image _afterView = new();
    readonly Grid _afterLayer = new();
    readonly RectangleGeometry _afterClip = new();
    readonly Canvas _overlay = new() { IsHitTestVisible = false };
    readonly Grid _handle;
    readonly TranslateTransform _handleOffset = new();
    readonly Button _zoomButton;
    readonly TextBlock _zoomLabel = new() { FontSize = 12.5, FontWeight = FontWeights.SemiBold };
    readonly TextBlock _hint;

    SKBitmap? _before, _after;
    SKImage? _beforeImage, _afterImage;
    System.Windows.Media.Imaging.BitmapSource? _beforeFit, _afterFit;
    bool _detail = true, _detailShown, _renderQueued;
    double _cx, _cy;
    enum Drag { None, Split, Pan }
    Drag _drag;
    Point _last;

    public CompareView()
    {
        SetResourceReference(BackgroundProperty, "Checker");

        _afterLayer.Clip = _afterClip;
        _afterLayer.Children.Add(_afterView);
        _stage.Children.Add(_beforeView);
        _stage.Children.Add(_afterLayer);
        Children.Add(_stage);

        // Divider + knob
        var line = new Border
        {
            Width = 2,
            Background = Brushes.White,
            Effect = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 0, Opacity = 0.35, Color = Color.FromRgb(0x2A, 0x2E, 0x45), RenderingBias = RenderingBias.Performance },
        };
        var knob = new Grid { Width = 36, Height = 36, VerticalAlignment = VerticalAlignment.Center };
        knob.Children.Add(new Ellipse
        {
            Fill = Brushes.White,
            Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Direction = 270, Opacity = 0.35, Color = Colors.Black, RenderingBias = RenderingBias.Performance },
        });
        knob.Children.Add(new TextBlock
        {
            Text = $"{(char)0xE76B}  {(char)0xE76C}", // chevron left / right
            FontFamily = (FontFamily)Application.Current.Resources["Icons"],
            FontSize = 9,
            Foreground = new SolidColorBrush(Color.FromRgb(0x11, 0x12, 0x16)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        });
        _handle = new Grid { Width = 38, RenderTransform = _handleOffset };
        _handle.Children.Add(line);
        _handle.Children.Add(knob);
        _overlay.Children.Add(_handle);
        Children.Add(_overlay);

        Children.Add(Badge("Before", HorizontalAlignment.Left));
        Children.Add(Badge("After", HorizontalAlignment.Right));

        _zoomButton = new Button
        {
            Style = (Style)Application.Current.Resources["SecondaryButton"],
            Height = 32,
            Padding = new Thickness(12, 0, 12, 0),
            Content = _zoomLabel,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(12),
        };
        _zoomButton.Click += (_, _) => SetDetail(!_detail, null);
        Children.Add(_zoomButton);

        _hint = new TextBlock
        {
            FontSize = 12,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(14, 0, 0, 18),
            Effect = new DropShadowEffect { BlurRadius = 6, ShadowDepth = 0, Opacity = 0.6, Color = Colors.Black, RenderingBias = RenderingBias.Performance },
            IsHitTestVisible = false,
        };
        Children.Add(_hint);

        _stage.MouseLeftButtonDown += OnDown;
        _stage.MouseMove += OnMove;
        _stage.MouseLeftButtonUp += OnUp;
        _stage.MouseWheel += (_, e) => SetDetail(e.Delta > 0, e.Delta > 0 ? e.GetPosition(_stage) : null);
        SizeChanged += (_, _) => { QueueRender(); UpdateSplit(); };
    }

    static Border Badge(string text, HorizontalAlignment side) => new()
    {
        // Neutral dark pill: readable on any photo, in either theme.
        Background = new SolidColorBrush(Color.FromArgb(0x99, 0x0C, 0x0D, 0x10)),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(9, 3, 9, 4),
        Margin = new Thickness(12),
        HorizontalAlignment = side,
        VerticalAlignment = VerticalAlignment.Top,
        IsHitTestVisible = false,
        Child = new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeights.Medium, Foreground = Brushes.White },
    };

    public static readonly DependencyProperty SplitProperty = DependencyProperty.Register(
        nameof(Split), typeof(double), typeof(CompareView), new PropertyMetadata(0.5, (d, _) => ((CompareView)d).UpdateSplit()));

    public double Split
    {
        get => (double)GetValue(SplitProperty);
        set => SetValue(SplitProperty, value);
    }

    /// <summary>Shows a new pair. The view keeps references but does not own the bitmaps.</summary>
    public void Show(SKBitmap before, SKBitmap after)
    {
        Clear();
        _before = before;
        _after = after;
        _beforeImage = SKImage.FromBitmap(before);
        _afterImage = SKImage.FromBitmap(after);
        _cx = after.Width / 2.0;
        _cy = after.Height / 2.0;

        using var afterFit = Resizer.Fit(after, 1800);
        using var beforeFit = Resizer.Resize(before, afterFit.Width, afterFit.Height);
        _afterFit = WpfImaging.ToBitmapSource(afterFit);
        _beforeFit = WpfImaging.ToBitmapSource(beforeFit);

        // Open at 100% so the new detail is visible right away (falls back to Fit when the output is small).
        _detail = true;
        QueueRender();

        // Reveal: sweep the divider in from the right.
        BeginAnimation(SplitProperty, new DoubleAnimation(1, 0.5, TimeSpan.FromMilliseconds(900))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
            BeginTime = TimeSpan.FromMilliseconds(150),
        });
    }

    public void Clear()
    {
        _beforeImage?.Dispose();
        _afterImage?.Dispose();
        _beforeImage = _afterImage = null;
        _before = _after = null;
        _beforeView.Source = _afterView.Source = null;
        _beforeFit = _afterFit = null;
    }

    void SetDetail(bool detail, Point? focus)
    {
        if (_after == null || detail == _detail) return;
        if (detail && focus is Point p && _afterView.ActualWidth > 0)
        {
            // Zoom into the point under the cursor.
            var local = _stage.TranslatePoint(p, _afterView);
            _cx = local.X / _afterView.ActualWidth * _after.Width;
            _cy = local.Y / _afterView.ActualHeight * _after.Height;
        }
        _detail = detail;
        QueueRender();
    }

    void QueueRender()
    {
        if (_renderQueued) return;
        _renderQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Render, Render);
    }

    void Render()
    {
        _renderQueued = false;
        if (_after == null || _before == null || _afterImage == null || _beforeImage == null || ActualWidth < 4 || ActualHeight < 4) return;

        var dpi = VisualTreeHelper.GetDpi(this);
        int vw = (int)(ActualWidth * dpi.DpiScaleX), vh = (int)(ActualHeight * dpi.DpiScaleY);
        bool canDetail = _after.Width > vw || _after.Height > vh;
        bool detail = _detail && canDetail;
        _detailShown = detail;

        _zoomButton.Visibility = canDetail ? Visibility.Visible : Visibility.Collapsed;
        _zoomLabel.Text = detail ? "Fit to view" : "Zoom to 100%";
        _hint.Text = detail ? "Drag to look around  ·  scroll to zoom out" : canDetail ? "Scroll or double-click to see real pixels" : "";

        if (!detail)
        {
            Show(_beforeView, _beforeFit, Stretch.Uniform, double.NaN, double.NaN, BitmapScalingMode.HighQuality);
            Show(_afterView, _afterFit, Stretch.Uniform, double.NaN, double.NaN, BitmapScalingMode.HighQuality);
            _stage.Cursor = Cursors.SizeWE;
            return;
        }

        int cw = Math.Min(vw, _after.Width), ch = Math.Min(vh, _after.Height);
        _cx = Math.Clamp(_cx, cw / 2.0, _after.Width - cw / 2.0);
        _cy = Math.Clamp(_cy, ch / 2.0, _after.Height - ch / 2.0);
        var rect = new SKRect((float)(_cx - cw / 2.0), (float)(_cy - ch / 2.0), (float)(_cx + cw / 2.0), (float)(_cy + ch / 2.0));
        float kx = (float)_before.Width / _after.Width, ky = (float)_before.Height / _after.Height;
        var beforeRect = new SKRect(rect.Left * kx, rect.Top * ky, rect.Right * kx, rect.Bottom * ky);

        using var afterCrop = Resizer.Crop(_afterImage, rect, cw, ch, new SKSamplingOptions(SKFilterMode.Nearest));
        using var beforeCrop = Resizer.Crop(_beforeImage, beforeRect, cw, ch, new SKSamplingOptions(SKFilterMode.Linear));
        Show(_beforeView, WpfImaging.ToBitmapSource(beforeCrop), Stretch.Fill, cw / dpi.DpiScaleX, ch / dpi.DpiScaleY, BitmapScalingMode.NearestNeighbor);
        Show(_afterView, WpfImaging.ToBitmapSource(afterCrop), Stretch.Fill, cw / dpi.DpiScaleX, ch / dpi.DpiScaleY, BitmapScalingMode.NearestNeighbor);
        _stage.Cursor = Cursors.SizeAll;
    }

    static void Show(Image view, ImageSource? source, Stretch stretch, double w, double h, BitmapScalingMode mode)
    {
        view.Source = source;
        view.Stretch = stretch;
        view.Width = w;
        view.Height = h;
        RenderOptions.SetBitmapScalingMode(view, mode);
    }

    void UpdateSplit()
    {
        double x = Math.Clamp(Split, 0, 1) * ActualWidth;
        _afterClip.Rect = new Rect(x, 0, Math.Max(0, ActualWidth - x), Math.Max(0, ActualHeight));
        _handle.Height = ActualHeight;
        _handleOffset.X = x - _handle.Width / 2;
    }

    void OnDown(object sender, MouseButtonEventArgs e)
    {
        var p = e.GetPosition(_stage);
        if (e.ClickCount == 2)
        {
            SetDetail(!_detail, p);
            return;
        }
        _drag = NearHandle(p) || !_detailShown ? Drag.Split : Drag.Pan;
        BeginAnimation(SplitProperty, null);
        if (_drag == Drag.Split) Split = Math.Clamp(p.X / ActualWidth, 0, 1);
        _last = p;
        _stage.CaptureMouse();
    }

    void OnMove(object sender, MouseEventArgs e)
    {
        var p = e.GetPosition(_stage);
        if (_drag == Drag.None)
        {
            _stage.Cursor = NearHandle(p) || !_detailShown ? Cursors.SizeWE : Cursors.SizeAll;
            return;
        }
        if (_drag == Drag.Split)
        {
            Split = Math.Clamp(p.X / ActualWidth, 0, 1);
        }
        else
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            _cx -= (p.X - _last.X) * dpi.DpiScaleX;
            _cy -= (p.Y - _last.Y) * dpi.DpiScaleY;
            QueueRender();
        }
        _last = p;
    }

    bool NearHandle(Point p) => Math.Abs(p.X - Split * ActualWidth) < 24;

    void OnUp(object sender, MouseButtonEventArgs e)
    {
        _drag = Drag.None;
        _stage.ReleaseMouseCapture();
    }
}
