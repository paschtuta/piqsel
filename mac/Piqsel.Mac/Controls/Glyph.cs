using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Piqsel.Controls;

public enum GlyphKind
{
    Folder, Refresh, Arrow, Expand, Download, Check, Sun, Moon, Link, Chevrons, Warning, Close, Image,
    Home, Settings, User, Edit, Publish, Back, Trash, RotateLeft, FlipH, FlipV, SignOut, Lock, History,
}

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
        [GlyphKind.Home] = Geometry.Parse("M3.5,11 L12,3.8 L20.5,11 M6,9.2 V19 A1,1 0 0 0 7,20 H17 A1,1 0 0 0 18,19 V9.2 M10,20 V14.5 H14 V20"),
        [GlyphKind.Settings] = Geometry.Parse("M12,5.5 A6.5,6.5 0 1 1 11.99,5.5 Z M12,9.5 A2.5,2.5 0 1 1 11.99,9.5 Z M12,2.5 V5.5 M12,18.5 V21.5 M2.5,12 H5.5 M18.5,12 H21.5 M5.3,5.3 L7.4,7.4 M16.6,16.6 L18.7,18.7 M5.3,18.7 L7.4,16.6 M16.6,7.4 L18.7,5.3"),
        [GlyphKind.User] = Geometry.Parse("M12,4 A4,4 0 1 1 11.99,4 Z M4.5,20 A7.5,7.5 0 0 1 19.5,20"),
        [GlyphKind.Edit] = Geometry.Parse("M4,20 H8 L19,9 A2.1,2.1 0 0 0 15,5 L4,16 Z M13.5,6.5 L17.5,10.5"),
        [GlyphKind.Publish] = Geometry.Parse("M12,15 V4 M7,9 L12,4 L17,9 M5,20 H19"),
        [GlyphKind.Back] = Geometry.Parse("M15,5.5 L8.5,12 L15,18.5"),
        [GlyphKind.Trash] = Geometry.Parse("M4.5,7 H19.5 M9.5,7 V4.5 H14.5 V7 M6.5,7 L7.5,20 H16.5 L17.5,7 M10.5,11 V16 M13.5,11 V16"),
        [GlyphKind.RotateLeft] = Geometry.Parse("M4.5,12 A7.5,7.5 0 1 0 7.2,6.3 M4.5,4 V8.5 H9"),
        [GlyphKind.FlipH] = Geometry.Parse("M12,3 V21 M9,7 L4,17 H9 Z M15,7 L20,17 H15 Z"),
        [GlyphKind.FlipV] = Geometry.Parse("M3,12 H21 M7,9 L17,4 V9 Z M7,15 L17,20 V15 Z"),
        [GlyphKind.SignOut] = Geometry.Parse("M10,4 H6 A2,2 0 0 0 4,6 V18 A2,2 0 0 0 6,20 H10 M14,8 L18,12 L14,16 M18,12 H9"),
        [GlyphKind.Lock] = Geometry.Parse("M6,11 H18 V20 H6 Z M8.5,11 V8 A3.5,3.5 0 0 1 15.5,8 V11"),
        [GlyphKind.History] = Geometry.Parse("M4.5,12 A7.5,7.5 0 1 0 7.2,6.3 M4.5,4 V8.5 H9 M12,8 V12 L15,14"),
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
