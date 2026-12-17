using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Caja.Local;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Caja.Windows;

// These records only describe this device. The task and timer data stay in AppServices.
public sealed record WidgetSpec
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public long Created { get; init; } = DateTime.UtcNow.Ticks;
    public bool Timer { get; init; }
    public bool Visible { get; set; }
    public bool Wide { get; set; }
    public bool Star { get; set; }
    public bool Sticky { get; set; }
    public bool Tuck { get; set; } = true;
    public string Screen { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public string Fold { get; set; } = "";

    [JsonIgnore] public string Name => Timer ? "番茄钟" : Star ? "重要事项" : "待办事项";
    [JsonIgnore]
    public (int Width, int Height) Size => Fold switch
    {
        "L" or "R" => (36, 72),
        "T" or "B" => (72, 36),
        _ => (Wide ? 356 : 170, 170)
    };
}

public sealed record WidgetAppearance
{
    public bool Glass { get; set; } = true;
    public string Ink { get; set; } = "light";
    public int Refraction { get; set; } = 100;
    public int Dispersion { get; set; } = 100;
    public int Shine { get; set; } = 100;
    public int Frost { get; set; } = 100;
}

internal sealed class WidgetKit : IDisposable
{
    private const string Bucket = "widgets";
    private const string StyleBucket = "widget-style";
    private readonly List<WidgetSpec> _items;
    private readonly Dictionary<string, WidgetWindow> _windows = new();
    private readonly Window _main;
    private CajaDialog? _manager;
    private StackPanel? _managerBody;
    private bool _expanded;
    private bool _disposed;
    private bool _loading;
    private DateTime _nextCheck;
    private DateTime _nextImageCheck;
    private string? _lastImage;
    private bool _dark;
    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(150) };

    internal AppServices App { get; }
    public bool HasVisible => _windows.Count > 0;
    internal WidgetAppearance Style { get; private set; }
    internal TileMonitor[] Monitors { get; private set; } = TileDesktop.Screens();
    internal TileWallpaper? Wallpaper { get; private set; }

    internal WidgetKit(AppServices app, Window main)
    {
        (App, _main, _dark) = (app, main, app.Dark);
        _settle.Tick += (_, _) => SaveAppearance();
        Style = app.Store.List<WidgetAppearance>(StyleBucket).FirstOrDefault() ?? new();
        _items = app.Store.List<WidgetSpec>(Bucket);
        foreach (bool timer in new[] { false, true })
            if (!_items.Any(s => s.Timer == timer)) _items.Add(NewItem(timer, 0));
        SortItems();
        foreach (var tile in _items.Where(s => s.Visible))
        {
            tile.X = Math.Clamp(tile.X, 0, 1);
            tile.Y = Math.Clamp(tile.Y, 0, 1);
            if (!tile.Tuck || tile.Fold is not ("L" or "R" or "T" or "B")) tile.Fold = "";
            Apply(tile);
        }
    }

    private static WidgetSpec NewItem(bool timer, int copy) => new()
    {
        Timer = timer,
        Wide = !timer,
        Visible = copy > 0,
        X = copy == 0 ? (timer ? .87 : .13) : .08 + (.23 * copy + (timer ? .41 : 0)) % .81,
        Y = copy == 0 ? (timer ? .616 : .188) : .05 + (.31 * copy + (timer ? .36 : 0)) % .86
    };

    internal void Remember(WidgetSpec spec) => App.Store.Put(Bucket, spec.Id, spec);

    private void SortItems() => _items.Sort((a, b) =>
        a.Timer == b.Timer ? a.Created.CompareTo(b.Created) : a.Timer.CompareTo(b.Timer));

    private void Apply(WidgetSpec tile)
    {
        if (!tile.Visible)
        {
            if (_windows.Remove(tile.Id, out var existing)) existing.Close();
            return;
        }
        if (_windows.TryGetValue(tile.Id, out var win)) win.Rebuild();
        else
        {
            var widget = new WidgetWindow(this, tile);
            _windows.Add(tile.Id, widget);
            widget.Closed += (_, _) =>
            {
                // Alt+F4 is a per-window hide. Shutting down the app preserves the layout.
                if (_disposed || !_windows.Remove(tile.Id)) return;
                tile.Visible = false;
                Remember(tile);
                RefreshManager();
            };
            widget.ShowTile();
        }
    }

    internal void Commit(WidgetSpec tile, bool refreshManager = true)
    {
        if (_disposed) return;
        Remember(tile);
        Apply(tile);
        if (refreshManager) RefreshManager();
        _nextImageCheck = default;
    }

    internal void Duplicate(WidgetSpec tile)
    {
        if (App.Store.Get<WidgetSpec>(Bucket, tile.Id) == null) Remember(tile);
        int count = _items.Count(s => s.Timer == tile.Timer);
        var copy = NewItem(tile.Timer, count);
        copy.Wide = tile.Wide;
        copy.Sticky = tile.Sticky;
        copy.Star = tile.Star;
        copy.Tuck = tile.Tuck;
        copy.Screen = tile.Screen;
        _items.Add(copy);
        SortItems();
        Commit(copy);
    }

    private void SaveAppearance()
    {
        _settle.Stop();
        if (_disposed) return;
        App.Store.Put(StyleBucket, "desktop", Style);
        _nextImageCheck = default;
        foreach (var win in _windows.Values) win.UpdateMaterial();
    }

    internal TileMonitor MonitorOf(WidgetSpec spec) =>
        Monitors.FirstOrDefault(m => m.Device == spec.Screen, Monitors[0]);

    // No screen capture. Only a local, non-cloud wallpaper may be decoded as
    // a texture. Drop it when the last glass sticker is gone.
    private async void RefreshWallpaper()
    {
        if (_loading) return;
        if (!Style.Glass || !_windows.Values.Any(w => w.Spec.Sticky))
        {
            _lastImage = null;
            Wallpaper = null;
            return;
        }
        var path = TileDesktop.WallpaperPath();
        if (_lastImage == path) return;
        _loading = true;
        try
        {
            var result = path == null ? null : await TileWallpaper.LoadAsync(path);
            if (_disposed) return;
            _lastImage = path;
            Wallpaper = result;
            foreach (var win in _windows.Values.Where(w => w.Spec.Sticky)) win.UpdateMaterial();
        }
        finally { _loading = false; }
    }

    public void Refresh()
    {
        if (_disposed) return;
        if (_windows.Count == 0) { _lastImage = null; Wallpaper = null; return; }
        var now = DateTime.UtcNow;
        if (now >= _nextCheck)
        {
            _nextCheck = now.AddSeconds(2);
            var monitors = TileDesktop.Screens();
            if (!monitors.SequenceEqual(Monitors))
            {
                Monitors = monitors;
                foreach (var win in _windows.Values) win.Restore();
            }
        }
        if (now >= _nextImageCheck)
        {
            _nextImageCheck = now.AddSeconds(15);
            RefreshWallpaper();
        }
        bool darkChanged = App.Dark != _dark;
        _dark = App.Dark;
        foreach (var win in _windows.Values)
        {
            if (darkChanged) win.UpdateMaterial();
            win.Refresh();
        }
    }

    public async void ShowManager()
    {
        if (_disposed) return;
        if (!_main.AppWindow.IsVisible) App.Open("home");
        _main.Activate();
        if (_manager != null) return;
        _managerBody = Col(12);
        _expanded = false;
        var dialog = new CajaDialog
        {
            Title = "桌面组件库",
            BodyWidth = 500,
            CloseButtonText = "完成",
            RequestedTheme = App.Dark ? ElementTheme.Dark : ElementTheme.Light,
            XamlRoot = _main.Content.XamlRoot,
            Content = _managerBody
        };
        _manager = dialog;
        try
        {
            RefreshManager();
            await dialog.ShowAsync();
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            App.Notify("请先关闭当前对话框，再打开桌面组件库。");
        }
        finally { _manager = null; _managerBody = null; }
    }

    private void RefreshManager()
    {
        if (_managerBody == null || _disposed) return;
        // The dialog owns the single vertical scroller. Retain it across structural edits.
        _managerBody.Children.Clear();
        foreach (var group in _items.GroupBy(item => item.Timer))
        {
            int number = 1, count = group.Count();
            foreach (var tile in group)
                _managerBody.Children.Add(WidgetPanel(tile, number++, count));
        }
        _managerBody.Children.Add(AppearancePanel());
        var note = Txt("拖动空白处移动，右键设置。显示桌面时，系统可能会收起贴纸。", 12, Muted, wrap: true);
        note.Margin = new(4, 0, 4, 2);
        _managerBody.Children.Add(note);
    }

    private FrameworkElement WidgetPanel(WidgetSpec tile, int number, int count)
    {
        string name = (tile.Timer ? "番茄钟" : "待办事项") + (count > 1 ? $" {number}" : "");
        var details = Col(9);
        var caption = Txt("", 12, Muted, wrap: true);
        void Update()
        {
            details.Visibility = tile.Visible ? Visibility.Visible : Visibility.Collapsed;
            caption.Text = tile.Visible
                ? (tile.Fold != "" ? "已靠边收起" : tile.Sticky ? "贴在普通窗口下方" : "悬浮在其他窗口上方")
                : tile.Timer ? "显示当前阶段和剩余时间" : "在桌面查看和完成待办";
        }
        void ApplyChanges()
        {
            Commit(tile, refreshManager: false);
            Update();
        }
        var title = Heading(tile.Timer ? "clock" : "tasks", Ink, name, caption);
        var actions = RowOf(5);
        if (count > 1)
            actions.Children.Add(IconBtn("trash", "移除" + name, () =>
            {
                App.Store.Delete(Bucket, tile.Id);
                _items.Remove(tile);
                tile.Visible = false;
                Apply(tile);
                RefreshManager();
            }, Muted, 15));
        actions.Children.Add(IconBtn("plus", "添加同类组件", () => Duplicate(tile), Tint, 15));
        actions.Children.Add(Switch(name, tile.Visible, enabled => { tile.Visible = enabled; ApplyChanges(); }));
        var layout = new List<FrameworkElement>
        {
            FieldGroup("显示方式", Picker(["悬浮置顶", "桌面贴纸"], tile.Sticky ? 1 : 0, "显示方式", i =>
                { tile.Sticky = i == 1; ApplyChanges(); })),
            FieldGroup("尺寸", Picker(["小号", "中号"], tile.Wide ? 1 : 0, "组件尺寸", i =>
                { tile.Wide = i == 1; tile.Fold = ""; ApplyChanges(); }))
        };
        if (!tile.Timer)
            layout.Add(FieldGroup("内容", Picker(["待办事项", "仅重要"], tile.Star ? 1 : 0, "待办筛选", i =>
                { tile.Star = i == 1; ApplyChanges(); })));
        details.Children.Add(ChoiceGrid(layout));
        var tuck = new CheckBox { IsChecked = tile.Tuck, Content = "靠边半隐藏", MinWidth = 0, FontSize = 13, Foreground = BrushOf(Ink) };
        tuck.Checked += ChangeTuck;
        tuck.Unchecked += ChangeTuck;
        void ChangeTuck(object sender, RoutedEventArgs e)
        {
            tile.Tuck = tuck.IsChecked == true;
            if (!tile.Tuck) tile.Fold = "";
            ApplyChanges();
        }
        details.Children.Add(Split(tuck, Btn("找回位置", () =>
        {
            var reset = NewItem(tile.Timer, number - 1);
            tile.Fold = ""; tile.Screen = ""; tile.X = reset.X; tile.Y = reset.Y;
            ApplyChanges();
        }, null, false, true)));
        Update();
        return Card(Col(12, Split(title, actions), details), 15);
    }

    private FrameworkElement AppearancePanel()
    {
        var title = Heading("spark", Ink, "玻璃效果", Txt("应用于所有桌面组件", 12, Muted));
        var ink = Picker(["统一白字", "统一黑字", "自动字色"],
            Style.Ink == "dark" ? 1 : Style.Ink == "auto" ? 2 : 0, "组件字色", i =>
            {
                Style.Ink = i == 1 ? "dark" : i == 2 ? "auto" : "light";
                SaveAppearance();
            });
        var settings = Col(8);
        void LoadDials()
        {
            settings.Children.Clear();
            settings.Children.Add(Dial("折射", Style.Refraction, v => Style.Refraction = v));
            settings.Children.Add(Dial("色散", Style.Dispersion, v => Style.Dispersion = v));
            settings.Children.Add(Dial("高光", Style.Shine, v => Style.Shine = v));
            settings.Children.Add(Dial("模糊", Style.Frost, v => Style.Frost = v));
            settings.Children.Add(Split(
                Txt("桌面贴纸可用本机壁纸折射，悬浮窗使用系统亚克力。", 12, Muted, wrap: true),
                Btn("恢复默认", () =>
                {
                    Style = new();
                    ink.SelectedIndex = 0;
                    SaveAppearance();
                    LoadDials();
                }, null, false, true)));
        }
        var chevron = new Border();
        var disclosure = Hit(Split(RowOf(8, UI.Glyph("tune", 15, Muted), Txt("玻璃调校", 13, Ink, true)), chevron),
            () => { _expanded = !_expanded; Expand(); }, "玻璃调校", true);
        disclosure.Padding = new(2, 2, 6, 2);
        disclosure.MinHeight = 30;
        void Expand()
        {
            if (_expanded && settings.Children.Count == 0) LoadDials();
            settings.Visibility = _expanded ? Visibility.Visible : Visibility.Collapsed;
            chevron.Child = UI.Glyph(_expanded ? "expand" : "right", 12, Muted);
        }
        Expand();
        var details = Col(8, Rule(), disclosure, settings);
        void Update() => details.Visibility = ink.Visibility = Style.Glass ? Visibility.Visible : Visibility.Collapsed;
        var toggle = Switch("玻璃效果", Style.Glass, on => { Style.Glass = on; SaveAppearance(); Update(); });
        Update();
        return Card(Col(10, Split(title, RowOf(12, ink, toggle)), details), 15);
    }

    private Grid Dial(string title, int value, Action<int> setter)
    {
        var label = Txt(title, 13); label.Width = 40;
        var number = Txt(value + "%", 13, Muted); number.Width = 46;
        number.TextAlignment = TextAlignment.Right;
        var slider = new Slider { Minimum = 0, Maximum = 180, StepFrequency = 1, Value = value, Height = 26 };
        GlassThumb.Attach(slider, Night ? "DFDFDF" : "484848", Night ? "555555" : "DEDEDE");
        AutomationProperties.SetName(slider, title);
        slider.ValueChanged += (_, _) =>
        {
            setter((int)slider.Value);
            number.Text = ((int)slider.Value) + "%";
            _settle.Stop();
            _settle.Start();
        };
        return Split(Leading(label, slider, 8), number, gap: 10);
    }

    private static Grid Leading(FrameworkElement first, FrameworkElement rest, double spacing)
    {
        var grid = new Grid { ColumnSpacing = spacing };
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        grid.Children.Add(first);
        Grid.SetColumn(rest, 1); grid.Children.Add(rest);
        return grid;
    }

    private static FrameworkElement Heading(string icon, string color, string title, TextBlock caption)
    {
        var badge = new Border
        {
            Background = BrushOf(color, Night ? (byte)25 : (byte)14),
            CornerRadius = new(12), Width = 38, Height = 38,
            Child = UI.Glyph(icon, 21, color)
        };
        return Leading(badge, Col(1, Txt(title, 15, Ink, true), caption), 11);
    }

    private static FrameworkElement FieldGroup(string label, FrameworkElement entry) =>
        Col(5, Txt(label, 12, Muted), entry);

    private static Grid ChoiceGrid(List<FrameworkElement> fields)
    {
        var grid = new Grid { ColumnSpacing = 10, RowSpacing = 8 };
        foreach (var field in fields) grid.Children.Add(field);
        void Arrange(int columns)
        {
            if (grid.ColumnDefinitions.Count == columns) return;
            grid.ColumnDefinitions.Clear(); grid.RowDefinitions.Clear();
            for (int i = 0; i < columns; i++) grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
            for (int i = 0; i < fields.Count; i++)
            {
                if (i % columns == 0) grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
                Grid.SetRow(fields[i], i / columns); Grid.SetColumn(fields[i], i % columns);
            }
        }
        Arrange(fields.Count);
        grid.SizeChanged += (_, e) => Arrange(e.NewSize.Width < fields.Count * 120 ? 1 : fields.Count);
        return grid;
    }

    private static CajaChoice Picker(string[] labels, int index, string description, Action<int> selected)
    {
        var picker = new CajaChoice
        {
            ItemsSource = labels, SelectedIndex = index,
            MinWidth = 105, HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(picker, description);
        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedIndex < 0 || picker.SelectedIndex == index) return;
            index = picker.SelectedIndex;
            selected(index);
        };
        return picker;
    }

    private static FrameworkElement Switch(string name, bool value, Action<bool> changed)
    {
        var highContrast = new global::Windows.UI.ViewManagement.AccessibilitySettings().HighContrast;
        var knob = new Border
        {
            Width = 18, Height = 18, CornerRadius = new(9), Background = BrushOf("FFFFFF"),
            BorderThickness = new(1), BorderBrush = BrushOf("000000", 20),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        var track = new Border { Width = 40, Height = 23, CornerRadius = new(12), Padding = new(2.5), Child = knob };
        var toggle = new Microsoft.UI.Xaml.Controls.Primitives.ToggleButton
        {
            Content = highContrast ? null : track, IsChecked = value, Padding = new(0), BorderThickness = new(0),
            MinWidth = 0, MinHeight = 0, Width = 44, Height = 32, CornerRadius = new(16),
            FocusVisualPrimaryBrush = BrushOf(Ink, 192), FocusVisualSecondaryBrush = BrushOf(Ink, 0),
            FocusVisualPrimaryThickness = new(1), FocusVisualMargin = new(1)
        };
        AutomationProperties.SetName(toggle, name);
        void Update(bool animated)
        {
            bool on = toggle.IsChecked == true;
            if (highContrast) { toggle.Content = on ? "开" : "关"; return; }
            track.Background = on ? BrushOf(Night ? "EAEAEA" : "333333") : BrushOf(Night ? "606060" : "CFCFCF");
            knob.Background = BrushOf(on && Night ? "292929" : "FFFFFF");
            var target = new System.Numerics.Vector3(on ? 17 : 0, 0, 0);
            if (!animated || !new global::Windows.UI.ViewManagement.UISettings().AnimationsEnabled)
            {
                knob.Translation = target;
                return;
            }
            var compositor = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(track).Compositor;
            var animation = compositor.CreateVector3KeyFrameAnimation();
            animation.Target = nameof(UIElement.Translation);
            animation.Duration = TimeSpan.FromMilliseconds(165);
            animation.InsertKeyFrame(1, target, compositor.CreateCubicBezierEasingFunction(new(.16f, .82f), new(.25f, 1)));
            knob.StartAnimation(animation);
        }
        if (!highContrast)
        {
            var clear = BrushOf(Paper, 0);
            toggle.Background = clear;
            foreach (var state in new[] { "PointerOver", "Pressed", "Checked", "CheckedPointerOver", "CheckedPressed" })
                toggle.Resources["ToggleButtonBackground" + state] = clear;
        }
        Update(false);
        toggle.Checked += Changed;
        toggle.Unchecked += Changed;
        void Changed(object sender, RoutedEventArgs e) { Update(true); changed(toggle.IsChecked == true); }
        return toggle;
    }

    public void Dispose()
    {
        if (_disposed) return;
        if (_settle.IsEnabled)
        {
            _settle.Stop();
            App.Store.Put(StyleBucket, "desktop", Style);
        }
        _disposed = true;
        _manager?.Hide();
        foreach (var win in _windows.Values.ToArray()) win.Close();
        _windows.Clear();
        Wallpaper = null;
    }
}

