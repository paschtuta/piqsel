using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Piqsel.Controls;

/// <summary>Segmented picker with a thumb that glides to the selected option.</summary>
public sealed class Segmented : Border
{
    readonly Grid _host = new();
    readonly UniformGrid _cells = new() { Rows = 1 };
    readonly Border _thumb;
    readonly TranslateTransform _thumbOffset = new();
    readonly List<TextBlock> _labels = new();

    public event EventHandler? SelectionChanged;

    /// <summary>Button template that draws only its content on a transparent, clickable background.</summary>
    internal static readonly ControlTemplate PlainButton = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(
        "<ControlTemplate TargetType='Button' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>" +
        "<Border Background='Transparent' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' /></Border>" +
        "</ControlTemplate>");

    public Segmented()
    {
        SetResourceReference(BackgroundProperty, "Surface2Brush");
        SetResourceReference(BorderBrushProperty, "LineBrush");
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(11);
        Padding = new Thickness(3);
        Height = 38;
        SnapsToDevicePixels = true;

        _thumb = new Border
        {
            CornerRadius = new CornerRadius(8),
            HorizontalAlignment = HorizontalAlignment.Left,
            RenderTransform = _thumbOffset,
        };
        _thumb.SetResourceReference(BackgroundProperty, "ThumbBrush");
        _thumb.SetResourceReference(EffectProperty, "ThumbShadow");
        _host.Children.Add(_thumb);
        _host.Children.Add(_cells);
        Child = _host;
        _host.SizeChanged += (_, _) => PlaceThumb(false);
    }

    public static readonly DependencyProperty SelectedIndexProperty = DependencyProperty.Register(
        nameof(SelectedIndex), typeof(int), typeof(Segmented),
        new PropertyMetadata(0, (d, _) => ((Segmented)d).OnSelected()));

    public int SelectedIndex
    {
        get => (int)GetValue(SelectedIndexProperty);
        set => SetValue(SelectedIndexProperty, value);
    }

    public void SetItems(params string[] items)
    {
        _cells.Children.Clear();
        _labels.Clear();
        for (int i = 0; i < items.Length; i++)
        {
            int index = i;
            var label = new TextBlock
            {
                Text = items[i],
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            // A real (template-less) button, so each option is reachable by keyboard and screen readers.
            var cell = new Button { Template = PlainButton, Cursor = Cursors.Hand, Content = label, Padding = new Thickness(6, 0, 6, 0), FocusVisualStyle = null };
            System.Windows.Automation.AutomationProperties.SetName(cell, items[i]);
            cell.Click += (_, _) => { if (IsEnabled) SelectedIndex = index; };
            _labels.Add(label);
            _cells.Children.Add(cell);
        }
        UpdateLabels();
        PlaceThumb(false);
    }

    public void SetLabel(int index, string text) => _labels[index].Text = text;

    void OnSelected()
    {
        UpdateLabels();
        PlaceThumb(true);
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    void UpdateLabels()
    {
        for (int i = 0; i < _labels.Count; i++)
            _labels[i].SetResourceReference(TextBlock.ForegroundProperty, i == SelectedIndex ? "TextBrush" : "TextSecondaryBrush");
    }

    void PlaceThumb(bool animate)
    {
        if (_labels.Count == 0 || _host.ActualWidth <= 0) return;
        double cell = _host.ActualWidth / _labels.Count;
        _thumb.Width = cell;
        double x = cell * Math.Clamp(SelectedIndex, 0, _labels.Count - 1);
        if (animate)
        {
            _thumbOffset.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, TimeSpan.FromMilliseconds(260))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            });
        }
        else
        {
            _thumbOffset.BeginAnimation(TranslateTransform.XProperty, null);
            _thumbOffset.X = x;
        }
    }
}
