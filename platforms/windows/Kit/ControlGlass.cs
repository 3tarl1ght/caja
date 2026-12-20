using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Numerics;
using global::Windows.Foundation;
using global::Windows.UI;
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

    internal static Brush Panel() => Night
        ? Wash("343435", "2C2C2E", "28282A") : Wash("FFFFFF", "FAFAFB", "F6F6F7");
    internal static Brush Tab() => Night ? BrushOf("49494C") : BrushOf("FFFFFF", 226);

    // WinUI composites acrylic against the XAML content behind this element.
    // The optical rim is a separate transparent layer, not a grey fill.
    internal static Brush Backdrop(bool dark, bool card = false, Color? workspace = null)
    {
        var fallback = Rgb(dark ? (card ? "28282A" : "343436") : (card ? "FFFFFF" : "EEEEEF"));
        var tint = Rgb(dark ? "24282F" : "FAFBFD");
        if (workspace is { } color)
        {
            byte Mix(byte a, byte b) => (byte)Math.Round(a * .26 + b * .74);
            tint = Color.FromArgb(255, Mix(tint.R, color.R), Mix(tint.G, color.G), Mix(tint.B, color.B));
            fallback = tint;
        }
        if (Flat) return new SolidColorBrush(fallback);
        return new AcrylicBrush
        {
            TintColor = tint,
            FallbackColor = fallback,
            TintOpacity = workspace.HasValue ? .53 : dark ? (card ? .35 : .16) : (card ? .30 : .13),
            TintLuminosityOpacity = card ? .47 : .26
        };
    }

    internal static Border SegmentTrack(StackPanel options, double radius, double padding)
    {
        var track = new Border
        {
            CornerRadius = new(radius), BorderThickness = new(1), Padding = new(padding - 1),
            Child = options, HorizontalAlignment = HorizontalAlignment.Left
        };
        (bool Dark, bool HighContrast, Color? Hue)? shown = null;
        void Update()
        {
            bool dark = track.IsLoaded ? track.ActualTheme == ElementTheme.Dark : Night;
            bool highContrast = accessibility.HighContrast;
            var next = (Dark: dark, HighContrast: highContrast,
                Hue: track.IsLoaded && !highContrast ? WorkspacePalette.Behind(track) : null);
            if (shown == next) return;
            shown = next;
            track.Background = highContrast ? BrushOf(Soft) : Backdrop(dark, workspace: next.Hue);
            track.BorderBrush = CardRim();
        }
        Update();
        track.Loaded += (_, _) => Update();
        track.LayoutUpdated += (_, _) => { if (track.IsLoaded) Update(); };
        track.ActualThemeChanged += (_, _) => Update();
        return track;
    }

    internal static Brush CardRim()
    {
        if (Flat) return BrushOf(Line);
        var edge = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(.68, 1) };
        edge.GradientStops.Add(new() { Color = Rgb(Night ? "EDF4FF" : "B5C2CC", Night ? (byte)60 : (byte)62) });
        edge.GradientStops.Add(new() { Color = Rgb(Night ? "B3BECE" : "A9B3BE", Night ? (byte)31 : (byte)58), Offset = .48 });
        edge.GradientStops.Add(new() { Color = Rgb("81909E", Night ? (byte)29 : (byte)62), Offset = 1 });
        return edge;
    }

    internal static Brush? CardInset()
    {
        if (Flat) return null;
        var edge = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(.6, 1) };
        edge.GradientStops.Add(new() { Color = Rgb(Night ? "FFFFFF" : "F1F4F7", Night ? (byte)12 : (byte)53) });
        edge.GradientStops.Add(new() { Color = Rgb("283541", 0), Offset = .38 });
        edge.GradientStops.Add(new() { Color = Rgb("283541", Night ? (byte)40 : (byte)19), Offset = 1 });
        return edge;
    }


    // Pixel-space falloff keeps the corner localized on both tall cards and menu rows.
    internal static Brush? CornerReflection(bool compact = false)
    {
        if (Flat || Night) return null;
        var reflection = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = new(20, 6), GradientOrigin = new(20, 6),
            RadiusX = compact ? 57 : 103, RadiusY = compact ? 13 : 27
        };
        reflection.GradientStops.Add(new() { Color = Rgb("8298AC", 27) });
        reflection.GradientStops.Add(new() { Color = Rgb("99AEC0", 12), Offset = .46 });
        reflection.GradientStops.Add(new() { Color = Rgb("99AEC0", 0), Offset = 1 });
        return reflection;
    }

    private const string RestingGlass = "CajaRestingGlass";
    private const string GlassAttached = "CajaGlassAttached";

    internal static void Highlight(Button button) => button.Resources[RestingGlass] = true;

    internal static void Attach(Button button, bool atRest = false, bool cardSurface = false)
    {
        if (atRest) Highlight(button);
        if (button.Resources.ContainsKey(GlassAttached)) return;
        button.Resources[GlassAttached] = true;
        Border? relief = null;
        Border? fill = null;
        Border? inset = null;
        Border? reflection = null;
        Border? pressLight = null;
        VisualStateGroup? states = null;
        bool hovering = false, pressed = false;
        Shape? current = null;

        void Update()
        {
            if (relief == null || fill == null) return;
            bool resting = button.Resources.ContainsKey(RestingGlass);
            double visible = resting || hovering || pressed ? 1 : 0;
            relief.Opacity = fill.Opacity = visible;
            if (inset != null) inset.Opacity = cardSurface ? visible : 0;
            if ((!resting && !hovering && !pressed) || button.ActualHeight < 1 || button.ActualWidth < 1) return;
            bool dark = button.ActualTheme == ElementTheme.Dark;
            if (Flat)
            {
                fill.Background = Backdrop(dark, card: cardSurface);
                relief.Background = null;
                current = null;
                return;
            }
            int width = (int)Math.Round(button.ActualWidth), height = (int)Math.Round(button.ActualHeight);
            int radius = Math.Min(Math.Min(width, height) / 2, (int)Math.Round(button.CornerRadius.TopLeft));
            var shape = new Shape(width, height, radius, dark);
            if (current?.Dark != dark || fill.Background == null) fill.Background = Backdrop(dark, card: cardSurface);
            if (shape == current) return;
            if (cardSurface)
            {
                fill.BorderBrush = CardRim();
                fill.BorderThickness = new(1);
                if (inset != null)
                {
                    inset.Background = CornerReflection(compact: true);
                    inset.BorderBrush = CardInset();
                }
            }
            else
            {
                relief.Background = Surface(shape);
                relief.Margin = new(-Halo);
            }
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
            pressLight.BorderBrush = null;
        }

        void PressStateChanged(object sender, VisualStateChangedEventArgs e)
        {
            string? state = e.NewState?.Name;
            bool down = state == "Pressed";
            bool pressChanged = pressed != down;
            if (!down) hovering = state == "PointerOver";
            pressed = down;
            Update();
            if (pressChanged && down) PaintPress();
        }

        button.Loaded += (_, _) =>
        {
            if (VisualTreeHelper.GetChildrenCount(button) < 1 ||
                VisualTreeHelper.GetChild(button, 0) is not FrameworkElement root) return;
            relief = root.FindName("Relief") as Border;
            fill = root.FindName("GlassFill") as Border;
            inset = root.FindName("GlassInset") as Border;
            reflection = root.FindName("Reflection") as Border;
            pressLight = root.FindName("PressLight") as Border;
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
        button.SizeChanged += (_, _) => Update();
        button.ActualThemeChanged += (_, _) => Update();
        RadialGradientBrush? shine = null;
        void FollowPointer(object sender, PointerRoutedEventArgs e)
        {
            if (!hovering) { hovering = true; Update(); }
            if (Flat || reflection == null || button.ActualWidth <= 0 || button.ActualHeight <= 0) return;
            if (shine == null)
            {
                shine = new RadialGradientBrush { RadiusX = .4, RadiusY = .93 };
                shine.GradientStops.Add(new());
                shine.GradientStops.Add(new() { Color = Rgb("FFFFFF", 0), Offset = 1 });
            }
            shine.GradientStops[0].Color = Rgb("FFFFFF", button.ActualTheme == ElementTheme.Dark ? (byte)36 : (byte)83);
            var point = e.GetCurrentPoint(button).Position;
            double x = Math.Clamp(point.X / button.ActualWidth, 0, 1);
            double y = Math.Clamp(point.Y / button.ActualHeight, 0, 1);
            shine.Center = shine.GradientOrigin = new(x, .10 + y * .60);
            reflection.Background = shine;
        }
        button.PointerEntered += FollowPointer;
        button.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(FollowPointer), true);
        button.PointerExited += (_, _) =>
        {
            hovering = false;
            Update();
            if (reflection != null) reflection.Background = null;
            if (fill != null && !pressed && !button.Resources.ContainsKey(RestingGlass))
                fill.Background = null;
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
        var chrome = new Grid { Margin = new(Halo), Children = { glass, track } };
        var snapshot = new Grid { Margin = new(-Halo), Children = { chrome } };
        var surface = new GlassPressSurface { Width = 40, Height = 23, Children = { snapshot } };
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

    internal static double Distance(double x, double y, double width, double height, double r)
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
                double v = (py - bend * ny) / s.Height;
                double facing = -(.60 * nx + .80 * ny);
                double glint = Bell((d - .56) / .73);
                double scatter = Bell((d - 1.9) / 1.28);
                double top = Math.Max(0, facing), bottom = Math.Max(0, -facing);
                if (s.Dark)
                {
                    tone = 231;
                    a = (.06 + .29 * top + .11 * bottom) * glint + .045 * scatter;
                }
                else
                {
                    // A thin bright lip above, with a low-contrast inner
                    // edge below. Neither extends across the glass face.
                    double light = (.21 + .40 * top) * glint;
                    double shade = (.045 + .11 * bottom) * scatter * (.63 + .37 * v);
                    a = light + shade;
                    tone = (255 * light + 118 * shade) / Math.Max(.001, a);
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
