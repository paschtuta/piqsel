using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Piqsel.Core;
using Piqsel.Services;
using SkiaSharp;

namespace Piqsel;

public partial class MainWindow : Window
{
    readonly string? _startupFile;
    readonly Storyboard _ambient = new();
    readonly List<(Preset? Preset, RadioButton Chip, TextBlock Dims)> _chips = new();
    RadioButton _customChip = null!;

    // Source image
    SKBitmap? _source;
    string _sourceName = "";
    string? _sourceFolder;
    OutputFormat _sourceFormat;

    // Current settings
    (int W, int H) _target;
    bool _targetValid;
    string _targetTag = "";

    // Result
    SKBitmap? _result;
    byte[]? _resultBytes;
    OutputFormat _resultFormat;
    string _resultTag = "";

    CancellationTokenSource? _estimateCts, _upscaleCts;
    bool _busy, _syncingCustom, _introDone, _dragHighlight;
    double _shownBytes;
    DispatcherTimer? _tween, _toastTimer;
    Action? _toastAction;

    static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };
    static readonly IEasingFunction EaseInOut = new SineEase { EasingMode = EasingMode.EaseInOut };

    public MainWindow(string? startupFile)
    {
        _startupFile = startupFile;
        InitializeComponent();
        InitAccount();
        InitUpdates();

        BuildPresetChips();
        EngineSeg.SetItems("AI Enhance", "Fast");
        ModelSeg.SetItems("Photo", "Art & Anime");
        FormatSeg.SetItems("Same", "PNG", "JPG", "WebP");
        EngineSeg.SelectionChanged += (_, _) => { UpdateEngineUi(); Recompute(); };
        // Format matters for which sizes are possible (WebP tops out at 16383 px).
        FormatSeg.SelectionChanged += (_, _) => UpdatePresetChips(resetCustom: false);
        QualitySlider.ValueChanged += (_, _) => { QualityValue.Text = ((int)QualitySlider.Value).ToString(); Recompute(); };
        UpdateEngineUi();

        MinButton.Click += (_, _) => WindowState = WindowState.Minimized;
        MaxButton.Click += (_, _) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        CloseButton.Click += (_, _) => Close();
        ThemeToggle.IsChecked = Theme.IsDark;
        ThemeToggle.ToolTip = Theme.IsDark ? "Switch to light" : "Switch to dark";
        ThemeToggle.Checked += (_, _) => SwitchTheme(true);
        ThemeToggle.Unchecked += (_, _) => SwitchTheme(false);
        StateChanged += OnStateChanged;
        Activated += (_, _) => _ambient.Resume(this);
        Deactivated += (_, _) => _ambient.Pause(this);

        ChooseButton.Click += (_, _) => Browse();
        ChangeButton.Click += (_, _) => BackToDrop();
        UpscaleButton.Click += async (_, _) => await UpscaleAsync();
        CancelButton.Click += (_, _) => _upscaleCts?.Cancel();
        SaveButton.Click += async (_, _) => await SaveAsync();
        AdjustButton.Click += (_, _) => ShowReady();
        ToastAction.Click += (_, _) => { _toastAction?.Invoke(); HideToast(); };

        WidthBox.TextChanged += (_, _) => OnCustomChanged(widthDriven: true);
        HeightBox.TextChanged += (_, _) => OnCustomChanged(widthDriven: false);
        WidthBox.PreviewTextInput += DigitsOnly;
        HeightBox.PreviewTextInput += DigitsOnly;
        LockToggle.Click += (_, _) => OnCustomChanged(widthDriven: true);

        DragEnter += OnDragOver;
        DragOver += OnDragOver;
        DragLeave += OnDragLeave;
        Drop += OnDrop;
        PreviewKeyDown += OnKeyDown;
        Intro.MouseLeftButtonDown += (_, _) => FinishIntro();

        DropCard.MouseEnter += (_, _) => FloatIcon(true);
        DropCard.MouseLeave += (_, _) => FloatIcon(false);
        PreviewFrame.SizeChanged += (_, _) =>
            PreviewFrame.Clip = new RectangleGeometry(new Rect(PreviewFrame.RenderSize), 10, 10);

        Loaded += (_, _) => { StartAmbient(); PlayIntro(); };
        Closed += (_, _) => { _upscaleCts?.Cancel(); _estimateCts?.Cancel(); };
    }

    // ───────────────────────── Window chrome ─────────────────────────

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        int round = 2; // DWMWCP_ROUND: native rounded corners on Windows 11
        DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
        ApplyDwmTheme();
    }

    /// <summary>Lets Windows draw the window border and shadow to match the theme.</summary>
    void ApplyDwmTheme()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        int dark = Theme.IsDark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
    }

    /// <summary>Cross-fades from a snapshot of the current look to the new palette.</summary>
    void SwitchTheme(bool dark)
    {
        if (dark == Theme.IsDark) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        int w = (int)(Root.ActualWidth * dpi.DpiScaleX), h = (int)(Root.ActualHeight * dpi.DpiScaleY);
        if (w > 0 && h > 0)
        {
            var snapshot = new RenderTargetBitmap(w, h, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
            snapshot.Render(Root);
            ThemeFade.Source = snapshot;
            ThemeFade.Visibility = Visibility.Visible;
        }

        Theme.Apply(dark, save: true);
        ApplyDwmTheme();
        ThemeToggle.ToolTip = dark ? "Switch to light" : "Switch to dark";

        Animate(ThemeFade, OpacityProperty, 1, 0, 380, 0, EaseOut, () =>
        {
            ThemeFade.Visibility = Visibility.Collapsed;
            ThemeFade.Source = null;
        });
    }

    void OnStateChanged(object? sender, EventArgs e)
    {
        Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
        MaxButton.Content = WindowState == WindowState.Maximized ? "" : "";
        MaxButton.ToolTip = WindowState == WindowState.Maximized ? "Restore" : "Maximize";
        if (WindowState == WindowState.Minimized) _ambient.Pause(this);
        else if (IsActive) _ambient.Resume(this);
    }

    // ───────────────────────── Ambient + intro ─────────────────────────

    void StartAmbient()
    {
        var blobs = new (TranslateTransform T, double X, double Y, double Seconds)[]
        {
            (BlobA, 160, 100, 25), (BlobB, -140, 120, 31), (BlobC, 180, -80, 28),
        };
        foreach (var (t, x, y, s) in blobs)
        {
            foreach (var (prop, to) in new[] { (TranslateTransform.XProperty, x), (TranslateTransform.YProperty, y) })
            {
                var a = new DoubleAnimation(0, to, TimeSpan.FromSeconds(prop == TranslateTransform.XProperty ? s : s * 0.8))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = EaseInOut,
                };
                // The drift is slow, so a low frame rate looks identical and costs far less.
                Timeline.SetDesiredFrameRate(a, 20);
                Storyboard.SetTarget(a, t);
                Storyboard.SetTargetProperty(a, new PropertyPath(prop));
                _ambient.Children.Add(a);
            }
        }
        _ambient.Begin(this, true);
    }

    void PlayIntro()
    {
        // The lens grows in, then its handle breaks off into pixels, the last one shooting out.
        var spring = new BackEase { Amplitude = 0.55, EasingMode = EasingMode.EaseOut };
        var ringScale = new ScaleTransform(0.55, 0.55, 40, 40);
        IntroMark.Ring.RenderTransform = ringScale;
        IntroMark.Ring.Opacity = 0;
        Animate(IntroMark.Ring, OpacityProperty, 0, 1, 260, 60);
        Animate(ringScale, ScaleTransform.ScaleXProperty, 0.55, 1, 620, 60, spring);
        Animate(ringScale, ScaleTransform.ScaleYProperty, 0.55, 1, 620, 60, spring);

        var pixels = new[] { (IntroMark.PixelA, 9.0, 420), (IntroMark.PixelB, 6.0, 560) };
        foreach (var (pixel, half, delay) in pixels)
        {
            var group = new TransformGroup();
            var scale = new ScaleTransform(0, 0, half, half);
            var move = new TranslateTransform(-14, -14);
            group.Children.Add(scale);
            group.Children.Add(move);
            pixel.RenderTransform = group;
            var pop = new BackEase { Amplitude = 0.8, EasingMode = EasingMode.EaseOut };
            Animate(scale, ScaleTransform.ScaleXProperty, 0, 1, 460, delay, pop);
            Animate(scale, ScaleTransform.ScaleYProperty, 0, 1, 460, delay, pop);
            Animate(move, TranslateTransform.XProperty, -14, 0, 520, delay, spring);
            Animate(move, TranslateTransform.YProperty, -14, 0, 520, delay, spring);
        }

        string word = "piqsel";
        for (int i = 0; i < word.Length; i++)
        {
            var move = new TranslateTransform(0, 16);
            var letter = new TextBlock
            {
                Text = word[i].ToString(),
                FontSize = 48,
                FontWeight = FontWeights.SemiBold,
                Opacity = 0,
                RenderTransform = move,
                Margin = new Thickness(0.5, 0, 0.5, 0),
            };
            IntroWord.Children.Add(letter);
            int delay = 640 + i * 50;
            Animate(letter, OpacityProperty, 0, 1, 320, delay);
            Animate(move, TranslateTransform.YProperty, 16, 0, 520, delay, EaseOut);
        }
        Animate(IntroTag, OpacityProperty, 0, 1, 450, 1000);

        var hold = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2150) };
        hold.Tick += (_, _) => { hold.Stop(); FinishIntro(); };
        hold.Start();
    }

    void FinishIntro()
    {
        if (_introDone) return;
        _introDone = true;

        var zoom = new ScaleTransform(1, 1);
        Intro.RenderTransformOrigin = new Point(0.5, 0.5);
        Intro.RenderTransform = zoom;
        Intro.IsHitTestVisible = false;
        Animate(zoom, ScaleTransform.ScaleXProperty, 1, 1.05, 380, 0, EaseOut);
        Animate(zoom, ScaleTransform.ScaleYProperty, 1, 1.05, 380, 0, EaseOut);
        Animate(Intro, OpacityProperty, 1, 0, 320, 0, null, () => Intro.Visibility = Visibility.Collapsed);

        var rise = Translate(Views);
        Animate(rise, TranslateTransform.YProperty, 18, 0, 520, 160, EaseOut);
        Animate(Views, OpacityProperty, 0, 1, 420, 160);
        Animate(TitleBrand, OpacityProperty, 0, 1, 420, 300);

        if (_startupFile != null) _ = LoadFileAsync(_startupFile);
        _ = AfterIntroAsync();
        _ = StartUpdateChecksAsync();
    }

    // ───────────────────────── Getting an image in ─────────────────────────

    void Browse()
    {
        if (_busy) return;
        var dialog = new OpenFileDialog
        {
            Title = "Choose a photo to upscale",
            Filter = "Images|" + string.Join(";", ImageIO.SupportedExtensions.Select(e => "*" + e)) + "|All files|*.*",
            InitialDirectory = _sourceFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        if (dialog.ShowDialog(this) == true) _ = LoadFileAsync(dialog.FileName);
    }

    static string? DroppedFile(DragEventArgs e) =>
        e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files
            ? files.FirstOrDefault(ImageIO.IsSupported)
            : null;

    void OnDragOver(object sender, DragEventArgs e)
    {
        bool ok = _introDone && !_busy && DroppedFile(e) != null;
        e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        SetDragHighlight(ok);
    }

    void OnDragLeave(object sender, DragEventArgs e)
    {
        // DragLeave also fires when moving between child elements; only react when the pointer actually left.
        var p = e.GetPosition(this);
        if (p.X <= 0 || p.Y <= 0 || p.X >= ActualWidth || p.Y >= ActualHeight) SetDragHighlight(false);
    }

    void OnDrop(object sender, DragEventArgs e)
    {
        SetDragHighlight(false);
        if (_introDone && !_busy && DroppedFile(e) is string file) _ = LoadFileAsync(file);
    }

    void SetDragHighlight(bool on)
    {
        if (_dragHighlight == on) return;
        _dragHighlight = on;
        double s = on ? 1.03 : 1;
        var spring = new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseOut };
        Animate(DropScale, ScaleTransform.ScaleXProperty, null, s, 320, 0, spring);
        Animate(DropScale, ScaleTransform.ScaleYProperty, null, s, 320, 0, spring);
        Animate(DropGlow, OpacityProperty, null, on ? 1 : 0, 200);
        Animate(DropDash, OpacityProperty, null, on ? 0 : 1, 200);
        DropTitle.Text = on ? "Release to open" : "Drop an image";
        if (EditorView.Visibility == Visibility.Visible)
            Animate(PreviewFrame, OpacityProperty, null, on ? 0.55 : 1, 200);
    }

    void FloatIcon(bool on)
    {
        if (on)
        {
            DropIconMove.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -7, TimeSpan.FromMilliseconds(1300))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = EaseInOut,
            });
        }
        else
        {
            DropIconMove.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(400)) { EasingFunction = EaseOut });
        }
    }

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (!_introDone) { FinishIntro(); return; }
        // Overlays and other pages own the keyboard; shortcuts belong to the upscaler.
        if (WelcomeOverlay.IsVisible || PublishOverlay.IsVisible || Keyboard.FocusedElement is PasswordBox) return;
        bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        if (ctrl && e.Key == Key.V && Keyboard.FocusedElement is not TextBox) { Paste(); e.Handled = true; }
        else if (ctrl && e.Key == Key.O) { Browse(); e.Handled = true; }
        else if (ctrl && e.Key == Key.S && _resultBytes != null) { _ = SaveAsync(); e.Handled = true; }
        else if (e.Key == Key.Escape && _busy) { _upscaleCts?.Cancel(); e.Handled = true; }
    }

    void Paste()
    {
        if (_busy) return;
        try
        {
            if (Clipboard.ContainsFileDropList() &&
                Clipboard.GetFileDropList().Cast<string>().FirstOrDefault(ImageIO.IsSupported) is string file)
            {
                _ = LoadFileAsync(file);
                return;
            }
            if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } image)
            {
                SetSource(WpfImaging.FromBitmapSource(image), "Pasted image", null, OutputFormat.Png, 0);
                return;
            }
        }
        catch (Exception ex)
        {
            ShowToast("", "Couldn't read the clipboard. " + ex.Message);
            return;
        }
        ShowToast("", "There's no image on the clipboard.");
    }

    async Task LoadFileAsync(string path)
    {
        if (_busy) return;
        if (!File.Exists(path) || !ImageIO.IsSupported(path))
        {
            ShowToast("", "That file isn't an image Piqsel can open.");
            return;
        }
        try
        {
            var (bitmap, format) = await Task.Run(() => { var b = ImageIO.Load(path, out var f); return (b, f); });
            SetSource(bitmap, Path.GetFileName(path), Path.GetDirectoryName(path), format, new FileInfo(path).Length);
        }
        catch (Exception ex)
        {
            ShowToast("", "Couldn't open that image. " + ex.Message);
        }
    }

    void SetSource(SKBitmap bitmap, string name, string? folder, OutputFormat format, long bytes)
    {
        if (_page != Page.Home) NavHome.IsChecked = true;
        _lastGalleryPath = null;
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
            PreviewImage.Source = WpfImaging.ToBitmapSource(preview);

        FileName.Text = name;
        FileMeta.Text = $"{bitmap.Width} × {bitmap.Height}   ·   {ImageIO.Label(format)}" + (bytes > 0 ? $"   ·   {ImageIO.FormatBytes(bytes)}" : "");
        SrcDims.Text = $"{bitmap.Width} × {bitmap.Height}";
        FormatSeg.SetLabel(0, $"Same · {ImageIO.Label(format)}");
        _shownBytes = 0;

        UpdatePresetChips(resetCustom: true);
        ShowReady();

        if (EditorView.Visibility != Visibility.Visible)
        {
            SwapViews(DropView, EditorView);
        }
        else
        {
            Animate(PreviewImage, OpacityProperty, 0, 1, 350);
        }
    }

    /// <summary>
    /// Bitmaps may still be in use by a background size estimate. Estimates hold the bitmap's
    /// lock while they read it, so disposing under the same lock is safe.
    /// </summary>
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
        var titleText = new TextBlock { Text = title, FontSize = wide ? 14 : 16.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var dims = new TextBlock { FontSize = 11.5 };
        dims.SetResourceReference(TextBlock.ForegroundProperty, "TextFaintBrush");
        FrameworkElement content;
        if (wide)
        {
            dims.HorizontalAlignment = HorizontalAlignment.Right;
            dims.VerticalAlignment = VerticalAlignment.Center;
            dims.Margin = new Thickness(0, 0, 4, 0);
            var row = new Grid();
            row.Children.Add(titleText);
            row.Children.Add(dims);
            content = row;
        }
        else
        {
            dims.Margin = new Thickness(0, 1, 0, 0);
            var stack = new StackPanel();
            stack.Children.Add(titleText);
            stack.Children.Add(dims);
            content = stack;
        }
        var chip = new RadioButton { Style = (Style)FindResource("ChipRadio"), GroupName = "preset", Content = content };
        ToolTipService.SetShowOnDisabled(chip, true);
        chip.Checked += (_, _) => OnPresetChecked(chip);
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
            chip.ToolTip = !bigger ? "Your image is already at least this big"
                : problem ?? $"{preset.Caption}  ·  {tw} × {th}";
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
        if (custom && CustomBox.Visibility != Visibility.Visible)
        {
            CustomBox.Visibility = Visibility.Visible;
            Animate(CustomBox, OpacityProperty, 0, 1, 260);
            Animate(Translate(CustomBox), TranslateTransform.YProperty, -8, 0, 320, 0, EaseOut);
        }
        else if (!custom)
        {
            CustomBox.Visibility = Visibility.Collapsed;
        }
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

    static void DigitsOnly(object sender, TextCompositionEventArgs e) => e.Handled = !e.Text.All(char.IsDigit);

    void UpdateEngineUi()
    {
        bool ai = EngineSeg.SelectedIndex == 0;
        ModelSeg.Visibility = ai ? Visibility.Visible : Visibility.Collapsed;
        EngineNote.Text = ai
            ? "Real-ESRGAN rebuilds real detail on your graphics card."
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
            CustomNote.SetResourceReference(TextBlock.ForegroundProperty, problem == null ? "TextFaintBrush" : "ErrorBrush");
        }

        QualityRow.Visibility = format == OutputFormat.Png ? Visibility.Collapsed : Visibility.Visible;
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
        Animate(SizeValue, OpacityProperty, null, 0.4, 200);

        Task.Run(async () =>
        {
            await Task.Delay(140, cts.Token);
            long bytes;
            lock (source)
            {
                cts.Token.ThrowIfCancellationRequested();
                bytes = SizeEstimator.Estimate(source, w, h, format, quality, ai, cts.Token);
            }
            await Dispatcher.InvokeAsync(() => { if (!cts.IsCancellationRequested) ShowEstimate(bytes); });
        }, cts.Token).ContinueWith(_ => { }, TaskScheduler.Default);
    }

    /// <summary>Counts the size display up or down to the new value.</summary>
    void ShowEstimate(long bytes)
    {
        Animate(SizeValue, OpacityProperty, null, 1, 200);
        double from = _shownBytes, to = bytes;
        var clock = Stopwatch.StartNew();
        _tween?.Stop();
        if (from <= 0)
        {
            _shownBytes = to;
            SizeValue.Text = "≈ " + ImageIO.FormatBytes(to);
            return;
        }
        _tween = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _tween.Tick += (_, _) =>
        {
            double t = Math.Min(1, clock.Elapsed.TotalMilliseconds / 380);
            double eased = 1 - Math.Pow(1 - t, 3);
            _shownBytes = from + (to - from) * eased;
            SizeValue.Text = "≈ " + ImageIO.FormatBytes(_shownBytes);
            if (t >= 1) _tween!.Stop();
        };
        _tween.Start();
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
            if (AppServices.Cloud.SignedIn) _ = RecordUpscaleAsync(bytes, format, tag, result.UsedAi, request.Model, elapsed);
            if (result.Notice != null) ShowToast(GlyphWarning, result.Notice);
        }
        catch (OperationCanceledException)
        {
            HideRenderScreen();
            ShowToast(GlyphCancel, "Upscale cancelled.");
        }
        catch (Exception ex)
        {
            HideRenderScreen();
            ShowToast(GlyphWarning, "Something went wrong: " + ex.Message);
        }
        finally
        {
            _upscaleCts = null;
            cts.Dispose();
            SetBusy(false);
        }
    }

    static readonly string GlyphWarning = ((char)0xE7BA).ToString();
    static readonly string GlyphCancel = ((char)0xE711).ToString();

    void SetBusy(bool busy)
    {
        _busy = busy;
        bool editable = !busy && DonePanel.Visibility != Visibility.Visible;
        SettingsPanel.IsEnabled = editable;
        Animate(SettingsPanel, OpacityProperty, null, editable ? 1 : 0.5, 220);
        UpscaleButton.IsEnabled = !busy && _targetValid;
        ChangeButton.IsEnabled = !busy;
    }

    void ShowDone(TimeSpan elapsed, bool usedAi)
    {
        HideRenderScreen();
        PreviewImage.Visibility = Visibility.Collapsed;
        Compare.Visibility = Visibility.Visible;
        Compare.Show(_source!, _result!);

        DoneTitle.Text = $"Upscaled in {elapsed.TotalSeconds:0.0}s";
        DoneMeta.Text = $"{_result!.Width} × {_result.Height}   ·   {ImageIO.FormatBytes(_resultBytes!.Length)}   ·   {ImageIO.Label(_resultFormat)}   ·   {(usedAi ? "AI" : "Fast")}";
        ReadyPanel.Visibility = Visibility.Collapsed;
        DonePanel.Visibility = Visibility.Visible;
        Animate(DonePanel, OpacityProperty, 0, 1, 300);
        Animate(Translate(DonePanel), TranslateTransform.YProperty, 12, 0, 420, 0, EaseOut);

        var pop = (ScaleTransform)DoneBadge.RenderTransform;
        var spring = new BackEase { Amplitude = 0.8, EasingMode = EasingMode.EaseOut };
        Animate(pop, ScaleTransform.ScaleXProperty, 0.3, 1, 520, 120, spring);
        Animate(pop, ScaleTransform.ScaleYProperty, 0.3, 1, 520, 120, spring);
    }

    void ShowReady()
    {
        Compare.Clear();
        Compare.Visibility = Visibility.Collapsed;
        PreviewImage.Visibility = Visibility.Visible;
        ReleaseLater(_result);
        _result = null;
        _resultBytes = null;

        if (DonePanel.Visibility == Visibility.Visible)
        {
            DonePanel.Visibility = Visibility.Collapsed;
            ReadyPanel.Visibility = Visibility.Visible;
            Animate(ReadyPanel, OpacityProperty, 0, 1, 260);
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
        var dialog = new SaveFileDialog
        {
            Title = "Save upscaled image",
            FileName = $"{baseName}_piqsel_{_resultTag}{ext}",
            DefaultExt = ext,
            AddExtension = true,
            Filter = _resultFormat == OutputFormat.Jpeg ? "JPG image|*.jpg;*.jpeg" : $"{ImageIO.Label(_resultFormat)} image|*{ext}",
            InitialDirectory = _sourceFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            await File.WriteAllBytesAsync(dialog.FileName, bytes);
            var path = dialog.FileName;
            ShowToast("", $"Saved {Path.GetFileName(path)}", "Show in folder",
                () => Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }));
        }
        catch (Exception ex)
        {
            ShowToast("", "Couldn't save the image. " + ex.Message);
        }
    }

    // ───────────────────────── Toast ─────────────────────────

    void ShowToast(string glyph, string text, string? action = null, Action? onAction = null)
    {
        ToastIcon.Text = glyph;
        ToastText.Text = text;
        _toastAction = onAction;
        ToastAction.Content = action;
        ToastAction.Visibility = action == null ? Visibility.Collapsed : Visibility.Visible;
        Toast.Visibility = Visibility.Visible;
        Animate(Toast, OpacityProperty, null, 1, 220);
        Animate(ToastMove, TranslateTransform.YProperty, 24, 0, 460, 0, new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseOut });

        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(action == null ? 4.5 : 7) };
        _toastTimer.Tick += (_, _) => HideToast();
        _toastTimer.Start();
    }

    void HideToast()
    {
        _toastTimer?.Stop();
        Animate(ToastMove, TranslateTransform.YProperty, null, 12, 220, 0, EaseOut);
        Animate(Toast, OpacityProperty, null, 0, 220, 0, null, () => Toast.Visibility = Visibility.Collapsed);
    }

    // ───────────────────────── Animation helpers ─────────────────────────

    void SwapViews(FrameworkElement from, FrameworkElement to, Action? afterHide = null)
    {
        Animate(Translate(from), TranslateTransform.YProperty, 0, -10, 200, 0, EaseOut);
        Animate(from, OpacityProperty, null, 0, 180, 0, null, () =>
        {
            from.Visibility = Visibility.Collapsed;
            afterHide?.Invoke();
        });
        to.Visibility = Visibility.Visible;
        Animate(to, OpacityProperty, 0, 1, 320, 120);
        Animate(Translate(to), TranslateTransform.YProperty, 16, 0, 460, 120, EaseOut);
    }

    static TranslateTransform Translate(UIElement element)
    {
        if (element.RenderTransform is TranslateTransform t && !t.IsFrozen) return t;
        var created = new TranslateTransform();
        element.RenderTransform = created;
        return created;
    }

    static void Animate(IAnimatable target, DependencyProperty property, double? from, double to, int ms,
        int delay = 0, IEasingFunction? easing = null, Action? completed = null)
    {
        var animation = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms))
        {
            BeginTime = TimeSpan.FromMilliseconds(delay),
            EasingFunction = easing,
        };
        if (from.HasValue) animation.From = from.Value;
        if (completed != null) animation.Completed += (_, _) => completed();
        target.BeginAnimation(property, animation);
    }
}
