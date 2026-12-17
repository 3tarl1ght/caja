using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using global::Windows.ApplicationModel.DataTransfer;
using global::Windows.Graphics.Imaging;
using global::Windows.Storage;
using global::Windows.Storage.Streams;

namespace Caja.Windows;

internal sealed partial class LibraryViews
{
    private const string TransferBucket = "transfer";
    private const string RetentionKey = "transfer-retention";
    private const int ImageSizeLimit = 8 * 1024 * 1024;
    private static readonly int[] RetentionHours = [1, 6, 12, 24, 72, 168];
    private static readonly string[] RetentionLabels = ["1 小时", "6 小时", "12 小时", "24 小时", "3 天", "7 天"];
    private Action? refreshExpired;

    public void RefreshExpiry() => refreshExpired?.Invoke();

    public FrameworkElement Transfer()
    {
        var preferences = app.Store.Get<TransferPreferences>(RetentionKey, "default");
        var index = Array.IndexOf(RetentionHours, preferences?.Hours ?? 24);
        var retention = new CajaChoice
        {
            ItemsSource = RetentionLabels,
            SelectedIndex = index >= 0 ? index : 3,
            Width = 108,
            CornerRadius = new CornerRadius(9)
        };
        AutomationProperties.SetName(retention, "新内容保留时长");
        var input = BodyField("输入随手要用的文字", height: 78);
        AutomationProperties.SetAutomationId(input, "TransferBody");
        var list = Column();
        var search = new TextBox { PlaceholderText = "搜索暂存文字或图片名", CornerRadius = new CornerRadius(9) }.WithMenu();
        AutomationProperties.SetName(search, "搜索中转记录");
        var count = Hint("");
        var items = Array.Empty<TransferEntry>();
        var nextExpiry = DateTimeOffset.MaxValue;
        int limit = 15;
        int Hours() => retention.SelectedIndex < 0 ? 24 : RetentionHours[retention.SelectedIndex];
        retention.SelectionChanged += (_, _) =>
        {
            try { app.Store.Put(RetentionKey, "default", new TransferPreferences(Hours())); }
            catch (Exception) { app.Notify("未能保存保留时长，下次打开时将沿用原设置"); }
        };

        void Render()
        {
            list.Children.Clear();
            var now = DateTimeOffset.Now;
            var query = search.Text.Trim();
            var matches = items.Where(x => x.Expires > now && Matches(query, x.Body)).ToArray();
            count.Text = $"{matches.Length} 条";
            if (matches.Length == 0)
                list.Children.Add(query.Length == 0
                    ? Empty("transfer", "这里可以临时放一放", "只在你点击粘贴时读取剪贴板。文字和图片保存在本机，到期自动清除。")
                    : Empty("search", "没有匹配的内容", "试试其他关键词。"));
            foreach (var entry in matches.Take(limit))
            {
                var actions = Row();
                actions.Children.Add(SmallButton("复制", "copy", () => CopyEntry(entry)));
                if (entry.Image == null)
                    actions.Children.Add(SmallButton("存入文本收藏", "star",
                        async () => { await EditFavorite(null, entry.Body, "临时中转"); }));
                actions.Children.Add(SmallButton("查看与编辑", "pencil", async () =>
                {
                    if (await EditTransfer(entry)) Reload();
                }));
                actions.Children.Add(SmallButton("删除", "trash", async () =>
                {
                    if (!await Confirm("提前清除？", "这条中转记录将立即从本机删除。")) return;
                    app.Store.Delete(TransferBucket, entry.Id);
                    Reload();
                }));
                var meta = Hint(Caption(entry.Image == null ? "文字" : "图片",
                    $"{entry.Created.ToLocalTime():MM.dd HH:mm} 存入", $"{entry.Expires.ToLocalTime():MM.dd HH:mm} 清除"));
                var body = Label(entry.Body, 15, lines: entry.Image == null ? 4 : 2);
                body.IsTextSelectionEnabled = true;
                var content = Column(Across(meta, actions));
                if (entry.Image != null) content.Children.Add(PreviewImage(entry.Image, 146));
                content.Children.Add(body);
                list.Children.Add(Surface(content));
            }
            if (matches.Length > limit)
                list.Children.Add(ActionButton("显示更多", () => { limit += 15; Render(); return Task.CompletedTask; }));
        }

        void Reload()
        {
            items = app.Store.List<TransferEntry>(TransferBucket)
                .Where(x => x.Expires > DateTimeOffset.Now).OrderByDescending(x => x.Created).ToArray();
            nextExpiry = items.Select(x => x.Expires).DefaultIfEmpty(DateTimeOffset.MaxValue).Min();
            Render();
        }

        void Save(string text, byte[]? image = null)
        {
            if (image == null && string.IsNullOrWhiteSpace(text)) { app.Notify("请输入要暂存的文字"); return; }
            var now = DateTimeOffset.Now;
            var item = new TransferEntry(Guid.NewGuid().ToString("N"), text, image, now, now.AddHours(Hours()));
            app.Store.Put(TransferBucket, item.Id, item, item.Expires);
            if (image == null && text == input.Text) input.Text = "";
            search.Text = "";
            Reload();
            app.Notify($"已暂存至 {item.Expires.ToLocalTime():MM.dd HH:mm}");
        }

        async Task SaveImage(string name, byte[] bytes)
        {
            using var stream = await ImageStream(bytes);
            try { await BitmapDecoder.CreateAsync(stream); }
            catch (Exception) { app.Notify("无法识别图片，请换一张有效的图片"); return; }
            Save(name, bytes);
        }

        async Task PickImage()
        {
            var result = await PictureSheet.Choose(window);
            if (result == null) return;
            await using var file = File.OpenRead(result);
            if (file.Length is <= 0 or > ImageSizeLimit) { app.Notify("请选择 8 MB 以内的非空图片"); return; }
            var bytes = new byte[(int)file.Length];
            await file.ReadExactlyAsync(bytes);
            await SaveImage(Path.GetFileName(result), bytes);
        }

        async Task Paste()
        {
            var data = Clipboard.GetContent();
            if (data.Contains(StandardDataFormats.Bitmap))
            {
                var image = await data.GetBitmapAsync();
                using var source = await image.OpenReadAsync();
                var bytes = await ReadImage(source);
                if (bytes != null) await SaveImage($"剪贴板图片 {DateTime.Now:MM.dd HH:mm}", bytes);
                return;
            }
            if (data.Contains(StandardDataFormats.StorageItems))
            {
                var files = await data.GetStorageItemsAsync();
                if (files.Count == 1 && files[0] is StorageFile file)
                {
                    using var source = await file.OpenReadAsync();
                    var bytes = await ReadImage(source);
                    if (bytes != null) await SaveImage(file.Name, bytes);
                }
                else app.Notify("每次可暂存一张图片");
                return;
            }
            if (data.Contains(StandardDataFormats.Text)) Save(await data.GetTextAsync());
            else app.Notify("剪贴板里没有可暂存的文字或图片");
        }

        var saveText = ActionButton("暂存文字", () => { Save(input.Text); return Task.CompletedTask; }, true);
        var compose = Surface(Column(input, Across(Hint("每张图片不超过 8 MB"),
            ActionButton("选择图片", PickImage, glyph: "image"),
            ActionButton("粘贴并暂存", Paste, glyph: "clipboard"), saveText)));
        search.TextChanged += (_, _) => { limit = 15; Render(); };
        Reload();
        var page = LibraryPage(Across(Label("临时中转", 30, true), Hint("新内容保留"), retention),
            Column(compose, Across(search, count)), list);
        void Check()
        {
            if (DateTimeOffset.Now < nextExpiry) return;
            try { Reload(); }
            catch (Exception) { Render(); }
        }
        page.Loaded += (_, _) => { refreshExpired = Check; Check(); };
        page.Unloaded += (_, _) => { if (refreshExpired == Check) refreshExpired = null; };
        return page;
    }

