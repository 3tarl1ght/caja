namespace Caja.Windows;

internal sealed partial class MainWindow
{
    double settingsOffset;
    string BackupFolder => Path.Combine(app.Folder, "Backups");
    string BackupName() => Path.Combine(BackupFolder, $"Caja-{DateTime.Now:yyyyMMdd-HHmmss-fff}.db");
    FrameworkElement BackgroundChoices()
    {
        var row = RowOf(5);
        var choices = new List<(WorkspacePalette Palette, Button Button, Border Sample)>();
        var customSample = new Border { Width = 28, Height = 16, CornerRadius = new(5), BorderThickness = new(1) };
        var custom = Hit(RowOf(7, customSample, Txt("自定义渐变", 13, Ink, true)), null, "自定义渐变", glassAtRest: true);
        custom.Click += (_, _) => EditWorkspaceGradient(PaintSelection);
        custom.Padding = new(10, 6, 12, 6);
        custom.CornerRadius = new(16);
        void PaintSelection()
        {
            foreach (var (palette, button, sample) in choices)
            {
                bool selected = palette.Key == app.Preferences.Background;
                sample.BorderBrush = selected ? BrushOf(Accent) : BrushOf(Ink, Night ? (byte)70 : (byte)40);
                sample.BorderThickness = new(selected ? 1.8 : 1);
                AutomationProperties.SetItemStatus(button, selected ? "已选择" : "");
            }
            var prefs = app.Preferences;
            bool active = prefs.Background == WorkspaceGradient.Key;
            customSample.Background = (prefs.CustomGradient ?? InitialWorkspaceGradient()).Background(Night);
            customSample.BorderBrush = active ? BrushOf(Accent) : BrushOf(Ink, 40);
            customSample.BorderThickness = new(active ? 1.8 : 1);
            AutomationProperties.SetItemStatus(custom, active ? "已选择" : "");
        }
        foreach (var palette in WorkspacePalette.Options)
        {
            var sample = new Border
            {
                Width = 41, Height = 25, CornerRadius = new(7),
                Background = palette.Background(Night, preview: true)
            };
            var text = Txt(palette.Name, 12);
            text.HorizontalAlignment = HorizontalAlignment.Center;
            var choice = Hit(Col(5, sample, text), () =>
            {
                if (app.Preferences.Background == palette.Key) return;
                app.Configure(app.Preferences with { Background = palette.Key }, refresh: false);
                ApplyWorkspacePalette();
                PaintSelection();
            }, palette.Name);
            choice.Padding = new(4);
            choice.CornerRadius = new(10);
            choices.Add((palette, choice, sample));
            row.Children.Add(choice);
        }
        PaintSelection();
        return Col(5, Split(Txt("窗口背景", 14, Ink, true), custom), row);
    }

    WorkspaceGradient InitialWorkspaceGradient()
    {
        var palette = WorkspacePalette.Find(app.Preferences.Background);
        var (start, _, end) = Night ? palette.Dark : palette.Light;
        return new("#" + start, "#" + end);
    }

    async void EditWorkspaceGradient(Action refresh)
    {
        var draft = app.Preferences.CustomGradient ?? InitialWorkspaceGradient();
        int active = 0;
        var preview = new Border
        {
            CornerRadius = new(12), Height = 48, BorderThickness = new(1), BorderBrush = BrushOf(Ink, 32)
        };
        AutomationProperties.SetName(preview, "渐变预览");
        AutomationProperties.SetAutomationId(preview, "WorkspaceGradientPreview");
        var editor = new HexColorEditor(draft.Start);
        var stops = new (Button Button, Border Swatch, FrameworkElement Check)[2];
        for (int i = 0; i < stops.Length; i++)
        {
            string label = i == 0 ? "起始颜色" : "结束颜色";
            var swatch = Dot("FFFFFF", 12);
            swatch.BorderBrush = BrushOf(Ink, 36);
            swatch.BorderThickness = new(1);
            var check = Glyph("check", 12, Accent);
            var button = Hit(RowOf(7, swatch, Txt(label, 13, Ink, true), check), null, label, fill: true, glassAtRest: true);
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            button.CornerRadius = new(16);
            button.MinHeight = 34;
            stops[i] = (button, swatch, check);
        }
        var panel = Col(10, preview, Halves(stops[0].Button, stops[1].Button, 8), editor.View);
        panel.Width = 312;
        panel.HorizontalAlignment = HorizontalAlignment.Center;
        var dialog = Dialog("自定义窗口背景", panel);

        void Paint()
        {
            preview.Background = draft.Background(Night);
            AutomationProperties.SetItemStatus(preview, $"{draft.Start} → {draft.End}");
            for (int i = 0; i < stops.Length; i++)
            {
                string hex = i == 0 ? draft.Start : draft.End;
                var (button, swatch, check) = stops[i];
                swatch.Background = BrushOf(hex[1..]);
                check.Opacity = i == active ? 1 : 0;
                AutomationProperties.SetItemStatus(button, i == active ? $"已选择 {hex}" : hex);
                ToolTipService.SetToolTip(button, hex);
            }
            dialog.IsPrimaryButtonEnabled = editor.IsValid;
        }

        void Select(int index)
        {
            if (index == active) return;
            active = index;
            editor.SetHex(active == 0 ? draft.Start : draft.End);
            Paint();
        }

        stops[0].Button.Click += (_, _) => Select(0);
        stops[1].Button.Click += (_, _) => Select(1);
        editor.Changed += () =>
        {
            if (editor.IsValid)
                draft = active == 0 ? draft with { Start = editor.Hex } : draft with { End = editor.Hex };
            Paint();
        };
        Paint();
        if (await Show(dialog))
        {
            app.Configure(app.Preferences with { Background = WorkspaceGradient.Key, CustomGradient = draft }, refresh: false);
            ApplyWorkspacePalette();
            refresh();
        }
    }

