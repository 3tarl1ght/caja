namespace Caja.Windows;

// Cards stay opaque. Only the smaller controls have optical feedback.
internal static class CardSurface
{
    internal const int Halo = 8;
    internal static Grid Wrap(UIElement child, Thickness padding)
    {
        var surface = new Grid
        {
            Background = BrushOf(Paper),
            BorderBrush = BrushOf(Night ? "414144" : "E4E4E5"),
            BorderThickness = new(1),
            CornerRadius = new(22),
            Shadow = new ThemeShadow(),
            Translation = new(0, 0, 5),
            Padding = new(padding.Left - 1, padding.Top - 1, padding.Right - 1, padding.Bottom - 1)
        };
        surface.Children.Add(child);
        return surface;
    }
}
