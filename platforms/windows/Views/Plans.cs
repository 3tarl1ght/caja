using global::Windows.ApplicationModel.DataTransfer;
using global::Windows.System;

namespace Caja.Windows;

internal sealed partial class MainWindow
{
    double planScroll;
    FrameworkElement PlansPage()
    {
        var plan = app.Plan; var s = app.Schedule;
        var planColors = new PlanColors(plan);
        var date = new CajaDate { Date = new DateTimeOffset(plan.Date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local)), MinWidth = 143, Width = 156, DateFormat = "year month day" };
        date.DateChanged += (_, e) => { if (e.NewDate is { } d && DateOnly.FromDateTime(d.DateTime) != app.Date) { planScroll = 0; app.SelectDate(DateOnly.FromDateTime(d.DateTime)); } };
        var header = Header("专注计划", "", Btn("今天", () => app.SelectDate(AppServices.Today), null, false, true), date, Btn("安排时间", EditSchedule, "tune", true));
        var open = app.Tasks.Where(t => !t.Done && !plan.Tasks.Any(a => a.Id == t.Id)).OrderByDescending(t => t.Star).ToArray();
        var backlog = Col(2);
        foreach (var t in open) { if (backlog.Children.Count > 0) backlog.Children.Add(Rule()); backlog.Children.Add(TaskRow(t, true, true)); }
        if (open.Length == 0) backlog.Children.Add(Empty("tasks", app.Tasks.Count == 0 ? "没有待分配的事项" : "已全部安排", "也可以直接开始自由专注", Btn("新建待办", app.NewTask, "plus", false, true)));
        var left = Card(Sections(Split(Txt("待办事项", 18, Ink, true), IconBtn("plus", "新建待办", app.NewTask)), backlog, 8), 18);
        left.VerticalAlignment = VerticalAlignment.Top;
        var clock = app.Clock;
        var label = Txt(ClockText(clock.Remaining), 29, Ink, true);
        var subtitle = Txt(clock.Phase + "  ·  " + clock.Title, 13, Muted);
        updateClock = () => label.Text = ClockText(app.Clock.Remaining);
        var actions = RowOf(5);
        if (clock.Started)
        {
            actions.Children.Add(IconBtn("stop", "结束本次计时", EndSession, Muted));
            actions.Children.Add(IconBtn("skip", "下一段", app.Skip, Muted));
        }
        var start = Btn(clock.Running ? "暂停" : clock.Started ? "继续" : "开始", app.Play, clock.Running ? "pause" : "play", true);
        start.IsEnabled = clock.Started || app.Date == AppServices.Today;
        actions.Children.Add(start);
        var timer = Col(9, Split(Col(2, label, subtitle), actions));
        if (app.Timer.Active is { } active)
        {
            timer.Children.Add(Rule());
            var adapt = Btn("重分剩余时间", Reassign, null, false, true); adapt.IsEnabled = !clock.Running && active.Plan.Date == app.Date;
            timer.Children.Add(Split(Txt($"{active.Plan.Date:M 月 d 日}  ·  " + (clock.Running ? "暂停后可重新分配" : "使用下方分配调整剩余专注"), 12, Muted), adapt));
        }
        var sum = Txt($"{s.Focus} 分钟专注   ·   {s.Rest + s.Gap} 分钟休息" + (s.Skip > 0 ? $"   ·   跳过 {s.Skip} 分钟" : ""), 13, Muted, false, true);
        var timeline = new Grid { Height = 14, CornerRadius = new(7), ColumnSpacing = 2 };
        int time = s.Start;
        void AddSlice(int end, string color, string title)
        {
            timeline.ColumnDefinitions.Add(new() { Width = new(end - time, GridUnitType.Star) });
            var slice = new Border { Background = BrushOf(color), BorderBrush = BrushOf(Ink, 20), BorderThickness = new(0, 1, 0, 1) };
            ToolTipService.SetToolTip(slice, $"{TimeText(time)} – {TimeText(end)}   {title}");
            Grid.SetColumn(slice, timeline.ColumnDefinitions.Count - 1); timeline.Children.Add(slice);
            time = end;
        }
        foreach (var phase in s.Phases(plan).Take(300))
        {
            AddSlice(time + phase.Seconds / 60, planColors.ForPhase(phase), PhaseTitle(phase));
        }
        if (time < s.End) AddSlice(s.End, Line, "其余时段");
        var colorActions = RowOf(8, PlanColorButton("休息", planColors.Rest, () => EditPlanColor(plan.Date, "休息", plan.RestColor, AutomaticRest,
            (p, color) => p with { RestColor = color })));
        if (plan.Tasks.Length == 0)
            colorActions.Children.Add(PlanColorButton("自由专注", planColors.FreeFocus, () => EditPlanColor(plan.Date, "自由专注", plan.FreeFocusColor, AutomaticFocus,
                (p, color) => p with { FreeFocusColor = color })));
        var agenda = Col(13, Split(Txt(plan.Day ? "全天分段" : "连续计时", 18, Ink, true), Btn(TimeText(s.Start) + " – " + TimeText(s.End), ShowTimeline, "clock", false, true)), TimelineGlass.Wrap(timeline), sum, colorActions);
        var rows = Col(8, Split(Txt("分配专注时间", 17, Ink, true), Txt($"{plan.Tasks.Length} 项", 13, Muted)));
        if (plan.Tasks.Length == 0) rows.Children.Add(Txt("拖入待办，或点击待办旁的 ＋。未分配的时间用于自由专注。", 13, Muted, false, true));
        for (int i = 0; i < plan.Tasks.Length; i++)
        {
            int k = i; var task = plan.Tasks[i]; int minutes = s.Minutes[i];
            string name = TaskName(task.Id);
            var swatch = PlanColorButton(name, planColors.Tasks[i], () => EditPlanColor(plan.Date, name, task.Color, AutomaticTask(k),
                (p, color) => p with { Tasks = p.Tasks.Select(a => a.Id == task.Id ? a with { Color = color } : a).ToArray() }), true);
            var taskLabel = new Grid { ColumnSpacing = 7 };
            taskLabel.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            taskLabel.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
            var title = Txt(name, 14, Ink, true);
            Grid.SetColumn(title, 1);
            taskLabel.Children.Add(swatch);
            taskLabel.Children.Add(title);
            var up = IconBtn("up", "提前", () => MoveAllocation(k, -1), Muted, 13); up.IsEnabled = k > 0;
            var down = IconBtn("down", "延后", () => MoveAllocation(k, 1), Muted, 13); down.IsEnabled = k < plan.Tasks.Length - 1;
            var remove = IconBtn("close", "移出计划", () => app.Update(plan with { Tasks = plan.Tasks.Where(t => t.Id != task.Id).ToArray() }), Muted, 12);
            var amount = Btn($"{minutes} 分钟", () => Adjust(k), null, false, true); amount.IsEnabled = plan.Tasks.Length > 1;
            var percent = Txt($"{100d * minutes / s.Focus:0.#}%", 13, Muted);
            rows.Children.Add(Split(taskLabel, RowOf(2, percent, amount, up, down, remove)));
            if (plan.Tasks.Length > 1)
            {
                var slider = new Slider { Minimum = 1, Maximum = s.Focus - plan.Tasks.Length + 1, StepFrequency = 1, Value = minutes, Height = 26 };
                GlassThumb.Attach(slider, planColors.Tasks[i].Hex,
                    plan.Tasks.Length == 2 ? planColors.Tasks[1 - i].Hex : Night ? "545457" : "DEDEE0", pressOptics: true);
                AutomationProperties.SetName(slider, "调整 " + TaskName(task.Id));
                slider.ValueChanged += (_, e) => { percent.Text = $"{e.NewValue:0} 分 · {e.NewValue * 100 / s.Focus:0.#}%"; amount.Visibility = Visibility.Collapsed; };
                void Apply()
                {
                    if ((int)slider.Value != minutes && app.Plan == plan) app.Update(Planner.Assign(plan, k, (int)slider.Value));
                    else { percent.Text = $"{100d * minutes / s.Focus:0.#}%"; amount.Visibility = Visibility.Visible; }
                }
                slider.AddHandler(UIElement.PointerCaptureLostEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => Apply()), true);
                slider.AddHandler(UIElement.PointerReleasedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => Apply()), true);
                slider.LostFocus += (_, _) => Apply();
                slider.KeyUp += (_, e) => { if (e.Key == VirtualKey.Enter) Apply(); };
                rows.Children.Add(slider);
            }
        }
        var allocations = Card(rows, 18); allocations.AllowDrop = true;
        allocations.DragOver += (_, e) =>
        {
            if (e.DataView.Properties.ContainsKey("Caja.Task")) { e.AcceptedOperation = DataPackageOperation.Copy; allocations.Background = BrushOf(Hover); }
        };
        allocations.DragLeave += (_, _) => allocations.Background = BrushOf(Paper);
        allocations.Drop += (_, e) =>
        {
            allocations.Background = BrushOf(Paper);
            if (e.DataView.Properties.TryGetValue("Caja.Task", out var value) && value is string id) app.Add(id);
        };
        var right = Col(14, Card(timer, 18), Card(agenda, 18), allocations);
        var panels = Halves(left, right, 17); panels.ColumnDefinitions[1].Width = new(1.6, GridUnitType.Star);
        bool compact = root.ActualWidth is > 0 and < 790;
        if (compact) panels.Children.Clear();
        var all = CardScroll(compact ? Col(12, right, left) : panels);
        all.Loaded += (_, _) => all.ChangeView(null, planScroll, null, true);
        all.ViewChanged += (_, _) => planScroll = all.VerticalOffset;
        return Sections(header, all, 20);
    }
    async void EndSession()
    {
        if (await Show(Dialog("结束本次计时？", "已用的专注时间会保留，之后可从头执行计划。", "结束"))) app.Stop();
    }
    async void Reassign()
    {
        var p = app.Plan;
        if (await Show(Dialog("重新分配剩余时间？", "保留已用时间和休息安排，按照当前计划中的任务顺序和比例分配剩余专注时长。", "重新分配")))
        {
            try { app.Timer.Reassign(p.Tasks); Notify("已调整本次剩余专注时间"); }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { Notify(e.Message); }
        }
    }
    void MoveAllocation(int index, int offset)
    {
        var next = app.Plan.Tasks.ToArray(); int other = index + offset;
        (next[index], next[other]) = (next[other], next[index]); app.Update(app.Plan with { Tasks = next });
    }
    async void Adjust(int index)
    {
        var p = app.Plan; var s = app.Schedule;
        var value = Field("输入分钟数", s.Minutes[index].ToString(), 6);
        var error = Txt("", 13, Orange, false, true);
        var dialog = Dialog("分配专注时间", Col(8, Txt(TaskName(p.Tasks[index].Id), 15, Ink, true), value, Txt($"共 {s.Focus} 分钟，其余事项按原比例调整。", 13, Muted), error));
        Plan? next = null;
        dialog.PrimaryButtonClick += (_, e) =>
        {
            try { next = Planner.Assign(p, index, int.TryParse(value.Text, out var n) ? n : 0); }
            catch (ArgumentException ex) { error.Text = ex.Message; e.Cancel = true; }
        };
        if (await Show(dialog) && next != null) app.Update(next);
    }
    string PhaseTitle(Phase phase) => phase.Type switch
    {
        "work" => TaskName(phase.Id),
        "gap" => "时段间休息",
        "skip" => "跳过",
        "break" => "短休",
        _ => phase.Type
    };
    async void ShowTimeline()
    {
        var plan = app.Plan;
        var schedule = app.Schedule;
        var colors = new PlanColors(plan);
        int current = schedule.Start;
        var table = Col(12);
        foreach (var phase in schedule.Phases(plan).Take(300))
        {
            int end = current + phase.Seconds / 60;
            var name = Txt(PhaseTitle(phase), 14, phase.Type == "work" ? Ink : Muted);
            table.Children.Add(Split(RowOf(8, PlanColorDot(colors.ForPhase(phase)), name), Txt($"{TimeText(current)} – {TimeText(end)}", 13, Muted)));
            current = end;
        }
        if (current < schedule.End) table.Children.Add(Txt("仅显示前 300 段", 12, Muted));
        var sc = Scroll(table); sc.MaxHeight = 410;
        var dlg = Dialog("计划时间表", sc, ""); dlg.CloseButtonText = "关闭"; dlg.DefaultButton = ContentDialogButton.Close; await Show(dlg);
    }
    async void EditSchedule()
    {
        var p = app.Plan;
        var mode = new CajaChoice { ItemsSource = new[] { "连续短时", "全天分段" }, SelectedIndex = p.Day ? 1 : 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(mode, "安排模式");
        TextBox Number(int n) => Field("分钟", n.ToString(), 4);
        var begin = Field("09:00", p.Start, 5); var total = Number(p.Total); var every = Number(p.Every); var rest = Number(p.Rest);
        var error = Txt("", 13, Night ? "FF9B89" : "C13323", false, true);
        var skips = Col(6); var periods = Col(6);
        void Add(StackPanel parent, string start, string end)
        {
            var a = Field("09:00", start, 5); var b = Field("11:30", end, 5);
            var row = Halves(a, b); var pair = Split(row, new Border()); pair.Tag = new[] { a, b };
            var remove = IconBtn("close", "删除时段", () => parent.Children.Remove(pair), Muted, 12);
            Grid.SetColumn(remove, 1); pair.Children.Add(remove); parent.Children.Add(pair);
        }
        foreach (var b in p.Blocks) Add(skips, b[0], b[1]);
        foreach (var b in p.Periods) Add(periods, b[0], b[1]);
        var shortMode = Col(9, Halves(Col(5, Txt("开始时间", 13, Muted), begin), Col(5, Txt("总分钟数，含短休", 13, Muted), total)),
            Split(Txt("跳过以下时段，结束时间顺延", 13, Muted), Btn("添加", () => Add(skips, "", ""), "plus", false, true)), skips,
            RowOf(6, Btn("跳过午休", () => Add(skips, "12:00", "13:00")), Btn("跳过晚饭", () => Add(skips, "18:00", "19:00"))));
        var dayMode = Col(9, Split(Txt("各段之间的空档计为休息", 13, Muted), Btn("添加时段", () => Add(periods, "", ""), "plus", false, true)), periods);
        void RenderMode()
        {
            shortMode.Visibility = mode.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
            dayMode.Visibility = mode.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        }
        RenderMode(); mode.SelectionChanged += (_, _) => RenderMode();
        var layout = Col(12, mode, shortMode, dayMode, Halves(Col(5, Txt("每次专注（分钟）", 13, Muted), every), Col(5, Txt("短休（分钟）", 13, Muted), rest)),
            Txt("按 24 小时制填写。手动开始计时，每段结束时提醒，确认后进入下一段。", 12, Muted, false, true), error);
        var scroll = Scroll(layout); scroll.MaxHeight = 470; var dlg = Dialog("安排时间", scroll);
        Plan? next = null;
        dlg.PrimaryButtonClick += (_, args) =>
        {
            try
            {
                int Read(TextBox box, int min) => int.TryParse(box.Text, out int value) && value >= min && value <= 1440 ? value : throw new ArgumentException($"分钟数应在 {min} 和 1440 之间。");
                string[][] Ranges(StackPanel panel) => panel.Children.Cast<Grid>().Select(row => ((TextBox[])row.Tag).Select(f => f.Text.Trim()).ToArray()).ToArray();
                bool day = mode.SelectedIndex == 1;
                next = p with { Day = day, Start = day ? p.Start : begin.Text.Trim(), Total = day ? p.Total : Read(total, 1), Blocks = day ? p.Blocks : Ranges(skips), Periods = day ? Ranges(periods) : p.Periods, Every = Read(every, 1), Rest = Read(rest, 0) };
                var s = Planner.Compute(next);
                if (s.Focus < next.Tasks.Length || s.Focus == 0) throw new ArgumentException("请增加时长，每项待办至少需要 1 分钟。");
            }
            catch (ArgumentException ex) { args.Cancel = true; error.Text = ex.Message; scroll.ChangeView(null, scroll.ScrollableHeight, null, true); }
        };
        if (await Show(dlg) && next != null) { app.Update(next); if (app.Timer.Active != null) Notify("已修改计划，当前倒计时仍按开始时的安排运行"); }
    }
}

