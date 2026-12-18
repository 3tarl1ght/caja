using Microsoft.UI.Composition;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Numerics;
using global::Windows.Foundation;
using System.Runtime.InteropServices.WindowsRuntime;
using global::Windows.UI.ViewManagement;

namespace Caja.Windows;

// Local glass over the app's flat surfaces. Alpha exposes the real surface.
// A single cached texture contains the inner lens and its soft exterior shadow.
// Input, glyphs and text stay native, outside the raster layer.
internal static class ControlGlass
{
    readonly record struct Shape(int Width, int Height, int Radius, bool Dark);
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
    internal static Brush Tab() => Night ? BrushOf("49494C") : BrushOf("FFFFFF", 226);

    private const string RestingGlass = "CajaRestingGlass";
    private const string GlassAttached = "CajaGlassAttached";

    internal static void Highlight(Button button) => button.Resources[RestingGlass] = true;

    internal static void Attach(Button button, bool atRest = false)
    {
        if (atRest) Highlight(button);
        if (button.Resources.ContainsKey(GlassAttached)) return;
        button.Resources[GlassAttached] = true;
        Border? relief = null;
        Border? reflection = null;
        Border? pressLight = null;
        Visual? lens = null;
        VisualStateGroup? states = null;
        RadialGradientBrush? pressGlow = null;
        Point pressPoint = new(.5, .5);
        bool hovering = false, pressed = false;
        Shape? current = null;

        void Update()
        {
            if (relief == null) return;
            bool resting = button.Resources.ContainsKey(RestingGlass);
            relief.Opacity = resting ? 1 : 0;
            if (lens != null)
                lens.CenterPoint = new((float)button.ActualWidth / 2, (float)button.ActualHeight / 2, 0);
            if (Flat)
            {
                if (resting)
                {
                    if (button.Background is not SolidColorBrush background || background.Color.A == 0)
                        button.Background = BrushOf(Soft);
                    if (button.BorderThickness == new Thickness(0))
                    {
                        button.BorderThickness = new(1);
                        button.BorderBrush = BrushOf(Ink, accessibility.HighContrast ? (byte)255 : (byte)72);
                    }
                }
                return;
            }
            if ((!resting && !hovering && !pressed) || button.ActualHeight < 1 || button.ActualWidth < 1) return;
            int width = (int)Math.Round(button.ActualWidth), height = (int)Math.Round(button.ActualHeight);
            int radius = Math.Min(Math.Min(width, height) / 2, (int)Math.Round(button.CornerRadius.TopLeft));
            var shape = new Shape(width, height, radius, button.ActualTheme == ElementTheme.Dark);
            if (shape == current) return;
            relief.Background = Surface(shape);
            relief.Margin = new(-Halo);
            current = shape;
        }

        void PaintPress()
        {
            if (pressLight == null) return;
            if (Flat)
            {
                pressLight.Background = null;
                pressLight.BorderBrush = BrushOf(Ink, accessibility.HighContrast ? (byte)255 : (byte)140);
                return;
            }
            bool dark = button.ActualTheme == ElementTheme.Dark;
            pressGlow = new RadialGradientBrush { Center = pressPoint, GradientOrigin = pressPoint, RadiusX = .72, RadiusY = 1 };
            pressGlow.GradientStops.Add(new() { Color = Rgb("FFFFFF", dark ? (byte)45 : (byte)142) });
            pressGlow.GradientStops.Add(new() { Color = Rgb("FFFFFF", 0), Offset = 1 });
            pressLight.Background = pressGlow;
            var rim = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 1) };
            rim.GradientStops.Add(new() { Color = Rgb("FFFFFF", 220) });
            rim.GradientStops.Add(new() { Color = Rgb(dark ? "D6EAFF" : "5C88AF", dark ? (byte)104 : (byte)82), Offset = 1 });
            pressLight.BorderBrush = rim;
        }

        void PressStateChanged(object sender, VisualStateChangedEventArgs e)
        {
            bool down = e.NewState?.Name == "Pressed";
            if (pressed == down || lens == null) return;
            pressed = down;
            if (down) { Update(); PaintPress(); }
            else pressPoint = new(.5, .5);

            if (Flat || !settings.AnimationsEnabled)
            {
                lens.StopAnimation(nameof(Visual.Scale));
                lens.Scale = Vector3.One;
                return;
            }
            var compositor = lens.Compositor;
            var animation = compositor.CreateVector3KeyFrameAnimation();
            animation.Duration = TimeSpan.FromMilliseconds(down ? 115 : 235);
            var ease = compositor.CreateCubicBezierEasingFunction(new(.18f, .72f), new(.32f, 1));
            if (down)
            {
                // Grow the glass within its visual layer, keeping the native hit target fixed.
                float growX = (float)Math.Min(.045, 5 / Math.Max(button.ActualWidth, 1));
                animation.InsertKeyFrame(1, new(1 + growX, 1.045f, 1), ease);
            }
            else
            {
                animation.InsertKeyFrame(.64f, new(.994f, .994f, 1), ease);
                animation.InsertKeyFrame(1, Vector3.One, ease);
            }
            lens.StartAnimation(nameof(Visual.Scale), animation);
        }

        button.Loaded += (_, _) =>
        {
            if (VisualTreeHelper.GetChildrenCount(button) < 1 ||
                VisualTreeHelper.GetChild(button, 0) is not FrameworkElement root) return;
            relief = root.FindName("Relief") as Border;
            reflection = root.FindName("Reflection") as Border;
            pressLight = root.FindName("PressLight") as Border;
            lens = root.FindName("Lens") is UIElement layer ? ElementCompositionPreview.GetElementVisual(layer) : null;
            var common = VisualStateManager.GetVisualStateGroups(root).FirstOrDefault(group => group.Name == "CommonStates");
            if (states != common)
            {
                if (states != null) states.CurrentStateChanged -= PressStateChanged;
                states = common;
                if (states != null) states.CurrentStateChanged += PressStateChanged;
            }
            current = null;
            Update();
        };
        button.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            var point = e.GetCurrentPoint(button).Position;
            pressPoint = new(Math.Clamp(point.X / Math.Max(button.ActualWidth, 1), 0, 1),
                Math.Clamp(point.Y / Math.Max(button.ActualHeight, 1), 0, 1));
            if (pressGlow != null) pressGlow.Center = pressGlow.GradientOrigin = pressPoint;
        }), true);
        button.SizeChanged += (_, _) => Update();
        button.ActualThemeChanged += (_, _) => Update();
        button.PointerEntered += (_, _) => { hovering = true; Update(); };

        RadialGradientBrush? shine = null;
        button.PointerMoved += (_, e) =>
        {
            if (Flat || reflection == null || button.ActualWidth <= 0) return;
            if (shine == null)
            {
                shine = new RadialGradientBrush { RadiusX = .4, RadiusY = .93 };
                shine.GradientStops.Add(new());
                shine.GradientStops.Add(new() { Color = Rgb("FFFFFF", 0), Offset = 1 });
            }
            shine.GradientStops[0].Color = Rgb("FFFFFF", button.ActualTheme == ElementTheme.Dark ? (byte)30 : (byte)134);
            double x = Math.Clamp(e.GetCurrentPoint(button).Position.X / button.ActualWidth, 0, 1);
            shine.Center = shine.GradientOrigin = new(x, .02);
            reflection.Background = shine;
        };
        button.PointerExited += (_, _) =>
        {
            hovering = false;
            if (reflection != null) reflection.Background = null;
        };
    }

    private static ImageBrush Surface(Shape shape)
    {
        if (!cache.TryGetValue(shape, out var image))
        {
            if (cache.Count >= 96) cache.Clear();
            cache[shape] = image = Render(shape);
        }
        return new ImageBrush { ImageSource = image, Stretch = Stretch.Fill };
    }

    internal static FrameworkElement Toggle(string name, bool value, Action<bool> changed,
        string? onLabel = null, string? offLabel = null)
    {
        bool highContrast = accessibility.HighContrast;
        bool labeled = onLabel != null && offLabel != null;
        var knob = new Border
        {
            Width = 18, Height = 18, CornerRadius = new(9), Background = BrushOf("FFFFFF"),
            BorderThickness = new(1), BorderBrush = BrushOf("000000", 20),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        var track = new Border { CornerRadius = new(12), Padding = new(2.5), Child = knob };
        var glass = new Border { Margin = new(-Halo), IsHitTestVisible = false };
        var surface = new Grid { Width = 40, Height = 23, Children = { glass, track } };
        var label = Txt("", 13, Ink, true);
        label.IsHitTestVisible = false;
        var toggle = new Microsoft.UI.Xaml.Controls.Primitives.ToggleButton
        {
            Content = surface, IsChecked = value, Padding = new(0), BorderThickness = new(0),
            MinWidth = 0, MinHeight = 0, Width = labeled ? 40 : 44, Height = labeled ? 23 : 32, CornerRadius = new(labeled ? 12 : 16),
            FocusVisualPrimaryBrush = BrushOf(Accent), FocusVisualSecondaryBrush = BrushOf(Ink, 0),
            FocusVisualPrimaryThickness = new(1), FocusVisualMargin = new(1)
        };
        AutomationProperties.SetName(toggle, name);
        bool hover = false;
        void PaintTrack()
        {
            if (highContrast) return;
            bool on = toggle.IsChecked == true;
            bool dark = toggle.ActualTheme == ElementTheme.Dark;
            var tint = on ? (dark ? "8CBFFF" : "235EB6") : (dark ? "606060" : "CFCFCF");
            byte opacity = (on, hover) switch
            {
                (true, true) => 200,
                (true, false) => 174,
                (false, true) => 76,
                _ => 42
            };
            track.Background = BrushOf(tint, Flat ? (byte)255 : opacity);
        }
        void UpdateTrackMaterial()
        {
            glass.Background = Flat ? null : Surface(new Shape(40, 23, 11, toggle.ActualTheme == ElementTheme.Dark));
            PaintTrack();
        }
        toggle.Loaded += (_, _) => UpdateTrackMaterial();
        toggle.ActualThemeChanged += (_, _) => UpdateTrackMaterial();
        toggle.PointerEntered += (_, _) => { hover = true; PaintTrack(); };
        toggle.PointerExited += (_, _) => { hover = false; PaintTrack(); };
        void Update(bool animated)
        {
            bool on = toggle.IsChecked == true;
            if (labeled) label.Text = on ? onLabel! : offLabel!;
            if (highContrast) { toggle.Content = on ? "开" : "关"; return; }
            PaintTrack();
            knob.Background = BrushOf("FFFFFF");
            var target = new System.Numerics.Vector3(on ? 17 : 0, 0, 0);
            if (!animated || !new global::Windows.UI.ViewManagement.UISettings().AnimationsEnabled)
            {
                knob.Translation = target;
                return;
            }
            var compositor = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(track).Compositor;
            var animation = compositor.CreateVector3KeyFrameAnimation();
            animation.Target = nameof(UIElement.Translation);
            animation.Duration = TimeSpan.FromMilliseconds(165);
            animation.InsertKeyFrame(1, target, compositor.CreateCubicBezierEasingFunction(new(.16f, .82f), new(.25f, 1)));
            knob.StartAnimation(animation);
        }
        if (!highContrast)
        {
            var clear = BrushOf(Paper, 0);
            toggle.Background = clear;
            foreach (var state in new[] { "PointerOver", "Pressed", "Checked", "CheckedPointerOver", "CheckedPressed" })
                toggle.Resources["ToggleButtonBackground" + state] = clear;
        }
        Update(false);
        toggle.Checked += Changed;
        toggle.Unchecked += Changed;
        void Changed(object sender, RoutedEventArgs e) { Update(true); changed(toggle.IsChecked == true); }
        return labeled ? RowOf(9, toggle, label) : toggle;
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
        // Match the material of the workbench's Customize button at every size.
        const double lift = .32;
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
                    tone = 95 - 19 * v + 20 * diffuse;
                    a = .28 + rim * .17;
                    tone += (40 + curve * 36) * rim + 50 * spec + 16 * caustic;
                }
                else
                {
                    // Bright glass on the silver rail, neutral refraction on white.
                    tone = 240 + 10 * diffuse - 11 * v;
                    a = .57;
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