    FrameworkElement SettingsPage()
    {
        var prefs = app.Preferences;
        var theme = ControlGlass.Toggle("切换深色模式", app.Dark,
            enabled => app.Configure(app.Preferences with { Dark = enabled }), "深色", "浅色");
        var appearance = Card(Col(12, Split(Txt("外观", 18, Ink, true), theme), Rule(),
            BackgroundChoices(), Rule(), Split(Txt("桌面组件", 15, Ink, true), Btn("管理组件库", () => widgets?.ShowManager(), "widgets")),
            Txt("待办和番茄钟可分别开启桌面贴纸和悬浮置顶。", 13, Muted, false, true)));
        var navigation = Col(6, Split(Txt("侧边栏", 18, Ink, true), Btn("恢复默认", () => app.Configure(app.Preferences with { Order = Preferences.Default.Order, Hidden = [] }), null, false, true)));
        navigation.Children.Add(Txt("取消勾选仅隐藏入口，已有数据仍会保留。", 13, Muted, false, true));
        foreach (string key in prefs.Order)
        {
            if (!modules.ContainsKey(key)) continue;
            int i = Array.IndexOf(prefs.Order, key);
            var check = new CheckBox { Content = modules[key].Name, IsChecked = !prefs.Hidden.Contains(key) };
            check.Click += (_, _) =>
            {
                var current = app.Preferences;
                app.Configure(current with { Hidden = check.IsChecked == true ? current.Hidden.Where(x => x != key).ToArray() : [.. current.Hidden, key] });
            };
            void Move(int dest)
            {
                var current = app.Preferences;
                var keys = current.Order.ToArray(); (keys[i], keys[dest]) = (keys[dest], keys[i]); app.Configure(current with { Order = keys });
            }
            var up = IconBtn("up", "上移", () => Move(i - 1), Muted); up.IsEnabled = i > 0;
            var down = IconBtn("down", "下移", () => Move(i + 1), Muted); down.IsEnabled = i < prefs.Order.Length - 1;
            navigation.Children.Add(Split(check, RowOf(5, up, down)));
        }
        var ai = Card(Col(9, Split(Txt("报告整理", 18, Ink, true), Btn(app.Model.Configured ? "编辑配置" : "配置模型", ModelSettings, "pencil")),
            Txt(app.Model.Configured ? app.Model.Name + "   ·   " + app.Model.Endpoint : "尚未配置模型", 14, app.Model.Configured ? Tint : Muted, false, true),
            Txt("只有主动生成时才会发送你选中的报告。密钥由当前 Windows 用户加密保存在本机。", 13, Muted, false, true)));
        var files = Directory.Exists(BackupFolder) ? Directory.GetFiles(BackupFolder, "Caja-*.db").OrderDescending().ToArray() : [];
        var backup = Col(12, Split(Txt("本机备份", 18, Ink, true), Btn("立即备份", CreateBackup, "download", true)),
            Txt("备份待办、计划、专注、收藏、每日记录和报告版本。临时中转、进行中的倒计时和模型密钥不随备份恢复。", 13, Muted, false, true),
            Txt(BackupFolder, 12, Muted, false, true));
        if (files.Length > 0)
        {
            var choices = new CajaChoice { ItemsSource = files.Select(f => File.GetLastWriteTime(f).ToString("yyyy/MM/dd   HH:mm:ss")).ToArray(), SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
            backup.Children.Add(Split(choices, Btn("还原", () => Restore(files[choices.SelectedIndex]))));
        }
        backup.Children.Add(Btn("打开资料目录", OpenFolder, "folder", false, true));
        var about = Card(Col(10, RowOf(8, IconKit.Mark(32), Txt("Caja   0.2.13   ·   Windows 离线版", 15, Ink, true)),
            Txt("无需账号，所有资料保存在这台电脑。有桌面组件或正在计时时，关闭主窗口会收进系统托盘。右键托盘图标可完全退出。", 13, Muted, false, true),
            Txt("官方安装包限个人非商业使用。", 12, Muted)));
        var left = Col(16, appearance, Card(navigation)); var right = Col(16, ai, Card(backup), about);
        var content = CardScroll(root.ActualWidth is > 0 and < 860 ? Col(16, left, right) : Halves(left, right, 16));
        content.Loaded += (_, _) => content.ChangeView(null, settingsOffset, null, true); content.ViewChanged += (_, _) => settingsOffset = content.VerticalOffset;
        return Sections(Header("设置", "", Btn("自定义工作台", Customize, "tune")), content);
    }
    async void OpenFolder()
    {
        try { await global::Windows.System.Launcher.LaunchFolderPathAsync(app.Folder); }
        catch (Exception) { Notify("无法打开资料目录"); }
    }
    void CreateBackup()
    {
        try { Directory.CreateDirectory(BackupFolder); app.Store.Backup(BackupName()); Draw(); Notify("已创建本机备份"); }
        catch (Exception e) { Notify("备份失败，" + e.Message); }
    }
    async void Restore(string path)
    {
        if (app.Timer.Active != null) { Notify("请先结束当前计时，再还原资料"); return; }
        try
        {
            var date = File.GetLastWriteTime(path);
            using var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var summary = app.Store.Inspect(path);
            if (!await Show(Dialog("还原本机资料？", $"备份时间  {date:yyyy 年 M 月 d 日 HH:mm:ss}\n\n待办 {summary.Tasks} 项、计划 {summary.Plans} 份、倒计时 {summary.Countdowns} 项、专注记录 {summary.Sessions} 条、收藏 {summary.Favorites} 条、报告 {summary.Reports} 份，另有 {summary.DailyCompletions} 条完成记录和 {summary.DailyNotes} 篇每日正文。\n\n当前资料会先自动备份。临时中转与设备设置保持不变。", "备份并还原"))) return;
            if (app.Timer.Active != null) { Notify("计时已开始，已取消还原"); return; }
            app.Store.Backup(BackupName()); app.Store.Restore(path);
            app.SelectDate(AppServices.Today); Notify("本机资料已恢复，原资料已备份");
        }
        catch (Exception e) { Notify("还原失败，" + e.Message); }
    }
    async void ModelSettings()
    {
        var url = Field("https://…/v1 或 http://127.0.0.1:端口/v1", app.Model.Endpoint, 1024);
        var model = Field("模型名称", app.Model.Name);
        var key = new PasswordBox { PlaceholderText = app.Model.Configured ? "重新输入密钥，留空将清除旧密钥" : "本机免鉴权服务可留空", MaxLength = 2048 }.WithMenu();
        AutomationProperties.SetName(key, "API 密钥");
        var warning = Txt("", 13, Night ? "FF9B89" : "C13323", false, true);
        var dlg = Dialog("配置报告模型", Col(9, Txt("兼容 Chat Completions 的服务地址", 13, Muted), url, Txt("模型", 13, Muted), model, Txt("API 密钥", 13, Muted), key,
            Txt("只在确认生成时连接。远程地址须使用 HTTPS。保存不会发起测试请求。", 13, Muted, false, true), warning));
        if (app.Model.Configured) dlg.SecondaryButtonText = "移除配置";
        bool cleared = false;
        dlg.SecondaryButtonClick += (_, e) => { try { app.Model.Clear(); cleared = true; } catch (IOException ex) { warning.Text = ex.Message; e.Cancel = true; } };
        dlg.PrimaryButtonClick += (_, e) =>
        {
            try
            {
                if (model.Text.Trim() == "") throw new ArgumentException("请输入模型名称。");
                app.Model.Save(url.Text, model.Text, key.Password);
            }
            catch (Exception ex) { warning.Text = ex.Message; e.Cancel = true; }
        };
        if (await Show(dlg) || cleared) { Draw(); Notify(cleared ? "已移除本机配置" : "模型配置已保存"); }
    }
}

