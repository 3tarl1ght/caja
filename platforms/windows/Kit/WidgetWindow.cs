using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using global::Windows.Foundation;
using global::Windows.Graphics;
using global::Windows.UI;
using global::Windows.UI.ViewManagement;

namespace Caja.Windows;

internal sealed partial class WidgetWindow : Window
{
    private readonly WidgetKit _kit;
    private readonly nint _handle;
    private readonly OverlappedPresenter _presenter;
    private readonly bool _customCorners;
    private int Radius => !_customCorners ? 8 : Spec.Fold != "" ? 17 : Spec.Sticky ? 25 : 20;
    private int ShadowInset => _customCorners && Spec.Sticky && Spec.Fold == "" ? 16 : 0;
    private readonly Grid _root = new() { Background = new SolidColorBrush(Colors.Transparent) };
    private readonly Grid _face = new();
    private readonly Image _image = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
    private readonly Border _tint = new() { IsHitTestVisible = false };
    private readonly Border _reflection = new() { IsHitTestVisible = false };
    private readonly SolidColorBrush _ink = new(Colors.White);
    private readonly AccessibilitySettings _accessibility = new();
    private bool _closed, _moving, _highContrast;
    private uint? _pointer;
    private int _generation;
    private PointInt32 _start;
    private double _grabX, _grabY;
    private AppServices App => _kit.App;
    internal WidgetSpec Spec { get; }

    public WidgetWindow(WidgetKit kit, WidgetSpec spec)
    {
        (_kit, Spec) = (kit, spec);
        _handle = WinRT.Interop.WindowNative.GetWindowHandle(this);
        _presenter = (OverlappedPresenter)AppWindow.Presenter;
        _presenter.IsResizable = _presenter.IsMaximizable = _presenter.IsMinimizable = false;
        _presenter.SetBorderAndTitleBar(true, false);
        _presenter.PreferredMinimumWidth = 1;
        _presenter.PreferredMinimumHeight = 1;
        WindowCorners.Apply(_handle, hideBorder: true);
        AppWindow.IsShownInSwitchers = false;
        _root.Children.Add(_image);
        _root.Children.Add(_tint);
        _root.Children.Add(_face);
        _root.Children.Add(_reflection);
        Content = new Grid { Children = { _root } };
        _customCorners = WindowFrame.TryUseClearBackdrop(this, _handle, resizable: false);
        if (_customCorners)
        {
            _presenter.SetBorderAndTitleBar(false, false);
            WindowCorners.UseCustomContour(_handle, true);
        }
        _root.PointerPressed += StartDrag;
        _root.PointerMoved += Drag;
        _root.PointerReleased += EndDrag;
        _root.PointerCaptureLost += EndDrag;
        _root.PointerCanceled += EndDrag;
        _root.ContextRequested += OpenMenu;
        Activated += (_, args) =>
        {
            if (Spec.Sticky && args.WindowActivationState == WindowActivationState.Deactivated)
                DispatcherQueue.TryEnqueue(LowerSticker);
        };
        Closed += (_, _) => { _closed = true; _generation++; WidgetMenu.DismissFor(_handle); };
    }

    internal void ShowTile()
    {
        Rebuild();
        AppWindow.Show(false);
        LowerSticker();
    }

    private void LowerSticker()
    {
        if (!_closed && Spec.Sticky && !_moving) TileDesktop.Lower(_handle);
    }

    internal void Rebuild()
    {
        Title = "Caja · " + Spec.Name + (Spec.Sticky ? " · 桌面贴纸" : " · 悬浮置顶");
        _presenter.IsAlwaysOnTop = !Spec.Sticky;
        BuildFace();
        Restore();
    }

    // The stored position and the wallpaper sample always refer to the glass,
    // including when the surrounding shadow extends beyond the desktop edge.
    private RectInt32 WindowBounds(TileMonitor screen)
    {
        var tile = screen.Bounds(Spec);
        if (ShadowInset == 0) return tile;
        int pad = screen.Pixels(ShadowInset);
        return new(tile.X - pad, tile.Y - pad, tile.Width + pad * 2, tile.Height + pad * 2);
    }

