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
            "home" => Night ? "65ACFF" : "2476F4",
            "calendar" => Night ? "72C1FC" : "2276CC",
            "countdowns" => Night ? "FFB272" : "DB7021",
            "focus" => Night ? "AB91FF" : "7852ED",
            "star" => Night ? "FFBD50" : "CB6B0B",
            "tasks" => Night ? "44DCA2" : "0B9569",
            "favorites" => Night ? "FF77A7" : "DC3C7D",
            "reports" => Night ? "67C4FF" : "2D85DF",
            "transfer" => Night ? "43D4E7" : "008DAA",
            "folder" => Night ? "91A9FF" : "5D7BD8",
            "widgets" => Night ? "D096FF" : "A04BE5",
            "settings" => Night ? "9BB5E4" : "6380B8",
            _ => Accent
        };
        if (new global::Windows.UI.ViewManagement.AccessibilitySettings().HighContrast) color = Ink;
        return Symbol(key, size, BrushOf(color), filledModule: true);
    }

    internal static FrameworkElement TaskCircle(double size, Brush ink, bool done)
    {
        var circle = new Grid { Width = size, Height = size, IsHitTestVisible = false };
        circle.Children.Add(new Ellipse { Stroke = ink, StrokeThickness = 1.65 });
        if (done) circle.Children.Add(Symbol("check", size * .67, ink));
        return circle;
    }

    internal static FrameworkElement Icon(string key, double size, string color) => Symbol(key, size, BrushOf(color));
    internal static FrameworkElement Symbol(string name, double size, Brush ink, bool filledModule = false)
    {
        bool navigation = name is "home" or "calendar" or "countdowns" or "focus" or "tasks" or "favorites" or "reports" or "transfer" or "widgets" or "settings"
            || filledModule && name is ("star" or "folder");
        var asset = IOPath.Combine(navigation ? "Navigation" : "Symbols", name + ".svg");
        if (!shapes.TryGetValue(asset, out var source))
        {
            source = XElement.Load(IOPath.Combine(AppContext.BaseDirectory, "Assets", asset));
            shapes.Add(asset, source);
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
                        Data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry),
                            ((string?)item.Attribute("fill-rule") == "evenodd" ? "F0 " : "") + (string)item.Attribute("d")!)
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

