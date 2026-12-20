using Caja.Local;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace Caja.Windows;

internal sealed partial class WidgetWindow
{
    private TextBlock _counter = null!;
    private StackPanel _rows = null!;
    private (string Id, string Title, string? Start)[]? _visibleTasks;
    private IReadOnlyList<TodoItem>? _source;
    private Plan? _plan;
    private DateOnly _today;
    private ClockInfo? _lastClock;
    private TextBlock? _phase, _time, _title;
    private FrameworkElement? _playGlyph;
    private FrameworkElement? _pauseGlyph;
    private Button? _play;
    private Ellipse? _remaining;
    private ProgressBar? _progress;

    private TextBlock Label(string text, double size, bool emphatic = false) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = _ink,
        FontWeight = emphatic ? FontWeights.Bold : FontWeights.Normal,
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
        IsTextScaleFactorEnabled = false
    };

    private Button Press(UIElement content, string name, Action invoke, double radius = 8)
    {
        var button = new Button
        {
            Content = content,
            CornerRadius = new CornerRadius(radius),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            MinWidth = 0,
            MinHeight = 0,
            Background = new SolidColorBrush(Colors.Transparent),
            Foreground = _ink,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => invoke();
        if (!Spec.Timer && Spec.Fold == "")
            button.Style = (Style)Application.Current.Resources["WidgetTaskAction"];
        else
            ControlGlass.Attach(button, atRest: Spec.Timer);
        return button;
    }

    private FrameworkElement Glyph(string key, double size) => IconKit.Symbol(key, size, _ink);

    private void BuildFace()
    {
        _source = null;
        _lastClock = null;
        _remaining = null;
        _progress = null;
        _title = null;
        _face.Children.Clear();
        if (Spec.Fold != "")
        {
            _face.Children.Add(Press(Glyph(Spec.Timer ? "clock" : "list", 19), "展开" + Spec.Name, () =>
            {
                Spec.Fold = "";
                _kit.Commit(Spec);
            }, 17));
        }
        else if (Spec.Sticky && Spec.Timer) BuildTimer();
        else if (Spec.Timer) BuildFloatingTimer();
        else BuildTasks();
        Refresh();
    }

    internal void Refresh()
    {
        if (_closed) return;
        if (_highContrast != _accessibility.HighContrast) UpdateMaterial();
        if (Spec.Fold != "") return;
        if (Spec.Timer) UpdateTimer();
        else UpdateTasks();
    }

    private void BuildTasks()
    {
        var column = new StackPanel { Margin = new Thickness(16, 11, 16, 10), Spacing = 1 };
        var header = new Grid { Height = 32, ColumnSpacing = 8 };
        header.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        header.Children.Add(Label(Spec.Name, 16, true));
        _counter = Label("", Spec.Sticky ? 25 : 13, true);
        if (Spec.Sticky)
        {
            _counter.FontFamily = new FontFamily("Segoe UI Variable Display");
            var counter = _counter;
            var add = Press(counter, "添加待办", App.CreateTaskFromSticker, 16);
            add.MinWidth = 32;
            var plus = Glyph("plus", 16);
            void Swap(bool hover) => add.Content = hover || add.FocusState == FocusState.Keyboard ? plus : counter;
            add.PointerEntered += (_, _) => Swap(true);
            add.PointerExited += (_, _) => Swap(false);
            add.GotFocus += (_, _) => Swap(false);
            add.LostFocus += (_, _) => Swap(false);
            Grid.SetColumn(add, 1);
            header.Children.Add(add);
        }
        else
        {
            header.ColumnDefinitions.Add(new() { Width = new(30) });
            Grid.SetColumn(_counter, 1);
            _counter.Opacity = .64;
            header.Children.Add(_counter);
            var add = Press(IconKit.Icon("plus", 16, Accent), "添加待办", App.NewTask);
            Grid.SetColumn(add, 2);
            header.Children.Add(add);
            var rule = Rule();
            rule.VerticalAlignment = VerticalAlignment.Bottom;
            Grid.SetColumnSpan(rule, 3);
            header.Children.Add(rule);
        }
        column.Children.Add(header);
        _rows = new StackPanel();
        column.Children.Add(_rows);
        _face.Children.Add(column);
        _visibleTasks = null;
    }

    private void UpdateTasks()
    {
        var today = AppServices.Today;
        if (ReferenceEquals(_source, App.Tasks) && ReferenceEquals(_plan, App.Plan) && today == _today) return;
        _source = App.Tasks;
        _plan = App.Plan;
        _today = today;
        var pending = _source.Where(t => !t.Done && (!Spec.Star || t.Star)).ToArray();
        _counter.Text = pending.Length.ToString();
        var times = new Dictionary<string, string>();
        if (Spec.Wide && _plan.Date == today && _plan.Tasks.Length > 0)
        {
            int minute = App.Schedule.Start;
            foreach (var part in App.Schedule.Phases(_plan))
            {
                if (part.Type == "work" && part.Id.Length > 0)
                    times.TryAdd(part.Id, $"{minute / 60 % 24:00}:{minute % 60:00}");
                minute += part.Seconds / 60;
            }
        }
        var next = pending.Take(Spec.Wide ? 4 : 3)
            .Select(t => (t.Id, t.Title, Start: times.GetValueOrDefault(t.Id))).ToArray();
        if (_visibleTasks != null && _visibleTasks.SequenceEqual(next)) return;
        _visibleTasks = next;
        _rows.Children.Clear();
        if (next.Length == 0)
        {
            string empty = Spec.Star ? "暂无重要事项" : "暂无待办";
            var create = Press(Label(empty + "  ＋", 13), "添加待办", Spec.Sticky ? App.CreateTaskFromSticker : App.NewTask);
            create.Height = Spec.Sticky ? 88 : 68;
            _rows.Children.Add(create);
        }
        foreach (var (id, title, start) in next)
        {
            var line = new Grid { Height = !Spec.Sticky || Spec.Wide ? 29 : 37 };
            if (_rows.Children.Count > 0)
                line.Children.Add(new Border
                {
                    Background = _ink,
                    Height = 1,
                    Margin = new Thickness(25, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Top,
                    Opacity = .16
                });
            var check = Press(IconKit.TaskCircle(16, _ink, false),
                "完成 " + title, () => App.Toggle(id), 15);
            check.HorizontalAlignment = HorizontalAlignment.Left;
            check.Width = 28; check.Height = 28; check.Margin = new Thickness(-6, 0, 0, 0);
            line.Children.Add(check);
            var open = Press(Label(title, 13.5), "打开待办事项 " + title, () => App.Open("tasks"), 5);
            open.HorizontalContentAlignment = HorizontalAlignment.Left;
            open.Margin = new Thickness(25, 0, start != null ? 44 : 0, 0);
            line.Children.Add(open);
            if (start != null)
            {
                var time = Label(start, 12);
                time.HorizontalAlignment = HorizontalAlignment.Right;
                time.Opacity = .84;
                line.Children.Add(time);
            }
            _rows.Children.Add(line);
        }
    }

    private void BuildTimer()
    {
        var dial = new Grid { Width = 156, Height = 156 };
        var marks = new Canvas { Width = 156, Height = 156, IsHitTestVisible = false };
        dial.Children.Add(marks);
        for (int i = 0; i < 60; i++)
        {
            bool big = i % 5 == 0;
            double radians = Math.PI * i / 30;
            double dx = Math.Sin(radians), dy = -Math.Cos(radians);
            double r = big ? 62 : 65;
            marks.Children.Add(new Line
            {
                X1 = 78 + r * dx,
                Y1 = 78 + r * dy,
                X2 = 78 + 69 * dx,
                Y2 = 78 + 69 * dy,
                Stroke = _ink,
                StrokeThickness = big ? 1.5 : 1.05,
                Opacity = big ? .86 : .45
            });
        }
        Ellipse Ring(double opacity) => new()
        {
            Width = 147,
            Height = 147,
            Stroke = _ink,
            StrokeThickness = 2.65,
            Opacity = opacity,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        dial.Children.Add(Ring(.18));
        _remaining = Ring(1);
        _remaining.RenderTransform = new RotateTransform { Angle = -90, CenterX = 73.5, CenterY = 73.5 };
        dial.Children.Add(_remaining);
        var center = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 1,
            Margin = new Thickness(0, 5, 0, 0)
        };
        _phase = Label("", 12, true);
        _phase.HorizontalAlignment = HorizontalAlignment.Center;
        _phase.MaxWidth = 88;
        center.Children.Add(_phase);
        _time = Label("", 34);
        _time.FontFamily = new FontFamily("Segoe UI Variable Display");
        _time.CharacterSpacing = -25;
        _time.HorizontalAlignment = HorizontalAlignment.Center;
        center.Children.Add(_time);
        var icon = new Grid { Width = 33, Height = 33 };
        icon.Children.Add(new Ellipse { Fill = _ink, Opacity = .17 });
        _play = TimerButton(icon);
        _play.HorizontalAlignment = HorizontalAlignment.Center;
        _play.Margin = new Thickness(0, 3, 0, 0);
        center.Children.Add(_play);
        dial.Children.Add(center);
        _title = null;
        if (!Spec.Wide) { _face.Children.Add(dial); return; }
        dial.HorizontalAlignment = HorizontalAlignment.Left;
        dial.Margin = new Thickness(10, 0, 0, 0);
        _face.Children.Add(dial);
        var info = new StackPanel { Margin = new Thickness(176, 0, 18, 0), Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(Label("专注计划", 12));
        _title = Label("", 16, true);
        _title.TextWrapping = TextWrapping.Wrap;
        _title.MaxLines = 2;
        info.Children.Add(_title);
        var plan = Press(Label("查看时间安排  ›", 12), "打开专注计划", () => App.Open("focus"));
        plan.HorizontalAlignment = HorizontalAlignment.Left;
        plan.Height = 28;
        info.Children.Add(plan);
        _face.Children.Add(info);
    }

    private Button TimerButton(Grid icon)
    {
        _playGlyph = Glyph("play", 16);
        _playGlyph.Margin = new Thickness(1, 0, 0, 0);
        icon.Children.Add(_playGlyph);
        _pauseGlyph = Glyph("pause", 16);
        icon.Children.Add(_pauseGlyph);
        var button = Press(icon, "开始专注", App.Play, 17);
        button.VerticalAlignment = VerticalAlignment.Center;
        return button;
    }

    private void BuildFloatingTimer()
    {
        var panel = Col(4);
        panel.Margin = new(15, 8, 15, 8);
        _phase = Label("", 12, true);
        _phase.Opacity = .75;
        _time = Label("", 31, true);
        _time.FontFamily = new("Segoe UI Variable Display");
        var icon = new Grid { Width = 34, Height = 34 };
        icon.Children.Add(new Ellipse { Fill = BrushOf(Accent, 55) });
        _play = TimerButton(icon);
        panel.Children.Add(Split(Col(2, _phase, _time), _play));
        _progress = new ProgressBar { Minimum = 0, Maximum = 1, Foreground = BrushOf(Accent), Height = 5 };
        _progress.Margin = new(0, 4, 0, 0);
        AutomationProperties.SetName(_progress, "当前阶段进度");
        panel.Children.Add(_progress);
        if (Spec.Wide)
        {
            _title = Label("", 13);
            var open = Press(_title, "打开专注计划", () => App.Open("focus"));
            open.Height = 25;
            open.HorizontalContentAlignment = HorizontalAlignment.Left;
            panel.Children.Add(open);
        }
        _face.Children.Add(panel);
    }

    private void UpdateTimer()
    {
        var clock = App.Clock;
        if (clock == _lastClock) return;
        _lastClock = clock;
        int remaining = Math.Max(0, clock.Remaining);
        _time!.Text = $"{remaining / 60:00}:{remaining % 60:00}";
        _time.FontSize = remaining >= 6000 ? 28 : 34;
        _phase!.Text = !clock.Running && clock.Started ? "已暂停" : clock.Phase;
        _playGlyph!.Visibility = clock.Running ? Visibility.Collapsed : Visibility.Visible;
        _pauseGlyph!.Visibility = clock.Running ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(_play!, clock.Running ? "暂停" : clock.Started ? "继续" : "开始专注");
        if (_title != null) _title.Text = string.IsNullOrWhiteSpace(clock.Title) ? clock.Phase : clock.Title;
        double turns = Math.Clamp(clock.Fraction, 0, 1);
        if (_progress != null) _progress.Value = turns;
        if (_remaining == null) return;
        double radius = (_remaining.Width - _remaining.StrokeThickness) / 2;
        _remaining.StrokeDashArray = new DoubleCollection
        {
            Math.Max(.01, 2 * Math.PI * radius * turns / _remaining.StrokeThickness), 200
        };
    }
}
