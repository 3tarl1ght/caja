using global::Windows.Foundation;
using System.Globalization;
using Microsoft.UI.Xaml.Input;

namespace Caja.Windows;

internal sealed partial class MainWindow
{
    sealed class TaskSchedule
    {
        readonly CajaChoice mode;
        readonly CajaDate date;
        readonly TextBox from, until;
        public FrameworkElement View { get; }
        public TimeSlot? Slot { get; private set; }
        public DateOnly? Date { get; private set; }

        public TaskSchedule(DateOnly? day, TimeSlot? slot)
        {
            mode = new CajaChoice { ItemsSource = new[] { "待安排", "全天", "指定时段" },
                SelectedIndex = day == null ? 0 : slot == null ? 1 : 2, Width = 130 };
            date = new CajaDate { Date = new DateTimeOffset((day ?? AppServices.Today).ToDateTime(TimeOnly.MinValue, DateTimeKind.Local)) };
            from = Field("09:00", TimeSlot.Format(slot?.Start ?? 540), 5);
            until = Field("09:30", TimeSlot.Format(slot?.End ?? 570), 5);
            AutomationProperties.SetName(mode, "安排方式");
            AutomationProperties.SetName(date, "待办日期");
            AutomationProperties.SetName(from, "开始时间");
            AutomationProperties.SetName(until, "结束时间");
            var hint = Txt("", 12, Muted);
            var times = Col(4, Halves(Col(3, Txt("开始时间", 12, Muted), from),
                Col(3, Txt("结束时间", 12, Muted), until), 12), hint);
            void Update()
            {
                date.Visibility = mode.SelectedIndex == 0 ? Visibility.Collapsed : Visibility.Visible;
                times.Visibility = mode.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
                hint.Text = TimeSlot.Parse(from.Text, until.Text)?.End >= 1440 ? "结束时间为次日" : "";
                hint.Visibility = hint.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            }
            mode.SelectionChanged += (_, _) => Update();
            from.TextChanged += (_, _) => Update();
            until.TextChanged += (_, _) => Update();
            Update();
            View = Col(6, Txt("日历计划", 13, Muted), Split(date, mode), times);
        }

        public bool Read()
        {
            Date = mode.SelectedIndex == 0 || date.Date == null ? null : DateOnly.FromDateTime(date.Date.Value.DateTime);
            Slot = mode.SelectedIndex == 2 ? TimeSlot.Parse(from.Text, until.Text) : null;
            return mode.SelectedIndex == 0 || Date.HasValue && (mode.SelectedIndex != 2 || Slot != null);
        }
    }

    static readonly string[] calendarModes = ["列表", "月历", "单日", "周视图"];
    static readonly CultureInfo zh = CultureInfo.GetCultureInfo("zh-CN");
    DateOnly calendarDay = AppServices.Today;
    int calendarMode = 3;
    bool showUnscheduled;
    double? calendarOffset;
    Action? updateCalendar;

    void SelectCalendar(DateOnly date, int mode)
    {
        calendarDay = date;
        calendarMode = mode;
        calendarOffset = null;
        Draw();
        UI.Enter(main.Child, 5, 145);
    }

