namespace Caja.Windows;

internal sealed partial class MainWindow
{
    sealed record PlanColor(string Id, string Label, string Light, string Dark)
    {
        public string Hex => Night ? Dark : Light;
    }

    static readonly PlanColor[] planPalette =
    [
        new("coral", "珊瑚红", "DB656D", "F38890"),
        new("tangerine", "蜜橙", "D47D32", "F3A661"),
        new("amber", "琥珀黄", "B78A20", "E6B852"),
        new("mint", "薄荷绿", "369B78", "69CBA4"),
        new("lagoon", "湖水青", "2E929F", "64C6D1"),
        new("sky", "晴空蓝", "5188DA", "82B1F5"),
        new("iris", "鸢尾紫", "8667CF", "B49CF1"),
        new("rose", "玫瑰粉", "CE6099", "EE91C2")
    ];

    static readonly int[] automaticTaskColors = [5, 1, 6, 0, 4, 7, 2];
    static PlanColor AutomaticFocus => planPalette[6];
    static PlanColor AutomaticRest => planPalette[3];
    static PlanColor AutomaticTask(int index) => planPalette[automaticTaskColors[index % automaticTaskColors.Length]];

    static PlanColor ResolvePlanColor(string? value, PlanColor automatic)
    {
        if (HexColorEditor.Normalize(value) is { } hex) return new(hex, hex, hex[1..], hex[1..]);
        return Array.Find(planPalette, color => color.Id == value) ?? automatic;
    }

    sealed class PlanColors
    {
        readonly Dictionary<string, PlanColor> byTask = new(StringComparer.Ordinal);
        public PlanColor FreeFocus { get; }
        public PlanColor Rest { get; }
        public PlanColor[] Tasks { get; }

        public PlanColors(Plan plan)
        {
            FreeFocus = ResolvePlanColor(plan.FreeFocusColor, AutomaticFocus);
            Rest = ResolvePlanColor(plan.RestColor, AutomaticRest);
            Tasks = new PlanColor[plan.Tasks.Length];
            for (int i = 0; i < Tasks.Length; i++)
            {
                var task = plan.Tasks[i];
                Tasks[i] = ResolvePlanColor(task.Color, AutomaticTask(i));
                byTask.TryAdd(task.Id, Tasks[i]);
            }
        }

        public string ForPhase(Phase phase) => phase.Type switch
        {
            "work" => byTask.GetValueOrDefault(phase.Id, FreeFocus).Hex,
            "skip" => Line,
            _ => Rest.Hex
        };
    }

    static Border PlanColorDot(string hex, double size = 8)
    {
        var dot = Dot(hex, size);
        dot.BorderThickness = new(1);
        dot.BorderBrush = BrushOf(Ink, 36);
        return dot;
    }

    static Button PlanColorButton(string label, PlanColor color, Action click, bool compact = false)
    {
        string name = label + "颜色";
        var swatch = PlanColorDot(color.Hex, 11);
        UIElement content = compact ? swatch : RowOf(7, swatch, Txt(label, 13, Ink, true));
        var button = Hit(content, click, name, glassAtRest: true);
        button.MinWidth = 32;
        button.MinHeight = 32;
        button.CornerRadius = new(16);
        if (!compact) button.Padding = new(10, 0, 12, 0);
        AutomationProperties.SetItemStatus(button, color.Label);
        ToolTipService.SetToolTip(button, $"{name} · {color.Label}");
        return button;
    }

    async void EditPlanColor(DateOnly date, string title, string? configured, PlanColor automatic, Func<Plan, string?, Plan> apply)
    {
        var initial = ResolvePlanColor(configured, automatic);
        string? selected = configured;
        var check = Glyph("check", 13, Tint);
        var reset = new Button
        {
            Content = RowOf(6, check, Txt("自动配色", 13, Ink, true)),
            CornerRadius = new(18), Padding = new(12, 7, 12, 7),
            MinHeight = 36, VerticalAlignment = VerticalAlignment.Bottom
        };
        AutomationProperties.SetName(reset, "自动配色");
        ControlGlass.Attach(reset, true);
        var editor = new HexColorEditor("#" + initial.Hex, reset);
        var dialog = Dialog(title + "颜色", editor.View);

        void PaintSelection()
        {
            bool isAutomatic = editor.IsValid && selected == null;
            check.Opacity = isAutomatic ? 1 : 0;
            AutomationProperties.SetItemStatus(reset, isAutomatic ? "已选择" : "");
            dialog.IsPrimaryButtonEnabled = editor.IsValid;
        }

        editor.Changed += () =>
        {
            if (editor.IsValid) selected = editor.Hex;
            PaintSelection();
        };
        reset.Click += (_, _) =>
        {
            selected = null;
            editor.SetHex("#" + automatic.Hex);
            PaintSelection();
        };
        PaintSelection();
        if (await Show(dialog) && app.Date == date && selected != configured)
            app.Update(apply(app.Plan, selected));
    }
}
