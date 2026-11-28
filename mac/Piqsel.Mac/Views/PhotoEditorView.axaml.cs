using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Piqsel.Core;
using Piqsel.Services;
using SkiaSharp;
using Transform = Piqsel.Core.Transform;

namespace Piqsel.Views;

/// <summary>
/// Gallery photo editor: filters, light/color/effect sliders, crop and rotate. Edits preview live
/// on a screen-sized copy and are applied to the full-resolution image when saving.
/// </summary>
public partial class PhotoEditorView : UserControl
{
    sealed record SliderSpec(string Key, string Label, int Min, int Max, StackPanel Panel);

    static readonly (string Name, double? Aspect)[] Crops =
        { ("Original", null), ("1:1", 1.0), ("4:5", 0.8), ("3:2", 1.5), ("16:9", 16.0 / 9) };

    readonly Dictionary<string, Slider> _sliders = new();
    readonly DispatcherTimer _renderTimer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(30) };
    readonly List<(RadioButton Tile, FilterPreset Preset)> _filters = new();

    SKBitmap? _source, _preview;
    string _path = "";
    Adjustments _values = Adjustments.None;
    Transform _transform = Transform.None;
    int _renderVersion;
    bool _syncing, _showingBefore;

    public event EventHandler? Back;
    public event EventHandler<string>? Saved;
    /// <summary>Asks the window to open the publish dialog with the edited image (the handler takes ownership).</summary>
    public event EventHandler<(SKBitmap Image, int OriginalWidth, int OriginalHeight, string Title)>? PublishRequested;

    public PhotoEditorView()
    {
        InitializeComponent();
        BuildSliders();
        CropSeg.SetItems(Crops.Select(c => c.Name).ToArray());
        CropSeg.SelectionChanged += (_, _) => SetTransform(_transform with { CropAspect = Crops[CropSeg.SelectedIndex].Aspect });
        RotateLeft.Click += (_, _) => SetTransform(_transform with { Rotation = (Rotation)(((int)_transform.Rotation + 270) % 360) });
        RotateRight.Click += (_, _) => SetTransform(_transform with { Rotation = (Rotation)(((int)_transform.Rotation + 90) % 360) });
        FlipH.Click += (_, _) => SetTransform(_transform with { FlipX = !_transform.FlipX });
        FlipV.Click += (_, _) => SetTransform(_transform with { FlipY = !_transform.FlipY });
        ResetButton.Click += (_, _) => { CropSeg.SelectedIndex = 0; _transform = Transform.None; ApplyPreset(Adjustments.None); };
        BackButton.Click += (_, _) => Back?.Invoke(this, EventArgs.Empty);
        SaveButton.Click += async (_, _) => await SaveAsync();
        PublishButton.Click += async (_, _) => await PublishAsync();
        // Buttons swallow pointer presses, so listen on the way down.
        BeforeButton.AddHandler(PointerPressedEvent, (_, _) => ShowBefore(true), RoutingStrategies.Tunnel);
        BeforeButton.AddHandler(PointerReleasedEvent, (_, _) => ShowBefore(false), RoutingStrategies.Tunnel);
        BeforeButton.PointerExited += (_, _) => ShowBefore(false);
        _renderTimer.Tick += async (_, _) => { _renderTimer.Stop(); await RenderAsync(); };
        Stage.Background = Checker.Make(this);
        ActualThemeVariantChanged += (_, _) => Stage.Background = Checker.Make(this);
    }

    void BuildSliders()
    {
        var specs = new[]
        {
            new SliderSpec(nameof(Adjustments.Exposure), "Exposure", -100, 100, LightPanel),
            new SliderSpec(nameof(Adjustments.Brightness), "Brightness", -100, 100, LightPanel),
            new SliderSpec(nameof(Adjustments.Contrast), "Contrast", -100, 100, LightPanel),
            new SliderSpec(nameof(Adjustments.Highlights), "Highlights", -100, 100, LightPanel),
            new SliderSpec(nameof(Adjustments.Shadows), "Shadows", -100, 100, LightPanel),
            new SliderSpec(nameof(Adjustments.Saturation), "Saturation", -100, 100, ColorPanel),
            new SliderSpec(nameof(Adjustments.Vibrance), "Vibrance", -100, 100, ColorPanel),
            new SliderSpec(nameof(Adjustments.Temperature), "Temperature", -100, 100, ColorPanel),
            new SliderSpec(nameof(Adjustments.Tint), "Tint", -100, 100, ColorPanel),
            new SliderSpec(nameof(Adjustments.Fade), "Fade", 0, 100, EffectsPanel),
            new SliderSpec(nameof(Adjustments.Sharpness), "Sharpness", 0, 100, EffectsPanel),
            new SliderSpec(nameof(Adjustments.Vignette), "Vignette", 0, 100, EffectsPanel),
            new SliderSpec(nameof(Adjustments.Grain), "Grain", 0, 100, EffectsPanel),
        };
        foreach (var s in specs)
        {
            var label = new TextBlock { Text = s.Label, FontSize = 13, Cursor = new Cursor(StandardCursorType.Hand) }
                .Themed(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            ToolTip.SetTip(label, "Double-click to reset");
            var value = new TextBlock { Text = "0", FontSize = 13, FontWeight = FontWeight.Medium, HorizontalAlignment = HorizontalAlignment.Right };
            var slider = new Slider
            {
                Classes = { "flat" },
                Minimum = s.Min,
                Maximum = s.Max,
                Value = 0,
                SmallChange = 1,
                LargeChange = 10,
                IsSnapToTickEnabled = true,
                TickFrequency = 1,
                Margin = new Thickness(0, -6, 0, -6),
            };
            AutomationProperties.SetName(slider, s.Label);
            label.DoubleTapped += (_, _) => slider.Value = 0;
            slider.PropertyChanged += (_, e) =>
            {
                if (e.Property != RangeBase.ValueProperty) return;
                value.Text = ((int)slider.Value).ToString("+0;-0;0");
                if (_syncing) return;
                _values = With(_values, s.Key, (float)slider.Value);
                SelectFilter(null);
                QueueRender();
            };
            s.Panel.Children.Add(new Panel { Margin = new Thickness(1, 8, 0, 0), Children = { label, value } });
            s.Panel.Children.Add(slider);
            _sliders[s.Key] = slider;
        }
    }

    static Adjustments With(Adjustments a, string key, float v) => key switch
    {
        nameof(Adjustments.Exposure) => a with { Exposure = v },
        nameof(Adjustments.Brightness) => a with { Brightness = v },
        nameof(Adjustments.Contrast) => a with { Contrast = v },
        nameof(Adjustments.Highlights) => a with { Highlights = v },
        nameof(Adjustments.Shadows) => a with { Shadows = v },
        nameof(Adjustments.Saturation) => a with { Saturation = v },
        nameof(Adjustments.Vibrance) => a with { Vibrance = v },
        nameof(Adjustments.Temperature) => a with { Temperature = v },
        nameof(Adjustments.Tint) => a with { Tint = v },
        nameof(Adjustments.Fade) => a with { Fade = v },
        nameof(Adjustments.Sharpness) => a with { Sharpness = v },
        nameof(Adjustments.Vignette) => a with { Vignette = v },
        nameof(Adjustments.Grain) => a with { Grain = v },
        _ => a,
    };

    static float Get(Adjustments a, string key) =>
        (float)(typeof(Adjustments).GetProperty(key)!.GetValue(a) ?? 0f);

    /// <summary>Opens an image from the gallery.</summary>
    public async Task LoadAsync(string path)
    {
        Busy.IsVisible = true;
        PreviewImage.Source = null;
        _path = path;
        FileName.Text = Path.GetFileName(path);
        FileMeta.Text = "";
        try
        {
            var (source, preview) = await Task.Run(() =>
            {
                var s = ImageIO.Load(path, out _);
                return (s, Resizer.Fit(s, 1600));
            });
            _source?.Dispose();
            _preview?.Dispose();
            _source = source;
            _preview = preview;
            FileMeta.Text = $"{source.Width} × {source.Height}";
            _transform = Transform.None;
            CropSeg.SelectedIndex = 0;
            await BuildFilterTilesAsync();
            ApplyPreset(Adjustments.None);
        }
        finally
        {
            Busy.IsVisible = false;
        }
    }

    async Task BuildFilterTilesAsync()
    {
        FilterPanel.Children.Clear();
        _filters.Clear();
        using var tiny = Resizer.Fit(_preview!, 160);
        foreach (var preset in FilterPreset.All)
        {
            var thumb = await Task.Run(() =>
            {
                using var edited = PhotoAdjust.Apply(tiny, Transform.None, preset.Values);
                return SkiaBridge.ToAvalonia(edited);
            });
            var tile = new RadioButton
            {
                Classes = { "chip" },
                GroupName = "filter",
                Width = 88,
                Height = 104,
                Content = new StackPanel
                {
                    Margin = new Thickness(-8, 0),
                    Children =
                    {
                        new Border
                        {
                            Width = 64, Height = 64, CornerRadius = new CornerRadius(9), ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Center,
                            Child = new Image { Source = thumb, Stretch = Stretch.UniformToFill },
                        },
                        new TextBlock { Text = preset.Name, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) },
                    },
                },
            };
            AutomationProperties.SetName(tile, preset.Name + " filter");
            tile.IsCheckedChanged += (_, _) => { if (!_syncing && tile.IsChecked == true) ApplyPreset(preset.Values); };
            _filters.Add((tile, preset));
            FilterPanel.Children.Add(tile);
        }
    }

    void ApplyPreset(Adjustments values)
    {
        _syncing = true;
        _values = values;
        foreach (var (key, slider) in _sliders) slider.Value = Get(values, key);
        SelectFilter(values);
        _syncing = false;
        QueueRender();
    }

    void SelectFilter(Adjustments? values)
    {
        bool was = _syncing;
        _syncing = true;
        foreach (var (tile, preset) in _filters) tile.IsChecked = values != null && preset.Values == values;
        _syncing = was;
    }

    void SetTransform(Transform t)
    {
        _transform = t;
        QueueRender();
    }

    void QueueRender()
    {
        _renderTimer.Stop();
        _renderTimer.Start();
    }

    async Task RenderAsync()
    {
        if (_preview == null) return;
        int version = ++_renderVersion;
        var (preview, transform, values) = (_preview, _transform, _showingBefore ? Adjustments.None : _values);
        var image = await Task.Run(() =>
        {
            using var edited = PhotoAdjust.Apply(preview, transform, values);
            return SkiaBridge.ToAvalonia(edited);
        });
        if (version == _renderVersion) PreviewImage.Source = image;
    }

    void ShowBefore(bool before)
    {
        if (_showingBefore == before) return;
        _showingBefore = before;
        BeforeTag.IsVisible = before;
        _ = RenderAsync();
    }

    async Task SaveAsync()
    {
        if (_source == null) return;
        SaveButton.IsEnabled = false;
        try
        {
            var (source, transform, values, path) = (_source, _transform, _values, _path);
            var saved = await Task.Run(() =>
            {
                using var edited = PhotoAdjust.Apply(source, transform, values);
                var ext = Path.GetExtension(path).ToLowerInvariant();
                var format = ext is ".jpg" or ".jpeg" ? OutputFormat.Jpeg : ext == ".webp" ? OutputFormat.Webp : OutputFormat.Png;
                var bytes = ImageIO.Encode(edited, format, 93);
                return AppServices.Gallery.Save(Path.GetFileNameWithoutExtension(path) + " edit", ImageIO.Extension(format), bytes);
            });
            Saved?.Invoke(this, saved);
        }
        finally
        {
            SaveButton.IsEnabled = true;
        }
    }

    async Task PublishAsync()
    {
        if (_source == null) return;
        PublishButton.IsEnabled = false;
        try
        {
            var (source, transform, values) = (_source, _transform, _values);
            // Posts are shared at 2048 px at most, so edit a copy of that size rather than the full file.
            var edited = await Task.Run(() =>
            {
                using var web = Resizer.Fit(source, 2048);
                return PhotoAdjust.Apply(web, transform, values);
            });
            PublishRequested?.Invoke(this, (edited, source.Width, source.Height, Path.GetFileNameWithoutExtension(_path)));
        }
        finally
        {
            PublishButton.IsEnabled = true;
        }
    }
}
