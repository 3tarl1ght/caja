using System.Numerics;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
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
    readonly bool pressOptics;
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
    WriteableBitmap? restingTexture, pressedTexture;
    uint? pointer;
    bool over, dragging;

    public static void Attach(Slider slider, string active, string remaining, bool pressOptics = false) =>
        _ = new GlassThumb(slider, active, remaining, pressOptics);

    GlassThumb(Slider slider, string active, string remaining, bool pressOptics)
    {
        this.slider = slider;
        this.active = active;
        this.remaining = remaining;
        this.pressOptics = pressOptics;
        slider.Loaded += OnLoaded;
        // Unpackaged desktop apps cannot subscribe to AccessibilitySettings.HighContrastChanged.
        // WinUI refreshes the native theme brushes when the system contrast scheme changes.
        slider.ActualThemeChanged += (_, _) => Update();
        slider.RegisterPropertyChangedCallback(Control.BackgroundProperty, (_, _) => Update());
        slider.IsEnabledChanged += (_, _) => Update();
        if (pressOptics)
        {
            slider.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(Press), true);
            slider.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(Release), true);
            slider.AddHandler(UIElement.PointerCanceledEvent, new PointerEventHandler(Release), true);
            slider.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler(Release), true);
            slider.Unloaded += (_, _) => { pointer = null; over = dragging = false; };
        }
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
        if (glass) lens.Source = restingTexture ??= Render(pressed: false);
        // A 32-DIP native template in this 26-DIP row would clip the bottom edge.
        double inset = glass ? Math.Min(0, (slider.Height - template!.MinHeight) / 2) : 0;
        template!.Margin = new(0, inset, 0, inset);
        face!.Opacity = rail!.Opacity = progress!.Opacity = glass ? 0 : 1;
        thumb.MinWidth = glass ? Width : 0;
        thumb.MinHeight = glass ? Height : 0;
        before.Visibility = after.Visibility = lens.Visibility = glass ? Visibility.Visible : Visibility.Collapsed;
    }

    void Press(object sender, PointerRoutedEventArgs e)
    {
        if (!settings.AdvancedEffectsEnabled || lens.Visibility != Visibility.Visible || pointer != null ||
            !e.GetCurrentPoint(slider).Properties.IsLeftButtonPressed) return;
        pointer = e.Pointer.PointerId;
        lens.Source = pressedTexture ??= Render(pressed: true);
        Animate();
    }

    void Release(object sender, PointerRoutedEventArgs e)
    {
        if (pointer != e.Pointer.PointerId) return;
        pointer = null;
        lens.Source = restingTexture;
        Animate();
    }

    void Animate()
    {
        if (lens.Visibility != Visibility.Visible) return;
        bool pressed = pointer != null;
        float scale = pressed ? 1.32f : dragging ? 1.13f : over ? 1.075f : 1;
        var size = new Vector3(scale, pressed ? 1.25f : Math.Min(scale, 1.04f), 1);
        if (!settings.AnimationsEnabled) { lens.Scale = pressed ? size : Vector3.One; return; }
        var compositor = ElementCompositionPreview.GetElementVisual(before).Compositor;
        var animation = compositor.CreateVector3KeyFrameAnimation();
        animation.Target = nameof(UIElement.Scale);
        animation.Duration = TimeSpan.FromMilliseconds(175);
        animation.InsertKeyFrame(1, size, compositor.CreateCubicBezierEasingFunction(new(.2f, .8f), new(.25f, 1)));
        lens.StartAnimation(animation);
    }

    // In lens coordinates the split is always at x=0. Sample the two uniform rails
    // analytically rather than reading pixels from the desktop or redrawing on every move.
    WriteableBitmap Render(bool pressed)
    {
        static bool Gray(Vector3 c) => c.X == c.Y && c.Y == c.Z;
        var a = GlassLens.ColorOf(active);
        var b = GlassLens.ColorOf(remaining);
        var paper = GlassLens.ColorOf(Paper);
        // Refraction stays visible on gray rails without introducing colored fringes.
        float dispersion = Gray(a) && Gray(b) ? 0 : pressed ? 2.1f : .6f;
        return new GlassLens(Width, Height, Padding, 3)
            .Render(Sample, Night, pressed ? 1.85f : 1.42f, pressed ? 8.1f : 6.3f, dispersion);
        Vector4 Sample(Vector2 uv)
        {
            float track = GlassLens.Sat(.5f + (Rail / 2f - MathF.Abs(uv.Y)) * 2);
            return new(Vector3.Lerp(paper, Vector3.Lerp(a, b, GlassLens.Sat(.5f + uv.X * 2)), track), 1);
        }
    }
}
