using global::Windows.System;
using WeekDay = global::Windows.Globalization.DayOfWeek;

namespace Caja.Windows;

internal sealed class CajaDateChangedEventArgs(DateTimeOffset? oldDate, DateTimeOffset? newDate) : EventArgs
{
    public DateTimeOffset? OldDate { get; } = oldDate;
    public DateTimeOffset? NewDate { get; } = newDate;
}

internal sealed partial class CajaDate : CajaPicker
{
    enum Level { Days, Months, Years }
    DateTimeOffset? date;
    public DateTimeOffset MinDate { get; set; } = new(1900, 1, 1, 0, 0, 0, TimeSpan.Zero);
    public DateTimeOffset MaxDate { get; set; } = new(2200, 12, 31, 23, 59, 59, TimeSpan.Zero);
    public WeekDay FirstDayOfWeek { get; set; } = WeekDay.Monday;
    public string DateFormat { get; set; } = "year month day";
    public event EventHandler<CajaDateChangedEventArgs>? DateChanged;
    public DateTimeOffset? Date
    {
        get => date;
        set
        {
            if (date?.Date == value?.Date) return;
            var old = date;
            string previous = Value;
            date = value;
            Caption.Text = value?.ToString(DateFormat == "year month day" ? "yyyy年M月d日" : "yyyy-MM-dd") ?? "选择日期";
            ValueChanged(previous);
            DateChanged?.Invoke(this, new(old, value));
        }
    }
    public CajaDate() : base(CalendarMark()) => Caption.Text = "选择日期";

    static Grid CalendarMark()
    {
        var grid = new Grid { Width = 15, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        var color = BrushOf(Tint);
        grid.Children.Add(new Border { BorderBrush = color, BorderThickness = new(1.4), CornerRadius = new(3.5), Margin = new(0, 2, 0, 0) });
        grid.Children.Add(new Border { Height = 1.3, Background = color, Margin = new(1, 6, 1, 0), VerticalAlignment = VerticalAlignment.Top });
        foreach (int x in new[] { 4, 10 })
            grid.Children.Add(new Border { Height = 5, Width = 1.5, Background = color, CornerRadius = new(1),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new(x, 0, 0, 0) });
        return grid;
    }

    protected override bool HandleKey(VirtualKey key)
    {
        if (key is not (VirtualKey.Down or VirtualKey.Up)) return false;
        Open();
        return true;
    }

    protected override (FrameworkElement Body, Button Initial) Menu()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var selected = date is { } value ? DateOnly.FromDateTime(value.Date) : today;
        var min = DateOnly.FromDateTime(MinDate.Date);
        var max = DateOnly.FromDateTime(MaxDate.Date);
        DateOnly Clamp(DateOnly d) => d < min ? min : d > max ? max : d;
        var cursor = Clamp(selected);
        var level = Level.Days;
        var panel = new Border { Width = 280, Padding = new(9, 8, 9, 7) };
        var page = new Border();
        var go = Btn("回到今天", () => Commit(today), plain: true);
        go.IsEnabled = today >= min && today <= max;
        var cancel = Btn("取消", Close, plain: true);
        go.UseSystemFocusVisuals = cancel.UseSystemFocusVisuals = false;
        panel.Child = Col(5, page, Rule(), Split(go, cancel));
        Button active = null!;

        void Commit(DateOnly day)
        {
            Close();
            // Local noon remains on the selected date across daylight-saving changes.
            Date = new DateTimeOffset(day.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Local));
        }

        void Show(DateOnly day, Level next, FocusState focus = FocusState.Programmatic)
        {
            cursor = Clamp(day);
            level = next;
            // Keep focus inside the flyout while replacing the old calendar grid.
            if (page.Child != null) cancel.Focus(FocusState.Programmatic);
            Render();
            if (focus != FocusState.Unfocused)
            {
                var target = active;
                if (target.IsLoaded) target.Focus(focus);
                else target.Loaded += (_, _) => target.Focus(focus);
            }
        }

