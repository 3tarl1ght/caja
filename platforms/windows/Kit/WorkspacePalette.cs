using global::Windows.UI;

namespace Caja.Windows;

internal sealed record WorkspaceGradient(string Start, string End)
{
    public const string Key = "custom";

    public WorkspaceGradient? Normalize()
    {
        string? start = HexColorEditor.Normalize(Start);
        string? end = HexColorEditor.Normalize(End);
        return start == null || end == null ? null : new(start, end);
    }

    public Brush Background(bool dark)
    {
        var gradient = WorkspacePalette.Gradient();
        gradient.GradientStops.Add(new() { Color = Tone(Start, dark) });
        gradient.GradientStops.Add(new() { Offset = 1, Color = Tone(End, dark) });
        return gradient;
    }

    static Color Tone(string hex, bool dark)
    {
        var color = Rgb(hex[1..]);
        // Keep the saved colors exact. Only the window backdrop is tinted
        // where necessary for the current light or dark chrome.
        static double Linear(byte channel)
        {
            double value = channel / 255d;
            return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
        }
        double r = Linear(color.R), g = Linear(color.G), b = Linear(color.B);
        double luminance = .2126 * r + .7152 * g + .0722 * b;
        double limit = dark ? .038 : .82;
        if (dark ? luminance <= limit : luminance >= limit) return color;
        double neutral = dark ? 0 : 1;
        double mix = (limit - luminance) / (neutral - luminance);
        byte Channel(double channel)
        {
            double value = channel + (neutral - channel) * mix;
            double encoded = value <= .0031308 ? 12.92 * value : 1.055 * Math.Pow(value, 1 / 2.4) - .055;
            return (byte)Math.Round(255 * encoded);
        }
        return Color.FromArgb(255, Channel(r), Channel(g), Channel(b));
    }
}

internal sealed record WorkspacePalette(string Key, string Name,
    (string Start, string Center, string End) Light, (string Start, string Center, string End) Dark)
{
    internal const string SurfaceResource = "CajaWorkspaceSurface";

    internal static readonly WorkspacePalette[] Options =
    [
        new("mist", "雾蓝", ("E5EDF6", "F7F9FC", "EBEFF8"), ("26323F", "1B2028", "252939")),
        new("rose", "烟粉", ("F4E7E5", "FCF8F8", "EEEAF4"), ("3A2B30", "241E25", "302A38")),
        new("sage", "灰绿", ("E5EFE7", "F7FAF7", "EBEFF0"), ("26352F", "1B2422", "252D33")),
        new("lilac", "灰紫", ("EEE8F5", "FBF8FC", "EBF0F6"), ("332C40", "22202D", "272F39")),
        new("neutral", "中性灰", ("F7F7F8", "F7F7F8", "F7F7F8"), ("19191B", "19191B", "19191B"))
    ];

    internal static WorkspacePalette Find(string? key) => Options.FirstOrDefault(option => option.Key == key) ?? Options[0];

    internal static LinearGradientBrush Gradient() => new() { StartPoint = new(0, .05), EndPoint = new(1, .84) };

    internal static Color? Behind(FrameworkElement element)
    {
        if (element.XamlRoot?.Content is not FrameworkElement root ||
            !root.Resources.TryGetValue(SurfaceResource, out var resource)) return null;
        if (resource is SolidColorBrush solid) return solid.Color;
        if (resource is not LinearGradientBrush gradient ||
            root.ActualWidth <= 0 || root.ActualHeight <= 0 || gradient.GradientStops.Count < 2) return null;

        var midpoint = element.TransformToVisual(root).TransformPoint(new(element.ActualWidth / 2, element.ActualHeight / 2));
        double dx = gradient.EndPoint.X - gradient.StartPoint.X, dy = gradient.EndPoint.Y - gradient.StartPoint.Y;
        double position = Math.Clamp(((midpoint.X / root.ActualWidth - gradient.StartPoint.X) * dx +
            (midpoint.Y / root.ActualHeight - gradient.StartPoint.Y) * dy) / (dx * dx + dy * dy), 0, 1);
        var stops = gradient.GradientStops;
        for (int i = 1; i < stops.Count; i++)
        {
            if (position > stops[i].Offset) continue;
            var a = stops[i - 1];
            var b = stops[i];
            double weight = (position - a.Offset) / (b.Offset - a.Offset);
            byte Mix(byte x, byte y) => (byte)Math.Round(x + (y - x) * weight);
            return Color.FromArgb(255, Mix(a.Color.R, b.Color.R), Mix(a.Color.G, b.Color.G), Mix(a.Color.B, b.Color.B));
        }
        return stops[^1].Color;
    }

    internal Brush Background(bool dark, bool preview = false)
    {
        if (Key == "neutral") return BrushOf(dark ? (preview ? "303034" : Dark.Center) : (preview ? "EDEDEF" : Light.Center));
        var (start, center, end) = dark ? Dark : Light;
        var gradient = Gradient();
        gradient.GradientStops.Add(new() { Color = Rgb(start) });
        gradient.GradientStops.Add(new() { Offset = .53, Color = Rgb(center) });
        gradient.GradientStops.Add(new() { Offset = 1, Color = Rgb(end) });
        return gradient;
    }

}
