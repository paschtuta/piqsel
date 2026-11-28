using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Piqsel.Controls;

/// <summary>Segmented picker with a thumb that glides to the selected option.</summary>
public sealed class Segmented : Border
{
    readonly Panel _host = new();
    readonly UniformGrid _cells = new() { Rows = 1 };
    readonly Border _thumb;
    readonly TranslateTransform _thumbOffset = new();
    readonly List<TextBlock> _labels = new();
    int _selected;

    public event EventHandler? SelectionChanged;

    public Segmented()
    {
        this.Bind(BackgroundProperty, this.GetResourceObservable("Surface2Brush"));
        this.Bind(BorderBrushProperty, this.GetResourceObservable("LineBrush"));
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(11);
        Padding = new Thickness(3);
        Height = 38;

        _thumb = new Border
        {
            CornerRadius = new CornerRadius(8),
            HorizontalAlignment = HorizontalAlignment.Left,
            RenderTransform = _thumbOffset,
        };
        _thumb.Bind(BackgroundProperty, _thumb.GetResourceObservable("ThumbBrush"));
        _thumb.Bind(Border.BoxShadowProperty, _thumb.GetResourceObservable("ThumbShadow"));
        _host.Children.Add(_thumb);
        _host.Children.Add(_cells);
        Child = _host;
        _host.SizeChanged += (_, _) => PlaceThumb(false);
    }

    public int SelectedIndex
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            UpdateLabels();
            PlaceThumb(true);
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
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
                FontWeight = FontWeight.Medium,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(6, 0),
            };
            // Real buttons, so the options work with the keyboard and screen readers.
            var cell = new Button
            {
                Classes = { "plain" },
                Content = label,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                ClickMode = ClickMode.Press,
            };
            AutomationProperties.SetName(cell, items[i]);
            cell.Click += (_, _) => SelectedIndex = index;
            _labels.Add(label);
            _cells.Children.Add(cell);
        }
        UpdateLabels();
        PlaceThumb(false);
    }

    public void SetLabel(int index, string text)
    {
        _labels[index].Text = text;
        if (_labels[index].Parent is Button cell) AutomationProperties.SetName(cell, text);
    }

    void UpdateLabels()
    {
        for (int i = 0; i < _labels.Count; i++)
            _labels[i].Bind(TextBlock.ForegroundProperty, _labels[i].GetResourceObservable(i == _selected ? "TextBrush" : "TextSecondaryBrush"));
    }

    void PlaceThumb(bool animate)
    {
        if (_labels.Count == 0 || _host.Bounds.Width <= 0) return;
        double cell = _host.Bounds.Width / _labels.Count;
        _thumb.Width = cell;
        _thumb.Height = _host.Bounds.Height;
        double x = cell * Math.Clamp(_selected, 0, _labels.Count - 1);
        if (animate) Anim.To(_thumbOffset, "x", _thumbOffset.X, x, 260, v => _thumbOffset.X = v);
        else
        {
            Anim.Stop(_thumbOffset, "x");
            _thumbOffset.X = x;
        }
    }
}