    FrameworkElement CalendarPage()
    {
        var unscheduled = app.Tasks.Where(t => !t.Done && t.DueDate == null).OrderByDescending(t => t.Star).ToArray();
        var header = Header("日历计划", "",
            Btn(showUnscheduled ? "收起待安排" : $"待安排 {unscheduled.Length}", () => { showUnscheduled = !showUnscheduled; Draw(); }, "list"),
            Btn("新建待办", () => EditTask(seed: calendarDay), "plus", true));
        var picker = new CajaDate { Date = new DateTimeOffset(calendarDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local)), Width = 158 };
        picker.DateChanged += (_, e) =>
        {
            if (e.NewDate is { } d && DateOnly.FromDateTime(d.DateTime) != calendarDay)
                SelectCalendar(DateOnly.FromDateTime(d.DateTime), calendarMode);
        };
        var modes = new CajaChoice { ItemsSource = calendarModes, SelectedIndex = calendarMode, Width = 110 };
        AutomationProperties.SetName(modes, "日历视图");
        modes.SelectionChanged += (_, _) => SelectCalendar(calendarDay, modes.SelectedIndex);
        void Move(int step)
        {
            var date = calendarMode == 1 ? calendarDay.AddMonths(step) : calendarDay.AddDays(calendarMode == 2 ? step : step * 7);
            if (date.Year is >= 1900 and <= 2200) SelectCalendar(date, calendarMode);
        }
        var options = Split(RowOf(7, IconBtn("left", "上一段日期", () => Move(-1)), picker,
            IconBtn("right", "下一段日期", () => Move(1)), Btn("今天", () => SelectCalendar(AppServices.Today, calendarMode))), modes);
        var origin = calendarMode == 3 ? calendarDay.AddDays(-(((int)calendarDay.DayOfWeek + 6) % 7)) : calendarDay;
        var days = Enumerable.Range(0, calendarMode == 2 ? 1 : 7).Select(i => origin.AddDays(i)).ToArray();
        FrameworkElement view = calendarMode switch
        {
            0 => CalendarList(days),
            1 => CalendarMonth(),
            _ => CalendarTime(days)
        };
        if (showUnscheduled)
        {
            var pool = Col(8);
            if (unscheduled.Length == 0) pool.Children.Add(Txt("暂无待安排事项", 13, Muted));
            foreach (var task in unscheduled) pool.Children.Add(CalendarEntry(task, false));
            var sidebar = Card(Sections(Col(5, Txt("待安排", 16, Ink, true), Txt("拖到日期或时段，点击编辑", 12, Muted, wrap: true)), Scroll(pool), 10), 13);
            view = Split(view, sidebar, 186, 12);
        }
        return Sections(header, Sections(options, view, 14), 14);
    }

    async void ScheduleAt(DateOnly day, int? start)
    {
        var tasks = app.Tasks.Where(t => !t.Done).OrderBy(t => t.DueDate).ThenBy(t => t.Title).ToArray();
        TimeSlot? slot = start.HasValue ? new(start.Value, start.Value + 30) : null;
        TodoItem? task = null;
        if (tasks.Length > 0)
        {
            var choices = new CajaChoice { ItemsSource = new[] { "新建待办" }.Concat(tasks.Select(t =>
                $"{t.Title}    {t.DueDate?.ToString("M月d日") ?? "待安排"} {t.Slot?.Label}")), SelectedIndex = 0 };
            AutomationProperties.SetName(choices, "选择待办");
            if (!await Show(Dialog("安排待办", Col(12, Txt($"{day:M月d日}  {slot?.Label ?? "全天"}", 15, Ink, true),
                choices, Txt("也可选择已有待办，保存后将更新它的安排。", 13, Muted)), "继续"))) return;
            if (choices.SelectedIndex > 0) task = tasks[choices.SelectedIndex - 1];
        }
        EditTask(task, seed: day, seededSlot: slot);
    }

    FrameworkElement CalendarEntry(TodoItem task, bool compact, bool timed = false)
    {
        var color = task.Category.Length == 0 ? Accent : Shade(task.Category);
        var text = Txt(task.Title, compact ? 12 : 14, task.Done ? Muted : Ink, !task.Done);
        if (task.Done) text.TextDecorations = global::Windows.UI.Text.TextDecorations.Strikethrough;
        var label = Col(1, text);
        string time = task.Slot?.Label ?? (task.DueDate == null ? "待安排" : "全天");
        if (!compact || timed) label.Children.Add(Txt(time, 11, Muted));
        var check = Check(task);
        if (compact) check.Width = check.Height = 24;
        bool moving = false;
        var edit = Hit(label, () => { if (!moving) EditTask(task); }, "编辑 " + task.Title, true);
        edit.Padding = new(1);
        edit.VerticalAlignment = VerticalAlignment.Stretch;
        var row = Split(edit, check, null, 1);
        if (compact)
        {
            row.SizeChanged += (_, e) =>
            {
                bool narrow = e.NewSize.Width < 78;
                check.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
                if (timed) label.Children[1].Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
                text.TextWrapping = narrow && timed ? TextWrapping.Wrap : TextWrapping.NoWrap;
                text.MaxLines = narrow && timed ? 3 : 1;
            };
        }
        var entry = new Border
        {
            CornerRadius = new(8), Background = BrushOf(color, task.Done ? (byte)14 : Night ? (byte)58 : (byte)31),
            BorderBrush = BrushOf(color), BorderThickness = new(3, 0, 0, 0), Child = row,
            Padding = compact ? new(2, 0, 0, 0) : new(7, 5, 4, 5)
        };
        ToolTipService.SetToolTip(entry, $"{task.Title}   {time}   {task.Category}");
        Point? pressed = null;
        void Reset()
        {
            if (moving) notice.Visibility = Visibility.Collapsed;
            pressed = null;
            moving = false;
            entry.Opacity = 1;
        }
        TodoItem? Destination(PointerRoutedEventArgs args)
        {
            var point = args.GetCurrentPoint(root).Position;
            foreach (var element in VisualTreeHelper.FindElementsInHostCoordinates(point, root))
            {
                if (element is not FrameworkElement target || !calendarTargets.TryGetValue(target, out var slot)) continue;
                var current = app.Tasks.FirstOrDefault(t => t.Id == task.Id);
                return current == null ? null : slot(current, args.GetCurrentPoint(target).Position.Y);
            }
            return null;
        }
        edit.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, args) =>
        {
            Reset();
            var point = args.GetCurrentPoint(root);
            if (point.Properties.IsLeftButtonPressed) pressed = point.Position;
        }), true);
        edit.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler((_, args) =>
        {
            if (pressed is not { } origin) return;
            var point = args.GetCurrentPoint(root);
            if (!point.Properties.IsLeftButtonPressed) { Reset(); return; }
            if (!moving && Math.Abs(point.Position.X - origin.X) + Math.Abs(point.Position.Y - origin.Y) < 8) return;
            moving = true;
            entry.Opacity = .55;
            var to = Destination(args);
            string hint = to == null ? "拖到日期或时段" : $"{to.DueDate:M月d日}   {to.Slot?.Label ?? "全天"}";
            if (notice.Child is not TextBlock label || label.Text != hint || notice.Visibility != Visibility.Visible) Notify(hint);
        }), true);
        edit.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, args) =>
        {
            var to = moving ? Destination(args) : null;
            Reset();
            if (to == null) return;
            app.Save(to);
            Notify($"已安排到 {to.DueDate:M月d日}   {to.Slot?.Label ?? "全天"}");
        }), true);
        edit.PointerCanceled += (_, _) => Reset();
        edit.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler((_, _) =>
        {
            // Button releases capture during PointerReleased, before it bubbles.
            DispatcherQueue.TryEnqueue(() => { if (pressed != null) Reset(); });
        }), true);
        return entry;
    }

    readonly Dictionary<FrameworkElement, Func<TodoItem, double, TodoItem>> calendarTargets = new();
    void ReceiveTask(FrameworkElement target, DateOnly date, Func<double, int?> minute, bool keepTime = false) =>
        calendarTargets[target] = (task, y) => Agenda.Move(task, date, keepTime ? task.Slot?.Start : minute(y));

    FrameworkElement CalendarList(DateOnly[] days)
    {
        var list = Col(10);
        foreach (var date in days)
        {
            var tasks = Agenda.OnDate(app.Tasks, date);
            var section = Col(6, Split(Txt(date.ToString("M月d日 dddd", zh), 15, date == AppServices.Today ? Accent : Ink, true),
                IconBtn("plus", $"安排 {date:M月d日}", () => ScheduleAt(date, null))));
            if (tasks.Length == 0) section.Children.Add(Txt("暂无安排", 13, Muted));
            foreach (var task in tasks) section.Children.Add(CalendarEntry(task, false));
            var card = Card(section, 13);
            ReceiveTask(card, date, _ => null, true);
            list.Children.Add(card);
        }
        return Scroll(list);
    }

    FrameworkElement CalendarMonth()
    {
        var first = new DateOnly(calendarDay.Year, calendarDay.Month, 1);
        var origin = first.AddDays(-(((int)first.DayOfWeek + 6) % 7));
        var grid = new Grid { ColumnSpacing = 5, RowSpacing = 5 };
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        for (int i = 0; i < 7; i++)
        {
            grid.ColumnDefinitions.Add(new());
            var dayLabel = Txt(origin.AddDays(i).ToString("ddd", zh), 12, Muted);
            dayLabel.Margin = new(5, 0, 0, 3);
            Grid.SetColumn(dayLabel, i);
            grid.Children.Add(dayLabel);
        }
        int weeks = (first.DayNumber - origin.DayNumber + DateTime.DaysInMonth(first.Year, first.Month) + 6) / 7;
        for (int i = 0; i < weeks * 7; i++)
        {
            if (i % 7 == 0) grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var date = origin.AddDays(i);
            var tasks = Agenda.OnDate(app.Tasks, date);
            var label = Txt(date.ToString("d日", zh), 13,
                date == AppServices.Today ? Accent : date.Month == first.Month ? Ink : Muted, true);
            var contents = Col(4, label);
            int remaining = tasks.Count(t => !t.Done);
            if (tasks.Length > 0) contents.Children.Add(Txt(remaining > 0 ? $"{remaining} 项待办" : "已完成", 11, remaining > 0 ? Muted : Jade));
            var cell = Hit(contents, () => SelectCalendar(date, 1), $"选择 {date:M月d日}", true);
            cell.Height = 57;
            cell.Padding = new(5);
            if (date == calendarDay) ControlGlass.Highlight(cell);
            ReceiveTask(cell, date, _ => null, true);
            Grid.SetColumn(cell, i % 7);
            Grid.SetRow(cell, 1 + i / 7);
            grid.Children.Add(cell);
        }
        var dayList = Col(8, Split(Txt($"{calendarDay:M月d日} 安排", 16, Ink, true),
            IconBtn("plus", "安排当天待办", () => ScheduleAt(calendarDay, null))));
        var selected = Agenda.OnDate(app.Tasks, calendarDay);
        if (selected.Length == 0) dayList.Children.Add(Txt("暂无安排", 13, Muted));
        foreach (var task in selected) dayList.Children.Add(CalendarEntry(task, false));
        return Scroll(Col(12, Card(grid, 12), Card(dayList, 15)));
    }

    FrameworkElement CalendarTime(DateOnly[] days)
    {
        const double hour = 84;
        static int Snap(double y) => Math.Clamp((int)(y * 2 / hour), 0, 47) * 30;
        var headings = new Grid { ColumnSpacing = 3 };
        var allDay = new Grid { ColumnSpacing = 3 };
        var timeline = new Grid { ColumnSpacing = 3, Height = hour * 24 };
        foreach (var grid in new[] { headings, allDay, timeline })
        {
            grid.ColumnDefinitions.Add(new() { Width = new(46) });
            foreach (var day in days) grid.ColumnDefinitions.Add(new());
        }
        static void Put(Grid grid, FrameworkElement item, int column)
        {
            Grid.SetColumn(item, column);
            grid.Children.Add(item);
        }
        Put(allDay, Txt("全天", 12, Muted), 0);
        var hours = new Canvas();
        for (int i = 0; i < 24; i++)
        {
            var label = Txt($"{i:D2}:00", 11, Muted);
            Canvas.SetTop(label, i * hour);
            hours.Children.Add(label);
        }
        Put(timeline, hours, 0);
        var marker = new Border { IsHitTestVisible = false, Background = BrushOf("E65B53"), Height = 2,
            VerticalAlignment = VerticalAlignment.Top };
        for (int i = 0; i < days.Length; i++)
        {
            var date = days[i];
            bool today = date == AppServices.Today;
            var title = Hit(Txt(date.ToString("ddd M/d", zh), 13, today ? Accent : Ink, true),
                () => SelectCalendar(date, 2), $"查看 {date:M月d日}", true);
            title.Padding = new(3, 6, 3, 6);
            if (today) ControlGlass.Highlight(title);
            Put(headings, title, i + 1);
            var entries = Col(3);
            entries.Background = BrushOf(Paper, 1);
            foreach (var task in Agenda.OnDate(app.Tasks, date).Where(t => t.Slot == null))
                entries.Children.Add(CalendarEntry(task, true));
            var add = Hit(Glyph("plus", 12, Muted), () => ScheduleAt(date, null), $"添加 {date:M月d日} 全天事项", true);
            add.Height = 26;
            entries.Children.Add(add);
            ReceiveTask(entries, date, _ => null);
            Put(allDay, entries, i + 1);
            var track = new Grid { Background = BrushOf(Accent, today ? (byte)9 : (byte)2) };
            var lines = new Grid();
            for (int half = 0; half < 48; half++)
            {
                lines.Children.Add(new Border { Background = BrushOf(Line, half % 2 == 0 ? (byte)255 : (byte)105),
                    Height = 1, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, half * hour / 2, 0, 0) });
            }
            lines.Background = BrushOf(Paper, 1);
            lines.Tapped += (_, e) => ScheduleAt(date, Snap(e.GetPosition(lines).Y));
            track.Children.Add(lines);
            ReceiveTask(track, date, y => Snap(y));
            foreach (var b in Agenda.Layout(app.Tasks, date))
            {
                double h = Math.Max(31, (b.End - b.Start) * hour / 60 - 2);
                var block = CalendarEntry(b.Task, true, h >= 50);
                var lanes = new Grid { VerticalAlignment = VerticalAlignment.Top, Height = h,
                    Margin = new(0, Math.Min(24 * hour - h, b.Start * hour / 60), 0, 0) };
                for (int lane = 0; lane < b.Lanes; lane++) lanes.ColumnDefinitions.Add(new());
                Put(lanes, block, b.Lane);
                track.Children.Add(lanes);
            }
            if (today) track.Children.Add(marker);
            Put(timeline, track, i + 1);
        }
        var scroll = Scroll(timeline);
        var initial = calendarOffset ?? hour * (days.Contains(AppServices.Today) ? Math.Max(DateTime.Now.Hour - 1, 0) : 8);
        scroll.Loaded += (_, _) => scroll.ChangeView(null, initial, null, true);
        scroll.ViewChanged += (_, _) => calendarOffset = scroll.VerticalOffset;
        var current = AppServices.Today;
        int last = -1;
        updateCalendar = () =>
        {
            if (current != AppServices.Today) { Draw(); return; }
            int minute = (int)DateTime.Now.TimeOfDay.TotalMinutes;
            if (last == minute) return;
            last = minute;
            marker.Margin = new(0, minute * hour / 60, 0, 0);
        };
        updateCalendar();
        var pinned = Scroll(allDay);
        pinned.MaxHeight = 118;
        return Card(Sections(Col(6, headings, pinned, Rule()), scroll, 5), 12);
    }
}
