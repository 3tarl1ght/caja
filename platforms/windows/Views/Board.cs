using Microsoft.UI.Xaml.Shapes;
using global::Windows.Foundation;

namespace Caja.Windows;

internal sealed partial class MainWindow
{
    int days = 7;
    bool counts;
    readonly string[] lightSeries = ["393B3D", "58AB98", "9685BA", "D58482", "6D9190", "95AB6F"];
    readonly string[] darkSeries = ["E3E4E5", "6FC8B6", "AA98DC", "EB9796", "80A8AC", "B2C98E"];
    string[] colors => Night ? darkSeries : lightSeries;
    static readonly Dictionary<string, string> cardNames = new() { { "chart", "趋势图" }, { "focus", "专注计划" }, { "tasks", "待办事项" }, { "recent", "近期动态" } };
    FrameworkElement Board()
    {
        var header = Header("工作台", DateTime.Today.ToString("M 月 d 日   dddd", new System.Globalization.CultureInfo("zh-CN")),
            Btn("自定义", Customize, "tune"), Btn("新建待办", app.NewTask, "plus", true));
        var cards = app.Preferences.Cards.Where(cardNames.ContainsKey).ToArray();
        bool small = root.ActualWidth is > 0 and < 855;
        var grid = new Grid { RowSpacing = 21, ColumnSpacing = 21 };
        if (!small) for (int i = 0; i < 2; i++) grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        int cols = small ? 1 : 2;
        for (int i = 0; i < cards.Length; i++)
        {
            var element = cards[i] switch { "chart" => Trend(), "focus" => PlanCard(), "tasks" => TodoBoard(), _ => Recent() };
            if (i % cols == 0) grid.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star), MinHeight = 296 });
            Grid.SetColumn(element, i % cols); Grid.SetRow(element, i / cols);
            grid.Children.Add(element);
        }
        var scroll = CardScroll(grid);
        scroll.SizeChanged += (_, e) => grid.MinHeight = Math.Max(0, e.NewSize.Height - 2 * CardSurface.Halo - 1);
        return Sections(header, scroll, 23);
    }
    async void Customize()
    {
        var order = app.Preferences.Cards.Concat(cardNames.Keys).Distinct().ToList();
        var enabled = app.Preferences.Cards.ToHashSet(); var rows = Col(7); var error = Txt("", 13, Orange);
        void Rebuild()
        {
            rows.Children.Clear();
            foreach (var key in order)
            {
                int i = order.IndexOf(key);
                var check = new CheckBox { Content = cardNames[key], IsChecked = enabled.Contains(key) };
                check.Click += (_, _) => { if (check.IsChecked == true) enabled.Add(key); else enabled.Remove(key); };
                var up = IconBtn("up", "上移", () => { order.RemoveAt(i); order.Insert(i - 1, key); Rebuild(); }); up.IsEnabled = i > 0;
                var down = IconBtn("down", "下移", () => { order.RemoveAt(i); order.Insert(i + 1, key); Rebuild(); }); down.IsEnabled = i < order.Count - 1;
                rows.Children.Add(Split(check, RowOf(5, up, down)));
            }
        }
        Rebuild(); var dialog = Dialog("自定义工作台", Col(10, Txt("勾选看板，使用箭头调整位置。", 13, Muted), rows, error));
        dialog.PrimaryButtonClick += (_, e) => { if (enabled.Count == 0) { error.Text = "请至少选择一张看板"; e.Cancel = true; } };
        if (await Show(dialog)) app.Configure(app.Preferences with { Cards = order.Where(enabled.Contains).ToArray() });
    }
    Button DetailLink(string title, string key) => Hit(RowOf(7, Txt(title, 18, Ink, true), Glyph("right", 11, Muted)), () => Go(key), title);
    FrameworkElement TodoBoard()
    {
        var list = app.Tasks.Where(x => !x.Done).OrderByDescending(x => x.Star).ThenByDescending(x => x.Created).Take(4).ToList();
        var entries = Col(2);
        foreach (var task in list)
        {
            if (entries.Children.Count > 0) entries.Children.Add(Rule());
            entries.Children.Add(TaskRow(task, true));
        }
        var title = Split(DetailLink("待办事项", "tasks"), Txt($"已完成 {app.Tasks.Count(t => t.Done)} / {app.Tasks.Count}", 13, Muted));
        return Card(Sections(title, list.Count > 0 ? entries : Empty("tasks", app.Tasks.Count == 0 ? "记下第一件事" : "待办已清空", "无需设置截止日期", Btn("添加待办", app.NewTask, "plus", false, true)), 9));
    }
    FrameworkElement Recent()
    {
        var items = Col(6);
        void Item(string key, string title, string caption)
        {
            var badge = new Grid { Width = 40, Height = 40, VerticalAlignment = VerticalAlignment.Center };
            badge.Children.Add(IconKit.Detail(key, key == "transfer" ? 36 : 35));
            var body = Split(Col(3, Txt(title, 14, Ink, true), Txt(caption, 12, Muted)), Glyph("right", 11, Muted));
            body.ColumnDefinitions.Insert(0, new() { Width = GridLength.Auto });
            Grid.SetColumn((FrameworkElement)body.Children[0], 1); Grid.SetColumn((FrameworkElement)body.Children[1], 2);
            body.Children.Add(badge); body.MinHeight = 56;
            var b = Hit(body, () => Go(key), title, true); b.Padding = new(2, 1, 2, 1); b.Height = 58;
            if (items.Children.Count > 0) items.Children.Add(Rule());
            items.Children.Add(b);
        }
        var favorite = app.Store.List<FavoriteEntry>("favorites").FirstOrDefault();
        var report = app.Store.List<ReportEntry>("reports").FirstOrDefault();
        var note = app.Store.Get<DailyReportNote>(DailyReportNote.Bucket, DailyReportNote.Key(AppServices.Today));
        var todayCount = app.Done(AppServices.Today).Count;
        string reportCaption = note?.Body.Trim().Length > 0 ? note.Body.Trim().ReplaceLineEndings(" ")
            : todayCount > 0 ? $"今天已完成 {todayCount} 项待办 · 查看日报"
            : report is null ? "从今天的工作记录开始" : $"{report.Start:M 月 d 日} 至 {report.End:M 月 d 日} · " + (report.Archived ? "已归档" : "草稿");
        var transfer = app.Store.List<TransferHead>("transfer").FirstOrDefault();
        Item("transfer", "临时中转", transfer is null ? "暂存文字或图片，到期自动清除" : $"最近一条将在 {transfer.Expires.ToLocalTime():M 月 d 日 HH:mm} 清除");
        Item("reports", "周报记录", reportCaption);
        Item("favorites", "文本收藏", favorite?.Title ?? "保存常用片段和参考资料");
        return Card(Sections(Txt("近期动态", 18, Ink, true), items, 9));
    }
    record TransferHead(DateTimeOffset Expires);
    FrameworkElement Trend()
    {
        var series = Enumerable.Range(1 - days, days).Select(i => AppServices.Today.AddDays(i)).Select(d => counts ? app.Done(d).Count : app.Focused(d)).ToArray();
        string Format(int n) => counts ? $"{n} 项" : Duration(n);
        var title = Hit(RowOf(8, Txt(counts ? "完成事项" : "专注时长", 18, Ink, true), Glyph("expand", 11, Muted)), () => { counts = !counts; Draw(); }, "切换统计指标");
        var seg = RowOf(0);
        foreach (int n in new[] { 7, 30 })
        {
            var b = Hit(Txt($"近 {n} 天", 12, n == days ? Ink : Muted, n == days), () => { days = n; Draw(); }, $"近 {n} 天");
            b.Padding = new(11, 4, 11, 5); b.CornerRadius = new(15);
            if (n == days) ControlGlass.Segment(b);
            seg.Children.Add(b);
        }
        var tabs = new Border { CornerRadius = new(17), Background = BrushOf(Soft), Padding = new(3), Child = seg };
        int total = series.Sum();
        var labels = RowOf(14, Txt(Format(total), 26, Ink, true), Txt("日均 " + Format((int)Math.Round((double)total / days)), 13, Muted));
        var plot = new Canvas { MinHeight = 126, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        plot.SizeChanged += (_, e) =>
        {
            plot.Children.Clear();
            double w = e.NewSize.Width - 48, h = e.NewSize.Height - 36;
            if (w <= 0 || h <= 0) return;
            int step = Math.Max(counts ? 1 : 15, (int)Math.Ceiling(series.Max() / 4d / (counts ? 1 : 15)) * (counts ? 1 : 15));
            void At(FrameworkElement item, double x, double y) { Canvas.SetLeft(item, x); Canvas.SetTop(item, y); plot.Children.Add(item); }
            for (int i = 0; i <= 4; i++)
            {
                double y = 7 + h * i / 4;
                int val = step * (4 - i);
                At(Txt(counts || val == 0 ? val.ToString() : val % 60 == 0 ? $"{val / 60}h" : $"{val}m", 11, Muted), 0, y - 8);
                At(new Line { X2 = w, Stroke = BrushOf(UI.Line), StrokeDashArray = new DoubleCollection { 3, 3 } }, 36, y);
            }
            var points = series.Select((v, i) => new Point(36 + w * i / (days - 1), 7 + h * (1 - (double)v / (step * 4)))).ToArray();
            if (!counts)
            {
                var curve = new PathFigure { StartPoint = points[0] };
                for (int i = 1; i < days; i++)
                {
                    var a = points[i - 1]; var b = points[i]; var mx = (a.X + b.X) / 2;
                    curve.Segments.Add(new BezierSegment { Point1 = new(mx, a.Y), Point2 = new(mx, b.Y), Point3 = b });
                }
                var geometry = new PathGeometry { Figures = { curve } };
                var fill = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) };
                fill.GradientStops.Add(new() { Color = Rgb(Jade, 46), Offset = 0 }); fill.GradientStops.Add(new() { Color = Rgb(Jade, 1), Offset = 1 });
                var area = new PathFigure { StartPoint = points[0] };
                foreach (BezierSegment q in curve.Segments) area.Segments.Add(new BezierSegment { Point1 = q.Point1, Point2 = q.Point2, Point3 = q.Point3 });
                area.Segments.Add(new LineSegment { Point = new(36 + w, h + 7) }); area.Segments.Add(new LineSegment { Point = new(36, h + 7) });
                At(new Microsoft.UI.Xaml.Shapes.Path { Data = new PathGeometry { Figures = { area } }, Fill = fill }, 0, 0);
                At(new Microsoft.UI.Xaml.Shapes.Path { Data = geometry, Stroke = BrushOf(Graphite), StrokeThickness = 2.4 }, 0, 0);
            }
            for (int i = 0; i < days; i++)
            {
                var p = points[i]; var date = AppServices.Today.AddDays(1 - days + i);
                string label = i == days - 1 ? "今天" : date.ToString("M/d");
                if (days == 7 || i == days - 1 || i % 5 == 0) At(Txt(label, 11, i == days - 1 ? Tint : Muted), p.X - 13, h + 15);
                if (counts)
                {
                    var width = days == 7 ? 20 : 6;
                    At(new Border { Width = width, Height = Math.Max(2, h + 7 - p.Y), Background = BrushOf(i == days - 1 ? Jade : Graphite), CornerRadius = new(4) }, p.X - width / 2, p.Y);
                }
                else if (days == 7 || i == days - 1)
                {
                    if (i == days - 1) At(Dot(Jade, 18), p.X - 9, p.Y - 9);
                    if (i == days - 1) ((Border)plot.Children.Last()).Opacity = .16;
                    At(new Ellipse { Width = 8, Height = 8, Fill = BrushOf(i == days - 1 ? Jade : Paper), Stroke = BrushOf(i == days - 1 ? Jade : Graphite), StrokeThickness = 1.6 }, p.X - 4, p.Y - 4);
                }
                var target = new Border { Width = w / days, Height = h, Background = BrushOf(Paper, 0) };
                ToolTipService.SetToolTip(target, $"{date:M 月 d 日}  ·  {Format(series[i])}");
                At(target, p.X - w / days / 2, 5);
            }
        };
        return Card(Sections(Col(9, Split(title, tabs), labels), plot, 12));
    }
    FrameworkElement PlanCard()
    {
        var p = app.Plan; var s = app.Schedule; var clock = app.Clock;
        var title = Split(DetailLink("专注计划", "focus"), RowOf(6, Glyph("clock", 13, Muted), Txt((app.Date == AppServices.Today ? "" : app.Date.ToString("M/d  ")) + TimeText(s.Start) + " – " + TimeText(s.End), 12, Muted)));
        int total = s.Focus + s.Rest + s.Gap;
        var slices = new List<(string title, int n, string color)>();
        for (int i = 0; i < p.Tasks.Length; i++) slices.Add((TaskName(p.Tasks[i].Id), s.Minutes[i], colors[i % colors.Length]));
        if (slices.Count == 0) slices.Add(("自由专注", s.Focus, colors[0]));
        if (s.Gap + s.Rest > 0) slices.Add(("休息", s.Rest + s.Gap, Night ? "F1BC7D" : "E8A460"));
        var ring = FocusDial.Draw(slices, total);
        var number = Txt(total.ToString(), 26, Ink, true); number.HorizontalAlignment = HorizontalAlignment.Center;
        var note = Txt("总时长 · 分钟", 11, Muted); note.HorizontalAlignment = HorizontalAlignment.Center;
        var center = Col(0, number, note); center.VerticalAlignment = VerticalAlignment.Center;
        ring.Children.Add(center);
        if (clock.Started)
        {
            number.FontSize = 22;
            updateClock = () => { number.Text = ClockText(app.Clock.Remaining); note.Text = app.Clock.Phase + (app.Clock.Running ? "中" : " · 已暂停"); };
            updateClock();
        }
        var legend = Col(13); legend.VerticalAlignment = VerticalAlignment.Center;
        var shown = slices.Count <= 4 ? slices : slices.Take(3).Append(("其他", slices.Skip(3).Sum(s => s.n), Muted)).ToList();
        foreach (var (label, n, color) in shown)
        {
            var name = Txt(label, 13); name.Margin = new(14, 0, 0, 0);
            var left = new Grid(); var dot = Dot(color); dot.HorizontalAlignment = HorizontalAlignment.Left; left.Children.Add(dot); left.Children.Add(name);
            legend.Children.Add(Split(left, Txt($"{n} 分", 13, Ink, true)));
        }
        var area = Split(new Viewbox { Child = ring, MaxHeight = 167 }, legend, null, 17); area.ColumnDefinitions[1].Width = new(1.28, GridUnitType.Star);
        var start = Btn(clock.Running ? "暂停" : clock.Started ? "继续" : "开始专注", app.Play, clock.Running ? "pause" : "play", true);
        var bottom = Split(Btn("调整计划", () => Go("focus"), "tune", false, true), start);
        var result = Sections(area, bottom, 12); result.RowDefinitions[0].Height = new(1, GridUnitType.Star); result.RowDefinitions[1].Height = GridLength.Auto;
        return Card(Sections(title, result, 14));
    }
    string TaskName(string id) => app.Tasks.FirstOrDefault(t => t.Id == id)?.Title ?? "自由专注";
}

