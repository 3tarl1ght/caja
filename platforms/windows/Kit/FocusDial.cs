using Microsoft.UI.Xaml.Shapes;
using Microsoft.UI.Xaml.Input;
using global::Windows.Foundation;
using global::Windows.UI.ViewManagement;
using ShapePath = Microsoft.UI.Xaml.Shapes.Path;

namespace Caja.Windows;

// The dial uses the same sixty-division scale as the timer widget. Its
// static geometry is independent of the label updated by the running clock.
internal static class FocusDial
{
    const double Center = 74, Radius = 67, Weight = 10;
    static Point At(double angle, double r)
        => new(Center + r * Math.Sin(angle), Center - r * Math.Cos(angle));

    internal static Grid Draw(List<(string title, int n, string color)> slices, int total)
    {
        var face = new Grid { Height = Center * 2, Width = Center * 2 };
        var scale = new Canvas { IsHitTestVisible = false };
        face.Children.Add(scale);

        // A soft change of tone just below the divisions gives the dial depth.
        var cover = new RadialGradientBrush
        {
            Center = new(.5, .5), GradientOrigin = new(.5, .5), RadiusX = .5, RadiusY = .5
        };
        string edge = Night ? "D5D5D6" : "8E8E92";
        cover.GradientStops.Add(new() { Offset = .55, Color = Rgb(edge, 0) });
        cover.GradientStops.Add(new() { Offset = .91, Color = Rgb(edge, Night ? (byte)22 : (byte)27) });
        cover.GradientStops.Add(new() { Offset = 1, Color = Rgb(edge, 2) });
        var glass = new Ellipse { Width = 124, Height = 124, Fill = cover };
        Canvas.SetLeft(glass, 12); Canvas.SetTop(glass, 12);
        scale.Children.Add(glass);

        var marks = new PathGeometry[] { new(), new() };
        for (int i = 0; i < 60; i++)
        {
            bool major = i % 5 == 0;
            double angle = Math.Tau * i / 60;
            var line = new PathFigure { StartPoint = At(angle, 57) };
            line.Segments.Add(new LineSegment { Point = At(angle, major ? 52 : 54.5) });
            marks[major ? 1 : 0].Figures.Add(line);
        }
        for (int i = 0; i < marks.Length; i++)
            scale.Children.Add(new ShapePath
            {
                Data = marks[i], Stroke = BrushOf(Night ? "E2E2E2" : "454547", i == 0 ? (byte)90 : (byte)175),
                StrokeThickness = i == 0 ? .9 : 1.25, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
            });

        bool flat = new AccessibilitySettings().HighContrast || !new UISettings().AdvancedEffectsEnabled;
        if (!flat)
            scale.Children.Add(Stroke(Circle(), BrushOf(Night ? "CEDAF0" : "526781", Night ? (byte)29 : (byte)24), Weight + 1.5));

        double cursor = 0;
        foreach (var (_, minutes, color) in slices)
        {
            if (minutes <= 0 || total <= 0) continue;
            double angle = Math.Tau * minutes / total;
            if (minutes == total)
            {
                AddSlice(Circle, color, PenLineCap.Flat);
                break;
            }

            // Reserve exactly the space occupied by each cap. Tiny segments
            // get flat ends so a one-minute break cannot mask its neighbours.
            double gap = Math.Min(.025, angle * .12);
            double cap = Math.Asin(Weight / (2 * Radius));
            bool round = angle > 2 * (gap + cap);
            double trim = gap + (round ? cap : 0);
            double start = cursor + trim, end = cursor + angle - trim;
            AddSlice(() => Arc(start, end), color, round ? PenLineCap.Round : PenLineCap.Flat);
            cursor += angle;
        }
        AttachPress(face, scale);
        return face;

        void AddSlice(Func<PathGeometry> geometry, string color, PenLineCap tip)
        {
            scale.Children.Add(Stroke(geometry(), flat ? BrushOf(color) : Glass(color), Weight, tip));
            if (flat) return;

            var light = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(.85, .88) };
            light.GradientStops.Add(new() { Color = Rgb("FFFFFF", Night ? (byte)68 : (byte)97) });
            light.GradientStops.Add(new() { Offset = .55, Color = Rgb("FFFFFF", Night ? (byte)18 : (byte)22) });
            light.GradientStops.Add(new() { Offset = 1, Color = Rgb("FFFFFF", 0) });
            scale.Children.Add(Stroke(geometry(), light, Weight - 3, tip));
        }
    }

    static void AttachPress(Grid face, Canvas scale)
    {
        face.Background = BrushOf("FFFFFF", 0);
        var canvas = new Canvas();
        face.Children.Add(canvas);
        var warp = new LocalGlassWarp(scale, canvas, 25);
        uint? pointer = null;
        face.PointerPressed += (_, e) =>
        {
            var point = e.GetCurrentPoint(face);
            double dx = point.Position.X - Center, dy = point.Position.Y - Center;
            double distance = Math.Sqrt(dx * dx + dy * dy);
            if (pointer != null || !point.Properties.IsLeftButtonPressed || distance < 44 || distance > Center ||
                !LocalGlassWarp.Enabled || !face.CapturePointer(e.Pointer)) return;
            pointer = e.Pointer.PointerId;
            warp.Press(point.Position);
            e.Handled = true;
        };
        face.PointerMoved += (_, e) =>
        {
            if (pointer != e.Pointer.PointerId) return;
            warp.Move(e.GetCurrentPoint(face).Position);
            e.Handled = true;
        };
        face.PointerReleased += Release;
        face.PointerCanceled += Release;
        face.PointerCaptureLost += Release;
        face.Unloaded += (_, _) => { pointer = null; warp.Clear(); };

        void Release(object sender, PointerRoutedEventArgs e)
        {
            if (pointer != e.Pointer.PointerId) return;
            pointer = null;
            warp.Release();
            face.ReleasePointerCapture(e.Pointer);
        }
    }

    static PathGeometry Arc(double start, double end)
    {
        var figure = new PathFigure { StartPoint = At(start, Radius) };
        figure.Segments.Add(new ArcSegment
        {
            Point = At(end, Radius), Size = new Size(Radius, Radius),
            SweepDirection = SweepDirection.Clockwise, IsLargeArc = end - start > Math.PI
        });
        return new PathGeometry { Figures = { figure } };
    }

    static PathGeometry Circle()
    {
        var figure = new PathFigure { StartPoint = At(0, Radius), IsClosed = true, IsFilled = false };
        foreach (double angle in new[] { Math.PI, Math.Tau })
            figure.Segments.Add(new ArcSegment
            {
                Point = At(angle, Radius), Size = new Size(Radius, Radius), SweepDirection = SweepDirection.Clockwise
            });
        return new PathGeometry { Figures = { figure } };
    }

    static ShapePath Stroke(PathGeometry path, Brush brush, double thickness, PenLineCap cap = PenLineCap.Flat)
        => new()
        {
            Data = path, Stroke = brush, StrokeThickness = thickness, Stretch = Stretch.None,
            Width = Center * 2, Height = Center * 2, StrokeStartLineCap = cap, StrokeEndLineCap = cap
        };

    static Brush Glass(string hex)
    {
        var color = Rgb(hex);
        var pearl = Rgb("F5F9FF");
        var shade = Rgb("1A2738");
        var lens = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = new(Center, Center), GradientOrigin = new(Center, Center),
            RadiusX = Radius + Weight / 2, RadiusY = Radius + Weight / 2
        };

        void Stop(double offset, global::Windows.UI.Color target, double amount, byte alpha)
        {
            byte Mix(byte from, byte to) => (byte)Math.Round(from + (to - from) * amount);
            lens.GradientStops.Add(new()
            {
                Offset = offset,
                Color = global::Windows.UI.Color.FromArgb(alpha, Mix(color.R, target.R), Mix(color.G, target.G), Mix(color.B, target.B))
            });
        }

        // Stops run across the stroke width, so every segment gets the same
        // rounded glass cross-section without changing its angular extent.
        Stop(.85, shade, .17, 184);
        Stop(.875, pearl, .26, 198);
        Stop(.91, pearl, .06, 166);
        Stop(.945, pearl, .47, 214);
        Stop(.974, pearl, .29, 201);
        Stop(1, shade, .16, 192);
        return lens;
    }
}
