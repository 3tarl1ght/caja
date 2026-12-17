using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Input;
using System.Runtime.InteropServices;
using global::Windows.Foundation;
using global::Windows.Graphics;
using global::Windows.System;

namespace Caja.Windows;

// A separate surface can extend beyond a 36-DIP edge handle and still works
// when the main window is hidden in the notification area.
internal sealed class WidgetMenu : Window
{
    internal sealed record Command(string Label, string Symbol, Action Invoke, bool Enabled = true);
    static WidgetMenu? open;
    readonly nint owner;
    readonly List<Button> actions = [];
    bool closing;

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint hwnd);

    public static void Show(nint owner, PointInt32 point, IEnumerable<Command?> items)
    {
        open?.Dismiss();
        var menu = new WidgetMenu(owner, point, items);
        open = menu;
        menu.Activate();
        SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(menu));
    }

    public static void DismissFor(nint owner)
    {
        if (open?.owner == owner) open.Dismiss();
    }

    WidgetMenu(nint owner, PointInt32 point, IEnumerable<Command?> items)
    {
        this.owner = owner;
        Title = "Caja · 快捷菜单";
        var handle = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var presenter = (OverlappedPresenter)AppWindow.Presenter;
        presenter.IsResizable = presenter.IsMaximizable = presenter.IsMinimizable = false;
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsAlwaysOnTop = true;
        presenter.PreferredMinimumWidth = presenter.PreferredMinimumHeight = 1;
        AppWindow.IsShownInSwitchers = false;
        TileDesktop.RemoveFrame(handle);

        var list = Col(2);
        foreach (var item in items)
        {
            if (item == null)
            {
                var line = Rule();
                line.Margin = new(8, 4, 8, 4);
                list.Children.Add(line);
                continue;
            }
            var content = RowOf(11, UI.Glyph(item.Symbol, 16, Ink), Txt(item.Label, 14, Ink));
            var button = Hit(content, () => Dismiss(item.Invoke), item.Label, true);
            button.MinHeight = 35;
            button.Padding = new(11, 5, 11, 5);
            button.CornerRadius = new(9);
            button.IsEnabled = item.Enabled;
            if (item.Enabled) actions.Add(button);
            else content.Opacity = .46;
            list.Children.Add(button);
        }
        var surface = new Border
        {
            Background = ControlGlass.Panel(),
            BorderBrush = BrushOf(Line),
            BorderThickness = new(1), CornerRadius = new(16),
            RequestedTheme = Night ? ElementTheme.Dark : ElementTheme.Light,
            Padding = new(7), Child = Scroll(list)
        };
        surface.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(MoveFocus), true);
        surface.Loaded += (_, _) => actions.FirstOrDefault()?.Focus(FocusState.Programmatic);
        Content = surface;
        var screen = TileDesktop.At(TileDesktop.Screens(), point.X, point.Y);
        var area = screen.Work;
        int gap = screen.Pixels(5);
        surface.Measure(new Size(220, double.PositiveInfinity));
        int w = Math.Min(screen.Pixels(Math.Max(208, surface.DesiredSize.Width)), area.Width - 2 * gap);
        int h = Math.Min(screen.Pixels(surface.DesiredSize.Height + 3), area.Height - 2 * gap);
        int preferredY = point.Y + h + gap > area.Y + area.Height ? point.Y - h : point.Y;
        int x = Math.Clamp(point.X, area.X + gap, area.X + area.Width - w - gap);
        int y = Math.Clamp(preferredY, area.Y + gap, area.Y + area.Height - h - gap);
        var rect = new RectInt32(x, y, w, h);
        AppWindow.MoveAndResize(rect);
        TileDesktop.Clip(handle, rect, screen.Pixels(16));
        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated && !closing)
                DispatcherQueue.TryEnqueue(() => Dismiss());
        };
        Closed += (_, _) =>
        {
            closing = true;
            if (open == this) open = null;
        };
    }

    void MoveFocus(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape) { e.Handled = true; Dismiss(); return; }
        if (actions.Count == 0) return;
        int current = actions.FindIndex(b => b.FocusState != FocusState.Unfocused);
        int next = e.Key switch
        {
            VirtualKey.Down => (current + 1) % actions.Count,
            VirtualKey.Up => (current + actions.Count - 1) % actions.Count,
            VirtualKey.Home => 0,
            VirtualKey.End => actions.Count - 1,
            _ => -1
        };
        if (next < 0) return;
        e.Handled = true;
        actions[next].Focus(FocusState.Keyboard);
        actions[next].StartBringIntoView();
    }

    void Dismiss(Action? command = null)
    {
        if (closing) return;
        closing = true;
        Close();
        command?.Invoke();
    }
}
