using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Shapes;
using System.Xml.Linq;
using IOPath = System.IO.Path;

namespace Caja.Windows;

// Raster details are shared by list rows. Navigation and utility glyphs stay vector.
// Symbols are decoded once from our local SVG primitives, without a browser.
internal static class IconKit
{
    static readonly Dictionary<string, XElement> shapes = new();
    static readonly Dictionary<string, BitmapImage> art = [];
    internal static string ShellIcon => IOPath.Combine(AppContext.BaseDirectory, "Assets", "Marks", "Caja.ico");
    public static Image Mark(double size) => Raster("Marks", "Caja", size);
    internal static Image Detail(string name, double size) => Raster("Details", name, size);

    static Image Raster(string category, string id, double size)
    {
        if (!art.TryGetValue(id, out var source))
        {
            var path = IOPath.Combine(AppContext.BaseDirectory, "Assets", category, id + ".png");
            source = new BitmapImage { DecodePixelWidth = 152, UriSource = new Uri(path) };
            art[id] = source;
        }
        return new Image
        {
            Width = size, Height = size, Source = source, Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            IsHitTestVisible = false
        };
    }
    internal static FrameworkElement Icon(string key, double size, string color) => Symbol(key, size, BrushOf(color));
    internal static FrameworkElement Symbol(string name, double size, Brush ink)
    {
        bool filled = name == "starred";
        if (filled) name = "star";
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
            if (filled || (string?)item.Attribute("fill") != "none") shape.Fill = ink;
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

