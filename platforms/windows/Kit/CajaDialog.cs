using Microsoft.UI.Xaml.Input;
using global::Windows.System;
using System.Numerics;

namespace Caja.Windows;

// A workspace sheet is part of the same visual tree. Its title, scroll area
// and commands have separate rows, so resizing never hides the commands.
internal sealed class CajaDialog
{
    internal sealed class Request(ContentDialogResult result) : EventArgs
    {
        internal ContentDialogResult Result { get; } = result;
        internal bool Cancel { get; set; }
    }

    public required XamlRoot XamlRoot { get; init; }
    public ElementTheme RequestedTheme { get; init; }
    public string Title { get; init; } = "";
    public required object Content { get; init; }
    public double BodyWidth { get; init; } = 468;
    public string PrimaryButtonText { get; set; } = "";
    public string SecondaryButtonText { get; set; } = "";
    public string CloseButtonText { get; set; } = "取消";
    public ContentDialogButton DefaultButton { get; set; }
    public event EventHandler? Opened;
    public event EventHandler<Request>? PrimaryButtonClick, SecondaryButtonClick, Closing;
    bool primaryEnabled = true, secondaryEnabled = true;
    Button? primary, secondary, cancel;
    public bool IsPrimaryButtonEnabled
    {
        get => primaryEnabled;
        set { primaryEnabled = value; if (primary != null) primary.IsEnabled = value; }
    }
    public bool IsSecondaryButtonEnabled
    {
        get => secondaryEnabled;
        set { secondaryEnabled = value; if (secondary != null) secondary.IsEnabled = value; }
    }
    Grid? owner, scrim;
    Control? previous;
    FocusState returnFocus;
    TaskCompletionSource<ContentDialogResult>? completion;
    const string Layer = "Caja.ModalSheet";
    bool finishing;
    public void Hide() => End(ContentDialogResult.None);

    void End(ContentDialogResult result)
    {
        if (finishing || completion == null || scrim == null || owner == null) return;
        if (result == ContentDialogResult.Primary && primary?.IsEnabled != true ||
            result == ContentDialogResult.Secondary && secondary?.IsEnabled != true) return;
        finishing = true;
        try
        {
            var e = new Request(result);
            if (result == ContentDialogResult.Primary) PrimaryButtonClick?.Invoke(this, e);
            if (result == ContentDialogResult.Secondary) SecondaryButtonClick?.Invoke(this, e);
            if (e.Cancel) return;
            Closing?.Invoke(this, e);
            if (e.Cancel) return;
            var pending = completion;
            completion = null;
            owner.Children.Remove(scrim);
            if (previous?.IsLoaded == true && previous.IsEnabled)
                previous.Focus(returnFocus);
            scrim = owner = null;
            previous = null;
            pending.TrySetResult(result);
        }
        finally { finishing = false; }
    }

    void Key(object sender, KeyRoutedEventArgs e)
    {
        if (e.Handled || completion == null) return;
        if (e.Key == VirtualKey.Escape) { e.Handled = true; Hide(); return; }
        if (e.Key != VirtualKey.Enter || e.OriginalSource is TextBox { AcceptsReturn: true } ||
            FocusManager.GetFocusedElement(XamlRoot) is Button or CheckBox or TextBox { AcceptsReturn: true }) return;
        if (DefaultButton == ContentDialogButton.Primary && primary?.IsEnabled == true)
        { e.Handled = true; End(ContentDialogResult.Primary); }
        else if (DefaultButton == ContentDialogButton.Close) { e.Handled = true; Hide(); }
    }

    string Symbol => Title switch
    {
        "桌面组件库" => "widgets", "选择图片" => "image",
        "自定义工作台" => "tune", "安排时间" or "计划时间表" or "分配专注时间" => "focus",
        "配置报告模型" or "核对本次 AI 整理" => "spark",
        _ when Title.Contains("删除") => "trash",
        _ when Title.Contains("待办") => "tasks",
        _ when Title.Contains("收藏") => "favorites",
        _ when Title.Contains("中转") => "transfer",
        _ when Title.Contains("还原") => "download",
        _ when Title.Contains("计时") || Title.Contains("时间") => "clock",
        _ => "reports"
    };

