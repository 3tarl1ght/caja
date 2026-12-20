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
    public string? GroupId { get; init; }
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
        _ when Sticky => (Wide ? 356 : 170, 170),
        _ when Timer => (Wide ? 320 : 236, Wide ? 140 : 106),
        _ => (Wide ? 320 : 236, Wide ? 174 : 146)
    };
}

public sealed record WidgetAppearance
{
    public bool Glass { get; set; } = true;
    public bool LiveBackdrop { get; set; }
    public string Ink { get; set; } = "auto";
    public int Refraction { get; set; } = 84;
    public int Dispersion { get; set; } = 75;
    public int Shine { get; set; } = 116;
    public int Frost { get; set; } = 24;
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
    internal bool LiveWallpaper { get; private set; }
    internal bool UsesLiveBackdrop => Style.LiveBackdrop || LiveWallpaper;

    internal WidgetKit(AppServices app, Window main)
    {
        (App, _main, _dark) = (app, main, app.Dark);
        _settle.Tick += (_, _) => SaveAppearance();
        Style = app.Store.List<WidgetAppearance>(StyleBucket).FirstOrDefault() ?? new();
        _items = app.Store.List<WidgetSpec>(Bucket);
        foreach (bool timer in new[] { false, true })
            if (!_items.Any(s => s.Timer == timer)) _items.Add(NewItem(timer, 0));
        foreach (var group in _items.GroupBy(s => s.GroupId ?? s.Id).ToArray())
        {
            var first = group.First();
            if (!group.Any(s => s.Sticky != first.Sticky)) _items.Add(OtherPlacement(first));
        }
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

    private static WidgetSpec OtherPlacement(WidgetSpec tile) => new()
    {
        GroupId = tile.GroupId ?? tile.Id,
        Created = tile.Created,
        Timer = tile.Timer,
        Sticky = !tile.Sticky,
        Wide = tile.Wide,
        Star = tile.Star,
        X = tile.X < .5 ? .77 : .16,
        Y = tile.Y < .5 ? .70 : .18
    };

    internal void ShowOtherPlacement(WidgetSpec tile)
    {
        var other = _items.Single(s => s.Id != tile.Id && (s.GroupId ?? s.Id) == (tile.GroupId ?? tile.Id));
        if (other.Visible) return;
        other.Visible = true;
        // The original anchors the group, even if it was a fresh default.
        App.Store.Write(Workspace.Edit.Save(Bucket, tile.Id, tile), Workspace.Edit.Save(Bucket, other.Id, other));
        Apply(other);
        RefreshManager();
        _nextImageCheck = default;
    }

    internal void Duplicate(WidgetSpec tile)
    {
        int count = _items.Count(s => s.Timer == tile.Timer && !s.Sticky);
        var copy = NewItem(tile.Timer, count);
        copy.Wide = tile.Wide;
        copy.Sticky = tile.Sticky;
        copy.Star = tile.Star;
        copy.Tuck = tile.Tuck;
        copy.Screen = tile.Screen;
        _items.Add(copy);
        _items.Add(OtherPlacement(copy));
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

    // Animated backgrounds show through the window directly. Only static
    // wallpapers are decoded, and that texture stays in memory.
    private async void RefreshWallpaper()
    {
        if (_loading) return;
        if (!Style.Glass || !_windows.Values.Any(w => w.Spec.Sticky))
        {
            _lastImage = null;
            Wallpaper = null;
            LiveWallpaper = false;
            return;
        }
        bool wasLive = LiveWallpaper;
        LiveWallpaper = TileDesktop.HasLiveWallpaper();
        if (UsesLiveBackdrop)
        {
            bool repaint = !wasLive && LiveWallpaper || Wallpaper != null;
            _lastImage = null;
            Wallpaper = null;
            if (repaint) RefreshStickerMaterial();
            return;
        }
        var path = TileDesktop.WallpaperPath();
        if (_lastImage == path)
        {
            if (wasLive) RefreshStickerMaterial();
            return;
        }
        _loading = true;
        try
        {
            var result = path == null ? null : await TileWallpaper.LoadAsync(path);
            if (_disposed || !Style.Glass || UsesLiveBackdrop || !_windows.Values.Any(w => w.Spec.Sticky)) return;
            _lastImage = path;
            Wallpaper = result;
            RefreshStickerMaterial();
        }
        finally { _loading = false; }
    }

    void RefreshStickerMaterial()
    {
        foreach (var win in _windows.Values.Where(w => w.Spec.Sticky)) win.UpdateMaterial();
    }

    public void Refresh()
    {
        if (_disposed) return;
        if (_windows.Count == 0) { _lastImage = null; Wallpaper = null; LiveWallpaper = false; return; }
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
            var pairs = group.GroupBy(item => item.GroupId ?? item.Id).ToArray();
            for (int i = 0; i < pairs.Length; i++)
                _managerBody.Children.Add(WidgetPanel(pairs[i].ToArray(), i, pairs.Length));
        }
        _managerBody.Children.Add(AppearancePanel());
        var note = Txt("拖动空白处移动，右键设置。显示桌面时，系统可能会收起贴纸。", 12, Muted, wrap: true);
        note.Margin = new(4, 0, 4, 2);
        _managerBody.Children.Add(note);
    }

    private FrameworkElement WidgetPanel(WidgetSpec[] pair, int index, int count)
    {
        var tile = pair[0];
        string name = (tile.Timer ? "番茄钟" : "待办事项") + (count > 1 ? $" {index + 1}" : "");
        var title = Heading(tile.Timer ? "clock" : "tasks", Ink, name,
            Txt("可同时开启桌面贴纸和悬浮置顶", 12, Muted));
        var actions = RowOf(5);
        if (count > 1)
            actions.Children.Add(IconBtn("trash", "移除" + name, () =>
            {
                App.Store.Write(pair.Select(p => new Workspace.Edit(Bucket, p.Id, null)).ToArray());
                foreach (var placement in pair)
                {
                    _items.Remove(placement);
                    placement.Visible = false;
                    Apply(placement);
                }
                RefreshManager();
            }, Muted, 15));
        actions.Children.Add(IconBtn("plus", "添加同类组件", () => Duplicate(tile), Tint, 15));

        var panel = Col(12, Split(title, actions));
        foreach (var placement in pair.OrderByDescending(p => p.Sticky))
            panel.Children.Add(PlacementPanel(placement, name, index));
        return Card(panel, 15);
    }

    private FrameworkElement PlacementPanel(WidgetSpec tile, string name, int index)
    {
        string mode = tile.Sticky ? "桌面贴纸" : "悬浮置顶";
        var details = Col(9);
        var caption = Txt("", 12, Muted, wrap: true);
        void Update()
        {
            details.Visibility = tile.Visible ? Visibility.Visible : Visibility.Collapsed;
            caption.Text = tile.Fold != "" && tile.Visible ? "已靠边收起"
                : tile.Sticky ? "贴在普通窗口下方，支持静态壁纸和动态透底" : "独立控制窗，保持在其他窗口上方";
        }
        void ApplyChanges()
        {
            Commit(tile, refreshManager: false);
            Update();
        }
        var enabled = ControlGlass.Toggle(name + " " + mode, tile.Visible, on => { tile.Visible = on; ApplyChanges(); });
        var layout = new List<FrameworkElement>
        {
            FieldGroup("尺寸", Picker(["小号", "中号"], tile.Wide ? 1 : 0, mode + "尺寸", i =>
                { tile.Wide = i == 1; tile.Fold = ""; ApplyChanges(); }))
        };
        if (!tile.Timer)
            layout.Add(FieldGroup("内容", Picker(["待办事项", "仅重要"], tile.Star ? 1 : 0, mode + "待办筛选", i =>
                { tile.Star = i == 1; ApplyChanges(); })));
        details.Children.Add(ChoiceGrid(layout));
        var tuck = ControlGlass.Toggle("靠边半隐藏", tile.Tuck, on =>
        {
            tile.Tuck = on;
            if (!tile.Tuck) tile.Fold = "";
            ApplyChanges();
        });
        details.Children.Add(Split(RowOf(9, Txt("靠边半隐藏", 13), tuck), Btn("找回位置", () =>
        {
            var reset = NewItem(tile.Timer, index);
            if (tile.GroupId != null) reset = OtherPlacement(reset);
            tile.Fold = ""; tile.Screen = ""; tile.X = reset.X; tile.Y = reset.Y;
            ApplyChanges();
        }, null, false, true)));
        Update();
        return Col(8, Rule(), Split(Col(3, Txt(mode, 14, Ink, true), caption), enabled), details);
    }

    private FrameworkElement AppearancePanel()
    {
        var title = Heading("spark", Ink, "玻璃效果", Txt("应用于桌面贴纸", 12, Muted));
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
            var source = Picker(["自动识别", "实时透底"], Style.LiveBackdrop ? 1 : 0, "贴纸背景来源", i =>
            {
                Style.LiveBackdrop = i == 1;
                SaveAppearance();
                RefreshWallpaper();
                LoadDials();
            });
            settings.Children.Add(Split(Txt("背景来源", 13), source));
            if (!UsesLiveBackdrop)
            {
                settings.Children.Add(Dial("折射", Style.Refraction, v => Style.Refraction = v));
                settings.Children.Add(Dial("色散", Style.Dispersion, v => Style.Dispersion = v));
            }
            settings.Children.Add(Dial("高光", Style.Shine, v => Style.Shine = v));
            settings.Children.Add(Dial(UsesLiveBackdrop ? "底色浓度" : "模糊", Style.Frost, v => Style.Frost = v));
            settings.Children.Add(Split(
                Txt("静态壁纸可调折射与色散。动态壁纸实时透底，可调高光和底色浓度。", 12, Muted, wrap: true),
                Btn("恢复默认", () =>
                {
                    Style = new();
                    ink.SelectedIndex = 2;
                    SaveAppearance();
                    LoadDials();
                }, null, false, true)));
        }
        var chevron = new Border();
        var disclosure = Hit(Split(RowOf(8, UI.Glyph("tune", 15, Muted), Txt("玻璃调校", 13, Ink, true)), chevron),
            () => { _expanded = !_expanded; Expand(); }, "玻璃调校", fill: true, glassAtRest: true);
        disclosure.Padding = new(2, 2, 6, 2);
        disclosure.MinHeight = 34;
        disclosure.CornerRadius = new(17);
        void Expand()
        {
            if (_expanded && settings.Children.Count == 0) LoadDials();
            settings.Visibility = _expanded ? Visibility.Visible : Visibility.Collapsed;
            chevron.Child = UI.Glyph(_expanded ? "expand" : "right", 12, Muted);
        }
        Expand();
        var details = Col(8, Rule(), disclosure, settings);
        void Update() => details.Visibility = ink.Visibility = Style.Glass ? Visibility.Visible : Visibility.Collapsed;
        var toggle = ControlGlass.Toggle("玻璃效果", Style.Glass, on => { Style.Glass = on; SaveAppearance(); Update(); });
        Update();
        return Card(Col(10, Split(title, RowOf(12, ink, toggle)), details), 15);
    }

    private Grid Dial(string title, int value, Action<int> setter)
    {
        var label = Txt(title, 13); label.Width = 60;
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

