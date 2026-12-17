using Microsoft.UI.Xaml.Media.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
using global::Windows.UI.ViewManagement;

namespace Caja.Windows;

// Local glass over the app's flat surfaces. Alpha exposes the real surface.
// A single cached texture contains the inner lens and its soft exterior shadow.
// Input, glyphs and text stay native, outside the raster layer.
internal static class ControlGlass
{
    enum Kind { Quiet, Action, Row, Segment }
    readonly record struct Shape(int Width, int Height, int Radius, Kind Kind, bool Dark);
    static readonly Dictionary<Shape, WriteableBitmap> cache = [];
    static readonly AccessibilitySettings accessibility = new();
    static readonly UISettings settings = new();
    static bool Flat => accessibility.HighContrast || !settings.AdvancedEffectsEnabled;
    const int Halo = 8;

    static Brush Wash(string top, string body, string bottom)
    {
        var b = new LinearGradientBrush { StartPoint = new(.31, 0), EndPoint = new(.55, 1) };
        b.GradientStops.Add(new() { Color = Rgb(top) });
        b.GradientStops.Add(new() { Color = Rgb(body), Offset = .47 });
        b.GradientStops.Add(new() { Color = Rgb(bottom), Offset = 1 });
        return b;
    }

    internal static Brush Sidebar() => Night
        ? Wash("282829", "232325", "252527") : Wash("EDEDEE", "E9E9EB", "E6E6E8");
    internal static Brush Panel() => Night
        ? Wash("343435", "2C2C2E", "28282A") : Wash("FFFFFF", "FAFAFB", "F6F6F7");
    internal static Brush Quiet() => Night
        ? Wash("464648", "39393B", "353537") : Wash("FFFFFF", "EFEFF0", "E6E6E7");
    internal static Brush Tab() => Night ? BrushOf("49494C") : BrushOf("FFFFFF", 226);

    internal static void Select(Button button)
    {
        AutomationProperties.SetItemStatus(button, "已选择");
        Apply(button, Kind.Row);
    }
    internal static void ButtonFace(Button button, bool primary) => Apply(button, primary ? Kind.Action : Kind.Quiet);
    internal static void Segment(Button button) => Apply(button, Kind.Segment);

    static void Apply(Button button, Kind kind)
    {
        bool dark = Night;
        if (Flat)
        {
            button.Background = kind == Kind.Row || kind == Kind.Segment ? Tab() : BrushOf(Soft);
            button.BorderThickness = new(kind == Kind.Row ? 2 : 1);
            button.BorderBrush = BrushOf(Ink, accessibility.HighContrast ? (byte)255 : (byte)72);
            return;
        }
        Border? relief = null;
        void Update()
        {
            if (relief == null || button.ActualHeight < 1 || button.ActualWidth < 1) return;
            int w = (int)Math.Round(button.ActualWidth), h = (int)Math.Round(button.ActualHeight);
            int r = Math.Min(Math.Min(w, h) / 2, (int)Math.Round(button.CornerRadius.TopLeft));
            var shape = new Shape(w, h, r, kind, dark);
            if (!cache.TryGetValue(shape, out var image))
            {
                if (cache.Count >= 96) cache.Clear();
                cache[shape] = image = Render(shape);
            }
            relief.Background = new ImageBrush { ImageSource = image, Stretch = Stretch.Fill };
            relief.Margin = new(-Halo);
        }
        button.Loaded += (_, _) =>
        {
            if (VisualTreeHelper.GetChildrenCount(button) > 0 &&
                VisualTreeHelper.GetChild(button, 0) is FrameworkElement root)
            {
                relief = root.FindName("Relief") as Border;
                Update();
            }
        };
        button.SizeChanged += (_, _) => Update();

        // A small reflection follows the pointer within this button only.
        // No shared animation crosses the workspace when focus changes.
        RadialGradientBrush? shine = null;
        button.PointerMoved += (_, e) =>
        {
            if (relief?.Parent is not Grid grid || button.ActualWidth <= 0) return;
            if (shine == null)
            {
                shine = new RadialGradientBrush { RadiusX = .4, RadiusY = .93 };
                shine.GradientStops.Add(new() { Color = Rgb("FFFFFF", dark ? (byte)30 : (byte)134) });
                shine.GradientStops.Add(new() { Color = Rgb("FFFFFF", 0), Offset = 1 });
            }
            if (grid.FindName("Reflection") is not Border glint) return;
            double x = Math.Clamp(e.GetCurrentPoint(button).Position.X / button.ActualWidth, 0, 1);
            shine.Center = shine.GradientOrigin = new(x, .02);
            glint.Background = shine;
        };
        button.PointerExited += (_, _) =>
        {
            if (relief?.Parent is Grid grid && grid.FindName("Reflection") is Border glint)
                glint.Background = null;
        };
    }

