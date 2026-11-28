using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Piqsel.Controls;

public enum GlyphKind { Folder, Refresh, Arrow, Expand, Download, Check, Sun, Moon, Link, Chevrons, Warning, Close, Image }

/// <summary>
/// Line icons drawn as vectors on a 24-unit grid (the Windows app uses Segoe Fluent Icons,
/// which macOS doesn't have). Takes its color from the inherited text foreground.
/// </summary>
public sealed class Glyph : Control
{
    static readonly Dictionary<GlyphKind, Geometry> Shapes = new()
    {
        [GlyphKind.Folder] = Geometry.Parse("M3,7.5 A2,2 0 0 1 5,5.5 H9.5 L11.5,7.5 H19 A2,2 0 0 1 21,9.5 V17 A2,2 0 0 1 19,19 H5 A2,2 0 0 1 3,17 Z"),
        [GlyphKind.Refresh] = Geometry.Parse("M19.5,12 A7.5,7.5 0 1 1 16.8,6.3 M19.5,4 V8.5 H15"),
        [GlyphKind.Arrow] = Geometry.Parse("M5,12 H19 M13.5,6.5 L19,12 L13.5,17.5"),
        [GlyphKind.Expand] = Geometry.Parse("M14,4 H20 V10 M20,4 L13.5,10.5 M10,20 H4 V14 M4,20 L10.5,13.5"),
        [GlyphKind.Download] = Geometry.Parse("M12,4 V15 M7,10 L12,15 L17,10 M5,20 H19"),
        [GlyphKind.Check] = Geometry.Parse("M5,12.5 L10,17.5 L19,7"),
        [GlyphKind.Sun] = Geometry.Parse("M12,8 A4,4 0 1 1 11.99,8 Z M12,2 V4 M12,20 V22 M2,12 H4 M20,12 H22 M4.9,4.9 L6.3,6.3 M17.7,17.7 L19.1,19.1 M4.9,19.1 L6.3,17.7 M17.7,6.3 L19.1,4.9"),
        [GlyphKind.Moon] = Geometry.Parse("M20,14.5 A8.5,8.5 0 1 1 9.5,4 A6.5,6.5 0 0 0 20,14.5 Z"),
        [GlyphKind.Link] = Geometry.Parse("M9.5,14.5 L14.5,9.5 M8.5,11.5 L6.5,13.5 A3.2,3.2 0 0 0 11,18 L13,16 M11,8 L13,6 A3.2,3.2 0 0 1 17.5,10.5 L15.5,12.5"),
        [GlyphKind.Chevrons] = Geometry.Parse("M10,7.5 L5.5,12 L10,16.5 M14,7.5 L18.5,12 L14,16.5"),
        [GlyphKind.Warning] = Geometry.Parse("M12,4 L21,19.5 H3 Z M12,10 V14 M12,16.8 V17"),
        [GlyphKind.Close] = Geometry.Parse("M6.5,6.5 L17.5,17.5 M17.5,6.5 L6.5,17.5"),
        [GlyphKind.Image] = Geometry.Parse("M4,7 A3,3 0 0 1 7,4 H17 A3,3 0 0 1 20,7 V17 A3,3 0 0 1 17,20 H7 A3,3 0 0 1 4,17 Z M4.5,17 L9,12 L12.5,15.5 L14.5,13.5 L19.5,18"),
    };

    public static readonly StyledProperty<GlyphKind> KindProperty = AvaloniaProperty.Register<Glyph, GlyphKind>(nameof(Kind));
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<Glyph>();
    public static readonly StyledProperty<double> StrokeThicknessProperty = AvaloniaProperty.Register<Glyph, double>(nameof(StrokeThickness), 1.9);

    static Glyph() => AffectsRender<Glyph>(KindProperty, ForegroundProperty, StrokeThicknessProperty);

    public GlyphKind Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public double StrokeThickness { get => GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }

    public override void Render(DrawingContext context)
    {
        double s = Math.Min(Bounds.Width, Bounds.Height) / 24;
        if (s <= 0 || Foreground == null) return;
        var offset = new Vector((Bounds.Width - 24 * s) / 2, (Bounds.Height - 24 * s) / 2);
        using (context.PushTransform(Matrix.CreateScale(s, s) * Matrix.CreateTranslation(offset)))
        {
            var pen = new Pen(Foreground, StrokeThickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            context.DrawGeometry(null, pen, Shapes[Kind]);
        }
    }
}
