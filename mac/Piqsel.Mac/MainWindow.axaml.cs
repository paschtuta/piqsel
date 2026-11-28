using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Piqsel.Controls;
using Piqsel.Core;
using SkiaSharp;

namespace Piqsel;

public partial class MainWindow : Window
{
    readonly string? _startupFile;
    readonly List<(Preset? Preset, RadioButton Chip, TextBlock Dims)> _chips = new();
    RadioButton _customChip = null!;
    readonly TranslateTransform _blobA = new(), _blobB = new(), _blobC = new();
    readonly Stopwatch _ambientClock = Stopwatch.StartNew();
    DispatcherTimer? _ambientTimer;

    SKBitmap? _source;
    string _sourceName = "";
    string? _sourceFolder;
    OutputFormat _sourceFormat;

    (int W, int H) _target;
    bool _targetValid;
    string _targetTag = "";

    SKBitmap? _result;
    byte[]? _resultBytes;
    OutputFormat _resultFormat;
    string _resultTag = "";

    CancellationTokenSource? _estimateCts, _upscaleCts;
    bool _busy, _syncingCustom, _introDone, _dragHighlight;
    double _shownBytes;
    IDisposable? _toastTimer;
    Action? _toastAction;

    static KeyModifiers CommandKey => OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    public MainWindow() : this(null) { }

