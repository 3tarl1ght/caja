using System.Globalization;

namespace Caja.Windows;

internal sealed partial class MainWindow
{
    Action? updateCountdowns;

    FrameworkElement CountdownsPage()
    {
        var items = app.Store.List<Countdown>(Countdown.Bucket).Where(x => x.Valid).OrderBy(x => x.Target).ToArray();
        var now = DateTimeOffset.Now;
        int active = items.Count(x => x.Target > now);
        var header = Header("倒计时", $"进行中 {active} 项", Btn("新建倒计时", () => EditCountdown(), "plus", true));
        if (items.Length == 0) return Sections(header, Card(Empty("countdowns", "还没有倒计时",
            "添加纪念日、假期或项目截止时间。", Btn("添加日期", () => EditCountdown(), "plus", true))));

        var updates = new List<Action<DateTimeOffset>>();
        var cards = new Grid { RowSpacing = 16, ColumnSpacing = 16 };
        foreach (var item in items.Where(x => x.Target > now).Concat(items.Where(x => x.Target <= now).Reverse()))
        {
            var title = Txt(item.Title, 18, Ink, true);
            ToolTipService.SetToolTip(title, item.Title);
            var date = item.Target.ToLocalTime().ToString("yyyy年M月d日 ddd HH:mm", CultureInfo.GetCultureInfo("zh-CN"));
            var info = Split(Col(3, title, Txt(date, 13, Muted)), RowOf(7,
                IconBtn("pencil", "编辑倒计时", () => EditCountdown(item)),
                IconBtn("trash", "删除倒计时", () => DeleteCountdown(item), Muted)));
            info.ColumnDefinitions.Insert(0, new() { Width = GridLength.Auto });
            Grid.SetColumn((FrameworkElement)info.Children[0], 1);
            Grid.SetColumn((FrameworkElement)info.Children[1], 2);
            info.Children.Add(IconKit.Module("countdowns", 26));
            var content = Col(16, info);
            if (item.Target <= now) content.Children.Add(Txt("已到期", 14, Muted));
            else
            {
                var numbers = new Grid();
                var fields = new List<TextBlock>();
                foreach (string unit in new[] { "天", "时", "分", "秒" })
                {
                    var number = Txt("", 29, Ink, true);
                    number.TextAlignment = TextAlignment.Center;
                    var label = Txt(unit, 12, Muted);
                    label.TextAlignment = TextAlignment.Center;
                    var column = Col(3, number, label);
                    Grid.SetColumn(column, fields.Count);
                    numbers.ColumnDefinitions.Add(new() { Width = new(fields.Count == 0 && item.Remaining(now).Days > 999 ? 1.6 : 1, GridUnitType.Star) });
                    numbers.Children.Add(column);
                    fields.Add(number);
                }
                var progress = new ProgressBar { Maximum = 1, Foreground = BrushOf(Accent), Background = BrushOf(Line), Height = 5 };
                var detail = Txt("", 12, Muted);
                var percent = Txt("", 12, Muted);
                content.Children.Add(numbers);
                content.Children.Add(Col(7, progress, Split(detail, percent)));
                void Update(DateTimeOffset instant)
                {
                    var left = item.Remaining(instant);
                    fields[0].Text = left.Days.ToString("D2");
                    fields[1].Text = left.Hours.ToString("D2");
                    fields[2].Text = left.Minutes.ToString("D2");
                    fields[3].Text = left.Seconds.ToString("D2");
                    progress.Value = item.Elapsed(instant);
                    percent.Text = $"已过 {(int)(progress.Value * 100)}%";
                    detail.Text = left.Days >= 7
                        ? $"{left.Days / 7} 周零 {left.Days % 7} 天，约 {Math.Ceiling(left.TotalHours)} 小时"
                        : left.TotalHours >= 1 ? $"约 {Math.Ceiling(left.TotalHours)} 小时" : $"约 {Math.Ceiling(left.TotalMinutes)} 分钟";
                }
                Update(now);
                updates.Add(Update);
            }
            var card = Card(content, 18);
            card.VerticalAlignment = VerticalAlignment.Top;
            cards.Children.Add(card);
        }
        void Layout(int columns)
        {
            if (cards.ColumnDefinitions.Count == columns) return;
            cards.ColumnDefinitions.Clear();
            cards.RowDefinitions.Clear();
            for (int i = 0; i < columns; i++) cards.ColumnDefinitions.Add(new());
            for (int i = 0; i < cards.Children.Count; i++)
            {
                if (i % columns == 0) cards.RowDefinitions.Add(new() { Height = GridLength.Auto });
                Grid.SetRow((FrameworkElement)cards.Children[i], i / columns);
                Grid.SetColumn((FrameworkElement)cards.Children[i], i % columns);
            }
        }
        Layout(1);
        cards.SizeChanged += (_, e) => Layout(e.NewSize.Width >= 785 ? 2 : 1);
        long last = now.ToUnixTimeSeconds();
        updateCountdowns = () =>
        {
            var instant = DateTimeOffset.Now;
            if (last == instant.ToUnixTimeSeconds()) return;
            last = instant.ToUnixTimeSeconds();
            if (items.Count(x => x.Target > instant) != active) { Draw(); return; }
            foreach (var update in updates) update(instant);
        };
        return Sections(header, Scroll(cards));
    }

