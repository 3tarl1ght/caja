using System.Numerics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Input;
using global::Windows.UI.ViewManagement;

namespace Caja.Windows;

internal sealed class TimelineGlass
{
    const int Width = 62, Height = 36, Padding = 5;
    readonly record struct Slice(float Start, float End, Vector3 Color);
    readonly AccessibilitySettings accessibility = new();
    readonly UISettings settings = new();
    readonly Grid track;
    readonly Grid host = new() { Height = 18, Background = BrushOf("FFFFFF", 0) };
    readonly Canvas overlay = new() { IsHitTestVisible = false };
    readonly GlassLens renderer = new(Width, Height, Padding, 2);
    readonly Image lens = new()
    {
        Width = Width + 2 * Padding, Height = Height + 2 * Padding, Opacity = 0,
        Scale = new(.74f, .67f, 1),
        CenterPoint = new(Width / 2f + Padding, Height / 2f + Padding, 0)
    };
    Slice[] slices = [];
    uint? pointer;
    float center;
    bool pending;

    public static FrameworkElement Wrap(Grid track) => new TimelineGlass(track).host;

    TimelineGlass(Grid track)
    {
        this.track = track;
        track.VerticalAlignment = VerticalAlignment.Center;
        host.Children.Add(track);
        host.Children.Add(overlay);
        overlay.Children.Add(lens);
        AutomationProperties.SetAccessibilityView(overlay, global::Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        host.PointerPressed += Press;
        host.PointerMoved += Move;
        host.PointerReleased += Release;
        host.PointerCanceled += Release;
        host.PointerCaptureLost += Release;
        host.Unloaded += (_, _) => Hide();
        track.SizeChanged += (_, _) =>
        {
            if (pointer == null) return;
            ReadSlices();
            Draw();
        };
    }

    void ReadSlices()
    {
        slices = track.Children.OfType<Border>()
            .Where(slice => slice.ActualWidth > 0 && slice.Background is SolidColorBrush)
            .Select(slice =>
            {
                float x = (float)slice.TransformToVisual(track).TransformPoint(new(0, 0)).X;
                var color = ((SolidColorBrush)slice.Background).Color;
                return new Slice(x, x + (float)slice.ActualWidth, new Vector3(color.R, color.G, color.B) / 255f);
            }).OrderBy(slice => slice.Start).ToArray();
    }

    void Press(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(host);
        if (pointer != null || !point.Properties.IsLeftButtonPressed || accessibility.HighContrast ||
            !settings.AdvancedEffectsEnabled || !host.CapturePointer(e.Pointer)) return;
        pointer = e.Pointer.PointerId;
        center = (float)point.Position.X;
        ReadSlices();
        Draw();
        Animate(true);
        e.Handled = true;
    }

    void Move(object sender, PointerRoutedEventArgs e)
    {
        if (pointer != e.Pointer.PointerId) return;
        center = (float)e.GetCurrentPoint(host).Position.X;
        e.Handled = true;
        if (pending) return;
        pending = host.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            pending = false;
            if (pointer != null) Draw();
        });
    }

    void Release(object sender, PointerRoutedEventArgs e)
    {
        if (pointer != e.Pointer.PointerId) return;
        Hide();
        host.ReleasePointerCapture(e.Pointer);
    }

    void Hide()
    {
        if (pointer == null) return;
        pointer = null;
        Animate(false);
    }

    void Draw()
    {
        float x = Math.Clamp(center, 0, (float)track.ActualWidth);
        Canvas.SetLeft(lens, x - lens.Width / 2);
        Canvas.SetTop(lens, (host.ActualHeight - lens.Height) / 2);
        float halfRail = (float)track.ActualHeight / 2;
        var texture = renderer.Render(Sample, Night, zoom: 1.9f, bendStrength: 9, dispersion: 1.85f);
        if (lens.Source == null) lens.Source = texture;

        Vector4 Sample(Vector2 point)
        {
            float y = GlassLens.Sat(.5f + (halfRail - MathF.Abs(point.Y)) * 2);
            if (y == 0) return Vector4.Zero;
            float location = x + point.X;
            int low = 0, high = slices.Length;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (slices[middle].End < location - .5f) low = middle + 1;
                else high = middle;
            }
            if (low == slices.Length) return Vector4.Zero;
            var slice = slices[low];
            float coverage = .74f * y * GlassLens.Sat(.5f + MathF.Min(location - slice.Start, slice.End - location) * 2);
            return new(slice.Color * coverage, coverage);
        }
    }

    void Animate(bool visible)
    {
        bool animate = settings.AnimationsEnabled;
        var duration = TimeSpan.FromMilliseconds(visible ? 155 : 135);
        lens.OpacityTransition = animate ? new ScalarTransition { Duration = duration } : null;
        lens.ScaleTransition = animate ? new Vector3Transition { Duration = duration } : null;
        lens.Scale = visible ? Vector3.One : new(.74f, .67f, 1);
        lens.Opacity = visible ? 1 : 0;
    }
}