        int WeekOffset(DateOnly d) => ((int)d.DayOfWeek - (int)FirstDayOfWeek + 7) % 7;
        int FirstYear() => cursor.Year - (cursor.Year - min.Year) % 12;
        DateOnly Page(int direction) => level switch
        {
            Level.Days => cursor.AddMonths(direction),
            Level.Months => cursor.AddYears(direction),
            _ => cursor.AddYears(12 * direction)
        };
        DateOnly Step(int count) => level switch
        {
            Level.Days => cursor.AddDays(count),
            Level.Months => cursor.AddMonths(count),
            _ => cursor.AddYears(count)
        };
        void Render()
        {
            bool days = level == Level.Days;
            bool years = level == Level.Years;
            int firstYear = FirstYear();
            int lastYear = Math.Min(max.Year, firstYear + 11);
            int columns = days ? 7 : 4;
            var first = new DateOnly(cursor.Year, cursor.Month, 1);
            var start = first.AddDays(-WeekOffset(first));
            var title = days ? $"{cursor.Year} 年 {cursor.Month} 月" : years ? $"{firstYear} – {lastYear}" : $"{cursor.Year} 年";
            var up = Tile(Split(Txt(title, 15, Ink, true), Glyph("down", 13, Muted), gap: 6), title,
                () => Show(cursor, days ? Level.Months : Level.Years));
            up.HorizontalAlignment = HorizontalAlignment.Left;
            up.Padding = new(7, 4, 7, 5);
            var unit = days ? "月" : years ? "组" : "年";
            Button Arrow(int delta)
            {
                var arrow = IconBtn(delta < 0 ? "left" : "right", (delta < 0 ? "上一" : "下一") + unit,
                    () => Show(Page(delta), level), Muted, 15);
                arrow.UseSystemFocusVisuals = false;
                var next = Clamp(Page(delta));
                arrow.IsEnabled = days ? next.Month != cursor.Month || next.Year != cursor.Year :
                    years ? next.Year < firstYear || next.Year > lastYear : next.Year != cursor.Year;
                return arrow;
            }
            var top = Split(years ? Txt("  " + title, 15, Ink, true) : up, RowOf(3, Arrow(-1), Arrow(1)));
            var grid = new Grid { Height = 225, RowSpacing = 2, ColumnSpacing = 2 };
            for (int i = 0; i < columns; i++) grid.ColumnDefinitions.Add(new());
            if (days)
            {
                grid.RowDefinitions.Add(new() { Height = new GridLength(23) });
                for (int i = 0; i < 7; i++)
                {
                    var label = Txt("日一二三四五六"[((int)FirstDayOfWeek + i) % 7].ToString(), 12, Muted);
                    label.HorizontalAlignment = HorizontalAlignment.Center;
                    Grid.SetColumn(label, i);
                    grid.Children.Add(label);
                }
            }
            for (int i = 0; i < (days ? 6 : 3); i++) grid.RowDefinitions.Add(new());
            for (int i = 0; i < (days ? 42 : 12); i++)
            {
                if (years && firstYear + i > lastYear) break;
                var day = days ? start.AddDays(i) : years ? new DateOnly(firstYear + i, 1, 1) : new DateOnly(cursor.Year, i + 1, 1);
                var end = days ? day : years ? day.AddYears(1).AddDays(-1) : day.AddMonths(1).AddDays(-1);
                bool current = selected >= day && selected <= end;
                bool now = today >= day && today <= end;
                string label = days ? day.Day.ToString() : years ? day.Year.ToString() : $"{day.Month} 月";
                string name = days ? day.ToString("yyyy年M月d日") : years ? $"{day.Year} 年" : $"{day.Year} 年 {day.Month} 月";
                var color = current || now ? Tint : days && day.Month != cursor.Month ? Muted : Ink;
                var number = Txt(label, days ? 13 : 14, color, current || now);
                number.HorizontalAlignment = HorizontalAlignment.Center;
                var cell = Tile(number, name, () =>
                {
                    if (days) Commit(day);
                    else if (years) Show(cursor.AddYears(day.Year - cursor.Year), Level.Months);
                    else Show(cursor.AddMonths(day.Month - cursor.Month), Level.Days);
                }, current);
                cell.CornerRadius = new(days ? 16 : 13);
                cell.MinWidth = cell.MinHeight = 0;
                cell.VerticalAlignment = VerticalAlignment.Stretch;
                cell.IsEnabled = day <= max && end >= min;
                if (now)
                {
                    var outline = BrushOf(Ink, 100);
                    cell.Resources["ButtonBorderBrushPointerOver"] = BrushOf(Ink, 153);
                    cell.BorderBrush = outline;
                    cell.GotFocus += (_, _) => { if (cell.FocusState != FocusState.Keyboard) cell.BorderBrush = outline; };
                    cell.LostFocus += (_, _) => cell.BorderBrush = outline;
                    AutomationProperties.SetHelpText(cell, "今天");
                }
                cell.IsTabStop = cursor >= day && cursor <= end;
                if (cell.IsTabStop) active = cell;
                cell.GotFocus += (_, _) =>
                {
                    if (cursor < day || cursor > end) cursor = Clamp(day);
                };
                cell.PreviewKeyDown += (_, e) =>
                {
                    DateOnly? move = e.Key switch
                    {
                        VirtualKey.Left => Step(-1), VirtualKey.Right => Step(1),
                        VirtualKey.Up => Step(-columns), VirtualKey.Down => Step(columns),
                        VirtualKey.PageUp => Page(-1), VirtualKey.PageDown => Page(1),
                        VirtualKey.Home => days ? cursor.AddDays(-WeekOffset(cursor)) : years ? new(firstYear, 1, 1) : new(cursor.Year, 1, 1),
                        VirtualKey.End => days ? cursor.AddDays(6 - WeekOffset(cursor)) : years ? new(lastYear, 1, 1) : new(cursor.Year, 12, 1),
                        _ => null
                    };
                    if (move == null) return;
                    e.Handled = true;
                    Show(move.Value, level, FocusState.Keyboard);
                };
                Grid.SetRow(cell, i / columns + (days ? 1 : 0));
                Grid.SetColumn(cell, i % columns);
                grid.Children.Add(cell);
            }
            page.Child = Col(5, top, grid);
        }
        Show(cursor, level, FocusState.Unfocused);
        return (panel, active);
    }
}
