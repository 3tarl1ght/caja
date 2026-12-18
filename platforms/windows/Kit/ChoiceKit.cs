using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using global::Windows.System;
using global::Windows.UI.Core;

namespace Caja.Windows;

// The field, keyboard focus and UIA patterns are common to both pickers.
// A native Flyout handles placement and light dismissal, including in dialogs.
internal abstract partial class CajaPicker : UserControl
{
    readonly TextBlock header = Txt("", 14);
    readonly Border edge;
    readonly Button trigger;
    readonly Grid field = new();
    Flyout? popup;
    protected readonly TextBlock Caption = Txt("", 13);
    protected TextBox? Editor { get; private set; }
    protected bool IsOpen => popup != null;
    protected virtual string Value => Caption.Text;
    protected virtual void SetValue(string text) => throw new InvalidOperationException();
    protected abstract (FrameworkElement Body, Button Initial) Menu();

    protected CajaPicker(FrameworkElement? indicator = null)
    {
        IsTabStop = false;
        UseSystemFocusVisuals = false;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Center;
        CornerRadius = new(12);
        var label = Split(Caption, indicator ?? Glyph("down", 13, Muted), gap: 6);
        trigger = Hit(label, Open, "展开选项", true);
        trigger.UseSystemFocusVisuals = false;
        trigger.Padding = new(11, 5, 10, 6);
        trigger.MinHeight = 34;
        trigger.Resources["ButtonBackgroundPointerOver"] = BrushOf(Ink, 11);
        trigger.Resources["ButtonBackgroundPressed"] = BrushOf(Ink, 22);
        trigger.PreviewKeyDown += FieldKey;
        field.Children.Add(trigger);
        var finish = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) };
        finish.GradientStops.Add(new() { Color = Rgb(Night ? "404040" : "FCFCFC") });
        finish.GradientStops.Add(new() { Offset = .7, Color = Rgb(Night ? "3A3A3A" : "F7F7F7") });
        finish.GradientStops.Add(new() { Offset = 1, Color = Rgb(Night ? "373737" : "F2F2F2") });
        edge = new Border { Child = field, BorderThickness = new(1), Background = finish };
        header.Visibility = Visibility.Collapsed;
        Content = Col(6, header, edge);
        RegisterPropertyChangedCallback(CornerRadiusProperty, (_, _) => Radius());
        GotFocus += (_, _) => PaintFocus();
        LostFocus += (_, _) => PaintFocus();
        IsEnabledChanged += (_, _) => edge.Opacity = IsEnabled ? 1 : .5;
        Unloaded += (_, _) => Close();
        Radius();
        PaintFocus();
    }

    void Radius() => edge.CornerRadius = trigger.CornerRadius = CornerRadius;
    void PaintFocus()
    {
        bool highlight = IsOpen || trigger.FocusState == FocusState.Keyboard ||
            Editor is { FocusState: not FocusState.Unfocused };
        edge.BorderBrush = highlight ? BrushOf(Accent) : BrushOf(Ink, 32);
    }
    public string Header
    {
        get => header.Text;
        set { header.Text = value; header.Visibility = value.Length == 0 ? Visibility.Collapsed : Visibility.Visible; }
    }

    protected TextBox CreateEditor()
    {
        if (Editor != null) return Editor;
        Editor = new TextBox
        {
            Margin = new(0, 0, 31, 0), Padding = new(10, 4, 2, 5), BorderThickness = new(0),
            Background = BrushOf(Paper, 0), Foreground = BrushOf(Ink), FontSize = 13,
            VerticalContentAlignment = VerticalAlignment.Center, UseSystemFocusVisuals = false
        }.WithMenu(embedded: true);
        foreach (var key in new[] { "TextControlBackgroundPointerOver", "TextControlBackgroundFocused",
                     "TextControlBorderBrushFocused", "TextControlBorderBrushPointerOver" })
            Editor.Resources[key] = BrushOf(Paper, 0);
        AutomationProperties.SetAutomationId(Editor, "EditableText");
        Editor.Loaded += (_, _) => AutomationProperties.SetName(Editor, Header);
        Editor.PreviewKeyDown += FieldKey;
        field.Children.Add(Editor);
        return Editor;
    }

    void FieldKey(object sender, KeyRoutedEventArgs e)
    {
        if (IsOpen) return;
        bool alt = (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu) & CoreVirtualKeyStates.Down) != 0;
        if (e.Key == VirtualKey.F4 || (e.Key == VirtualKey.Down && (alt || sender is TextBox)))
        {
            e.Handled = true;
            Open();
        }
        else if (sender is Button && !alt) e.Handled = HandleKey(e.Key);
    }
    protected virtual bool HandleKey(VirtualKey key) => false;
    protected virtual bool CanOpen => true;
    protected void Close() => popup?.Hide();
    protected void Open()
    {
        if (IsOpen || !IsEnabled || !CanOpen || XamlRoot == null) return;
        var (body, initial) = Menu();
        var style = new Style(typeof(FlyoutPresenter));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        style.Setters.Add(new Setter(Control.MinWidthProperty, 0d));
        style.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(16)));
        style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
        style.Setters.Add(new Setter(Control.BorderBrushProperty, BrushOf(Line)));
        style.Setters.Add(new Setter(Control.BackgroundProperty, ControlGlass.Panel()));
        if (this is CajaChoice)
        {
            double width = Math.Min(edge.ActualWidth, Math.Max(1, XamlRoot.Size.Width - 16));
            // WinUI's stock presenter caps flyouts at 456 DIPs and adds its
            // own scrolling surface around the content.
            style.Setters.Add(new Setter(FrameworkElement.MaxWidthProperty, width));
            style.Setters.Add(new Setter(ScrollViewer.HorizontalScrollModeProperty, ScrollMode.Disabled));
            style.Setters.Add(new Setter(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled));
            body.Width = Math.Max(1, width - 2);
        }
        var flyout = new Flyout
        {
            Content = body, FlyoutPresenterStyle = style, Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft,
            AreOpenCloseAnimationsEnabled = new global::Windows.UI.ViewManagement.UISettings().AnimationsEnabled
        };
        body.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Escape || e.Key == VirtualKey.F4 ||
                (e.Key == VirtualKey.Up && InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu).HasFlag(CoreVirtualKeyStates.Down)))
            {
                e.Handled = true;
                Close();
            }
        };
        // Opened may run before the items are attached to the XAML tree.
        initial.Loaded += (_, _) =>
        {
            if (IsOpen)
            {
                initial.Focus(FocusState.Programmatic);
                initial.StartBringIntoView();
            }
        };
        flyout.Closed += (_, _) =>
        {
            popup = null;
            PaintFocus();
            Announce(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty,
                ExpandCollapseState.Expanded, ExpandCollapseState.Collapsed);
        };
        popup = flyout;
        PaintFocus();
        flyout.ShowAt(edge);
        Announce(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty,
            ExpandCollapseState.Collapsed, ExpandCollapseState.Expanded);
    }

    protected static Button Tile(FrameworkElement content, string name, Action click, bool selected = false)
    {
        var b = Hit(content, click, name, true);
        b.UseSystemFocusVisuals = false;
        b.BorderThickness = new(1);
        var clear = BrushOf(Ink, 0);
        b.BorderBrush = clear;
        b.GotFocus += (_, _) => b.BorderBrush = b.FocusState == FocusState.Keyboard ? BrushOf(Accent) : clear;
        b.LostFocus += (_, _) => b.BorderBrush = clear;
        if (selected)
        {
            ControlGlass.Highlight(b);
            b.Background = BrushOf(Accent, 30);
            AutomationProperties.SetItemStatus(b, "已选择");
        }
        b.Resources["ButtonBackgroundPointerOver"] = selected ? BrushOf(Accent, 48) : BrushOf(Soft);
        b.Resources["ButtonBackgroundPressed"] = BrushOf(Hover);
        return b;
    }

    protected void ValueChanged(string old)
    {
        AutomationProperties.SetName(trigger, Value.Length == 0 ? "展开选项" : Value);
        if (old != Value) Announce(ValuePatternIdentifiers.ValueProperty, old, Value);
    }
    void Announce(AutomationProperty property, object before, object after) =>
        FrameworkElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(property, before, after);
    protected override AutomationPeer OnCreateAutomationPeer() => new PickerPeer(this);
    sealed partial class PickerPeer(CajaPicker owner) : FrameworkElementAutomationPeer(owner),
        IExpandCollapseProvider, IValueProvider, IInvokeProvider
    {
        protected override string GetClassNameCore() => owner is CajaDate ? "CalendarDatePicker" : "ComboBox";
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ComboBox;
        protected override string GetNameCore()
        {
            var name = AutomationProperties.GetName(owner);
            return name.Length > 0 ? name : owner.Header.Length > 0 ? owner.Header : Value;
        }
        protected override object GetPatternCore(PatternInterface pattern) =>
            pattern is PatternInterface.ExpandCollapse or PatternInterface.Value or PatternInterface.Invoke
                ? this : base.GetPatternCore(pattern);
        public ExpandCollapseState ExpandCollapseState => owner.IsOpen ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
        public void Expand() => owner.Open();
        public void Collapse() => owner.Close();
        public void Invoke() { if (owner.IsOpen) Collapse(); else Expand(); }
        public string Value => owner.Value;
        public bool IsReadOnly => owner is not CajaChoice { IsEditable: true };
        public void SetValue(string value) => owner.SetValue(value);
    }
}