    public Task<ContentDialogResult> ShowAsync()
    {
        if (completion != null) return completion.Task;
        owner = (Grid)XamlRoot.Content;
        // Don't queue an action that might target stale data behind another editor.
        if (owner.Children.OfType<Grid>().Any(x => x.Tag as string == Layer))
            return Task.FromResult(ContentDialogResult.None);
        previous = FocusManager.GetFocusedElement(XamlRoot) as Control;
        returnFocus = previous?.FocusState == FocusState.Keyboard ? FocusState.Keyboard : FocusState.Pointer;
        scrim = new Grid
        {
            Tag = Layer, RequestedTheme = RequestedTheme, Padding = new(20, 36, 20, 22),
            TabFocusNavigation = KeyboardNavigationMode.Cycle,
            Background = BrushOf(Night ? "080808" : "222226", Night ? (byte)123 : (byte)58)
        };
        scrim.KeyDown += Key;
        var label = Txt(Title, 21, Ink, true, true);
        var badge = new Border
        {
            Background = ControlGlass.Tab(), BorderBrush = BrushOf(Ink, 28), BorderThickness = new(1),
            CornerRadius = new(12), Width = 36, Height = 36, Child = Glyph(Symbol, 21, Symbol == "trash" ? "D24452" : Tint)
        };
        var heading = Split(RowOf(11, badge, label), IconBtn("close", "关闭窗口", Hide, Muted, 12));
        var footer = RowOf(9);
        footer.HorizontalAlignment = HorizontalAlignment.Right;
        cancel = Btn(CloseButtonText, Hide, primary: PrimaryButtonText.Length == 0 && CloseButtonText == "完成");
        cancel.MinWidth = 78;
        footer.Children.Add(cancel);
        if (PrimaryButtonText.Length > 0)
        {
            primary = Btn(PrimaryButtonText, () => End(ContentDialogResult.Primary), primary: true);
            primary.MinWidth = 86;
            if (PrimaryButtonText == "删除") ((TextBlock)primary.Content).Foreground = BrushOf(Night ? "FF9D9D" : "BD3045");
            primary.IsEnabled = primaryEnabled;
            footer.Children.Add(primary);
        }
        if (SecondaryButtonText.Length > 0)
        {
            secondary = Btn(SecondaryButtonText, () => End(ContentDialogResult.Secondary));
            if (SecondaryButtonText is "删除" or "移除配置")
                ((TextBlock)secondary.Content).Foreground = BrushOf(Night ? "FF9D9D" : "BD3045");
            secondary.IsEnabled = secondaryEnabled;
        }
        var bottom = Split((UIElement?)secondary ?? new Border(), footer);
        var inside = Content as UIElement ?? Txt(Content.ToString() ?? "", 15, Ink, false, true);
        var viewport = inside as ScrollViewer ?? Scroll(inside);
        viewport.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        viewport.IsTabStop = false;
        viewport.VerticalAlignment = VerticalAlignment.Stretch;
        var layout = new Grid { RowSpacing = 18 };
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        Grid.SetRow(viewport, 1);
        var commands = Col(15, Rule(), bottom);
        Grid.SetRow(commands, 2);
        layout.Children.Add(heading); layout.Children.Add(viewport); layout.Children.Add(commands);
        var shell = new Border
        {
            Background = ControlGlass.Panel(), Padding = new(23, 21, 23, 20),
            BorderBrush = BrushOf(Night ? "606063" : "FFFFFF", 198), BorderThickness = new(1),
            CornerRadius = new(25), Child = layout
        };
        AutomationProperties.SetName(shell, Title);
        AutomationProperties.SetAutomationId(shell, "CajaDialog");
        // Elevate the decorative shadow only. The dialog and its hit targets
        // stay on the layout plane, including while the overlay fades in.
        var shadow = new Border
        {
            Background = BrushOf(Paper), CornerRadius = shell.CornerRadius,
            Shadow = new ThemeShadow(), Translation = new Vector3(0, 0, 34),
            IsHitTestVisible = false
        };
        var panel = new Grid
        {
            MaxWidth = BodyWidth + 48, VerticalAlignment = VerticalAlignment.Center,
            Children = { shadow, shell }
        };
        scrim.Children.Add(panel);
        var pending = completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        shell.Loaded += (_, _) =>
        {
            if (completion == null) return;
            var first = FocusManager.FindFirstFocusableElement(viewport) as Control;
            (first ?? (DefaultButton == ContentDialogButton.Primary ? primary : null) ?? cancel).Focus(FocusState.Programmatic);
            Opened?.Invoke(this, EventArgs.Empty);
        };
        owner.Children.Add(scrim);
        UI.Enter(scrim, 0, 150);
        UI.Enter(panel, 0, 210);
        return pending.Task;
    }
}
