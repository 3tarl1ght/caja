using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Shapes;
using System.Xml.Linq;
using IOPath = System.IO.Path;

namespace Caja.Windows;

// Module and action icons share vector assets across surfaces.
internal static class IconKit
{
    static readonly Dictionary<string, XElement> shapes = new();
    static BitmapImage? mark;
    internal static string ShellIcon => IOPath.Combine(AppContext.BaseDirectory, "Assets", "Marks", "Caja.ico");

    internal static Image Mark(double size)
    {
        mark ??= new BitmapImage
        {
            DecodePixelWidth = 152,
            UriSource = new Uri(IOPath.Combine(AppContext.BaseDirectory, "Assets", "Marks", "Caja.png"))
        };
        return new Image
        {
            Width = size, Height = size, Source = mark, Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            IsHitTestVisible = false
        };
    }

    internal static FrameworkElement Module(string key, double size)
    {
        var color = key switch
        {
            "focus" => Night ? "B1A6FF" : "5944C0",
            "star" => Night ? "FFD36A" : "A26B00",
            "tasks" => Night ? "7DE1B8" : "007758",
            "favorites" => Night ? "FFA9C3" : "A12E59",
            "reports" => Night ? "99CDFF" : "2464A8",
            "transfer" => Night ? "80DAEB" : "067386",
            "widgets" => Night ? "CCA8FA" : "7749AA",
            "settings" => Night ? "C1CBDA" : "576881",
            _ => Accent
        };
        if (new global::Windows.UI.ViewManagement.AccessibilitySettings().HighContrast) color = Ink;
        return Icon(key, size, color);
    }

    internal static FrameworkElement TaskCircle(double size, Brush ink, bool done)
    {
        var circle = new Grid { Width = size, Height = size, IsHitTestVisible = false };
        circle.Children.Add(new Ellipse { Stroke = ink, StrokeThickness = 1.65 });
        if (done) circle.Children.Add(Symbol("check", size * .67, ink));
        return circle;
    }

    internal static FrameworkElement Icon(string key, double size, string color) => Symbol(key, size, BrushOf(color));
    internal static FrameworkElement Symbol(string name, double size, Brush ink)
    {
        bool navigation = name is "home" or "focus" or "star" or "tasks" or "favorites" or "reports" or "transfer" or "widgets" or "settings";
        if (!shapes.TryGetValue(name, out var source))
        {
            source = XElement.Load(IOPath.Combine(AppContext.BaseDirectory, "Assets", navigation ? "Navigation" : "Symbols", name + ".svg"));
            shapes.Add(name, source);
        }
        var canvas = new Canvas { Width = 24, Height = 24 };
        foreach (var item in source.Elements())
        {
            double Read(string key) => (double?)item.Attribute(key) ?? 0;
            // SVG strokes straddle their geometry, XAML primitives draw inside.
            double outset = navigation ? Read("stroke-width") / 2 : 0;
            Shape shape;
            switch (item.Name.LocalName)
            {
                case "path":
                    shape = new Microsoft.UI.Xaml.Shapes.Path
                    {
                        Data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), (string)item.Attribute("d")!)
                    };
                    break;
                case "rect":
                    shape = new Rectangle { Width = Read("width") + 2*outset, Height = Read("height") + 2*outset, RadiusX = Read("rx") + outset, RadiusY = Read("rx") + outset };
                    Canvas.SetLeft(shape, Read("x") - outset); Canvas.SetTop(shape, Read("y") - outset);
                    break;
                case "circle":
                    double radius = Read("r") + outset;
                    shape = new Ellipse { Width = radius * 2, Height = radius * 2 };
                    Canvas.SetLeft(shape, Read("cx") - radius); Canvas.SetTop(shape, Read("cy") - radius);
                    break;
                default: throw new InvalidDataException($"Unsupported icon element in {name}");
            }
            if ((string?)item.Attribute("fill") != "none") shape.Fill = ink;
            if (item.Attribute("stroke") != null)
            {
                shape.Stroke = ink;
                shape.StrokeThickness = Read("stroke-width");
                shape.StrokeStartLineCap = shape.StrokeEndLineCap = PenLineCap.Round;
                shape.StrokeLineJoin = PenLineJoin.Round;
            }
            canvas.Children.Add(shape);
        }
        return new Viewbox
        {
            Width = size, Height = size, Child = canvas, VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false
        };
    }
}

