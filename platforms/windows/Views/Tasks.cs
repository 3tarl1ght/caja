using global::Windows.ApplicationModel.DataTransfer;
namespace Caja.Windows;

internal sealed partial class MainWindow
{
    string query = "", category = "";
    int status;
    double scrollOffset;
    async void EditTask(TodoItem? task = null)
    {
        var title = Field("要做什么？", task?.Title ?? "", 250);
        var detail = Field("补充说明", task?.Note ?? "", 8000);
        detail.AcceptsReturn = true; detail.TextWrapping = TextWrapping.Wrap; detail.Height = 105;
        var group = Field("未分类", task?.Category ?? category, 30);
        var star = new CheckBox { Content = "标为重要", IsChecked = task?.Star ?? page == "star" };
        var box = Col(10, Txt("事项", 13, Muted), title, Txt("备注", 13, Muted), detail, Txt("分类", 13, Muted), group, star);
        var cats = app.Tasks.Select(t => t.Category).Where(s => s != "").Distinct().Take(4).ToList();
        if (cats.Count > 0)
        {
            var chips = RowOf(6);
            foreach (string cat in cats)
            {
                var chip = Btn(cat, () => group.Text = cat);
                chip.MaxWidth = (468 - (cats.Count - 1) * 6) / cats.Count;
                ToolTipService.SetToolTip(chip, cat);
                chips.Children.Add(chip);
            }
            box.Children.Insert(6, chips);
        }
        var dialog = Dialog(task == null ? "新建待办" : "编辑待办", box, task == null ? "添加" : "保存");
        if (task != null) dialog.SecondaryButtonText = "删除";
        dialog.Opened += (_, _) => title.Focus(FocusState.Programmatic);
        dialog.PrimaryButtonClick += (_, e) => { if (title.Text.Trim() == "") { title.PlaceholderText = "请填写事项"; e.Cancel = true; } };
        bool delete = false; dialog.SecondaryButtonClick += (_, _) => delete = true;
        if (await Show(dialog))
        {
            var item = task ?? new TodoItem(Guid.NewGuid().ToString("N"), "", false, false, "", "", DateTimeOffset.Now);
            app.Save(item with { Title = title.Text.Trim(), Star = star.IsChecked == true, Note = detail.Text.Trim(), Category = group.Text.Trim() });
            if (page is "tasks" or "star") { status = 0; query = ""; category = ""; scrollOffset = 0; }
            Notify(task == null ? "已添加待办" : "已保存");
        }
        else if (delete && task != null && await Show(Dialog("删除这项待办？", "相关计划也会移除这项待办，已记录的专注时间保留。", "删除"))) app.Remove(task);
    }
    Button Check(TodoItem item)
    {
        var circle = new Grid { Width = 23, Height = 23 };
        var state = IconKit.Detail(item.Done ? "done" : "pending", 22);
        if (!item.Done && !Night) state.Opacity = .78;
        circle.Children.Add(state);
        var b = Hit(circle, () => app.Toggle(item.Id), item.Done ? "标记未完成" : "完成 " + item.Title); b.Height = 32; b.Width = 28; return b;
    }
    FrameworkElement TaskRow(TodoItem task, bool simple = false, bool draggable = false)
    {
        string title = task.Title;
        var text = Txt(title, 14, task.Done ? Muted : Ink);
        if (task.Done) text.TextDecorations = global::Windows.UI.Text.TextDecorations.Strikethrough;
        var detail = Col(3, text);
        if (!simple && task.Note.Length > 0) detail.Children.Add(Txt(task.Note.ReplaceLineEndings(" "), 12, Muted));
        var h = Hit(detail, () => EditTask(task), "编辑 " + title, true); h.Padding = new(5, 6, 4, 6);
        var tools = RowOf(5);
        if (!draggable && task.Category != "")
        {
            var shade = Shade(task.Category);
            var cat = Txt(task.Category, 12, Graphite); cat.MaxWidth = 100;
            var label = new Border
            {
                Child = RowOf(6, Dot(shade, 7), cat), Background = BrushOf(shade, Night ? (byte)46 : (byte)26),
                CornerRadius = new(12), Padding = new(9, 3, 9, 4), VerticalAlignment = VerticalAlignment.Center
            };
            tools.Children.Add(label);
        }
        if (!draggable && (!simple || task.Star))
        {
            string action = task.Star ? "取消重要" : "标为重要";
            var symbol = task.Star ? (FrameworkElement)IconKit.Detail("important", 21) : Glyph("star", 17, Muted);
            var button = Hit(symbol, () => app.Save(task with { Star = !task.Star }), action);
            button.Width = button.Height = 32; button.CornerRadius = new(16);
            ToolTipService.SetToolTip(button, action);
            if (simple) tools.Children.Insert(0, button);
            else tools.Children.Add(button);
        }
        if (!simple && !task.Done || draggable)
        {
            bool on = app.Plan.Tasks.Any(a => a.Id == task.Id);
            tools.Children.Add(IconBtn(on ? "focus" : "plus", on ? "查看计划" : $"加入 {app.Date:M 月 d 日} 的计划", () => { if (on) Go("focus"); else { app.Add(task.Id); if (app.Plan.Tasks.Any(a => a.Id == task.Id)) Notify($"已加入 {app.Date:M 月 d 日} 的专注计划"); } }, on ? Iris : Ink));
        }
        else if (!simple)
        {
            // Keep the category and star columns aligned on completed rows.
            tools.Children.Add(new Border { Width = 32, IsHitTestVisible = false });
        }
        var line = Split(h, tools);
        line.ColumnDefinitions.Insert(0, new() { Width = GridLength.Auto });
        Grid.SetColumn(h, 1); Grid.SetColumn(tools, 2);
        line.Children.Add(Check(task)); line.ColumnSpacing = 5; line.MinHeight = simple ? 48 : 58;
        if (draggable)
        {
            line.CanDrag = true; line.DragStarting += (_, args) => { args.Data.RequestedOperation = DataPackageOperation.Copy; args.Data.Properties.Add("Caja.Task", task.Id); args.Data.SetText(task.Id); };
        }
        return line;
    }
    FrameworkElement TasksPage()
    {
        var list = Col(2);
        var search = Field("搜索标题、备注或分类", query); search.MinWidth = 190;
        var tabs = new CajaChoice { ItemsSource = new[] { "全部状态", "未完成", "已完成" }, SelectedIndex = status, MinWidth = 124 };
        var categories = new[] { "全部分类" }.Concat(app.Tasks.Select(t => t.Category).Where(s => s.Length > 0).Distinct().Order()).ToArray();
        if (!categories.Contains(category)) category = "";
        var filter = new CajaChoice { ItemsSource = categories, SelectedIndex = category == "" ? 0 : Array.IndexOf(categories, category), MinWidth = 124, MaxWidth = 180 };
        var viewer = Scroll(list); viewer.Loaded += (_, _) => viewer.ChangeView(null, scrollOffset, null, true); viewer.ViewChanged += (_, _) => scrollOffset = viewer.VerticalOffset;
        void Populate()
        {
            list.Children.Clear();
            var result = app.Tasks.Where(t => (page != "star" || t.Star) && (status == 0 || t.Done == (status == 2)) && (category == "" || t.Category == category) &&
                (t.Title + "\n" + t.Note + "\n" + t.Category).Contains(query, StringComparison.OrdinalIgnoreCase)).OrderBy(t => t.Done).ThenByDescending(t => t.Star).ThenByDescending(t => t.Created).ToList();
            foreach (var task in result) { if (list.Children.Count > 0) list.Children.Add(Rule()); list.Children.Add(TaskRow(task)); }
            if (result.Count == 0) list.Children.Add(Empty("tasks", query == "" ? "这里还没有待办" : "没有匹配的事项", "添加后随时可以分配专注时间", Btn("新建待办", app.NewTask, "plus", true)));
        }
        search.TextChanged += (_, _) => { query = search.Text.Trim(); Populate(); };
        tabs.SelectionChanged += (_, _) => { status = tabs.SelectedIndex; Populate(); };
        filter.SelectionChanged += (_, _) => { category = filter.SelectedIndex <= 0 ? "" : categories[filter.SelectedIndex]; Populate(); };
        Populate();
        return Sections(Header(modules[page].Name, "", Btn("专注计划", () => Go("focus"), "focus"), Btn("新建待办", app.NewTask, "plus", true)),
            Sections(Split(search, RowOf(10, filter, tabs)), Card(viewer, 15)));
    }
    static FrameworkElement Empty(string icon, string label, string detail, Button action)
    {
        var badge = new Border { Background = BrushOf(Hover), CornerRadius = new(16), Width = 50, Height = 50, Child = Glyph(icon, 24, Tint) };
        var p = Col(9, badge, Txt(label, 16, Ink, true), Txt(detail, 13, Muted), action);
        foreach (FrameworkElement child in p.Children) child.HorizontalAlignment = HorizontalAlignment.Center;
        p.Margin = new(0, 20, 0, 13); p.VerticalAlignment = VerticalAlignment.Center; return p;
    }
}