    async void EditCountdown(Countdown? old = null)
    {
        var title = Field("倒计时名称", old?.Title ?? "", 80);
        var initial = old?.Target.ToLocalTime() ?? new DateTimeOffset(DateTime.Today.AddDays(1).AddHours(9));
        var date = new CajaDate { Date = initial };
        var time = Field("HH:mm", initial.ToString("HH:mm"), 5);
        AutomationProperties.SetName(title, "倒计时名称");
        AutomationProperties.SetName(date, "目标日期");
        AutomationProperties.SetName(time, "目标时间");
        var warning = Txt("", 13, Night ? "FF9B89" : "C13323");
        var dialog = Dialog(old == null ? "新建倒计时" : "编辑倒计时",
            Col(10, Txt("名称", 13, Muted), title, Split(Col(6, Txt("目标日期", 13, Muted), date),
                Col(6, Txt("目标时间", 13, Muted), time), 120), warning));
        Countdown? result = null;
        dialog.Opened += (_, _) => title.Focus(FocusState.Programmatic);
        dialog.PrimaryButtonClick += (_, e) =>
        {
            e.Cancel = true;
            if (string.IsNullOrWhiteSpace(title.Text)) { warning.Text = "请填写倒计时名称"; return; }
            if (date.Date == null || !TimeOnly.TryParseExact(time.Text.Trim(), "H:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var hour)) { warning.Text = "请填写有效时间，例如 09:30"; return; }
            var local = date.Date.Value.Date + hour.ToTimeSpan();
            if (TimeZoneInfo.Local.IsInvalidTime(local)) { warning.Text = "此时刻在当前时区不存在"; return; }
            var target = new DateTimeOffset(local);
            var now = DateTimeOffset.Now;
            if (target <= now && target != old?.Target) { warning.Text = "请选择未来的时间"; return; }
            result = new(old?.Id ?? Guid.NewGuid().ToString("N"), title.Text.Trim(), old?.Created ?? now, target);
            e.Cancel = false;
        };
        if (await Show(dialog) && result != null)
        {
            try { app.Store.Put(Countdown.Bucket, result.Id, result); }
            catch (Microsoft.Data.Sqlite.SqliteException) { Notify("倒计时保存失败，请检查存储空间"); return; }
            Draw();
        }
    }

    async void DeleteCountdown(Countdown item)
    {
        if (!await Show(Dialog("删除倒计时？", item.Title, "删除"))) return;
        try { app.Store.Delete(Countdown.Bucket, item.Id); }
        catch (Microsoft.Data.Sqlite.SqliteException) { Notify("删除失败，请稍后重试"); return; }
        Draw();
    }
}