    private async Task<bool> EditTransfer(TransferEntry item)
    {
        var edit = BodyField(item.Image == null ? "暂存文字" : "图片名称", item.Body, item.Image == null ? 200 : 58);
        AutomationProperties.SetAutomationId(edit, "TransferEdit");
        var retention = new CajaChoice
        {
            Header = "清除时间",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = RetentionLabels.Select(label => $"从现在起再保留 {label}")
                .Prepend($"保持 {item.Expires.ToLocalTime():MM.dd HH:mm} 清除").ToList(),
            SelectedIndex = 0
        };
        var content = Column();
        if (item.Image != null) content.Children.Add(PreviewImage(item.Image, 260));
        content.Children.Add(edit);
        content.Children.Add(retention);
        var dialog = Dialog("编辑中转内容", content, "保存");
        edit.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(edit.Text);
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return false;
        var now = DateTimeOffset.Now;
        if (item.Expires <= now) { app.Notify("该记录已到期清除"); return true; }
        var expires = retention.SelectedIndex <= 0 ? item.Expires : now.AddHours(RetentionHours[retention.SelectedIndex - 1]);
        app.Store.Put(TransferBucket, item.Id, item with { Body = edit.Text, Expires = expires }, expires);
        return true;
    }

    private async Task<byte[]?> ReadImage(IRandomAccessStream source)
    {
        if (source.Size is 0 or > ImageSizeLimit) { app.Notify("请粘贴 8 MB 以内的非空图片"); return null; }
        using var reader = new DataReader(source.GetInputStreamAt(0));
        var length = (uint)source.Size;
        if (await reader.LoadAsync(length) != length) { app.Notify("未能读取完整图片"); return null; }
        var bytes = new byte[length];
        reader.ReadBytes(bytes);
        return bytes;
    }

    private static async Task<InMemoryRandomAccessStream> ImageStream(byte[] bytes)
    {
        var stream = new InMemoryRandomAccessStream();
        using var writer = new DataWriter(stream);
        writer.WriteBytes(bytes);
        await writer.StoreAsync();
        writer.DetachStream();
        stream.Seek(0);
        return stream;
    }

    private static Image PreviewImage(byte[] bytes, int height)
    {
        var image = new Image { Height = height, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
        image.Loaded += async (_, _) =>
        {
            if (image.Source != null) return;
            try
            {
                using var stream = await ImageStream(bytes);
                var bitmap = new BitmapImage { DecodePixelHeight = height * 2 };
                await bitmap.SetSourceAsync(stream);
                image.Source = bitmap;
            }
            catch (Exception) { image.Visibility = Visibility.Collapsed; }
        };
        return image;
    }

    private async Task CopyEntry(TransferEntry item)
    {
        if (item.Image == null) { await CopyText(item.Body); return; }
        using var stream = await ImageStream(item.Image);
        var package = new DataPackage();
        package.SetBitmap(RandomAccessStreamReference.CreateFromStream(stream));
        CopyPackage(package);
    }
}
