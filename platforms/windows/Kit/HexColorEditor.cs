namespace Caja.Windows;

internal sealed class HexColorEditor
{
    readonly ColorPicker picker;
    readonly TextBox field;
    readonly TextBlock error;
    public string Hex { get; private set; }
    public bool IsValid { get; private set; } = true;
    public FrameworkElement View { get; }
    public event Action? Changed;

    public HexColorEditor(string hex, UIElement? action = null)
    {
        Hex = hex;
        picker = new ColorPicker
        {
            Color = Rgb(hex[1..]),
            ColorSpectrumShape = ColorSpectrumShape.Box,
            ColorSpectrumComponents = ColorSpectrumComponents.SaturationValue,
            IsAlphaEnabled = false,
            IsMoreButtonVisible = false,
            IsColorChannelTextInputVisible = false,
            IsHexInputVisible = false,
            CornerRadius = new(13),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(picker, "取色色板");
        field = Field("#RRGGBB", hex, 32);
        AutomationProperties.SetName(field, "十六进制颜色");
        error = Txt("请输入 6 位十六进制颜色，例如 #2E929F。", 12, Night ? "FF9B89" : "C13323", wrap: true);
        error.Visibility = Visibility.Collapsed;
        var input = Col(4, Txt("HEX", 12, Muted, true), field);
        View = Col(8, picker, action == null ? input : Split(input, action), error);
        View.Width = 312;
        View.HorizontalAlignment = HorizontalAlignment.Center;

        picker.ColorChanged += (_, _) =>
        {
            var color = picker.Color;
            string chosen = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
            if (chosen == Hex) return;
            SetHex(chosen);
            Changed?.Invoke();
        };
        field.TextChanged += (_, _) =>
        {
            string? valid = Normalize(field.Text);
            if (valid == Hex && IsValid) return;
            if (valid == null) SetValidity(false);
            else
            {
                Hex = valid;
                SetValidity(true);
                SetPicker(valid);
            }
            Changed?.Invoke();
        };
    }

    public static string? Normalize(string? value)
    {
        if (value == null) return null;
        string hex = value.Trim();
        if (hex.StartsWith('#')) hex = hex[1..];
        return hex.Length == 6 && hex.All(char.IsAsciiHexDigit) ? "#" + hex.ToUpperInvariant() : null;
    }

    public void SetHex(string hex)
    {
        Hex = hex;
        SetValidity(true);
        if (field.Text != hex) field.Text = hex;
        SetPicker(hex);
    }

    void SetPicker(string hex)
    {
        var color = Rgb(hex[1..]);
        if (picker.Color != color) picker.Color = color;
    }

    void SetValidity(bool valid)
    {
        IsValid = valid;
        error.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;
    }
}