internal sealed partial class CajaChoice : CajaPicker
{
    string[] items = [];
    int index = -1;
    string text = "";
    string hint = "";
    bool editable;
    public event EventHandler? SelectionChanged;
    public IEnumerable<string> ItemsSource
    {
        get => items;
        set
        {
            Close();
            items = value.ToArray();
            Change(IsEditable ? text : "", -1);
        }
    }
    public int SelectedIndex
    {
        get => index;
        set
        {
            int next = value >= 0 && value < items.Length ? value : -1;
            Change(next < 0 ? "" : items[next], next);
        }
    }
    public string SelectedItem => index < 0 ? "" : items[index];
    public bool IsEditable
    {
        get => editable;
        set
        {
            if (editable == value) return;
            editable = value;
            if (Editor == null)
            {
                var editor = CreateEditor();
                editor.TextChanged += (_, _) => { if (IsEditable && editor.Text != text) Text = editor.Text; };
            }
            Editor!.Visibility = editable ? Visibility.Visible : Visibility.Collapsed;
            Draw();
        }
    }
    public string PlaceholderText { get => hint; set { hint = value; Draw(); } }
    public string Text { get => text; set => Change(value, Array.IndexOf(items, value)); }
    protected override string Value => text;
    protected override bool CanOpen => items.Length > 0;
    protected override void SetValue(string value) { if (IsEditable) Text = value; else base.SetValue(value); }
    void Change(string value, int next)
    {
        bool changed = index != next;
        string old = text;
        text = value;
        index = next;
        Draw();
        ValueChanged(old);
        if (changed) SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
    void Draw()
    {
        Caption.Text = editable ? "" : text.Length == 0 ? hint : text;
        Caption.Foreground = BrushOf(text.Length == 0 ? Muted : Ink);
        if (Editor == null) return;
        Editor.PlaceholderText = hint;
        if (Editor.Text != text) Editor.Text = text;
    }
    static int Move(VirtualKey key, int n, int count) => key switch
    {
        VirtualKey.Home => 0, VirtualKey.End => count - 1,
        VirtualKey.Up => Math.Max(0, n - 1), VirtualKey.Down => Math.Min(count - 1, n + 1),
        VirtualKey.PageUp => Math.Max(0, n - 7), VirtualKey.PageDown => Math.Min(count - 1, n + 7),
        _ => -1
    };
    protected override bool HandleKey(VirtualKey key)
    {
        int n = Move(key, index, items.Length);
        if (n < 0 || items.Length == 0) return false;
        if (editable) Open(); else SelectedIndex = n;
        return true;
    }
    protected override (FrameworkElement Body, Button Initial) Menu()
    {
        var rows = Col(1);
        var buttons = new Button[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            int n = i;
            bool current = n == index;
            var label = Txt(items[n], 13, current ? Accent : Ink, current);
            var row = Tile(current ? Split(label, Glyph("check", 14, Accent)) : label, items[n], () =>
            {
                Close();
                SelectedIndex = n;
            }, current);
            row.MinHeight = 34;
            row.Padding = new(10, 5, 10, 6);
            row.PreviewKeyDown += (_, e) =>
            {
                int next = Move(e.Key, n, buttons.Length);
                if (next < 0) return;
                e.Handled = true;
                buttons[next].Focus(FocusState.Keyboard);
                buttons[next].StartBringIntoView();
            };
            label.IsTextTrimmedChanged += (_, _) => ToolTipService.SetToolTip(row, label.IsTextTrimmed ? label.Text : null);
            rows.Children.Add(buttons[n] = row);
        }
        var body = Scroll(rows);
        body.Padding = new(6);
        body.HorizontalContentAlignment = HorizontalAlignment.Stretch;

        body.MaxHeight = 279;
        body.IsTabStop = false;
        body.UseSystemFocusVisuals = false;
        return (body, buttons[Math.Max(0, index)]);
    }
}
