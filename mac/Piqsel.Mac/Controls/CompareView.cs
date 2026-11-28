using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Piqsel.Core;
using SkiaSharp;

namespace Piqsel.Controls;

/// <summary>
/// Before/after slider. "Fit" shows the whole picture; "100%" shows real output pixels next to
/// the original stretched to the same size. Drag to pan, drag the handle to compare,
/// double-click or scroll to switch zoom. Port of the Windows CompareView.
/// </summary>
public sealed class CompareView : Panel
{
    readonly Panel _stage = new() { ClipToBounds = true, Background = Brushes.Transparent };
    readonly Image _beforeView = new();
    readonly Image _afterView = new();
    readonly Panel _afterLayer = new();
    readonly RectangleGeometry _afterClip = new();
    readonly Panel _handle;
    readonly TranslateTransform _handleOffset = new();
    readonly Button _zoomButton;
    readonly TextBlock _hint;

    SKBitmap? _before, _after;
    SKImage? _beforeImage, _afterImage;
    Bitmap? _beforeFit, _afterFit;
    bool _detail = true, _detailShown, _renderQueued;
    double _cx, _cy, _split = 0.5;
    enum Drag { None, Split, Pan }
    Drag _drag;
    Point _last;

    public CompareView()
    {
        ClipToBounds = true;
        _afterLayer.Clip = _afterClip;
        _afterLayer.Children.Add(_afterView);
        _stage.Children.Add(_beforeView);
        _stage.Children.Add(_afterLayer);
        Children.Add(_stage);

        var line = new Border { Width = 2, Background = Brushes.White, BoxShadow = BoxShadows.Parse("0 0 8 0 #59000000") };
        var knob = new Panel { Width = 36, Height = 36, VerticalAlignment = VerticalAlignment.Center };
        knob.Children.Add(new Border { CornerRadius = new CornerRadius(18), Background = Brushes.White, BoxShadow = BoxShadows.Parse("0 3 14 0 #59000000") });
        knob.Children.Add(new Glyph { Kind = GlyphKind.Chevrons, Width = 16, Height = 16, Foreground = new SolidColorBrush(Color.Parse("#111216")) });
        _handle = new Panel { Width = 36, RenderTransform = _handleOffset, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false };
        _handle.Children.Add(line);
        _handle.Children.Add(knob);
        Children.Add(_handle);

        Children.Add(Badge("Before", HorizontalAlignment.Left));
        Children.Add(Badge("After", HorizontalAlignment.Right));

        _zoomButton = new Button
        {
            Classes = { "secondary" },
            Height = 32,
            Padding = new Thickness(12, 0),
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
            IsHitTestVisible = false,
        };
        Children.Add(_hint);

        _stage.PointerPressed += OnDown;
        _stage.PointerMoved += OnMove;
        _stage.PointerReleased += (_, _) => _drag = Drag.None;
        _stage.PointerWheelChanged += (_, e) => SetDetail(e.Delta.Y > 0, e.Delta.Y > 0 ? e.GetPosition(_stage) : null);
        _stage.DoubleTapped += (_, e) => SetDetail(!_detail, e.GetPosition(_stage));
        SizeChanged += (_, _) => { QueueRender(); UpdateSplit(); };
    }

