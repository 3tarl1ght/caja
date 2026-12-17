using System.Numerics;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media.Imaging;
using global::Windows.UI.ViewManagement;

namespace Caja.Windows;

// WinUI still owns the thumb, track geometry, input, automation and focus visuals.
// The three non-interactive layers share its columns, so they move without a drag loop.
internal sealed class GlassThumb
{
    const int Width = 33, Height = 24, Padding = 6, Rail = 8;
    readonly AccessibilitySettings accessibility = new();
    readonly UISettings settings = new();
    readonly Slider slider;
    readonly string active, remaining;
    readonly Border before = new() { Height = Rail, CornerRadius = new(Rail / 2), Margin = new(0, 0, -Width / 2d, 0) };
    readonly Border after = new() { Height = Rail, CornerRadius = new(Rail / 2), Margin = new(-Width / 2d, 0, 0, 0) };
    readonly Image lens = new()
    {
        Width = Width + 2 * Padding, Height = Height + 2 * Padding, Margin = new(-Padding),
        CenterPoint = new(Width / 2f + Padding, Height / 2f + Padding, 0)
    };
    Thumb? thumb;
    Grid? template;
    UIElement? face, rail, progress;
    bool over, dragging;

    public static void Attach(Slider slider, string active, string remaining) =>
        _ = new GlassThumb(slider, active, remaining);

    GlassThumb(Slider slider, string active, string remaining)
    {
        this.slider = slider;
        this.active = active;
        this.remaining = remaining;
        slider.Loaded += OnLoaded;
        // Unpackaged desktop apps cannot subscribe to AccessibilitySettings.HighContrastChanged.
        // WinUI refreshes the native theme brushes when the system contrast scheme changes.
        slider.ActualThemeChanged += (_, _) => Update();
        slider.RegisterPropertyChangedCallback(Control.BackgroundProperty, (_, _) => Update());
        slider.IsEnabledChanged += (_, _) => Update();
    }

    void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (thumb == null)
        {
            if (VisualTreeHelper.GetChildrenCount(slider) == 0 ||
                VisualTreeHelper.GetChild(slider, 0) is not FrameworkElement root ||
                root.FindName("HorizontalTemplate") is not Grid grid || grid.ColumnDefinitions.Count != 3 ||
                root.FindName("HorizontalThumb") is not Thumb handle ||
                root.FindName("HorizontalTrackRect") is not UIElement track ||
                root.FindName("HorizontalDecreaseRect") is not UIElement fill ||
                VisualTreeHelper.GetChildrenCount(handle) == 0) return;
            face = (UIElement)VisualTreeHelper.GetChild(handle, 0);
            template = grid; thumb = handle; rail = track; progress = fill;
            before.Background = BrushOf(active);
            after.Background = BrushOf(remaining);
            Add(before, 0); Add(after, 2); Add(lens, 1);
            void Add(FrameworkElement layer, int column)
            {
                layer.IsHitTestVisible = false;
                layer.VerticalAlignment = VerticalAlignment.Center;
                layer.Visibility = Visibility.Collapsed;
                AutomationProperties.SetAccessibilityView(layer, global::Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
                Grid.SetColumn(layer, column);
                Grid.SetRowSpan(layer, 3);
                grid.Children.Add(layer);
            }
            handle.PointerEntered += (_, _) => { over = true; Animate(); };
            handle.PointerExited += (_, _) => { over = false; Animate(); };
            handle.DragStarted += (_, _) => { dragging = true; Animate(); };
            handle.DragCompleted += (_, _) => { dragging = false; Animate(); };
        }
        Update();
    }

    void Update()
    {
        if (thumb == null || !slider.IsLoaded) return;
        bool glass = slider.IsEnabled && !accessibility.HighContrast;
        if (glass) lens.Source ??= Render(active, remaining, Paper, Night);
        // A 32-DIP native template in this 26-DIP row would clip the bottom edge.
        double inset = glass ? Math.Min(0, (slider.Height - template!.MinHeight) / 2) : 0;
        template!.Margin = new(0, inset, 0, inset);
        face!.Opacity = rail!.Opacity = progress!.Opacity = glass ? 0 : 1;
        thumb.MinWidth = glass ? Width : 0;
        thumb.MinHeight = glass ? Height : 0;
        before.Visibility = after.Visibility = lens.Visibility = glass ? Visibility.Visible : Visibility.Collapsed;
    }

