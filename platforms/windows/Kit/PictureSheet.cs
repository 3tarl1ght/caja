using global::Windows.System;

namespace Caja.Windows;

// Local browsing uses the same sheet and action styles as other editors.
// Read a directory on demand and create only one page of rows at a time.
internal static class PictureSheet
{
    static readonly HashSet<string> Formats = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp" };
    static bool ImageFile(string file) => Formats.Contains(Path.GetExtension(file));

    internal static async Task<string?> Choose(Window window)
    {
        const int PageSize = 30;
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var folder = Directory.Exists(pictures) ? pictures : home;
        var location = Field("输入文件夹或图片路径", folder, 32767);
        var list = Col(2);
        var scroll = Scroll(list); scroll.Height = 224;
        var message = Txt("", 12, Muted, wrap: true);
        var pager = RowOf(4);
        var panel = Col(11);
        var dialog = new CajaDialog
        {
            XamlRoot = window.Content.XamlRoot, Title = "选择图片", Content = panel, BodyWidth = 550,
            RequestedTheme = Night ? ElementTheme.Dark : ElementTheme.Light,
            PrimaryButtonText = "暂存图片", IsPrimaryButtonEnabled = false
        };
        int revision = 0;
        string? selected = null;
        FileSystemInfo[] entries = [];
        Button? last = null;
        void Display(int offset)
        {
            list.Children.Clear();
            pager.Children.Clear();
            message.Text = entries.Length == 0 ? "这个位置没有可用的文件夹或图片" : $"共 {entries.Length} 项    ·    图片不超过 8 MB";
            selected = null; last = null; dialog.IsPrimaryButtonEnabled = false;
            foreach (var file in entries.Skip(offset).Take(PageSize))
            {
                bool dir = file is DirectoryInfo;
                var text = Txt(file.Name, 14);
                var row = Split(text, dir ? Glyph("right", 12, Muted) : Txt($"{Math.Ceiling(((FileInfo)file).Length / 1024d):N0} KB", 12, Muted));
                row.ColumnDefinitions.Insert(0, new() { Width = GridLength.Auto });
                Grid.SetColumn(text, 1); Grid.SetColumn((FrameworkElement)row.Children[1], 2);
                row.Children.Add(Glyph(dir ? "folder" : "image", 17, dir ? Ink : Muted));
                var button = Hit(row, () => { }, file.Name, true);
                button.Padding = new(10, 8, 10, 8);
                button.Click += (_, _) =>
                {
                    if (dir) { Read(file.FullName); return; }
                    if (last != null) last.Background = BrushOf(Paper, 0);
                    button.Background = BrushOf(Hover); last = button;
                    selected = file.FullName;
                    dialog.IsPrimaryButtonEnabled = ((FileInfo)file).Length is > 0 and <= 8 * 1024 * 1024;
                    message.Text = dialog.IsPrimaryButtonEnabled ? file.Name : "请选取 8 MB 以内的非空图片";
                };
                list.Children.Add(button);
            }
            if (offset > 0) pager.Children.Add(IconBtn("left", "上一页", () => Display(offset - PageSize)));
            if (entries.Length > offset + PageSize) pager.Children.Add(IconBtn("right", "下一页", () => Display(offset + PageSize)));
            scroll.ChangeView(null, 0, null, true);
        }
        async void Read(string requested)
        {
            int token = ++revision;
            message.Text = "正在读取…";
            list.Children.Clear(); pager.Children.Clear();
            dialog.IsPrimaryButtonEnabled = false;
            selected = null;
            try
            {
                var path = Path.GetFullPath(requested.Trim().Trim('"'), folder);
                var result = await Task.Run(() =>
                {
                    if (File.Exists(path))
                    {
                        if (!ImageFile(path)) throw new IOException();
                        return new FileSystemInfo[] { new FileInfo(path) };
                    }
                    return new DirectoryInfo(path).EnumerateFileSystemInfos()
                        .Where(f => f is DirectoryInfo || ImageFile(f.Name))
                        .OrderByDescending(f => f is DirectoryInfo).ThenBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
                });
                if (token != revision) return;
                bool direct = result.Length == 1 && result[0].FullName == path && result[0] is FileInfo;
                folder = direct ? Path.GetDirectoryName(path)! : path;
                location.Text = path;
                entries = result; Display(0);
                if (direct)
                {
                    selected = path;
                    ((Button)list.Children[0]).Background = BrushOf(Hover);
                    dialog.IsPrimaryButtonEnabled = ((FileInfo)result[0]).Length is > 0 and <= 8 * 1024 * 1024;
                    if (!dialog.IsPrimaryButtonEnabled) message.Text = "请选取 8 MB 以内的非空图片";
                }
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
            {
                if (token == revision) message.Text = "无法打开此位置，请检查路径或选择其他文件夹";
            }
        }
        location.TextChanging += (_, _) => { revision++; dialog.IsPrimaryButtonEnabled = false; };
        location.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Enter) { e.Handled = true; Read(location.Text); }
        };
        var drives = Environment.GetLogicalDrives();
        var selector = new CajaChoice { ItemsSource = drives, SelectedIndex = Array.IndexOf(drives, Path.GetPathRoot(folder)), Width = 96 };
        AutomationProperties.SetName(selector, "选择磁盘");
        selector.SelectionChanged += (_, _) => { if (selector.SelectedIndex >= 0) Read(drives[selector.SelectedIndex]); };
        panel.Children.Add(Split(location, RowOf(7, IconBtn("right", "前往", () => Read(location.Text)),
            IconBtn("up", "上级文件夹", () => Read(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(folder)) ?? folder)))));
        panel.Children.Add(Split(RowOf(7, Btn("桌面", () => Read(desktop)), Btn("图片", () => Read(pictures)),
            Btn("下载", () => Read(Path.Combine(home, "Downloads"))), Btn("主目录", () => Read(home))), selector));
        panel.Children.Add(Card(scroll, 7));
        panel.Children.Add(Split(message, pager));
        dialog.Opened += (_, _) => Read(folder);
        dialog.Closing += (_, _) => revision++;
        return await dialog.ShowAsync() == ContentDialogResult.Primary ? selected : null;
    }
}
