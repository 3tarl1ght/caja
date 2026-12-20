using global::Windows.UI;
using global::Windows.UI.ViewManagement;

namespace Caja.Windows;

internal static class EditKit
{
    static readonly AccessibilitySettings accessibility = new();
    static readonly string[] backgroundStates = ["TextControlBackground", "TextControlBackgroundPointerOver",
        "TextControlBackgroundFocused", "TextControlBackgroundDisabled"];
    static readonly string[] borderStates = ["TextControlBorderBrush", "TextControlBorderBrushPointerOver",
        "TextControlBorderBrushFocused", "TextControlBorderBrushDisabled"];

    internal static TextBox Search(string placeholder, string text = "") => Field(placeholder, text);

    static void ApplySurface(Control edit, bool plain)
    {
        (bool Dark, bool HighContrast, Color? Workspace)? previous = null;
        void Refresh()
        {
            bool dark = edit.IsLoaded ? edit.ActualTheme == ElementTheme.Dark : Night;
            bool highContrast = accessibility.HighContrast;
            var state = (Dark: dark, HighContrast: highContrast,
                Workspace: plain || highContrast || !edit.IsLoaded ? null : WorkspacePalette.Behind(edit));
            if (state == previous) return;
            previous = state;
            if (highContrast)
            {
                edit.ClearValue(Control.BackgroundProperty);
                edit.ClearValue(Control.BorderBrushProperty);
                foreach (var key in backgroundStates.Concat(borderStates)) edit.Resources.Remove(key);
                return;
            }

            var surface = plain ? BrushOf(dark ? "29292C" : "FFFFFF") : ControlGlass.Backdrop(dark, card: true, workspace: state.Workspace);
            edit.Background = surface;
            edit.BorderBrush = plain ? BrushOf(Line) : ControlGlass.CardRim();
            foreach (var key in backgroundStates) edit.Resources[key] = surface;
            edit.Resources[borderStates[0]] = edit.BorderBrush;
            edit.Resources[borderStates[1]] = edit.BorderBrush;
            edit.Resources[borderStates[2]] = BrushOf(dark ? "8CBFFF" : "235EB6");
            edit.Resources[borderStates[3]] = edit.BorderBrush;
        }

        Refresh();
        edit.Loaded += (_, _) => Refresh();
        edit.LayoutUpdated += (_, _) => { if (edit.IsLoaded) Refresh(); };
        edit.ActualThemeChanged += (_, _) => Refresh();
    }

    // Keep native text services (IME, accessibility, undo) under our own chrome.
    internal static T WithMenu<T>(this T edit, bool embedded = false, bool plain = false) where T : Control
    {
        if (!embedded)
        {
            edit.BorderThickness = new(1);
            edit.CornerRadius = new(11);
            ApplySurface(edit, plain);
        }
        if (!accessibility.HighContrast)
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