    internal void Restore()
    {
        if (_closed || _moving) return;
        var screen = _kit.MonitorOf(Spec);
        if (_customCorners)
        {
            _root.CornerRadius = new(Radius);
            _root.Margin = new(ShadowInset);
            _root.Shadow = ShadowInset > 0 ? new ThemeShadow() : null;
            _root.Translation = new(0, 0, ShadowInset > 0 ? 18 : 0);
            // Some Windows builds still apply a minimum HWND width.
            _root.Width = Spec.Fold == "" ? double.NaN : Spec.Size.Width;
            _root.HorizontalAlignment = Spec.Fold == "" ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        }
        AppWindow.MoveAndResize(WindowBounds(screen));
        UpdateMaterial();
        LowerSticker();
    }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out PointInt32 cursor);

    private PointInt32 CursorAt(PointerRoutedEventArgs args)
    {
        if (args.Pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Mouse &&
            GetCursorPos(out var cursor)) return cursor;
        var local = args.GetCurrentPoint((Grid)Content).Position;
        double scale = _root.XamlRoot.RasterizationScale;
        var origin = AppWindow.Position;
        return new PointInt32(origin.X + (int)(local.X * scale), origin.Y + (int)(local.Y * scale));
    }

    private void StartDrag(object sender, PointerRoutedEventArgs args)
    {
        if (Spec.Fold != "" || _pointer != null || !args.GetCurrentPoint(_root).Properties.IsLeftButtonPressed) return;
        for (var o = args.OriginalSource as DependencyObject; o != null && o != _root; o = VisualTreeHelper.GetParent(o))
            if (o is Button) return;
        if (!_root.CapturePointer(args.Pointer)) return;
        _pointer = args.Pointer.PointerId;
        _start = CursorAt(args);
        var tile = _kit.MonitorOf(Spec).Bounds(Spec);
        _grabX = (_start.X - tile.X) / (double)tile.Width;
        _grabY = (_start.Y - tile.Y) / (double)tile.Height;
        args.Handled = true;
    }

    private void Drag(object sender, PointerRoutedEventArgs args)
    {
        if (_pointer != args.Pointer.PointerId) return;
        var cursor = CursorAt(args);
        if (!_moving && Math.Abs(cursor.X - _start.X) + Math.Abs(cursor.Y - _start.Y) < 4) return;
        _moving = true;
        var screen = TileDesktop.At(_kit.Monitors, cursor.X, cursor.Y);
        var (w, h) = Spec.Size;
        int x = cursor.X - (int)Math.Round(screen.Pixels(w) * _grabX);
        int y = cursor.Y - (int)Math.Round(screen.Pixels(h) * _grabY);
        screen.Place(Spec, x, y, false);
        var rect = WindowBounds(screen);
        if (rect.Width == AppWindow.Size.Width && rect.Height == AppWindow.Size.Height)
            AppWindow.Move(new PointInt32(rect.X, rect.Y));
        else AppWindow.MoveAndResize(rect);
        args.Handled = true;
    }

    private void EndDrag(object sender, PointerRoutedEventArgs args)
    {
        if (_pointer != args.Pointer.PointerId) return;
        _pointer = null;
        _root.ReleasePointerCapture(args.Pointer);
        if (!_moving || _closed) return;
        _moving = false;
        var screen = _kit.MonitorOf(Spec);
        var tile = screen.Bounds(Spec);
        screen.Place(Spec, tile.X, tile.Y, true);
        if (Spec.Fold != "") _kit.Commit(Spec);
        else { _kit.Remember(Spec); Restore(); }
    }

    private void OpenMenu(UIElement sender, ContextRequestedEventArgs args)
    {
        if (_closed) return;
        args.Handled = true;
        var host = (Grid)Content;
        if (!args.TryGetPosition(host, out var at))
            at = new Point(host.ActualWidth / 2, host.ActualHeight / 2);
        var origin = AppWindow.Position;
        double scale = _root.XamlRoot.RasterizationScale;
        var anchor = new PointInt32(origin.X + (int)(at.X * scale), origin.Y + (int)(at.Y * scale));
        WidgetMenu.Show(_handle, anchor, Commands());
    }

    private List<WidgetMenu.Command?> Commands()
    {
        var menu = new List<WidgetMenu.Command?>();
        void Change(Action edit)
        {
            edit();
            _kit.Commit(Spec);
        }
        if (Spec.Fold != "") menu.Add(new("展开组件", "expand", () => Change(() => Spec.Fold = "")));
        if (Spec.Timer)
        {
            var clock = App.Clock;
            menu.Add(new("打开专注计划", "focus", () => App.Open("focus")));
            menu.Add(new(clock.Running ? "暂停" : clock.Started ? "继续" : "开始专注", clock.Running ? "pause" : "play", App.Play));
            menu.Add(new("下一阶段", "skip", App.Skip, clock.Started));
            menu.Add(new("结束专注", "stop", App.Stop, clock.Started));
        }
        else
        {
            menu.Add(new("打开待办事项", "tasks", () => App.Open("tasks")));
            menu.Add(new("添加待办", "plus", Spec.Sticky ? App.CreateTaskFromSticker : App.NewTask));
            menu.Add(new(Spec.Star ? "显示全部待办" : "仅显示重要事项", Spec.Star ? "list" : "star", () => Change(() => Spec.Star = !Spec.Star)));
        }
        menu.Add(null);
        menu.Add(new(Spec.Wide ? "改为小号" : "改为中号", "widgets", () => Change(() => { Spec.Wide = !Spec.Wide; Spec.Fold = ""; })));
        menu.Add(new(Spec.Sticky ? "同时显示悬浮窗" : "同时显示桌面贴纸", "laptop", () => _kit.ShowOtherPlacement(Spec)));
        menu.Add(new(Spec.Tuck ? "关闭靠边半隐藏" : "开启靠边半隐藏", "left", () => Change(() => { Spec.Tuck = !Spec.Tuck; Spec.Fold = ""; })));
        menu.Add(null);
        menu.Add(new("添加同类组件", "copy", () => _kit.Duplicate(Spec)));
        menu.Add(new("管理桌面组件", "settings", _kit.ShowManager));
        menu.Add(new("隐藏此组件", "close", () => Change(() => Spec.Visible = false)));
        return menu;
    }


    internal async void UpdateMaterial()
    {
        if (_closed) return;
        int version = ++_generation;
        _highContrast = _accessibility.HighContrast;
        var style = Spec.Sticky ? _kit.Style with { } : new WidgetAppearance();
        bool glass = style.Glass && !_highContrast;
        bool live = glass && Spec.Sticky && _kit.UsesLiveBackdrop;
        bool clearLive = live && _customCorners;
        bool white = glass && style.Ink != "auto" ? style.Ink != "dark" : clearLive || App.Dark;
        var texture = glass && Spec.Sticky && !live ? _kit.Wallpaper : null;
        if (texture != null)
        {
            var screen = _kit.MonitorOf(Spec);
            var rect = screen.Bounds(Spec);
            var (width, height) = Spec.Size;
            var radius = Radius;
            try
            {
                // Coalesce dial changes. Never sample other windows, even while dragging.
                await Task.Delay(50);
                if (_closed || _generation != version) return;
                var result = await Task.Run(() => texture.Render(screen, rect, width, height, radius, style));
                if (_closed || _generation != version) return;
                var bitmap = new WriteableBitmap(result.Width, result.Height);
                using (var stream = bitmap.PixelBuffer.AsStream()) stream.Write(result.Data);
                bitmap.Invalidate();
                _image.Source = bitmap;
                white = result.White;
            }
            catch (Exception) when (!_closed && _generation == version)
            {
                // If the compositor or decoder is unavailable, keep a readable system surface.
                texture = null;
            }
            catch (Exception) { return; }
        }
        if (texture == null) _image.Source = null;
        _ink.Color = white ? Colors.White : Colors.Black;
        ((Grid)Content).RequestedTheme = white ? ElementTheme.Dark : ElementTheme.Light;
        // A window-wide acrylic would fill the transparent cutouts. On custom
        // frames all color, highlights and content live inside the same clip.
        bool acrylic = !_customCorners && glass && texture == null && DesktopAcrylicController.IsSupported();
        if (!acrylic && !_customCorners) SystemBackdrop = null;
        else if (acrylic && SystemBackdrop == null)
        {
            try { SystemBackdrop = new DesktopAcrylicBackdrop(); }
            catch (COMException) { acrylic = false; }
        }
        var tint = glass && texture == null ? Rgb(white ? "242731" : "E0E6F0") : white ? Colors.Black : Colors.White;
        if (clearLive)
        {
            // Keep the moving background visible. Auto ink uses white on a
            // neutral scrim, with density adjustable for brighter wallpaper.
            tint = Rgb(white ? "0B1420" : "DCE4EE",
                (byte)Math.Clamp(white ? 28 + style.Frost * .72 : 66 + style.Frost * .62, 20, 190));
        }
        else
        {
            tint.A = texture != null ? (byte)0 : acrylic
                ? (byte)Math.Clamp(48 + style.Frost * .27, 48, 105)
                : glass && _customCorners ? (byte)(Spec.Sticky ? 172 + style.Frost * .36 : 222) : (byte)255;
        }
        _tint.Background = new SolidColorBrush(_highContrast ? new UISettings().GetColorValue(UIColorType.Background) : tint);
        if (_highContrast) _ink.Color = new UISettings().GetColorValue(UIColorType.Foreground);
        // Only add a rim to surfaces without the wallpaper shader.
        var light = glass && texture == null && style.Shine > 0 ? style.Shine / 100.0 : 0;
        _reflection.CornerRadius = new(Radius);
        _reflection.BorderThickness = new(light > 0 ? 1 : 0);
        _reflection.BorderBrush = light > 0 ? AcrylicLight(clearLive ? light * .58 : light, true) : null;
        // A white face gradient washes out dark scenes even at low tint density.
        _reflection.Background = light > 0 && !clearLive ? AcrylicLight(light, false) : null;
    }

    private static LinearGradientBrush AcrylicLight(double intensity, bool edge)
    {
        var rim = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        void Stop(double offset, double alpha) => rim.GradientStops.Add(new GradientStop
        {
            Offset = offset,
            Color = Color.FromArgb((byte)Math.Clamp(alpha * intensity, 0, 255), 255, 255, 255)
        });
        if (edge)
        {
            Stop(0, 175); Stop(.33, 42); Stop(.62, 8); Stop(1, 108);
        }
        else
        {
            Stop(0, 82); Stop(.12, 32); Stop(.52, 0);
            Stop(.85, 4); Stop(1, 32);
        }
        return rim;
    }
}
