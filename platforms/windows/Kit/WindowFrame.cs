using Microsoft.UI.Windowing;
using System.Runtime.InteropServices;
using global::Windows.Foundation;
using ShapePath = Microsoft.UI.Xaml.Shapes.Path;

namespace Caja.Windows;

// WindowCorners owns the physical clipping and hit tests. This layer only
// paints the inside edge and contributes no desired size to the root grid.
internal static class WindowFrame
{
    [DllImport("user32.dll")]
    private static extern int GetWindowRgnBox(nint handle, out global::Windows.Graphics.RectInt32 bounds);

    internal static void Attach(Window window, Grid root, double radiusDip = 26)
    {
        var handle = WinRT.Interop.WindowNative.GetWindowHandle(window);
        var outline = new ShapePath { Stretch = Stretch.None, IsHitTestVisible = false };
        var layer = new Canvas { IsHitTestVisible = false, Children = { outline } };
        Canvas.SetZIndex(layer, 100);
        XamlRoot? host = null;
        (int W, int H, double Scale) previous = default;

        void Paint(FrameworkElement sender, object args) =>
            outline.Fill = BrushOf(root.ActualTheme == ElementTheme.Dark ? "5B5B5D" : "BCBCBF");

        void Update()
        {
            if (host == null) return;
            // If WindowCorners fell back to the system frame, leave that frame intact.
            bool round = window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored }
                && GetWindowRgnBox(handle, out _) == 3 /* COMPLEXREGION */;
            layer.Visibility = round ? Visibility.Visible : Visibility.Collapsed;
            if (!round) return;
            double scale = host.RasterizationScale;
            int w = (int)Math.Round(root.ActualWidth * scale), h = (int)Math.Round(root.ActualHeight * scale);
            if (w < 8 || h < 8 || previous == (w, h, scale)) return;
            previous = (w, h, scale);
            // Match the radius rounding in WindowCorners. Keep all four straight
            // edges on device pixels, including at 125% and 150% scaling.
            double radius = Math.Clamp(Math.Round(radiusDip * scale), 1, Math.Min(w, h) / 2) / scale;
            double thickness = Math.Max(1, Math.Round(scale * .9)) / scale;
            outline.Data = Ring(w / scale, h / scale, radius, thickness);
        }

        void Metrics(XamlRoot sender, XamlRootChangedEventArgs args) => Update();
        void Resize(object sender, SizeChangedEventArgs args) => Update();
        void Changed(AppWindow sender, AppWindowChangedEventArgs args)
        {
            if (args.DidSizeChange || args.DidPresenterChange) Update();
        }
        void Ready(object sender, RoutedEventArgs args)
        {
            layer.Loaded -= Ready;
            host = root.XamlRoot;
            host.Changed += Metrics;
            root.SizeChanged += Resize;
            root.ActualThemeChanged += Paint;
            window.AppWindow.Changed += Changed;
            Paint(root, args);
            Update();
        }
        void Closed(object sender, WindowEventArgs args)
        {
            window.Closed -= Closed;
            layer.Loaded -= Ready;
            if (host == null) return;
            host.Changed -= Metrics;
            host = null;
            root.SizeChanged -= Resize;
            root.ActualThemeChanged -= Paint;
            window.AppWindow.Changed -= Changed;
        }
        layer.Loaded += Ready;
        window.Closed += Closed;
        root.Children.Add(layer);
    }

    // An ordinary stroked rounded rectangle leaves small white gaps between
    // the vector curve and the pixel-stepped HWND region. Fill right up to
    // that region, with only the inner contour antialiased by WinUI.
    private static PathGeometry Ring(double w, double h, double radius, double inset)
    {
        var outer = new PathFigure { StartPoint = new(0, 0), IsClosed = true };
        outer.Segments.Add(new LineSegment { Point = new(w, 0) });
        outer.Segments.Add(new LineSegment { Point = new(w, h) });
        outer.Segments.Add(new LineSegment { Point = new(0, h) });
        var inner = new PathFigure { StartPoint = new(radius, inset), IsClosed = true };
        double curve = Math.Max(0, radius - inset);
        void Side(double x, double y, double endX, double endY)
        {
            inner.Segments.Add(new LineSegment { Point = new(x, y) });
            inner.Segments.Add(new ArcSegment
            {
                Point = new(endX, endY), Size = new Size(curve, curve), SweepDirection = SweepDirection.Clockwise
            });
        }
        Side(w - radius, inset, w - inset, radius);
        Side(w - inset, h - radius, w - radius, h - inset);
        Side(radius, h - inset, inset, h - radius);
        Side(inset, radius, radius, inset);
        return new PathGeometry { FillRule = FillRule.EvenOdd, Figures = { outer, inner } };
    }
}