    void Animate()
    {
        if (lens.Visibility != Visibility.Visible) return;
        float scale = dragging ? 1.13f : over ? 1.075f : 1;
        if (!settings.AnimationsEnabled) { lens.Scale = Vector3.One; return; }
        var compositor = ElementCompositionPreview.GetElementVisual(before).Compositor;
        var animation = compositor.CreateVector3KeyFrameAnimation();
        animation.Target = nameof(UIElement.Scale);
        animation.Duration = TimeSpan.FromMilliseconds(175);
        animation.InsertKeyFrame(1, new(scale, Math.Min(scale, 1.04f), 1), compositor.CreateCubicBezierEasingFunction(new(.2f, .8f), new(.25f, 1)));
        lens.StartAnimation(animation);
    }

    // In lens coordinates the split is always at x=0. Sample the two uniform rails
    // analytically rather than reading pixels from the desktop or redrawing on every move.
    static WriteableBitmap Render(string left, string right, string surface, bool dark)
    {
        const int density = 3, w = (Width + 2 * Padding) * density, h = (Height + 2 * Padding) * density;
        const float radius = Height / 2f, flat = (Width - Height) / 2f;
        const float zoom = 1.42f, bezel = 7, refraction = 6.3f;
        static Vector3 ColorOf(string hex) { var c = Rgb(hex); return new(c.R, c.G, c.B); }
        static bool Gray(Vector3 c) => c.X == c.Y && c.Y == c.Z;
        static float Sat(float v) => Math.Clamp(v, 0, 1);
        static float Bell(float v) => MathF.Exp(-v * v);
        var a = ColorOf(left); var b = ColorOf(right); var paper = ColorOf(surface);
        // Refraction stays visible on gray rails without introducing colored fringes.
        float dispersion = Gray(a) && Gray(b) ? 0 : .6f;
        var pixels = new byte[w * h * 4];
        var white = new Vector3(255);
        for (int j = 0; j < h; j++)
        for (int i = 0; i < w; i++)
        {
            var p = new Vector2((i + .5f - w / 2f) / density, (j + .5f - h / 2f) / density);
            var q = p - new Vector2(Math.Clamp(p.X, -flat, flat), 0);
            float distance = q.Length(), edge = radius - distance;
            var normal = q / MathF.Max(distance, .001f);
            float cover = Sat(.5f + edge * density);
            float shadow = (dark ? .16f : .08f) * Bell(MathF.Max(0, (q - .6f * Vector2.UnitY).Length() - radius) / 2.55f);
            float rim = Sat(1 - edge / bezel);
            float bend = refraction * rim * rim * (.47f + .5f * normal.X * normal.X);
            var point = p / zoom - normal * bend;
            var spread = normal * (dispersion * (.17f + .68f * rim * rim));
            Vector3 Sample(Vector2 uv)
            {
                float track = Sat(.5f + (Rail / 2f - MathF.Abs(uv.Y)) * 2);
                return Vector3.Lerp(paper, Vector3.Lerp(a, b, Sat(.5f + uv.X * 2)), track);
            }
            var color = new Vector3(Sample(point - spread).X, Sample(point).Y, Sample(point + spread).Z);
            float light = Vector2.Dot(normal, new(-.46f, -.888f));
            float shine = Bell((edge - 1.1f) / .72f) * (.06f + .23f * MathF.Pow(MathF.Abs(light), 4));
            color *= 1 - (.065f - .03f * light) * Bell((edge - 2.2f) / 1.5f);
            color = Vector3.Lerp(color, white, Sat((dark ? .065f : .11f) + shine));
            color *= cover * (1 - .08f * Bell(edge / .46f));
            int index = (j * w + i) * 4;
            pixels[index] = (byte)color.Z;
            pixels[index + 1] = (byte)color.Y;
            pixels[index + 2] = (byte)color.X;
            pixels[index + 3] = (byte)(255 * (cover + shadow * (1 - cover)));
        }
        var bitmap = new WriteableBitmap(w, h);
        using (var stream = bitmap.PixelBuffer.AsStream()) stream.Write(pixels);
        bitmap.Invalidate();
        return bitmap;
    }
}