    public MainWindow(string? startupFile)
    {
        _startupFile = startupFile;
        InitializeComponent();

        // macOS draws the traffic lights on the left; elsewhere the system buttons sit on the right.
        if (!OperatingSystem.IsMacOS())
        {
            TitleBrand.Margin = new Thickness(18, 0, 0, 0);
            ThemeToggle.Margin = new Thickness(0, 0, 150, 0);
            DropHint.Text = "or paste with Ctrl+V";
        }

        BlobA.RenderTransform = _blobA;
        BlobB.RenderTransform = _blobB;
        BlobC.RenderTransform = _blobC;
        PreviewFrame.Background = MakeChecker();
        RenderStage.Background = MakeChecker();
        ActualThemeVariantChanged += (_, _) =>
        {
            PreviewFrame.Background = MakeChecker();
            RenderStage.Background = MakeChecker();
        };

        BuildPresetChips();
        EngineSeg.SetItems("AI Enhance", "Fast");
        ModelSeg.SetItems("Photo", "Art & Anime");
        FormatSeg.SetItems("Same", "PNG", "JPG", "WebP");
        EngineSeg.SelectionChanged += (_, _) => { UpdateEngineUi(); Recompute(); };
        FormatSeg.SelectionChanged += (_, _) => UpdatePresetChips(resetCustom: false);
        QualitySlider.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty) return;
            QualityValue.Text = ((int)QualitySlider.Value).ToString();
            Recompute();
        };
        UpdateEngineUi();

        ThemeToggle.IsChecked = AppTheme.IsDark;
        ThemeToggle.IsCheckedChanged += (_, _) => SwitchTheme(ThemeToggle.IsChecked == true);

        ChooseButton.Click += async (_, _) => await BrowseAsync();
        ChangeButton.Click += (_, _) => BackToDrop();
        UpscaleButton.Click += async (_, _) => await UpscaleAsync();
        CancelButton.Click += (_, _) => _upscaleCts?.Cancel();
        SaveButton.Click += async (_, _) => await SaveAsync();
        AdjustButton.Click += (_, _) => ShowReady();
        ToastAction.Click += (_, _) => { _toastAction?.Invoke(); HideToast(); };

        WidthBox.TextChanged += (_, _) => OnCustomChanged(widthDriven: true);
        HeightBox.TextChanged += (_, _) => OnCustomChanged(widthDriven: false);
        WidthBox.AddHandler(TextInputEvent, DigitsOnly, RoutingStrategies.Tunnel);
        HeightBox.AddHandler(TextInputEvent, DigitsOnly, RoutingStrategies.Tunnel);
        LockToggle.IsCheckedChanged += (_, _) => OnCustomChanged(widthDriven: true);

        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragEnterEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, (_, _) => SetDragHighlight(false));
        AddHandler(DragDrop.DropEvent, OnDrop);
        KeyDown += OnKeyDown;
        Intro.PointerPressed += (_, _) => FinishIntro();
        DropCard.PointerEntered += (_, _) => FloatIcon(true);
        DropCard.PointerExited += (_, _) => FloatIcon(false);

        Activated += (_, _) => _ambientTimer?.Start();
        Deactivated += (_, _) => _ambientTimer?.Stop();
        Opened += (_, _) => { StartAmbient(); PlayIntro(); };
        Closed += (_, _) => { _upscaleCts?.Cancel(); _estimateCts?.Cancel(); };
    }

    IBrush MakeChecker()
    {
        Color a = Colors.White, b = Colors.LightGray;
        if (this.TryFindResource("CheckerA", ActualThemeVariant, out var ca) && ca is Color c1) a = c1;
        if (this.TryFindResource("CheckerB", ActualThemeVariant, out var cb) && cb is Color c2) b = c2;
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing { Brush = new SolidColorBrush(a), Geometry = new RectangleGeometry(new Rect(0, 0, 16, 16)) });
        group.Children.Add(new GeometryDrawing { Brush = new SolidColorBrush(b), Geometry = Geometry.Parse("M0,0 H8 V8 H0 Z M8,8 H16 V16 H8 Z") });
        return new DrawingBrush(group)
        {
            TileMode = TileMode.Tile,
            DestinationRect = new RelativeRect(0, 0, 16, 16, RelativeUnit.Absolute),
            SourceRect = new RelativeRect(0, 0, 16, 16, RelativeUnit.Absolute),
        };
    }

    // ───────────────────────── Theme ─────────────────────────

    void SwitchTheme(bool dark)
    {
        if (dark == AppTheme.IsDark) return;
        double scale = RenderScaling;
        int w = (int)(Root.Bounds.Width * scale), h = (int)(Root.Bounds.Height * scale);
        if (w > 0 && h > 0)
        {
            var snapshot = new RenderTargetBitmap(new PixelSize(w, h), new Vector(96 * scale, 96 * scale));
            snapshot.Render(Root);
            ThemeFade.Source = snapshot;
            ThemeFade.Opacity = 1;
            ThemeFade.IsVisible = true;
        }
        AppTheme.Apply(dark, save: true);
        Anim.Fade(ThemeFade, 0, 380, 0, () => { ThemeFade.IsVisible = false; ThemeFade.Source = null; });
    }

    // ───────────────────────── Ambient + intro ─────────────────────────

    void StartAmbient()
    {
        // One slow timer drifts all three glows; it stops whenever the window is in the background.
        _ambientTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Background, (_, _) =>
        {
            double t = _ambientClock.Elapsed.TotalSeconds;
            _blobA.X = 80 + 80 * Math.Sin(t * 2 * Math.PI / 50);
            _blobA.Y = 50 + 50 * Math.Sin(t * 2 * Math.PI / 40);
            _blobB.X = -70 - 70 * Math.Sin(t * 2 * Math.PI / 62);
            _blobB.Y = 60 + 60 * Math.Sin(t * 2 * Math.PI / 50);
            _blobC.X = 90 * Math.Sin(t * 2 * Math.PI / 56);
            _blobC.Y = -40 - 40 * Math.Sin(t * 2 * Math.PI / 45);
        });
        _ambientTimer.Start();
    }

    void PlayIntro()
    {
        var ringScale = new ScaleTransform(0.55, 0.55);
        IntroMark.Ring.RenderTransform = ringScale;
        IntroMark.Ring.Opacity = 0;
        Anim.To(IntroMark.Ring, "o", 0, 1, 260, v => IntroMark.Ring.Opacity = v, Anim.EaseOut, 60);
        Anim.To(ringScale, "s", 0.55, 1, 620, v => { ringScale.ScaleX = v; ringScale.ScaleY = v; }, Anim.Back(0.55), 60);

        foreach (var (pixel, delay) in new[] { (IntroMark.PixelA, 420), (IntroMark.PixelB, 560) })
        {
            var scale = new ScaleTransform(0, 0);
            var move = new TranslateTransform(-14, -14);
            pixel.RenderTransform = new TransformGroup { Children = { scale, move } };
            Anim.To(scale, "s", 0, 1, 460, v => { scale.ScaleX = v; scale.ScaleY = v; }, Anim.Back(0.8), delay);
            Anim.To(move, "m", -14, 0, 520, v => { move.X = v; move.Y = v; }, Anim.Back(0.55), delay);
        }

        string word = "piqsel";
        for (int i = 0; i < word.Length; i++)
        {
            var move = new TranslateTransform(0, 16);
            var letter = new TextBlock { Text = word[i].ToString(), FontSize = 48, FontWeight = FontWeight.SemiBold, Opacity = 0, RenderTransform = move, Margin = new Thickness(0.5, 0) };
            IntroWord.Children.Add(letter);
            int delay = 640 + i * 50;
            Anim.To(letter, "o", 0, 1, 320, v => letter.Opacity = v, Anim.EaseOut, delay);
            Anim.To(move, "y", 16, 0, 520, v => move.Y = v, Anim.EaseOut, delay);
        }
        Anim.To(IntroTag, "o", 0, 1, 450, v => IntroTag.Opacity = v, Anim.EaseOut, 1000);
        DispatcherTimer.RunOnce(FinishIntro, TimeSpan.FromMilliseconds(2150));
    }

    void FinishIntro()
    {
        if (_introDone) return;
        _introDone = true;
        var zoom = new ScaleTransform(1, 1);
        Intro.RenderTransform = zoom;
        Intro.IsHitTestVisible = false;
        Anim.To(zoom, "s", 1, 1.05, 380, v => { zoom.ScaleX = v; zoom.ScaleY = v; });
        Anim.Fade(Intro, 0, 320, 0, () => Intro.IsVisible = false);

        var rise = new TranslateTransform(0, 18);
        Views.RenderTransform = rise;
        Anim.To(rise, "y", 18, 0, 520, v => rise.Y = v, Anim.EaseOut, 160);
        Anim.Fade(Views, 1, 420, 160);
        Anim.Fade(TitleBrand, 1, 420, 300);

        if (_startupFile != null) _ = LoadFileAsync(_startupFile);
    }

    // ───────────────────────── Getting an image in ─────────────────────────

    static readonly FilePickerFileType ImageFiles = new("Images")
    {
        Patterns = ImageIO.SupportedExtensions.Select(e => "*" + e).ToArray(),
        AppleUniformTypeIdentifiers = new[] { "public.image" },
        MimeTypes = new[] { "image/*" },
    };

    async Task BrowseAsync()
    {
        if (_busy) return;
        var start = await StorageProvider.TryGetWellKnownFolderAsync(WellKnownFolder.Pictures);
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose an image to upscale",
            AllowMultiple = false,
            FileTypeFilter = new[] { ImageFiles },
            SuggestedStartLocation = start,
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is string path) await LoadFileAsync(path);
    }

    static string? DroppedFile(DragEventArgs e) =>
        e.DataTransfer.TryGetFiles()?.Select(f => f.TryGetLocalPath()).FirstOrDefault(p => p != null && ImageIO.IsSupported(p));

    void OnDragOver(object? sender, DragEventArgs e)
    {
        bool ok = _introDone && !_busy && DroppedFile(e) != null;
        e.DragEffects = ok ? DragDropEffects.Copy : DragDropEffects.None;
        SetDragHighlight(ok);
    }

    void OnDrop(object? sender, DragEventArgs e)
    {
        SetDragHighlight(false);
        if (_introDone && !_busy && DroppedFile(e) is string file) _ = LoadFileAsync(file);
    }

    void SetDragHighlight(bool on)
    {
        if (_dragHighlight == on) return;
        _dragHighlight = on;
        var scale = DropCard.RenderTransform as ScaleTransform ?? new ScaleTransform(1, 1);
        DropCard.RenderTransform = scale;
        Anim.To(scale, "s", scale.ScaleX, on ? 1.03 : 1, 320, v => { scale.ScaleX = v; scale.ScaleY = v; }, Anim.Back(0.5));
        Anim.Fade(DropGlow, on ? 1 : 0, 200);
        Anim.Fade(DropDash, on ? 0 : 1, 200);
        DropTitle.Text = on ? "Release to open" : "Drop an image";
        if (EditorView.IsVisible) Anim.Fade(PreviewFrame, on ? 0.55 : 1, 200);
    }

    void FloatIcon(bool on)
    {
        var move = DropIcon.RenderTransform as TranslateTransform ?? new TranslateTransform();
        DropIcon.RenderTransform = move;
        if (on)
        {
            var clock = Stopwatch.StartNew();
            Anim.To(move, "float", 0, 1, 60_000, _ => move.Y = -3.5 + 3.5 * Math.Cos(clock.Elapsed.TotalSeconds * Math.PI / 1.3), Anim.Linear);
        }
        else Anim.To(move, "float", move.Y, 0, 400, v => move.Y = v);
    }

    void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (!_introDone) { FinishIntro(); return; }
        bool cmd = e.KeyModifiers == CommandKey;
        if (cmd && e.Key == Key.V && FocusManager?.GetFocusedElement() is not TextBox) { _ = PasteAsync(); e.Handled = true; }
        else if (cmd && e.Key == Key.O) { _ = BrowseAsync(); e.Handled = true; }
        else if (cmd && e.Key == Key.S && _resultBytes != null) { _ = SaveAsync(); e.Handled = true; }
        else if (e.Key == Key.Escape && _busy) { _upscaleCts?.Cancel(); e.Handled = true; }
    }

    async Task PasteAsync()
    {
        if (_busy || Clipboard is not { } clipboard) return;
        try
        {
            var data = await clipboard.TryGetDataAsync();
            if (data == null)
            {
                ShowToast(GlyphKind.Warning, "There's no image on the clipboard.");
                return;
            }
            var files = await data.TryGetFilesAsync();
            var file = files?.Select(f => f.TryGetLocalPath()).FirstOrDefault(p => p != null && ImageIO.IsSupported(p));
            if (file != null)
            {
                await LoadFileAsync(file);
                return;
            }
            if (await data.TryGetBitmapAsync() is { } bitmap)
            {
                using var stream = new MemoryStream();
                bitmap.Save(stream);
                var decoded = SKBitmap.Decode(stream.ToArray()) ?? throw new InvalidDataException("Unreadable clipboard image.");
                SetSource(ImageIO.AsBgraPremul(decoded), "Pasted image", null, OutputFormat.Png, 0);
                return;
            }
        }
        catch (Exception ex)
        {
            ShowToast(GlyphKind.Warning, "Couldn't read the clipboard. " + ex.Message);
            return;
        }
        ShowToast(GlyphKind.Warning, "There's no image on the clipboard.");
    }

    async Task LoadFileAsync(string path)
    {
        if (_busy) return;
        if (!File.Exists(path) || !ImageIO.IsSupported(path))
        {
            ShowToast(GlyphKind.Warning, "That file isn't an image Piqsel can open.");
            return;
        }
        try
        {
            var (bitmap, format) = await Task.Run(() => { var b = ImageIO.Load(path, out var f); return (b, f); });
            SetSource(bitmap, Path.GetFileName(path), Path.GetDirectoryName(path), format, new FileInfo(path).Length);
        }
        catch (Exception ex)
        {
            ShowToast(GlyphKind.Warning, "Couldn't open that image. " + ex.Message);
        }
    }

    void SetSource(SKBitmap bitmap, string name, string? folder, OutputFormat format, long bytes)
    {
        Compare.Clear();
        _estimateCts?.Cancel();
        ReleaseLater(_source);
        ReleaseLater(_result);
        _result = null;
        _resultBytes = null;

        _source = bitmap;
        _sourceName = name;
        _sourceFolder = folder;
        _sourceFormat = format;

        using (var preview = Resizer.Fit(bitmap, 1600))
            PreviewImage.Source = SkiaBridge.ToAvalonia(preview);

        FileName.Text = name;
        FileMeta.Text = $"{bitmap.Width} × {bitmap.Height}   ·   {ImageIO.Label(format)}" + (bytes > 0 ? $"   ·   {ImageIO.FormatBytes(bytes)}" : "");
        SrcDims.Text = $"{bitmap.Width} × {bitmap.Height}";
        FormatSeg.SetLabel(0, $"Same · {ImageIO.Label(format)}");
        _shownBytes = 0;

        UpdatePresetChips(resetCustom: true);
        ShowReady();

        if (!EditorView.IsVisible) SwapViews(DropView, EditorView);
        else
        {
            PreviewImage.Opacity = 0;
            Anim.Fade(PreviewImage, 1, 350);
        }
    }

    /// <summary>Estimates hold the bitmap's lock while reading it, so disposing under the same lock is safe.</summary>
    static void ReleaseLater(SKBitmap? bitmap)
    {
        if (bitmap == null) return;
        Task.Run(() => { lock (bitmap) bitmap.Dispose(); });
    }

    void BackToDrop()
    {
        if (_busy) return;
        _estimateCts?.Cancel();
        SwapViews(EditorView, DropView, () =>
        {
            Compare.Clear();
            ReleaseLater(_source);
            ReleaseLater(_result);
            _source = _result = null;
            _resultBytes = null;
            PreviewImage.Source = null;
        });
    }

    // ───────────────────────── Settings ─────────────────────────

    void BuildPresetChips()
    {
        for (int i = 0; i < Preset.All.Length; i++)
        {
            var preset = Preset.All[i];
            var (chip, dims) = MakeChip(preset.Title, false);
            Grid.SetRow(chip, i / 3);
            Grid.SetColumn(chip, i % 3);
            PresetGrid.Children.Add(chip);
            _chips.Add((preset, chip, dims));
        }
        var (custom, customDims) = MakeChip("Custom", true);
        customDims.Text = "Any width and height";
        custom.Height = 42;
        Grid.SetRow(custom, 2);
        Grid.SetColumnSpan(custom, 3);
        PresetGrid.Children.Add(custom);
        _customChip = custom;
        _chips.Add((null, custom, customDims));
    }

    (RadioButton, TextBlock) MakeChip(string title, bool wide)
    {
        var titleText = new TextBlock { Text = title, FontSize = wide ? 14 : 16.5, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var dims = new TextBlock { FontSize = 11.5 };
        dims.Bind(TextBlock.ForegroundProperty, dims.GetResourceObservable("TextFaintBrush"));
        Control content;
        if (wide)
        {
            dims.HorizontalAlignment = HorizontalAlignment.Right;
            dims.VerticalAlignment = VerticalAlignment.Center;
            dims.Margin = new Thickness(0, 0, 4, 0);
            content = new Panel { Children = { titleText, dims } };
        }
        else
        {
            dims.Margin = new Thickness(0, 1, 0, 0);
            content = new StackPanel { Children = { titleText, dims } };
        }
        var chip = new RadioButton { Classes = { "chip" }, GroupName = "preset", Content = content };
        chip.IsCheckedChanged += (_, _) => { if (chip.IsChecked == true) OnPresetChecked(chip); };
        return (chip, dims);
    }

    void UpdatePresetChips(bool resetCustom)
    {
        if (_source == null) return;
        int w = _source.Width, h = _source.Height, shortSide = Math.Min(w, h);
        var format = EffectiveFormat;
        RadioButton? firstAvailable = null;
        foreach (var (preset, chip, dims) in _chips)
        {
            if (preset == null) continue;
            var (tw, th) = preset.TargetFor(w, h);
            bool bigger = preset.ShortSide == 0 || preset.ShortSide > shortSide;
            string? problem = Limits.Problem(tw, th, format);
            chip.IsEnabled = bigger && problem == null;
            dims.Text = $"{tw} × {th}";
            ToolTip.SetTip(chip, !bigger ? "Your image is already at least this big" : problem ?? $"{preset.Caption}  ·  {tw} × {th}");
            if (chip.IsEnabled && firstAvailable == null) firstAvailable = chip;
        }

        if (resetCustom)
        {
            _syncingCustom = true;
            WidthBox.Text = (w * 2).ToString();
            HeightBox.Text = (h * 2).ToString();
            _syncingCustom = false;
        }

        var current = _chips.FirstOrDefault(c => c.Chip.IsChecked == true).Chip;
        if (current == null || !current.IsEnabled) (firstAvailable ?? _customChip).IsChecked = true;
        Recompute();
    }

    void OnPresetChecked(RadioButton chip)
    {
        bool custom = chip == _customChip;
        if (custom && !CustomBox.IsVisible)
        {
            CustomBox.IsVisible = true;
            CustomBox.Opacity = 0;
            Anim.Fade(CustomBox, 1, 260);
        }
        else if (!custom) CustomBox.IsVisible = false;
        Recompute();
    }

    void OnCustomChanged(bool widthDriven)
    {
        if (_syncingCustom || _source == null) return;
        if (LockToggle.IsChecked == true)
        {
            _syncingCustom = true;
            double aspect = (double)_source.Height / _source.Width;
            if (widthDriven && int.TryParse(WidthBox.Text, out var w))
                HeightBox.Text = Math.Max(1, (int)Math.Round(w * aspect)).ToString();
            else if (!widthDriven && int.TryParse(HeightBox.Text, out var h))
                WidthBox.Text = Math.Max(1, (int)Math.Round(h / aspect)).ToString();
            _syncingCustom = false;
        }
        if (_customChip.IsChecked == true) Recompute();
    }

    static void DigitsOnly(object? sender, TextInputEventArgs e)
    {
        if (e.Text != null && !e.Text.All(char.IsDigit)) e.Handled = true;
    }

    void UpdateEngineUi()
    {
        bool ai = EngineSeg.SelectedIndex == 0;
        ModelSeg.IsVisible = ai;
        EngineNote.Text = ai
            ? "Real-ESRGAN rebuilds real detail on your graphics chip."
            : "Smooth resampling. Instant and very light, a bit softer.";
    }

    OutputFormat EffectiveFormat => FormatSeg.SelectedIndex switch
    {
        1 => OutputFormat.Png,
        2 => OutputFormat.Jpeg,
        3 => OutputFormat.Webp,
        _ => _sourceFormat,
    };

    void Recompute()
    {
        if (_source == null || _customChip == null) return;
        int sw = _source.Width, sh = _source.Height;

        var selected = _chips.FirstOrDefault(c => c.Chip.IsChecked == true);
        bool parsed = true;
        if (selected.Preset is Preset preset)
        {
            _target = preset.TargetFor(sw, sh);
            _targetTag = preset.FileTag;
        }
        else
        {
            parsed = int.TryParse(WidthBox.Text, out var w) & int.TryParse(HeightBox.Text, out var h);
            _target = (w, h);
            _targetTag = $"{w}x{h}";
        }
        var format = EffectiveFormat;
        string? problem = parsed ? Limits.Problem(_target.W, _target.H, format) : "Enter a width and height.";
        _targetValid = problem == null;

        if (selected.Preset == null)
        {
            CustomNote.Text = problem ?? $"×{(double)_target.W / sw:0.##} the original   ·   {(double)_target.W * _target.H / 1_000_000:0.#} MP";
            CustomNote.Bind(TextBlock.ForegroundProperty, CustomNote.GetResourceObservable(problem == null ? "TextFaintBrush" : "ErrorBrush"));
        }

        QualityRow.IsVisible = format != OutputFormat.Png;
        DstDims.Text = _targetValid ? $"{_target.W} × {_target.H}" : "—";
        ScaleBadge.Text = _targetValid ? $"×{Math.Max((double)_target.W / sw, (double)_target.H / sh):0.##}" : "×—";
        SizeCaption.Text = $"estimated · {ImageIO.Label(format)}";
        UpscaleButton.IsEnabled = _targetValid && !_busy;
        StartEstimate();
    }

    void StartEstimate()
    {
        _estimateCts?.Cancel();
        if (!_targetValid || _source == null)
        {
            SizeValue.Text = "—";
            _shownBytes = 0;
            return;
        }

        var cts = new CancellationTokenSource();
        _estimateCts = cts;
        var source = _source;
        var (w, h) = _target;
        var format = EffectiveFormat;
        int quality = (int)QualitySlider.Value;
        bool ai = EngineSeg.SelectedIndex == 0;
        Anim.Fade(SizeValue, 0.4, 200);

        Task.Run(async () =>
        {
            await Task.Delay(140, cts.Token);
            long bytes;
            lock (source)
            {
                cts.Token.ThrowIfCancellationRequested();
                bytes = SizeEstimator.Estimate(source, w, h, format, quality, ai, cts.Token);
            }
            await Dispatcher.UIThread.InvokeAsync(() => { if (!cts.IsCancellationRequested) ShowEstimate(bytes); });
        }, cts.Token).ContinueWith(_ => { }, TaskScheduler.Default);
    }

    void ShowEstimate(long bytes)
    {
        Anim.Fade(SizeValue, 1, 200);
        double from = _shownBytes;
        if (from <= 0)
        {
            _shownBytes = bytes;
            SizeValue.Text = "≈ " + ImageIO.FormatBytes(bytes);
            return;
        }
        Anim.To(SizeValue, "count", from, bytes, 380, v => { _shownBytes = v; SizeValue.Text = "≈ " + ImageIO.FormatBytes(v); });
    }

    // ───────────────────────── Upscaling ─────────────────────────

    async Task UpscaleAsync()
    {
        if (_source == null || !_targetValid || _busy) return;

        var cts = new CancellationTokenSource();
        _upscaleCts = cts;
        var request = new UpscaleRequest(_target.W, _target.H, EngineSeg.SelectedIndex == 0,
            ModelSeg.SelectedIndex == 1 ? AiModel.Art : AiModel.Photo);
        var format = EffectiveFormat;
        int quality = (int)QualitySlider.Value;
        string tag = _targetTag;
        var source = _source;

        SetBusy(true);
        ShowRenderScreen(request);
        var clock = Stopwatch.StartNew();
        var progress = new Progress<UpscaleProgress>(p => SetRenderProgress(p.Fraction * 0.88, p.Stage));
        try
        {
            var result = await Upscaler.RunAsync(source, request, progress, cts.Token);
            SetRenderProgress(0.9, $"Packing pixels into {ImageIO.Label(format)}…");
            var bytes = await Task.Run(() => ImageIO.Encode(result.Bitmap, format, quality));
            if (cts.IsCancellationRequested)
            {
                result.Bitmap.Dispose();
                throw new OperationCanceledException();
            }
            var elapsed = clock.Elapsed;
            SetRenderProgress(1, "Final pass");
            await RevealResultAsync(result.Bitmap);

            _result = result.Bitmap;
            _resultBytes = bytes;
            _resultFormat = format;
            _resultTag = tag;
            ShowDone(elapsed, result.UsedAi);
            if (result.Notice != null) ShowToast(GlyphKind.Warning, result.Notice);
        }
        catch (OperationCanceledException)
        {
            HideRenderScreen();
            ShowToast(GlyphKind.Close, "Upscale cancelled.");
        }
        catch (Exception ex)
        {
            HideRenderScreen();
            ShowToast(GlyphKind.Warning, "Something went wrong: " + ex.Message);
        }
        finally
        {
            _upscaleCts = null;
            cts.Dispose();
            SetBusy(false);
        }
    }

    void SetBusy(bool busy)
    {
        _busy = busy;
        bool editable = !busy && !DonePanel.IsVisible;
        SettingsPanel.IsEnabled = editable;
        Anim.Fade(SettingsPanel, editable ? 1 : 0.5, 220);
        UpscaleButton.IsEnabled = !busy && _targetValid;
        ChangeButton.IsEnabled = !busy;
    }

    void ShowDone(TimeSpan elapsed, bool usedAi)
    {
        HideRenderScreen();
        PreviewImage.IsVisible = false;
        Compare.IsVisible = true;
        Compare.Show(_source!, _result!);

        DoneTitle.Text = $"Upscaled in {elapsed.TotalSeconds:0.0}s";
        DoneMeta.Text = $"{_result!.Width} × {_result.Height}   ·   {ImageIO.FormatBytes(_resultBytes!.Length)}   ·   {ImageIO.Label(_resultFormat)}   ·   {(usedAi ? "AI" : "Fast")}";
        ReadyPanel.IsVisible = false;
        DonePanel.IsVisible = true;
        DonePanel.Opacity = 0;
        Anim.Fade(DonePanel, 1, 300);

        var pop = new ScaleTransform(0.3, 0.3);
        DoneBadge.RenderTransform = pop;
        Anim.To(pop, "s", 0.3, 1, 520, v => { pop.ScaleX = v; pop.ScaleY = v; }, Anim.Back(0.8), 120);
    }

    void ShowReady()
    {
        Compare.Clear();
        Compare.IsVisible = false;
        PreviewImage.IsVisible = true;
        ReleaseLater(_result);
        _result = null;
        _resultBytes = null;

        if (DonePanel.IsVisible)
        {
            DonePanel.IsVisible = false;
            ReadyPanel.IsVisible = true;
            ReadyPanel.Opacity = 0;
            Anim.Fade(ReadyPanel, 1, 260);
        }
        SetBusy(false);
        Recompute();
    }

    async Task SaveAsync()
    {
        if (_resultBytes == null) return;
        var bytes = _resultBytes;
        string baseName = _sourceFolder == null ? "pasted-image" : Path.GetFileNameWithoutExtension(_sourceName);
        string ext = ImageIO.Extension(_resultFormat);
        var start = _sourceFolder != null
            ? await StorageProvider.TryGetFolderFromPathAsync(_sourceFolder)
            : await StorageProvider.TryGetWellKnownFolderAsync(WellKnownFolder.Pictures);
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save upscaled image",
            SuggestedFileName = $"{baseName}_piqsel_{_resultTag}{ext}",
            DefaultExtension = ext.TrimStart('.'),
            SuggestedStartLocation = start,
            FileTypeChoices = new[]
            {
                new FilePickerFileType($"{ImageIO.Label(_resultFormat)} image") { Patterns = new[] { "*" + ext } },
            },
        });
        if (file == null) return;

        try
        {
            await using (var stream = await file.OpenWriteAsync())
                await stream.WriteAsync(bytes);
            var path = file.TryGetLocalPath();
            ShowToast(GlyphKind.Check, $"Saved {file.Name}", path == null ? null : OperatingSystem.IsMacOS() ? "Show in Finder" : "Show in folder",
                path == null ? null : () => Reveal(path));
        }
        catch (Exception ex)
        {
            ShowToast(GlyphKind.Warning, "Couldn't save the image. " + ex.Message);
        }
    }

    static void Reveal(string path)
    {
        if (OperatingSystem.IsMacOS()) Process.Start("open", new[] { "-R", path });
        else if (OperatingSystem.IsWindows()) Process.Start("explorer.exe", $"/select,\"{path}\"");
    }

    // ───────────────────────── Toast ─────────────────────────

    void ShowToast(GlyphKind glyph, string text, string? action = null, Action? onAction = null)
    {
        ToastIcon.Kind = glyph;
        ToastText.Text = text;
        _toastAction = onAction;
        ToastAction.Content = action;
        ToastAction.IsVisible = action != null;
        Toast.IsVisible = true;
        var move = Toast.RenderTransform as TranslateTransform ?? new TranslateTransform();
        Toast.RenderTransform = move;
        Anim.Fade(Toast, 1, 220);
        Anim.To(move, "y", 24, 0, 460, v => move.Y = v, Anim.Back(0.5));

        _toastTimer?.Dispose();
        _toastTimer = DispatcherTimer.RunOnce(HideToast, TimeSpan.FromSeconds(action == null ? 4.5 : 7));
    }

    void HideToast()
    {
        var move = Toast.RenderTransform as TranslateTransform ?? new TranslateTransform();
        Anim.To(move, "y", move.Y, 12, 220, v => move.Y = v);
        Anim.Fade(Toast, 0, 220, 0, () => Toast.IsVisible = false);
    }

    // ───────────────────────── Helpers ─────────────────────────

    static void SwapViews(Control from, Control to, Action? afterHide = null)
    {
        var fromMove = new TranslateTransform();
        from.RenderTransform = fromMove;
        Anim.To(fromMove, "y", 0, -10, 200, v => fromMove.Y = v);
        Anim.Fade(from, 0, 180, 0, () =>
        {
            from.IsVisible = false;
            afterHide?.Invoke();
        });
        to.IsVisible = true;
        to.Opacity = 0;
        var toMove = new TranslateTransform(0, 16);
        to.RenderTransform = toMove;
        Anim.Fade(to, 1, 320, 120);
        Anim.To(toMove, "y", 16, 0, 460, v => toMove.Y = v, Anim.EaseOut, 120);
    }
}
