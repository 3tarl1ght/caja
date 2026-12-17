using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

using global::Windows.ApplicationModel.DataTransfer;
using global::Windows.UI.Text;

namespace Caja.Windows;

internal sealed partial class LibraryViews(AppServices app, Window window)
{
    private const string FavoritesBucket = "favorites";
    private const string Unsorted = "未分类";

    private static StackPanel Column(params UIElement[] children)
    {
        var column = new StackPanel { Spacing = 12 };
        foreach (var child in children) column.Children.Add(child);
        return column;
    }

    private static StackPanel Row(params UIElement[] children)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };
        foreach (var child in children) row.Children.Add(child);
        return row;
    }

    private static Grid Across(FrameworkElement main, params UIElement[] actions)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        main.VerticalAlignment = VerticalAlignment.Center;
        var tools = Row(actions);
        Grid.SetColumn(tools, 1);
        grid.Children.Add(main);
        grid.Children.Add(tools);
        return grid;
    }

    private static TextBlock Label(string text, double size = 14, bool strong = false, int lines = 0) =>
        new()
        {
            Text = text,
            FontSize = size,
            FontWeight = new FontWeight { Weight = strong ? (ushort)700 : (ushort)400 },
            TextWrapping = TextWrapping.Wrap,
            MaxLines = lines,
            TextTrimming = lines == 0 ? TextTrimming.None : TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };

    private static TextBlock Hint(string text, int lines = 0)
    {
        var caption = Label(text, 13, lines: lines);
        caption.Opacity = 0.68;
        return caption;
    }

    private static Grid Surface(UIElement content) => CardSurface.Wrap(content, new Thickness(21, 18, 21, 18));

    private static Grid LibraryPage(FrameworkElement title, FrameworkElement tools, FrameworkElement items)
    {
        var grid = new Grid { RowSpacing = 18 };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var scroll = CardScroll(items);
        Grid.SetRow(tools, 1);
        Grid.SetRow(scroll, 2);
        grid.Children.Add(title);
        grid.Children.Add(tools);
        grid.Children.Add(scroll);
        return grid;
    }

    private static FrameworkElement Empty(string glyph, string title, string detail)
    {
        var text = Hint(detail);
        text.TextAlignment = TextAlignment.Center;
        var heading = Label(title, 18, true);
        heading.TextAlignment = TextAlignment.Center;
        FrameworkElement illustration = glyph is "favorites" or "transfer"
            ? IconKit.Detail(glyph, 52) : Glyph(glyph, 39, Muted);
        var group = Column(illustration, heading, text);
        group.Margin = new Thickness(12, 46, 12, 46);
        group.MaxWidth = 440;
        group.HorizontalAlignment = HorizontalAlignment.Center;
        return group;
    }

    private Button ActionButton(string title, Func<Task> action, bool primary = false, string? glyph = null)
    {
        var button = Btn(title, () => { }, glyph, primary);
        button.Click += async (_, _) =>
        {
            button.IsEnabled = false;
            try { await action(); }
            catch (OperationCanceledException) { app.Notify("已取消操作"); }
            catch (Exception) { app.Notify($"未能完成「{title}」，请稍后重试"); }
            finally { button.IsEnabled = true; }
        };
        return button;
    }

    private Button SmallButton(string title, string glyph, Func<Task> action)
    {
        var button = ActionButton(title, action);
        button.Content = Glyph(glyph, 17, glyph switch { "trash" => Night ? "F3A1AD" : "C75A6B", _ => Tint });
        button.Padding = new Thickness(0); button.Width = button.Height = button.MinHeight = 32;
        ToolTipService.SetToolTip(button, title);
        return button;
    }

    private static TextBox BodyField(string placeholder, string value = "", double height = 155)
    {
        var input = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            PlaceholderText = placeholder,
            Text = value,
            Height = height,
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(12, 10, 12, 10)
        }.WithMenu();
        ScrollViewer.SetVerticalScrollBarVisibility(input, ScrollBarVisibility.Auto);
        AutomationProperties.SetName(input, placeholder);
        return input;
    }

    private CajaDialog Dialog(string title, UIElement content, string primary = "", string close = "取消")
    {
        var main = (FrameworkElement)window.Content;
        return new CajaDialog
        {
            XamlRoot = main.XamlRoot,
            RequestedTheme = main.ActualTheme,
            Title = title,
            Content = content,
            PrimaryButtonText = primary,
            CloseButtonText = close
        };
    }

    private async Task<bool> Confirm(string title, string text, string accept = "删除")
    {
        var dialog = Dialog(title, Label(text), accept);
        dialog.DefaultButton = ContentDialogButton.Close;
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private void CopyPackage(DataPackage package)
    {
        if (!Clipboard.SetContentWithOptions(package, new ClipboardContentOptions
        { IsAllowedInHistory = false, IsRoamable = false }))
        {
            app.Notify("剪贴板正忙，请稍后再试");
            return;
        }
        Clipboard.Flush();
        app.Notify("已复制到剪贴板");
    }

    private Task CopyText(string text)
    {
        var package = new DataPackage();
        package.SetText(text);
        CopyPackage(package);
        return Task.CompletedTask;
    }

    private static string FirstLine(string text)
    {
        var first = text.Trim().Split(['\r', '\n'], 2)[0];
        if (first.Length <= 48) return first;
        return first[..(char.IsHighSurrogate(first[47]) ? 47 : 48)] + "…";
    }

    private static bool Matches(string query, params string[] fields) =>
        query.Length == 0 || fields.Any(value => value.Contains(query, StringComparison.OrdinalIgnoreCase));

    private static string Caption(params string[] fields) =>
        string.Join("  ·  ", fields.Where(value => !string.IsNullOrWhiteSpace(value)));

    public FrameworkElement Favorites()
    {
        var search = new TextBox { PlaceholderText = "搜索标题、正文、分类或来源", CornerRadius = new CornerRadius(9) }.WithMenu();
        AutomationProperties.SetName(search, "搜索收藏");
        var categories = new CajaChoice { Width = 164, CornerRadius = new CornerRadius(9) };
        AutomationProperties.SetName(categories, "筛选分类");
        var count = Hint("");
        var list = Column();
        var entries = new List<FavoriteEntry>();
        var refreshing = false;
        var limit = 30;

        void Render()
        {
            if (refreshing) return;
            list.Children.Clear();
            var category = categories.SelectedIndex > 0 ? (string)categories.SelectedItem : null;
            var query = search.Text.Trim();
            var results = entries.Where(x => (category == null || x.Category == category) &&
                Matches(query, x.Title, x.Body, x.Category, x.Source)).ToList();
            count.Text = $"{results.Count} 条";
            if (results.Count == 0)
                list.Children.Add(entries.Count == 0
                    ? Empty("favorites", "收好值得再读的文字", "新建收藏，记下正文、分类和出处。")
                    : Empty("search", "没有匹配的收藏", "换个关键词或查看全部分类。"));
            foreach (var entry in results.Take(limit))
            {
                var heading = Across(Label(entry.Title, 17, true, 2),
                    SmallButton("复制正文", "copy", () => CopyText(entry.Body)),
                    SmallButton("查看与编辑", "pencil", async () =>
                    {
                        if (await EditFavorite(entry)) Reload();
                    }),
                    SmallButton("删除收藏", "trash", async () =>
                    {
                        if (!await Confirm("删除收藏？", $"「{entry.Title}」及其正文将从本机删除。")) return;
                        app.Store.Delete(FavoritesBucket, entry.Id);
                        Reload();
                    }));
                var body = Label(entry.Body, 15, lines: 4);
                body.IsTextSelectionEnabled = true;
                list.Children.Add(Surface(Column(heading, body,
                    Hint(Caption(entry.Category, entry.Updated.ToLocalTime().ToString("yyyy.MM.dd"), entry.Source), 2))));
            }
            if (results.Count > limit)
                list.Children.Add(ActionButton("显示更多", () => { limit += 30; Render(); return Task.CompletedTask; }));
        }

        void Reload()
        {
            entries = app.Store.List<FavoriteEntry>(FavoritesBucket).OrderByDescending(x => x.Updated).ToList();
            var previous = categories.SelectedIndex > 0 ? (string)categories.SelectedItem : null;
            var values = entries.Select(x => x.Category).Distinct().OrderBy(x => x).ToList();
            refreshing = true;
            categories.ItemsSource = values.Prepend("全部分类").ToList();
            categories.SelectedIndex = previous == null ? 0 : values.IndexOf(previous) + 1;
            refreshing = false;
            Render();
        }

        search.TextChanged += (_, _) => { limit = 30; Render(); };
        categories.SelectionChanged += (_, _) => { limit = 30; Render(); };
        Reload();
        var create = ActionButton("新建收藏", async () =>
        {
            if (!await EditFavorite(null)) return;
            search.Text = "";
            categories.SelectedIndex = 0;
            Reload();
        }, true, "plus");
        return LibraryPage(Across(Label("文本收藏", 30, true), count, create), Across(search, categories), list);
    }

    private async Task<bool> EditFavorite(FavoriteEntry? entry, string initialBody = "", string initialSource = "")
    {
        var title = new TextBox { Header = "标题", PlaceholderText = "留空时使用正文首行", Text = entry?.Title ?? "" }.WithMenu();
        var body = BodyField("输入或粘贴想收藏的文字", entry?.Body ?? initialBody, 180);
        body.Header = "正文";
        var categories = app.Store.List<FavoriteEntry>(FavoritesBucket).Select(x => x.Category)
            .Append(Unsorted).Distinct().OrderBy(x => x).ToList();
        var category = new CajaChoice
        {
            IsEditable = true,
            ItemsSource = categories,
            Header = "分类",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = "选择已有分类，或直接输入新分类",
            Text = entry?.Category ?? ""
        };
        var source = new TextBox
        {
            Header = "来源",
            PlaceholderText = "可选，填写链接、书名或作者",
            Text = entry?.Source ?? initialSource
        }.WithMenu();
        AutomationProperties.SetAutomationId(title, "FavoriteTitle");
        AutomationProperties.SetAutomationId(body, "FavoriteBody");
        AutomationProperties.SetAutomationId(category, "FavoriteCategory");
        AutomationProperties.SetAutomationId(source, "FavoriteSource");
        var editor = Dialog(entry == null ? "新建收藏" : "编辑收藏", Column(title, body, category, source), "保存");
        editor.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(body.Text);
        body.TextChanged += (_, _) => editor.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(body.Text);
        if (await editor.ShowAsync() != ContentDialogResult.Primary) return false;
        var now = DateTimeOffset.Now;
        var result = new FavoriteEntry(entry?.Id ?? Guid.NewGuid().ToString("N"),
            string.IsNullOrWhiteSpace(title.Text) ? FirstLine(body.Text) : title.Text.Trim(),
            body.Text, string.IsNullOrWhiteSpace(category.Text) ? Unsorted : category.Text.Trim(),
            source.Text.Trim(), entry?.Created ?? now, now);
        app.Store.Put(FavoritesBucket, result.Id, result);
        app.Notify("收藏已保存");
        return true;
    }
}
