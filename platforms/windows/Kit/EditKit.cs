using Microsoft.UI.Xaml.Controls.Primitives;

namespace Caja.Windows;

internal static class EditKit
{
    // Keep native text services (IME, accessibility, undo) under our own chrome.
    internal static T WithMenu<T>(this T edit, bool embedded = false) where T : Control
    {
        if (!embedded)
        {
            edit.BorderThickness = new(1);
            edit.BorderBrush = BrushOf(Ink, 36);
            edit.Background = BrushOf(Paper);
            edit.CornerRadius = new(11);
            edit.Resources["TextControlBorderBrush"] = edit.BorderBrush;
            edit.Resources["TextControlBorderBrushPointerOver"] = BrushOf(Ink, 75);
            if (!new global::Windows.UI.ViewManagement.AccessibilitySettings().HighContrast)
            {
                edit.Resources["TextControlBorderBrushFocused"] = BrushOf(Accent);
                edit.Resources["TextControlBackgroundFocused"] = BrushOf(Night ? "283444" : "F3F8FF");
            }
        }
        if (!new global::Windows.UI.ViewManagement.AccessibilitySettings().HighContrast)
        {
            var selection = BrushOf(Night ? "375E8E" : "9AC8FF");
            if (edit is TextBox text) text.SelectionHighlightColor = selection;
            if (edit is PasswordBox password) password.SelectionHighlightColor = selection;
        }
        edit.MinHeight = Math.Max(edit.MinHeight, 33);
        edit.Loaded += ApplyButtons;
        var menu = new Flyout();
        var style = new Style(typeof(FlyoutPresenter));
        style.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(16)));
        style.Setters.Add(new Setter(Control.BackgroundProperty, ControlGlass.Panel()));
        style.Setters.Add(new Setter(Control.BorderBrushProperty, BrushOf(Line)));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(5)));
        menu.FlyoutPresenterStyle = style;
        var options = Col(2); options.Width = 184;
        menu.Content = options;
        menu.Opening += (_, _) =>
        {
            options.Children.Clear();
            void Add(string text, string shortcut, Action command, bool enabled = true)
            {
                var row = Split(Txt(text, 13), Txt(shortcut, 12, Muted));
                var btn = Hit(row, () =>
                {
                    menu.Hide(); edit.Focus(FocusState.Pointer);
                    try { command(); }
                    catch (System.Runtime.InteropServices.COMException) { /* Clipboard unavailable. */ }
                }, text, true);
                btn.Padding = new(11, 7, 11, 8);
                btn.IsEnabled = enabled;
                options.Children.Add(btn);
            }
            if (edit is TextBox box)
            {
                bool hasText = box.SelectionLength > 0;
                if (!box.IsReadOnly)
                {
                    Add("撤销", "Ctrl Z", box.Undo, box.CanUndo);
                    Add("重做", "Ctrl Y", box.Redo, box.CanRedo);
                    options.Children.Add(Rule());
                    Add("剪切", "Ctrl X", box.CutSelectionToClipboard, hasText);
                }
                Add("复制", "Ctrl C", box.CopySelectionToClipboard, hasText);
                if (!box.IsReadOnly) Add("粘贴", "Ctrl V", box.PasteFromClipboard);
                options.Children.Add(Rule());
                Add("全选", "Ctrl A", box.SelectAll, box.Text.Length > 0);
            }
            else if (edit is PasswordBox secret)
            {
                Add("粘贴", "Ctrl V", secret.PasteFromClipboard);
                Add("全选", "Ctrl A", secret.SelectAll);
            }
        };
        edit.ContextFlyout = menu;
        if (edit is TextBox field) field.SelectionFlyout = menu;
        return edit;
    }

    static void ApplyButtons(object sender, RoutedEventArgs e)
    {
        var control = (Control)sender;
        if (VisualTreeHelper.GetChildrenCount(control) < 1 ||
            VisualTreeHelper.GetChild(control, 0) is not FrameworkElement part) return;
        if (part.FindName("DeleteButton") is Button clear)
        {
            clear.Style = (Style)Application.Current.Resources["CajaAction"];
            clear.Content = Glyph("close", 10, Muted); clear.Width = clear.Height = 22;
            clear.VerticalAlignment = VerticalAlignment.Center;
            clear.Padding = new(0); clear.Margin = new(0, 0, 6, 0); clear.CornerRadius = new(11);
            ControlGlass.Attach(clear, atRest: true);
            AutomationProperties.SetName(clear, "清空输入");
        }
        if (part.FindName("RevealButton") is Button reveal)
        {
            reveal.Style = (Style)Application.Current.Resources["CajaAction"];
            reveal.Content = Txt("按住查看", 11, Tint);
            reveal.Padding = new(7, 4, 7, 4); reveal.Margin = new(0, 3, 4, 3);
            reveal.Width = 62; reveal.CornerRadius = new(12);
            ControlGlass.Attach(reveal, atRest: true);
            AutomationProperties.SetName(reveal, "按住查看");
        }
    }
}