    static double Distance(double x, double y, double width, double height, double r)
    {
        double dx = Math.Abs(x - width / 2) - (width / 2 - r);
        double dy = Math.Abs(y - height / 2) - (height / 2 - r);
        double ox = Math.Max(0, dx), oy = Math.Max(0, dy);
        return r - Math.Sqrt(ox * ox + oy * oy) - Math.Min(0, Math.Max(dx, dy));
    }

    static double Bell(double t) => Math.Exp(-t * t);

    static WriteableBitmap Render(Shape s)
    {
        const int scale = 3;
        int w = (s.Width + 2 * Halo) * scale, h = (s.Height + 2 * Halo) * scale;
        bool row = s.Kind == Kind.Row, primary = s.Kind == Kind.Action;
        double lift = primary ? .93 : row ? .84 : s.Kind == Kind.Segment ? .50 : .32;
        var pixels = new byte[4 * w * h];
        for (int y = 0; y < h; ++y)
        for (int x = 0; x < w; ++x)
        {
            double px = (x + .5) / scale - Halo, py = (y + .5) / scale - Halo;
            double d = Distance(px, py, s.Width, s.Height, s.Radius);
            double a, tone;
            if (d < 0)
            {
                // Two penumbras: a narrow contact shadow, and a wider, slightly
                // lower shadow. The falloff reaches zero before the image edge.
                double down = Distance(px, py - 1.4 * lift, s.Width, s.Height, s.Radius);
                double contact = Bell(Math.Min(0, down) / 1.02);
                double ambient = Bell(Math.Min(0, down) / 4.25);
                a = (.068 * contact + .079 * ambient) * lift * (s.Dark ? 2.8 : 1);
                tone = s.Dark ? 0 : 32;
            }
            else
            {
                double nx = px - Math.Clamp(px, s.Radius, s.Width - s.Radius);
                double ny = py - Math.Clamp(py, s.Radius, s.Height - s.Radius);
                double len = Math.Max(.001, Math.Sqrt(nx * nx + ny * ny));
                nx /= len; ny /= len;
                double bend = Math.Pow(Math.Max(0, 1 - d / 5.3), 2) * 5;
                double u = (px - bend * nx) / s.Width, v = (py - bend * ny) / s.Height;
                double diffuse = Bell((u - .30) / .59) * Bell(v / .78);
                double spec = Math.Pow(Math.Abs(.63 * nx + .777 * ny), 6) * Bell((d - 1.38) / 1.07);
                double rim = Bell((d - .28) / .5);
                double caustic = Bell((d - bend + .62) / 1.08);
                double curve = 2 * Math.Abs(nx * ny);
                double lower = Math.Max(0, ny);
                if (s.Dark)
                {
                    tone = (row ? 111 : primary ? 130 : 95) - 19 * v + 20 * diffuse;
                    a = (primary ? .48 : row ? .40 : .28) + rim * .17;
                    tone += (40 + curve * 36) * rim + 50 * spec + 16 * caustic;
                }
                else
                {
                    // Bright glass on the silver rail, neutral refraction on white.
                    tone = (row ? 255 : primary ? 251 : s.Kind == Kind.Segment ? 255 : 240) + 10 * diffuse - 11 * v;
                    a = row ? .69 : primary ? .64 : .57;
                    tone += spec * 22 + caustic * (7 + 9 * curve);
                    tone -= (18 + lower * 19 + 6 * curve) * rim;
                    tone -= Bell((d - 2.7) / 1.16) * (5 + 5 * lower) * (1 - spec);
                }
            }
            int p = (y * w + x) * 4;
            byte value = (byte)Math.Round(Math.Clamp(tone, 0, 255) * a);
            pixels[p] = pixels[p + 1] = pixels[p + 2] = value;
            pixels[p + 3] = (byte)Math.Round(a * 255);
        }
        var bitmap = new WriteableBitmap(w, h);
        using var stream = bitmap.PixelBuffer.AsStream();
        stream.Write(pixels); bitmap.Invalidate(); return bitmap;
    }
}
