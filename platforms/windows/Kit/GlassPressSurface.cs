using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

namespace Caja.Windows;

public sealed partial class GlassPressSurface : Grid
{
    readonly PointerEventHandler pressed, moved, ended;
    ButtonBase? button;
    FrameworkElement? material;
    LocalGlassWarp? warp;
    uint? pointer;

    public GlassPressSurface()
    {
        IsHitTestVisible = false;
        pressed = Press;
        moved = Move;
        ended = End;
        Loaded += Connect;
        Unloaded += Disconnect;
    }

    void Connect(object sender, RoutedEventArgs e)
    {
        if (button != null || Children.FirstOrDefault() is not FrameworkElement visual) return;
        for (var parent = VisualTreeHelper.GetParent(this); parent != null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is not ButtonBase owner) continue;
            button = owner;
            material = visual;
            if (warp == null)
            {
                // Keep the same overflow as the live glass rim and shadow.
                var canvas = new Canvas { Margin = visual.Margin };
                Children.Add(canvas);
                var inset = (float)Math.Max(0, -visual.Margin.Left);
                warp = new LocalGlassWarp(visual, canvas, 27,
                    (width, height) => Fallback(owner, width, height, inset), preserveCoverage: true);
            }
            owner.AddHandler(PointerPressedEvent, pressed, true);
            owner.AddHandler(PointerMovedEvent, moved, true);
            owner.AddHandler(PointerReleasedEvent, ended, true);
            owner.AddHandler(PointerCanceledEvent, ended, true);
            owner.AddHandler(PointerCaptureLostEvent, ended, true);
            owner.IsEnabledChanged += EnabledChanged;
            break;
        }
    }

    void Disconnect(object sender, RoutedEventArgs e)
    {
        if (button == null) return;
        button.RemoveHandler(PointerPressedEvent, pressed);
        button.RemoveHandler(PointerMovedEvent, moved);
        button.RemoveHandler(PointerReleasedEvent, ended);
        button.RemoveHandler(PointerCanceledEvent, ended);
        button.RemoveHandler(PointerCaptureLostEvent, ended);
        button.IsEnabledChanged -= EnabledChanged;
        button = null;
        material = null;
        pointer = null;
        warp?.Clear();
    }

    void Press(object sender, PointerRoutedEventArgs e)
    {
        if (button is not { IsEnabled: true } || pointer != null || !LocalGlassWarp.Enabled) return;
        var point = e.GetCurrentPoint(material);
        if (!point.Properties.IsLeftButtonPressed) return;
        pointer = e.Pointer.PointerId;
        warp?.Press(point.Position);
    }

    void Move(object sender, PointerRoutedEventArgs e)
    {
        if (pointer != e.Pointer.PointerId) return;
        var point = e.GetCurrentPoint(material);
        if (point.Properties.IsLeftButtonPressed) warp?.Move(point.Position);
        else End(sender, e);
    }

    void End(object sender, PointerRoutedEventArgs e)
    {
        if (pointer != e.Pointer.PointerId) return;
        pointer = null;
        warp?.Release();
    }

    void EnabledChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (button?.IsEnabled != false) return;
        pointer = null;
        warp?.Clear();
    }

    // Some popup hosts can't supply a XAML snapshot. Reconstruct the single
    // glass surface in that case, using the control's color and corner radius.
    static byte[] Fallback(ButtonBase button, float width, float height, float inset)
    {
        int w = (int)Math.Ceiling(width * 2), h = (int)Math.Ceiling(height * 2);
        var pixels = new byte[4 * w * h];
        bool dark = button.ActualTheme == ElementTheme.Dark;
        var tint = button.Background is SolidColorBrush { Color.A: > 25 } solid
            ? solid.Color : Rgb(dark ? "3A4048" : "F4F8FD");
        float innerWidth = width - 2 * inset, innerHeight = height - 2 * inset;
        float radius = Math.Min((float)button.CornerRadius.TopLeft, Math.Min(innerWidth, innerHeight) / 2);
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            double edge = ControlGlass.Distance((x + .5) * width / w - inset, (y + .5) * height / h - inset,
                innerWidth, innerHeight, radius);
            double coverage = Math.Clamp(.5 + edge * 2, 0, 1);
            double lip = Math.Exp(-Math.Pow((edge - .6) / .85, 2));
            double alpha = coverage * ((dark ? .55 : .38) + .24 * lip);
            if (edge < 0) alpha += (1 - coverage) * .09 * Math.Exp(-edge * edge / 6);
            int i = (y * w + x) * 4;
            pixels[i] = (byte)((tint.B + (255 - tint.B) * lip * .36) * alpha);
            pixels[i + 1] = (byte)((tint.G + (255 - tint.G) * lip * .36) * alpha);
            pixels[i + 2] = (byte)((tint.R + (255 - tint.R) * lip * .36) * alpha);
            pixels[i + 3] = (byte)(255 * alpha);
        }
        return pixels;
    }
}
