using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

namespace Piqsel.Controls;

/// <summary>
/// The Piqsel mark: a lens (and the "q" of piqsel) whose handle breaks up into pixels.
/// Same 96-unit geometry as the Windows app's LogoMark and tools\make-art.ps1.
/// </summary>
public sealed class LogoMark : Viewbox
{
    public Path Ring { get; }
    public Rectangle PixelA { get; }
    public Rectangle PixelB { get; }

    public LogoMark()
    {
        var ring = new GeometryGroup { FillRule = FillRule.EvenOdd };
        ring.Children.Add(new EllipseGeometry(new Rect(4, 4, 72, 72)));
        ring.Children.Add(new EllipseGeometry(new Rect(24, 24, 32, 32)));

        Ring = new Path { Data = ring };
        PixelA = Pixel(62, 18, 4.5);
        PixelB = Pixel(84, 12, 3);
        Ring.Bind(Shape.FillProperty, Ring.GetResourceObservable("TextBrush"));
        PixelA.Bind(Shape.FillProperty, PixelA.GetResourceObservable("TextBrush"));
        PixelB.Bind(Shape.FillProperty, PixelB.GetResourceObservable("IrisBrush"));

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
