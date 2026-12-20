using Microsoft.UI.Windowing;

using global::Windows.Graphics;

namespace Caja.Windows;

internal sealed partial class MainWindow : Window
{
    readonly AppServices app;
    WidgetKit? widgets;
    Tray? tray;
    bool exiting;
    readonly Grid root = new();
    readonly Grid body = new();
    readonly StackPanel captions = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 6, 24, 0), Spacing = 8 };
    readonly Border nav = new() { Margin = new(9, 9, 0, 9) };
    readonly Border main = new() { Padding = new(31, 6, 31, 26) };
    readonly Border notice = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Padding = new(18, 10, 18, 11), Margin = new(0, 0, 0, 18), CornerRadius = new(22), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromMilliseconds(400) };
    readonly Dictionary<string, (string Name, string Icon)> modules = new()
    {
        ["home"] = ("工作台", "home"),
        ["calendar"] = ("日历计划", "calendar"),
        ["countdowns"] = ("倒计时", "countdowns"),
        ["focus"] = ("专注计划", "focus"),
        ["star"] = ("重要事项", "star"),
        ["tasks"] = ("待办事项", "tasks"),
        ["categories"] = ("分类管理", "folder"),
        ["favorites"] = ("文本收藏", "favorites"),
        ["reports"] = ("周报记录", "reports"),
        ["transfer"] = ("临时中转", "transfer"),
        ["widgets"] = ("桌面组件", "widgets"),
        ["settings"] = ("设置", "settings")
    };
    string page = "home";
    DateTime hide, cleanup;
    DateOnly today = AppServices.Today;
    int remaining = -1;
    bool closed, editing;
    Action? updateClock;
    LibraryViews? library;
    public MainWindow(AppServices app)
    {
        this.app = app;
        Title = "Caja";
        AppWindow.SetIcon(IconKit.ShellIcon);
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        double scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        var w = Math.Min((int)(1250 * scale), area.Width - 24);
        var h = Math.Min((int)(800 * scale), area.Height - 24);
        if (AppWindow.Presenter is OverlappedPresenter presenter) { presenter.PreferredMinimumWidth = (int)Math.Min(w, 780 * scale); presenter.PreferredMinimumHeight = (int)Math.Min(h, 560 * scale); }
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h));
        var strip = new Grid { Height = 38, Background = BrushOf(Paper, 0), Margin = new(0, 0, 132, 0) };
        body.ColumnDefinitions.Add(new() { Width = new(225) });
        body.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        var content = Sections(strip, main, 0); Grid.SetColumn(content, 1);
        body.Children.Add(nav); body.Children.Add(content);
        root.Children.Add(body); root.Children.Add(captions); root.Children.Add(notice); Content = root;
        Canvas.SetZIndex(captions, 1);
        WindowFrame.Attach(this, root, strip, captions);
        app.Navigate = key => { Reveal(); Go(key); };
        app.CreateTask = () => { Reveal(); EditTask(); };
        app.CreateTaskFromSticker = () => { Reveal(); EditTask(fromSticker: true); };
        app.Toast = Notify;
        app.Timer.Reminder += text =>
        {
            Title = "Caja  ·  " + text;
            tray?.Alert(text);
            if (GetForegroundWindow() != WinRT.Interop.WindowNative.GetWindowHandle(this)) { FlashWindow(WinRT.Interop.WindowNative.GetWindowHandle(this), true); }
            MessageBeep(0x40);
        };
        app.Timer.Changed += () => Title = "Caja";
        app.Refresh = () => { if (!closed) DispatcherQueue.TryEnqueue(() => { if (!closed) { Draw(page is not ("reports" or "transfer" or "favorites")); widgets?.Refresh(); } }); };
        root.SizeChanged += (_, e) =>
        {
            bool compact = e.NewSize.Width < 980;
            body.ColumnDefinitions[0].Width = new(compact ? 66 : 225);
            main.Padding = new(compact ? 15 : 31, 6, compact ? 15 : 31, 22);
            if (compact != mini) { mini = compact; Draw(false); }
            int boundary = page switch { "home" => 855, "settings" => 860, "focus" => 790, _ => 0 };
            if ((e.NewSize.Width < boundary) != (e.PreviousSize.Width < boundary)) Draw();
        };
        AppWindow.Closing += (_, args) =>
        {
            library?.FlushDay();
            if (!exiting && (widgets?.HasVisible == true || app.Clock.Running) && tray?.Install() == true)
            {
                args.Cancel = true;
                AppWindow.Hide();
            }
        };
        Closed += (_, _) => { library?.FlushDay(); closed = true; tick.Stop(); tray?.Dispose(); widgets?.Dispose(); app.Store.Dispose(); };
        Draw();
    }
    [System.Runtime.InteropServices.DllImport("user32")] static extern uint GetDpiForWindow(IntPtr hwnd);
    [System.Runtime.InteropServices.DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32")] static extern bool FlashWindow(IntPtr hwnd, bool invert);
    [System.Runtime.InteropServices.DllImport("user32")] static extern bool MessageBeep(uint type);
    bool mini;
    void Reveal()
    {
        if (!AppWindow.IsVisible) AppWindow.Show();
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p) p.Restore();
        Activate();
        tray?.Remove();
    }
    void ExitApplication()
    {
        if (closed || exiting) return;
        // FocusTimer persists the current phase and its start time on every
        // transition. The normal Closed handler flushes drafts and disposes the host.
        exiting = true;
        Close();
    }
    public void Start(EventWaitHandle exitRequest)
    {
        tray = new(this, () => DispatcherQueue.TryEnqueue(Reveal),
            () => DispatcherQueue.TryEnqueue(() => { Reveal(); widgets?.ShowManager(); }),
            () => DispatcherQueue.TryEnqueue(ExitApplication));
        widgets = new WidgetKit(app, this);
        tick.Tick += (_, _) =>
        {
            if (closed || exiting) return;
            if (exitRequest.WaitOne(0)) { ExitApplication(); return; }
            app.Timer.Tick();
            updateCountdowns?.Invoke();
            updateCalendar?.Invoke();
            if (DateTime.Now >= hide) notice.Visibility = Visibility.Collapsed;
            if (File.Exists(Path.Combine(app.Folder, "activate"))) { File.Delete(Path.Combine(app.Folder, "activate")); Reveal(); }
            if (DateTime.Now >= cleanup)
            {
                if (app.Store.Sweep() > 0) { library?.RefreshExpiry(); if (page == "home") Draw(); }
                if (today != AppServices.Today)
                {
                    bool follow = app.Date == today; today = AppServices.Today;
                    if (follow && app.Timer.Active == null) app.SelectDate(today);
                }
                cleanup = DateTime.Now.AddSeconds(30);
            }
            var current = app.Clock.Remaining;
            widgets?.Refresh(); if (current == remaining) return;
            remaining = current; updateClock?.Invoke();
        };
        tick.Start();
    }
    void Notify(string s)
    {
        notice.Child = Txt(s, 14, Paper, true, true); notice.Background = BrushOf(Ink, 245);
        notice.Visibility = Visibility.Visible; hide = DateTime.Now.AddSeconds(4.5);
    }
    void Go(string key, string? taskCategory = null)
    {
        if (key == "widgets") { widgets?.ShowManager(); return; }
        bool changed = key != page;
        if (changed) { query = ""; status = 0; category = ""; scrollOffset = 0; }
        if (taskCategory != null) category = taskCategory;
        page = key; Draw(focusEntry: true);
        if (changed) UI.Enter(main.Child, 7, 160);
    }
    void ApplyWorkspacePalette()
    {
        var accessibility = new global::Windows.UI.ViewManagement.AccessibilitySettings();
        var prefs = app.Preferences;
        // The HWND still has transparent corners. Only the shell and sidebar
        // receive the selected color, behind the existing content surfaces.
        body.Background = accessibility.HighContrast
            ? WorkspacePalette.Find("neutral").Background(Night)
            : prefs.Background == WorkspaceGradient.Key && prefs.CustomGradient is { } custom
                ? custom.Background(Night)
                : WorkspacePalette.Find(prefs.Background).Background(Night);
        root.Resources[WorkspacePalette.SurfaceResource] = body.Background;
    }

    void Draw(bool refresh = true, bool focusEntry = false)
    {
        Night = app.Dark;
        root.RequestedTheme = Night ? ElementTheme.Dark : ElementTheme.Light;
        ApplyWorkspacePalette();
        var navigationPadding = mini ? new Thickness(6, 13, 6, 11) : new Thickness(12, 15, 12, 11);
        Button Entry(string key, int count = 0)
        {
            var title = modules[key].Name; bool on = page == key;
            var glyph = IconKit.Module(modules[key].Icon, 20);
            UIElement label = mini ? glyph : Split(RowOf(11, glyph, Txt(title, 14, on ? Tint : Ink, on)), Txt(count > 0 ? count.ToString() : "", 12, on ? Tint : Muted));
            var btn = Hit(label, () => Go(key), title, fill: true, cardSurface: true);
            AutomationProperties.SetAutomationId(btn, "Navigation-" + key);
            btn.Height = 41; btn.CornerRadius = new(13); btn.Padding = new(mini ? 0 : 12, 0, mini ? 0 : 13, 0);
            if (on)
            {
                ControlGlass.Highlight(btn);
                AutomationProperties.SetItemStatus(btn, "已选择");
                if (focusEntry) btn.Loaded += FocusDestination;
            }
            if (mini) ToolTipService.SetToolTip(btn, title);
            return btn;
        }
        var mark = IconKit.Mark(mini ? 34 : 37);
        var logo = mini ? RowOf(0, mark) : RowOf(9, mark, Txt("Caja", 24, Ink, true));
        logo.Margin = mini ? new(5, 3, 0, 10) : new(7, 2, 0, 11);
        var items = Col(3, Entry("home"));
        bool grouped = false;
        foreach (var key in app.Preferences.Order.Where(k => modules.ContainsKey(k) && !app.Preferences.Hidden.Contains(k)))
        {
            if (!grouped && key is "favorites" or "reports" or "transfer")
            {
                var group = Rule();
                group.Margin = new(9, 8, 9, 8);
                items.Children.Add(group); grouped = true;
            }
            int n = key switch { "star" => app.Tasks.Count(t => !t.Done && t.Star), "tasks" => app.Tasks.Count(t => !t.Done), "focus" => app.Plan.Tasks.Length, _ => 0 };
            items.Children.Add(Entry(key, n));
        }
        if (!mini)
        {
            var cats = app.Categories;
            if (!app.Preferences.Hidden.Contains("tasks")) items.Children.Add(Entry("categories"));
            if (cats.Length > 0 && !app.Preferences.Hidden.Contains("tasks"))
            {
                var t = Txt("分类", 12, Muted, true); t.Margin = new(14, 14, 0, 4); items.Children.Add(t);
                foreach (string cat in cats)
                {
                    var b = Hit(RowOf(13, Dot(Shade(cat)), Txt(cat)), () => Go("tasks", cat), cat, true);
                    b.Padding = new(17, 6, 0, 6); items.Children.Add(b);
                }
            }
        }
        if (mini && !app.Preferences.Hidden.Contains("tasks")) items.Children.Add(Entry("categories"));
        var bottom = Col(3, Entry("widgets"), Entry("settings"));
        if (!mini)
        {
            bottom.Children.Add(Rule()); var mode = RowOf(8, Glyph("laptop", 14, Muted), Txt("离线版", 12, Muted));
            mode.Margin = new(13, 8, 0, 3); bottom.Children.Add(mode);
        }
        var scroll = Scroll(new Border { Padding = new(8, 7, 8, 7), Child = items });
        scroll.Margin = new(-8, -7, -8, -7);
        var stack = Sections(scroll, bottom, 6); stack.RowDefinitions[0].Height = new(1, GridUnitType.Star); stack.RowDefinitions[1].Height = GridLength.Auto;
        nav.Child = CardSurface.Wrap(Sections(logo, stack, 3), navigationPadding, radius: 17);
        if (!refresh) return;
        library?.FlushDay();
        updateClock = null;
        updateCountdowns = null;
        updateCalendar = null;
        calendarTargets.Clear();
        library = page is "favorites" or "reports" or "transfer" ? new(app, this) : null;
        main.Child = page switch
        {
            "tasks" or "star" => TasksPage(),
            "categories" => CategoriesPage(),
            "focus" => PlansPage(),
            "calendar" => CalendarPage(),
            "countdowns" => CountdownsPage(),
            "settings" => SettingsPage(),
            "favorites" => library!.Favorites(),
            "reports" => library!.Reports(),
            "transfer" => library!.Transfer(),
            _ => Board()
        };
    }
    // WinUI may move focus to the nearest surviving button while the old view
    // unloads. Keep keyboard activation and the selected destination in sync.
    static void FocusDestination(object sender, RoutedEventArgs args)
    {
        var button = (Button)sender;
        button.Loaded -= FocusDestination;
        button.Focus(FocusState.Programmatic);
        button.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
    }
    static string Shade(string s) => new[] { "71858C", Mint, Orange, Violet, "C37C84" }[s.Sum(c => (int)c) % 5];
    Grid Header(string title, string caption, params UIElement[] actions)
    {
        var info = Txt(caption, 13, Muted); info.Margin = new(0, 10, 0, 0);
        return Split(RowOf(15, Txt(title, 30, Ink, true), info), RowOf(10, actions));
    }
    CajaDialog Dialog(string title, object content, string ok = "保存") => new()
    {
        XamlRoot = root.XamlRoot,
        RequestedTheme = root.RequestedTheme,
        Title = title,
        Content = content,
        PrimaryButtonText = ok,
        CloseButtonText = "取消",
        DefaultButton = ContentDialogButton.Primary
    };
    async Task<bool> Show(CajaDialog dialog)
    {
        if (editing) return false;
        editing = true;
        try { return await dialog.ShowAsync() == ContentDialogResult.Primary; }
        catch (System.Runtime.InteropServices.COMException) { Notify("请先完成当前操作"); return false; }
        finally { editing = false; }
    }
}


