namespace Caja.Windows;

internal sealed partial class MainWindow
{
    double settingsOffset;
    string BackupFolder => Path.Combine(app.Folder, "Backups");
    string BackupName() => Path.Combine(BackupFolder, $"Caja-{DateTime.Now:yyyyMMdd-HHmmss-fff}.db");
    FrameworkElement SettingsPage()
    {
        var prefs = app.Preferences;
        var theme = new ToggleSwitch { IsOn = app.Dark, OnContent = "深色", OffContent = "浅色", MinWidth = 98 };
        theme.Toggled += (_, _) => app.Configure(prefs with { Dark = theme.IsOn });
        var appearance = Card(Col(12, Split(Txt("外观", 18, Ink, true), theme), Rule(),
            Split(Txt("桌面组件", 15, Ink, true), Btn("管理组件库", () => widgets?.ShowManager(), "widgets")),
            Txt("可以分别添加多个待办和番茄钟，组件共用一套外观。", 13, Muted, false, true)));
        var navigation = Col(6, Split(Txt("侧边栏", 18, Ink, true), Btn("恢复默认", () => app.Configure(prefs with { Order = Preferences.Default.Order, Hidden = [] }), null, false, true)));
        navigation.Children.Add(Txt("取消勾选仅隐藏入口，已有数据仍会保留。", 13, Muted, false, true));
        foreach (string key in prefs.Order)
        {
            if (!modules.ContainsKey(key)) continue;
            int i = Array.IndexOf(prefs.Order, key);
            var check = new CheckBox { Content = modules[key].Name, IsChecked = !prefs.Hidden.Contains(key) };
            check.Click += (_, _) => app.Configure(prefs with { Hidden = check.IsChecked == true ? prefs.Hidden.Where(x => x != key).ToArray() : [.. prefs.Hidden, key] });
            void Move(int dest)
            {
                var keys = prefs.Order.ToArray(); (keys[i], keys[dest]) = (keys[dest], keys[i]); app.Configure(prefs with { Order = keys });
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
        var about = Card(Col(10, RowOf(8, IconKit.Mark(32), Txt("Caja   0.2.5   ·   Windows 离线版", 15, Ink, true)),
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
            if (!await Show(Dialog("还原本机资料？", $"备份时间  {date:yyyy 年 M 月 d 日 HH:mm:ss}\n\n待办 {summary.Tasks} 项、计划 {summary.Plans} 份、专注记录 {summary.Sessions} 条、收藏 {summary.Favorites} 条、报告 {summary.Reports} 份，另有 {summary.DailyCompletions} 条完成记录和 {summary.DailyNotes} 篇每日正文。\n\n当前资料会先自动备份。临时中转与设备设置保持不变。", "备份并还原"))) return;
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

