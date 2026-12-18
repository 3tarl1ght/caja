global using Caja.Local;
global using Microsoft.UI.Xaml;
global using Microsoft.UI.Xaml.Controls;
global using Microsoft.UI.Xaml.Media;
global using Microsoft.UI.Xaml.Automation;
global using static Caja.Windows.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Media.Animation;
using global::Windows.UI.ViewManagement;
using global::Windows.UI;
namespace Caja.Windows;

internal static class UI
{
    internal static bool Night;
    internal const string Mint = "4D9784", Orange = "D49348", Violet = "9284AE";
    // Color is carried by data and state. Controls share an untinted surface.
    internal static string Accent => Night ? "8CBFFF" : "235EB6";
    internal static string RestBlue => Night ? "86BAFF" : "3F7DC9";
    internal static string Jade => Night ? "68CDAF" : "268568";
    internal static string Iris => Night ? "BAABEB" : "765CA9";
    internal static string Graphite => Night ? "E5E5E6" : "383A3E";
    internal static string Ink => Night ? "F5F5F5" : "19191B";
    internal static string Muted => Night ? "B6B6B9" : "68696C";
    internal static string Tint => Ink;
    internal static string Line => Night ? "414143" : "E7E7E8";
    internal static string Paper => Night ? "28282A" : "FFFFFF";
    internal static string WorkspaceColor => Night ? "19191B" : "F7F7F8";
    internal static string Soft => Night ? "343436" : "EEEEEF";
    internal static string Hover => Night ? "444446" : "E6E6E8";
    internal static Color Rgb(string hex, byte alpha = 255) => Color.FromArgb(alpha, Convert.ToByte(hex[..2], 16), Convert.ToByte(hex[2..4], 16), Convert.ToByte(hex[4..6], 16));
    internal static SolidColorBrush BrushOf(string color, byte alpha = 255) => new(Rgb(color, alpha));
    internal static TextBlock Txt(string text, double size = 14, string? color = null, bool bold = false, bool wrap = false)
    {
        var b = new TextBlock
        {
            Text = text,
            FontSize = size,
            Foreground = BrushOf(color ?? Ink),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap
        };
        if (bold) b.FontWeight = FontWeights.Bold;
        return b;
    }
    internal static FrameworkElement Glyph(string code, double size = 16, string? color = null) => IconKit.Icon(code, size, color ?? Tint);
    internal static void Enter(UIElement element, float offset, int milliseconds)
    {
        if (!new UISettings().AnimationsEnabled) return;
        // Use XAML transforms so the moving surface and its hit region share
        // the same coordinates, even when the surface carries a ThemeShadow.
        var duration = new Duration(TimeSpan.FromMilliseconds(milliseconds));
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        var fade = new DoubleAnimation { From = 0, To = element.Opacity, Duration = duration, EasingFunction = easing };
        Storyboard.SetTarget(fade, element);
        Storyboard.SetTargetProperty(fade, nameof(UIElement.Opacity));
        var storyboard = new Storyboard { FillBehavior = FillBehavior.Stop };
        storyboard.Children.Add(fade);
        if (offset != 0)
        {
            var translate = new TranslateTransform();
            element.RenderTransform = translate;
            var slide = new DoubleAnimation { From = offset, To = 0, Duration = duration, EasingFunction = easing };
            Storyboard.SetTarget(slide, translate);
            Storyboard.SetTargetProperty(slide, nameof(TranslateTransform.Y));
            storyboard.Children.Add(slide);
        }
        storyboard.Begin();
    }