    static Border Badge(string text, HorizontalAlignment side) => new()
    {
        Background = new SolidColorBrush(Color.Parse("#990C0D10")),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(9, 3, 9, 4),
        Margin = new Thickness(12),
        HorizontalAlignment = side,
        VerticalAlignment = VerticalAlignment.Top,
        IsHitTestVisible = false,
        Child = new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeight.Medium, Foreground = Brushes.White },
    };

    public double Split
    {
        get => _split;
        set { _split = Math.Clamp(value, 0, 1); UpdateSplit(); }
    }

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
        _afterFit = SkiaBridge.ToAvalonia(afterFit);
        _beforeFit = SkiaBridge.ToAvalonia(beforeFit);

        // Open at 100% so the new detail is visible right away (falls back to Fit when the output is small).
        _detail = true;
        QueueRender();
        Anim.To(this, "split", 1, 0.5, 900, v => Split = v, Anim.EaseInOut, 150);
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
        if (detail && focus is Point p && _afterView.Bounds.Width > 0)
        {
            var local = _stage.TranslatePoint(p, _afterView) ?? p;
            _cx = local.X / _afterView.Bounds.Width * _after.Width;
            _cy = local.Y / _afterView.Bounds.Height * _after.Height;
        }
        _detail = detail;
        QueueRender();
    }

    void QueueRender()
    {
        if (_renderQueued) return;
        _renderQueued = true;
        Dispatcher.UIThread.Post(Render, DispatcherPriority.Render);
    }

    double Scale => TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;

    void Render()
    {
        _renderQueued = false;
        if (_after == null || _before == null || _afterImage == null || _beforeImage == null || Bounds.Width < 4 || Bounds.Height < 4) return;

        double scale = Scale;
        int vw = (int)(Bounds.Width * scale), vh = (int)(Bounds.Height * scale);
        bool canDetail = _after.Width > vw || _after.Height > vh;
        bool detail = _detail && canDetail;
        _detailShown = detail;

        _zoomButton.IsVisible = canDetail;
        _zoomButton.Content = detail ? "Fit to view" : "Zoom to 100%";
        _hint.Text = detail ? "Drag to look around  ·  scroll to zoom out" : canDetail ? "Scroll or double-click to see real pixels" : "";

        if (!detail)
        {
            Show(_beforeView, _beforeFit, Stretch.Uniform, double.NaN, double.NaN, BitmapInterpolationMode.HighQuality);
            Show(_afterView, _afterFit, Stretch.Uniform, double.NaN, double.NaN, BitmapInterpolationMode.HighQuality);
            _stage.Cursor = new Cursor(StandardCursorType.SizeWestEast);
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
        Show(_beforeView, SkiaBridge.ToAvalonia(beforeCrop), Stretch.Fill, cw / scale, ch / scale, BitmapInterpolationMode.None);
        Show(_afterView, SkiaBridge.ToAvalonia(afterCrop), Stretch.Fill, cw / scale, ch / scale, BitmapInterpolationMode.None);
        _stage.Cursor = new Cursor(StandardCursorType.SizeAll);
    }

    static void Show(Image view, Bitmap? source, Stretch stretch, double w, double h, BitmapInterpolationMode mode)
    {
        view.Source = source;
        view.Stretch = stretch;
        view.Width = w;
        view.Height = h;
        RenderOptions.SetBitmapInterpolationMode(view, mode);
    }

    void UpdateSplit()
    {
        double x = _split * Bounds.Width;
        _afterClip.Rect = new Rect(x, 0, Math.Max(0, Bounds.Width - x), Math.Max(0, Bounds.Height));
        _afterLayer.InvalidateVisual();
        _handle.Height = Bounds.Height;
        _handleOffset.X = x - _handle.Width / 2;
    }

    bool NearHandle(Point p) => Math.Abs(p.X - _split * Bounds.Width) < 24;

    void OnDown(object? sender, PointerPressedEventArgs e)
    {
        var p = e.GetPosition(_stage);
        _drag = NearHandle(p) || !_detailShown ? Drag.Split : Drag.Pan;
        Anim.Stop(this, "split");
        if (_drag == Drag.Split) Split = p.X / Bounds.Width;
        _last = p;
    }

    void OnMove(object? sender, PointerEventArgs e)
    {
        var p = e.GetPosition(_stage);
        if (_drag == Drag.None)
        {
            _stage.Cursor = new Cursor(NearHandle(p) || !_detailShown ? StandardCursorType.SizeWestEast : StandardCursorType.SizeAll);
            return;
        }
        if (_drag == Drag.Split) Split = p.X / Bounds.Width;
        else
        {
            _cx -= (p.X - _last.X) * Scale;
            _cy -= (p.Y - _last.Y) * Scale;
            QueueRender();
        }
        _last = p;
    }
}
