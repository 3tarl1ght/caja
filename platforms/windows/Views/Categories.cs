namespace Caja.Windows;

internal sealed partial class MainWindow
{
    FrameworkElement CategoriesPage()
    {
        var list = Col(2);
        var names = app.Categories;
        var counts = app.Tasks.GroupBy(task => task.Category).ToDictionary(group => group.Key, group => group.Count());
        foreach (var name in names)
        {
            if (list.Children.Count > 0) list.Children.Add(Rule());
            var label = RowOf(10, Dot(Shade(name)), Txt(name, 14, Ink, true));
            var count = counts.GetValueOrDefault(name);
            var open = Hit(label, () => Go("tasks", name), "查看分类 " + name, fill: true);
            open.MinHeight = 40; open.Padding = new(7, 3, 9, 3);
            var actions = RowOf(7, Txt($"{count} 项待办", 12, Muted),
                IconBtn("pencil", "重命名分类 " + name, () => EditCategory(name)),
                IconBtn("trash", "删除分类 " + name, () => DeleteCategory(name), Muted));
            list.Children.Add(Split(open, actions));
        }
        if (names.Length == 0)
            list.Children.Add(Empty("folder", "还没有分类", "新建分类后，可以在待办事项中选择。", Btn("新建分类", () => EditCategory(), "plus")));
        return Sections(Header("分类管理", "", Btn("新建分类", () => EditCategory(), "plus")),
            Card(Scroll(list), 15));
    }

    async void EditCategory(string? name = null)
    {
        var input = Field("分类名称", name ?? "", TaskCategory.MaxLength);
        AutomationProperties.SetName(input, "分类名称");
        var warning = Txt("", 13, Night ? "FF9B89" : "C13323", wrap: true);
        var dialog = Dialog(name == null ? "新建分类" : "重命名分类", Col(8, input, warning));
        dialog.Opened += (_, _) => { input.Focus(FocusState.Programmatic); input.SelectAll(); };
        dialog.PrimaryButtonClick += (_, e) =>
        {
            try { app.ChangeCategory(name, input.Text); }
            catch (ArgumentException error) { warning.Text = error.Message; e.Cancel = true; }
        };
        if (await Show(dialog)) Notify(name == null ? "已新建分类" : "分类已更新");
    }

    async void DeleteCategory(string name)
    {
        if (!await Show(Dialog("删除分类？", $"「{name}」中的待办会移至未分类，事项及其专注记录会保留。", "删除"))) return;
        try { app.ChangeCategory(name, null); Notify("已删除分类"); }
        catch (ArgumentException error) { Notify(error.Message); }
    }
}
