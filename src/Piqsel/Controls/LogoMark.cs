using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Piqsel.Controls;

/// <summary>
/// The Piqsel mark: a lens (and the "q" of piqsel) whose handle breaks up into pixels.
/// Drawn in a 96-unit box; keep in sync with Draw-Mark in tools\make-art.ps1.
/// </summary>
public sealed class LogoMark : Viewbox
{
    public Path Ring { get; }
    public Rectangle PixelA { get; }
    public Rectangle PixelB { get; }

    public LogoMark()
    {
        var ring = new GeometryGroup { FillRule = FillRule.EvenOdd };
        ring.Children.Add(new EllipseGeometry(new Point(40, 40), 36, 36));
        ring.Children.Add(new EllipseGeometry(new Point(40, 40), 16, 16));
        ring.Freeze();

        Ring = new Path { Data = ring };
        PixelA = Pixel(62, 18, 4.5);
        PixelB = Pixel(84, 12, 3);
        Ring.SetResourceReference(Shape.FillProperty, "TextBrush");
        PixelA.SetResourceReference(Shape.FillProperty, "TextBrush");
        PixelB.Fill = (Brush)Application.Current.Resources["IrisBrush"];

        var canvas = new Canvas { Width = 96, Height = 96 };
        canvas.Children.Add(Ring);
        canvas.Children.Add(PixelA);
        canvas.Children.Add(PixelB);
        Child = canvas;
    }

    static Rectangle Pixel(double at, double size, double radius)
    {
        var r = new Rectangle { Width = size, Height = size, RadiusX = radius, RadiusY = radius };
        Canvas.SetLeft(r, at);
        Canvas.SetTop(r, at);
        return r;
    }
}