    internal static StackPanel Col(double spacing, params UIElement[] items)
    {
        var p = new StackPanel { Spacing = spacing }; foreach (var item in items) p.Children.Add(item); return p;
    }
    internal static StackPanel RowOf(double spacing, params UIElement[] items)
    {
        var p = Col(spacing, items); p.Orientation = Orientation.Horizontal; p.VerticalAlignment = VerticalAlignment.Center; return p;
    }
    internal static Grid Split(UIElement left, UIElement right, double? width = null, double gap = 10)
    {
        var g = new Grid { ColumnSpacing = gap };
        g.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new() { Width = width.HasValue ? new(width.Value) : GridLength.Auto });
        Grid.SetColumn((FrameworkElement)right, 1); g.Children.Add(left); g.Children.Add(right); return g;
    }
    internal static Grid Sections(UIElement top, UIElement rest, double gap = 18)
    {
        var g = new Grid { RowSpacing = gap };
        g.RowDefinitions.Add(new() { Height = GridLength.Auto });
        g.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow((FrameworkElement)rest, 1); g.Children.Add(top); g.Children.Add(rest); return g;
    }
    internal static Grid Halves(UIElement a, UIElement b, double gap = 20)
    {
        var g = Split(a, b, null, gap); g.ColumnDefinitions[1].Width = new(1, GridUnitType.Star); return g;
    }
    internal static Grid Card(UIElement child, double pad = 22) => CardSurface.Wrap(child, new Thickness(pad + 1));
    internal static ScrollViewer CardScroll(UIElement element)
    {
        // Leave enough space around the viewport to show the contact shadows.
        int h = CardSurface.Halo;
        var viewer = Scroll(new Border { Child = element, Padding = new Thickness(h) });
        viewer.Margin = new Thickness(-h);
        return viewer;
    }
    internal static Border Rule() => new() { Height = 1, Background = BrushOf(Line) };
    internal static Border Dot(string color, double size = 8) => new() { Background = BrushOf(color), Width = size, Height = size, CornerRadius = new(size / 2), VerticalAlignment = VerticalAlignment.Center };
    internal static ScrollViewer Scroll(UIElement element) => new() { Content = element, HorizontalScrollMode = ScrollMode.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    internal static Button Hit(UIElement content, Action click, string name, bool fill = false, bool glassAtRest = false)
    {
        var b = new Button
        {
            Content = content,
            Padding = new(0),
            Margin = new(0),
            BorderThickness = new(0),
            CornerRadius = new(10),
            Background = BrushOf(Paper, 0),
            HorizontalContentAlignment = fill ? HorizontalAlignment.Stretch : HorizontalAlignment.Center,
            HorizontalAlignment = fill ? HorizontalAlignment.Stretch : HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(b, name);
        b.Click += (_, _) => click();
        ControlGlass.Attach(b, glassAtRest);
        return b;
    }
    internal static Button Btn(string title, Action click, string? icon = null, bool primary = false, bool plain = false)
    {
        var fg = Ink;
        var label = Txt(title, 13, fg, true);
        var b = Hit(icon == null ? label : RowOf(7, Glyph(icon, 14, fg), label), click, title, glassAtRest: true);
        b.CornerRadius = new(18); b.Padding = new(plain ? 5 : 15, 7, plain ? 5 : 15, 8); b.MinHeight = 35;
        if (plain) { b.Padding = new(11, 6, 11, 7); b.MinHeight = 32; }
        return b;
    }
    internal static Button IconBtn(string icon, string title, Action click, string? color = null, double size = 16)
    {
        var b = Hit(Glyph(icon, size, color), click, title, glassAtRest: true); b.Width = 32; b.Height = 32; b.CornerRadius = new(16);
        ToolTipService.SetToolTip(b, title); return b;
    }
    internal static TextBox Field(string hint, string value = "", int max = 200) => new TextBox { PlaceholderText = hint, Text = value, MaxLength = max, CornerRadius = new(11), MinHeight = 36 }.WithMenu();
    internal static string ClockText(int sec) => sec >= 3600 ? $"{sec / 3600}:{sec / 60 % 60:D2}:{sec % 60:D2}" : $"{sec / 60:D2}:{sec % 60:D2}";
    internal static string TimeText(int min) => (min >= 1440 ? $"+{min / 1440} 天 " : "") + $"{min / 60 % 24:D2}:{min % 60:D2}";
    internal static string Duration(int minutes) => minutes >= 60 ? $"{minutes / 60} 小时" + (minutes % 60 == 0 ? "" : $" {minutes % 60} 分钟") : $"{minutes} 分钟";
}



