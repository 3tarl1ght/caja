namespace Caja.Windows;

// Cards carry the same in-app backdrop as the controls, with a quieter rim.
internal static class CardSurface
{
    internal const int Halo = 8;
    internal static Grid Wrap(UIElement child, Thickness padding, double radius = 22)
    {
        var surface = new Grid
        {
            Background = ControlGlass.Backdrop(Night, card: true),
            BorderBrush = ControlGlass.CardRim(),
            BorderThickness = new(1),
            CornerRadius = new(radius),
            Shadow = new ThemeShadow(),
            Translation = new(0, 0, 7)
        };
        surface.Children.Add(new Border
        {
            CornerRadius = new(radius - 1), Margin = new(1),
            Background = ControlGlass.CornerReflection(),
            BorderBrush = ControlGlass.CardInset(), BorderThickness = new(1, 1, 1, 2),
            IsHitTestVisible = false
        });
        surface.Children.Add(new Border
        {
            Padding = new(padding.Left - 1, padding.Top - 1, padding.Right - 1, padding.Bottom - 1),
            Child = child
        });
        return surface;
    }
}
