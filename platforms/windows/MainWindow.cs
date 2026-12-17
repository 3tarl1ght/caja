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
        VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
    readonly Border nav = new() { CornerRadius = new(17), Margin = new(9, 9, 0, 9), BorderThickness = new(1) };
    readonly Border main = new() { Padding = new(31, 6, 31, 26) };
    readonly Border notice = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Padding = new(18, 10, 18, 11), Margin = new(0, 0, 0, 18), CornerRadius = new(22), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromMilliseconds(400) };
    readonly Dictionary<string, (string Name, string Icon)> modules = new()
    {
        ["home"] = ("工作台", "home"),
        ["focus"] = ("专注计划", "focus"),
        ["star"] = ("重要事项", "starred"),
        ["tasks"] = ("待办事项", "tasks"),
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
        ExtendsContentIntoTitleBar = true;
        var strip = new Grid { Height = 34, Background = BrushOf(Paper, 0), Margin = new(0, 0, 142, 0) };
        body.ColumnDefinitions.Add(new() { Width = new(225) });
        body.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        var content = Sections(strip, main, 0); Grid.SetColumn(content, 1);
        body.Children.Add(nav); body.Children.Add(content);
        root.Children.Add(body); root.Children.Add(captions); root.Children.Add(notice); Content = root; SetTitleBar(strip);
        WindowCorners.Attach(this, 26);
        WindowFrame.Attach(this, root, 26);
        AppWindow.Changed += (_, args) =>
        {
            if (!closed && (args.DidSizeChange || args.DidPresenterChange)) DrawCaptions();
        };
        app.Navigate = key => { Reveal(); Go(key); };
        app.CreateTask = () => { Reveal(); EditTask(); };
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
    // Draw the capsule material behind the OS caption symbols. Windows retains
    // resize, maximize hover layouts, system commands and keyboard shortcuts.
    (bool Dark, bool Zoom, double W, double H) captionKey;
    void DrawCaptions()
    {
        var bar = AppWindow.TitleBar;
        bool zoom = AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Maximized };
        var scale = root.XamlRoot?.RasterizationScale ?? 1;
        double w = bar.RightInset > 0 ? bar.RightInset / scale / 3 : 46;
        double h = bar.Height > 0 ? bar.Height / scale : 32;
        w = Math.Clamp(w, 32, 52); h = Math.Clamp(h, 26, 34);
        if (captionKey == (Night, zoom, w, h)) return;
        captionKey = (Night, zoom, w, h);
        var clear = Rgb(Paper, 0);
        bar.ButtonBackgroundColor = bar.ButtonInactiveBackgroundColor = clear;
        bar.ButtonForegroundColor = bar.ButtonInactiveForegroundColor = Rgb(Muted);
        bar.ButtonHoverForegroundColor = bar.ButtonPressedForegroundColor = Rgb(Ink);
        bar.ButtonHoverBackgroundColor = Rgb(Ink, 23);
        bar.ButtonPressedBackgroundColor = Rgb(Ink, 44);
        captions.Children.Clear();
        for (int i = 0; i < 3; i++)
        {
            var surface = new Border { Background = ControlGlass.Quiet(), Width = 23, Height = 23,
                CornerRadius = new(12), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            captions.Children.Add(new Grid { Width = w, Height = h, Children = { surface } });
        }
    }
    void Notify(string s)
    {
        notice.Child = Txt(s, 14, Paper, true, true); notice.Background = BrushOf(Ink, 245);
        notice.Visibility = Visibility.Visible; hide = DateTime.Now.AddSeconds(4.5);
    }
    void Go(string key)
    {
        if (key == "widgets") { widgets?.ShowManager(); return; }
        if (key != page) { query = ""; status = 0; category = ""; scrollOffset = 0; }
        page = key; Draw(focusEntry: true);
    }
    void Draw(bool refresh = true, bool focusEntry = false)
    {
        Night = app.Dark;
        root.RequestedTheme = Night ? ElementTheme.Dark : ElementTheme.Light;
        root.Background = BrushOf(WorkspaceColor);
        DrawCaptions();
        nav.Background = ControlGlass.Sidebar();
        nav.BorderBrush = BrushOf(Night ? "49494B" : "DCDCDD");
        nav.Padding = mini ? new(5, 12, 5, 10) : new(11, 14, 11, 10);
        Button Entry(string key, int count = 0)
        {
            var title = modules[key].Name; bool on = page == key;
            var glyph = Glyph(key, 20, Ink);
            UIElement label = mini ? glyph : Split(RowOf(11, glyph, Txt(title, 14, on ? Tint : Ink, on)), Txt(count > 0 ? count.ToString() : "", 12, on ? Tint : Muted));
            var btn = Hit(label, () => Go(key), title, true);
            AutomationProperties.SetAutomationId(btn, "Navigation-" + key);
            btn.Height = 41; btn.CornerRadius = new(13); btn.Padding = new(mini ? 0 : 12, 0, mini ? 0 : 13, 0);
            if (on)
            {
                ControlGlass.Select(btn);
                if (focusEntry) btn.Loaded += FocusDestination;
            }
            else btn.Resources["ButtonBackgroundPointerOver"] = BrushOf(Ink, 11);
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
            var cats = app.Tasks.Select(t => t.Category).Where(c => c.Length > 0).Distinct().Order().ToArray();
            if (cats.Length > 0 && !app.Preferences.Hidden.Contains("tasks"))
            {
                var t = Txt("分类", 12, Muted, true); t.Margin = new(14, 14, 0, 4); items.Children.Add(t);
                foreach (string cat in cats)
                {
                    var b = Hit(RowOf(13, Dot(Shade(cat)), Txt(cat)), () => { Go("tasks"); category = cat; Draw(); }, cat, true);
                    b.Padding = new(17, 6, 0, 6); items.Children.Add(b);
                }
            }
        }
        var bottom = Col(3, Entry("widgets"), Entry("settings"));
        if (!mini)
        {
            bottom.Children.Add(Rule()); var mode = RowOf(8, Glyph("laptop", 14, Muted), Txt("离线版", 12, Muted));
            mode.Margin = new(13, 8, 0, 3); bottom.Children.Add(mode);
        }
        var scroll = Scroll(new Border { Padding = new(8, 7, 8, 7), Child = items });
        scroll.Margin = new(-8, -7, -8, -7);
        var stack = Sections(scroll, bottom, 6); stack.RowDefinitions[0].Height = new(1, GridUnitType.Star); stack.RowDefinitions[1].Height = GridLength.Auto;
        nav.Child = Sections(logo, stack, 3);
        if (!refresh) return;
        library?.FlushDay();
        updateClock = null;
        library = page is "favorites" or "reports" or "transfer" ? new(app, this) : null;
        main.Child = page switch
        {
            "tasks" or "star" => TasksPage(),
            "focus" => PlansPage(),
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


