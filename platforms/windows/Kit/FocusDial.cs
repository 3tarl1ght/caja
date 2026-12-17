using Microsoft.UI.Xaml.Shapes;
using global::Windows.Foundation;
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

        double cursor = 0;
        foreach (var (_, minutes, color) in slices)
        {
            if (minutes <= 0 || total <= 0) continue;
            double angle = Math.Tau * minutes / total;
            if (minutes == total)
            {
                var full = new Ellipse { Width = 2 * Radius + Weight, Height = 2 * Radius + Weight, Stroke = BrushOf(color), StrokeThickness = Weight };
                Canvas.SetLeft(full, 2); Canvas.SetTop(full, 2);
                scale.Children.Add(full);
                break;
            }

            // Reserve exactly the space occupied by each cap. Tiny segments
            // get flat ends so a one-minute break cannot mask its neighbours.
            double gap = Math.Min(.025, angle * .12);
            double cap = Math.Asin(Weight / (2 * Radius));
            bool round = angle > 2 * (gap + cap);
            double trim = gap + (round ? cap : 0);
            var path = new PathFigure { StartPoint = At(cursor + trim, Radius) };
            path.Segments.Add(new ArcSegment
            {
                Point = At(cursor + angle - trim, Radius),
                Size = new Size(Radius, Radius), SweepDirection = SweepDirection.Clockwise,
                IsLargeArc = angle - 2 * trim > Math.PI
            });
            var tip = round ? PenLineCap.Round : PenLineCap.Flat;
            scale.Children.Add(new ShapePath
            {
                Data = new PathGeometry { Figures = { path } }, Stroke = BrushOf(color),
                StrokeThickness = Weight, StrokeStartLineCap = tip, StrokeEndLineCap = tip
            });
            cursor += angle;
        }
        return face;
    }
}
