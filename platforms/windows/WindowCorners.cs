using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace Caja.Windows;

// Use the actual client rectangle as the visual contour. Applying a window
// region makes the system's usual invisible resize margins visibly gray.
internal sealed class WindowCorners
{
    private readonly Window _window;
    private readonly nint _hwnd;
    private readonly double _radius;
    private readonly WindowProc _hitTest;
    private Shape? _shape;
    private bool _queued, _updating, _closed;
    private const nuint SubclassId = 0xca3;

    public static void Attach(Window window, double radiusDip = 26) =>
        _ = new WindowCorners(window, radiusDip);

    private WindowCorners(Window window, double radius)
    {
        _window = window;
        _radius = radius;
        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        _hitTest = HitTest;
        // Retain the standard frame if custom hit testing could not be installed.
        if (!SetWindowSubclass(_hwnd, _hitTest, SubclassId, 0)) return;
        uint border = 0xfffffffe; // DWMWA_COLOR_NONE
        DwmSetWindowAttribute(_hwnd, 34 /* DWMWA_BORDER_COLOR */, ref border, 4);
        window.AppWindow.Changed += Changed;
        window.Closed += Closed;
        Update();
    }

    private void Closed(object sender, WindowEventArgs args)
    {
        _closed = true;
        RemoveWindowSubclass(_hwnd, _hitTest, SubclassId);
        _window.AppWindow.Changed -= Changed;
        _window.Closed -= Closed;
    }

    private void Changed(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (_updating || _closed) return;
        if (args.DidSizeChange || args.DidPresenterChange) Update();
        RequestLayout();
    }

    private void RequestLayout()
    {
        // A DPI transition or restore can deliver new non-client metrics slightly
        // later than the first WM_SIZE. Coalesce the follow-up into one layout pass.
        if (_queued || _closed) return;
        _queued = _window.DispatcherQueue.TryEnqueue(() => { _queued = false; Update(); });
    }

    private readonly record struct Shape(int Width, int Height, int Left, int Top, int Right, int Bottom, int Radius);

    private void Update()
    {
        if (_closed || _updating || IsIconic(_hwnd)) return;
        _updating = true;
        try
        {
            bool square = IsZoomed(_hwnd) || _window.AppWindow.Presenter is not OverlappedPresenter;
            if (square)
            {
                if (_shape != null && SetWindowRgn(_hwnd, 0, true) != 0) _shape = null;
                return;
            }

            var origin = new Point();
            if (!GetWindowRect(_hwnd, out var window) || !GetClientRect(_hwnd, out var client)
                || !ClientToScreen(_hwnd, ref origin) || client.Right <= 1 || client.Bottom <= 1) return;
            int width = window.Right - window.Left, height = window.Bottom - window.Top;
            int l = origin.X - window.Left, t = origin.Y - window.Top;
            int r = l + client.Right, b = t + client.Bottom;
            int radius = Math.Clamp((int)Math.Round(_radius * GetDpiForWindow(_hwnd) / 96d),
                1, Math.Min(client.Right, client.Bottom) / 2);
            var shape = new Shape(width, height, l, t, r, b, radius);
            if (shape == _shape) return;
            nint region = CreateRoundRectRgn(l, t, r + 1, b + 1, radius * 2, radius * 2);
            if (region == 0) return;
            // Only a successful SetWindowRgn transfers ownership to Windows.
            if (SetWindowRgn(_hwnd, region, true) == 0) DeleteObject(region);
            else _shape = shape;
        }
        finally { _updating = false; }
    }

    private nint HitTest(nint hwnd, uint message, nuint w, nint l, nuint id, nuint data)
    {
        var result = DefSubclassProc(hwnd, message, w, l);
        if (message is 0x02e0 /* WM_DPICHANGED */ or 0x007e /* WM_DISPLAYCHANGE */)
            RequestLayout();
        if (message != 0x84 /* WM_NCHITTEST */ || _shape is not { } s ||
            result is not (1 or 2 or 10 or 11 or 12 or 15 or 20) || !GetWindowRect(hwnd, out var bounds)) return result;

        // Remap the lost hit area to a narrow band following the new perimeter.
        // The diagonal grip at the very tip of the upper-right arc precedes
        // HTCLOSE. All three caption glyphs and their centers remain native.
        int x = (short)l - bounds.Left, y = (short)(l >> 16) - bounds.Top;
        int dx = Math.Max(0, s.Radius - Math.Min(x - s.Left, s.Right - 1 - x));
        int dy = Math.Max(0, s.Radius - Math.Min(y - s.Top, s.Bottom - 1 - y));
        double inner = s.Radius * .84;
        if (dx * dx + dy * dy < inner * inner) return result;
        if (result == 20 && (dx * 3 < dy || dy * 3 < dx)) return result;
        bool left = x < s.Width / 2, top = y < s.Height / 2;
        if (dx * 3 < dy) return top ? 12 : 15; // HTTOP / HTBOTTOM
        if (dy * 3 < dx) return left ? 10 : 11; // HTLEFT / HTRIGHT
        return top ? (left ? 13 : 14) : (left ? 16 : 17);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }
    private delegate nint WindowProc(nint hwnd, uint message, nuint w, nint l, nuint id, nuint data);
    [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(nint hwnd, WindowProc proc, nuint id, nuint data);
    [DllImport("comctl32.dll")] private static extern bool RemoveWindowSubclass(nint hwnd, WindowProc proc, nuint id);
    [DllImport("comctl32.dll")] private static extern nint DefSubclassProc(nint hwnd, uint message, nuint w, nint l);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, uint attr, ref uint value, int size);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint hwnd, ref Point point);
    [DllImport("user32.dll")] private static extern bool IsZoomed(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(nint hwnd, nint region, bool redraw);
    [DllImport("gdi32.dll")] private static extern nint CreateRoundRectRgn(int x, int y, int r, int b, int w, int h);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
}
