using global::Windows.ApplicationModel.DataTransfer;
namespace Caja.Windows;

internal sealed partial class MainWindow
{
    string query = "", category = "";
    int status;
    double scrollOffset;
    async void EditTask(TodoItem? task = null, bool fromSticker = false, DateOnly? seed = null, TimeSlot? seededSlot = null)
    {
        var title = Field("要做什么？", task?.Title ?? "", 250, plain: fromSticker);
        AutomationProperties.SetAutomationId(title, "TaskTitle");
        if (fromSticker)
        {
            title.Height = 40;
            title.Padding = new(12, 8, 12, 8);
        }
        var detail = Field("补充说明", task?.Note ?? "", 8000);
        detail.AcceptsReturn = true; detail.TextWrapping = TextWrapping.Wrap; detail.Height = 105;
        var group = new CajaChoice
        {
            ItemsSource = app.Categories, IsEditable = true, PlaceholderText = "未分类",
            EditorMaxLength = TaskCategory.MaxLength, Text = task?.Category ?? category
        };
        AutomationProperties.SetName(group, "待办分类");
        var warning = Txt("", 13, Night ? "FF9B89" : "C13323", wrap: true);
        warning.Visibility = Visibility.Collapsed;
        var star = new CheckBox { Content = "标为重要", IsChecked = task?.Star ?? page == "star" };
        var schedule = new TaskSchedule(seed ?? task?.DueDate, seed != null ? seededSlot : task?.Slot);
        var box = Col(10, Txt("事项", 13, Muted), title, Txt("备注", 13, Muted), detail,
            Txt("分类", 13, Muted), group, schedule.View, warning, star);
        var dialog = Dialog(task == null ? "新建待办" : "编辑待办", box, task == null ? "添加" : "保存");
        if (task != null) dialog.SecondaryButtonText = "删除";
        dialog.Opened += (_, _) => title.Focus(FocusState.Programmatic);
        string chosenCategory = "";
        dialog.PrimaryButtonClick += (_, e) =>
        {
            if (title.Text.Trim() == "")
            {
                title.PlaceholderText = "请填写事项"; title.Focus(FocusState.Programmatic); e.Cancel = true;
                return;
            }
            if (!schedule.Read())
            {
                warning.Text = "请输入有效的起止时间，例如 09:00 至 09:30，起止时间不能相同";
                warning.Visibility = Visibility.Visible; e.Cancel = true; return;
            }
            try { chosenCategory = app.ResolveCategory(group.Text); }
            catch (ArgumentException error) { warning.Text = error.Message; warning.Visibility = Visibility.Visible; e.Cancel = true; }
        };
        bool delete = false; dialog.SecondaryButtonClick += (_, _) => delete = true;
        if (await Show(dialog))
        {
            var item = task ?? new TodoItem(Guid.NewGuid().ToString("N"), "", false, false, "", "", DateTimeOffset.Now);
            app.Save(item with { Title = title.Text.Trim(), Star = star.IsChecked == true, Note = detail.Text.Trim(), Category = chosenCategory, DueDate = schedule.Date, Slot = schedule.Slot });
            if (page is "tasks" or "star") { status = 0; query = ""; category = ""; scrollOffset = 0; }
            Notify(task == null ? "已添加待办" : "已保存");
        }
        else if (delete && task != null && await Show(Dialog("删除这项待办？", "相关计划也会移除这项待办，已记录的专注时间保留。", "删除"))) app.Remove(task);
    }
    Button Check(TodoItem item)
    {
        var circle = IconKit.TaskCircle(19, BrushOf(item.Done ? Jade : Muted), item.Done);
        var b = Hit(circle, () => app.Toggle(item.Id), item.Done ? "标记未完成" : "完成 " + item.Title);
        b.Height = b.Width = 32;
        b.CornerRadius = new(16);
        return b;
    }
    FrameworkElement TaskRow(TodoItem task, bool simple = false, bool draggable = false)
    {
        string title = task.Title;
        var text = Txt(title, 14, task.Done ? Muted : Ink);
        if (task.Done) text.TextDecorations = global::Windows.UI.Text.TextDecorations.Strikethrough;
        var detail = Col(3, text);
        if (!simple && task.DueDate is { } date)
            detail.Children.Add(Txt($"{date:yyyy年M月d日}  {task.Slot?.Label ?? "全天"}", 12, Muted));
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
            var symbol = task.Star ? IconKit.Module("star", 17) : Glyph("star", 17, Muted);
            var button = Hit(symbol, () => app.Save(task with { Star = !task.Star }), action, glassAtRest: true);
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
        var search = EditKit.Search("搜索标题、备注或分类", query);
        AutomationProperties.SetName(search, "搜索待办");
        search.MinWidth = 190;
        var tabs = new CajaChoice { ItemsSource = new[] { "全部状态", "未完成", "已完成" }, SelectedIndex = status, MinWidth = 124 };
        var names = app.Categories;
        var categories = new[] { "全部分类" }.Concat(names).ToArray();
        if (!names.Contains(category)) category = "";
        var filter = new CajaChoice { ItemsSource = categories, SelectedIndex = category == "" ? 0 : Array.IndexOf(names, category) + 1, MinWidth = 124, MaxWidth = 180 };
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
        return Sections(Header(modules[page].Name, "", Btn("分类管理", () => Go("categories"), "folder"), Btn("专注计划", () => Go("focus"), "focus"), Btn("新建待办", app.NewTask, "plus", true)),
            Sections(Split(search, RowOf(10, filter, tabs)), Card(viewer, 15)));
    }
    static FrameworkElement Empty(string icon, string label, string detail, Button action)
    {
        var badge = new Border { Background = BrushOf(icon == "tasks" ? Jade : Ink, Night ? (byte)27 : (byte)14), CornerRadius = new(16), Width = 50, Height = 50, Child = IconKit.Module(icon, 24) };
        var p = Col(9, badge, Txt(label, 16, Ink, true), Txt(detail, 13, Muted), action);
        foreach (FrameworkElement child in p.Children) child.HorizontalAlignment = HorizontalAlignment.Center;
        p.Margin = new(0, 20, 0, 13); p.VerticalAlignment = VerticalAlignment.Center; return p;
    }
}

