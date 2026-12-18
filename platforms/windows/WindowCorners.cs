using System.Runtime.InteropServices;

namespace Caja.Windows;

internal static class WindowCorners
{
    // Let DWM composite the contour against the actual desktop. HWND regions
    // clip to whole pixels and prevent Windows from rounding the window.
    internal static void Apply(nint hwnd, bool small = false, bool hideBorder = false)
    {
        uint corner = small ? 3u : 2u; // DWMWCP_ROUNDSMALL / DWMWCP_ROUND
        DwmSetWindowAttribute(hwnd, 33, ref corner, sizeof(uint));
        if (hideBorder)
        {
            uint border = 0xfffffffe; // DWMWA_COLOR_NONE
            DwmSetWindowAttribute(hwnd, 34, ref border, sizeof(uint));
        }
    }

    private const uint AlphaAttribute = 39;
    private const uint RenderingPolicy = 2; // DWMWA_NCRENDERING_POLICY
    internal const int MainRadius = 26;
    internal const int GripWidth = 5;
    private const nuint BackgroundSubclassId = 0xca51;
    private static readonly SubclassProc backgroundProc = PaintBackground;

    internal static bool TryEnableAlpha(nint hwnd, bool resizable)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100) ||
            !SetWindowSubclass(hwnd, backgroundProc, BackgroundSubclassId, resizable ? 1u : 0u))
            return false;

        // A DWM frame casts a rectangular shadow that stops abruptly inside
        // transparent corners. Keep the window styles for native sizing and snap.
        uint policy = 1; // DWMNCRP_DISABLED
        uint enabled = 1;
        if (DwmSetWindowAttribute(hwnd, RenderingPolicy, ref policy, sizeof(uint)) == 0 &&
            DwmSetWindowAttribute(hwnd, AlphaAttribute, ref enabled, sizeof(uint)) == 0 && EnableRedirectedAlpha(hwnd))
        {
            SetWindowPos(hwnd, 0, 0, 0, 0, 0, 0x0037); // FRAMECHANGED | NOACTIVATE | NOZORDER | NOMOVE | NOSIZE
            ClearBackingStore(hwnd);
            return true;
        }
        DisableAlpha(hwnd);
        return false;
    }

    internal static void DisableAlpha(nint hwnd)
    {
        RemoveWindowSubclass(hwnd, backgroundProc, BackgroundSubclassId);
        uint enabled = 0;
        DwmSetWindowAttribute(hwnd, AlphaAttribute, ref enabled, sizeof(uint));
        var blur = new BlurBehind { Flags = 1 };
        DwmEnableBlurBehindWindow(hwnd, in blur);
        DwmExtendFrameIntoClientArea(hwnd, default);
        uint policy = 0; // DWMNCRP_USEWINDOWSTYLE
        DwmSetWindowAttribute(hwnd, RenderingPolicy, ref policy, sizeof(uint));
        SetWindowPos(hwnd, 0, 0, 0, 0, 0, 0x0037);
    }

    private static bool EnableRedirectedAlpha(nint hwnd)
    {
        DwmExtendFrameIntoClientArea(hwnd, default);
        var region = CreateRectRgn(-2, -2, -1, -1);
        if (region == 0) return false;
        try
        {
            var blur = new BlurBehind { Flags = 3, Enable = 1, Region = region };
            return DwmEnableBlurBehindWindow(hwnd, in blur) == 0;
        }
        finally { DeleteObject(region); }
    }

    private static nint PaintBackground(nint hwnd, uint message, nuint wParam, nint lParam, nuint id, nuint data)
    {
        // Keep the whole restored window client-sized. Windows still accounts
        // for the taskbar and the hidden frame when maximizing.
        if (message == 0x0083 && !IsZoomed(hwnd)) return 0; // WM_NCCALCSIZE
        if (message == 0x0085) return 0; // WM_NCPAINT
        // On first activation or title changes Win32 can repaint the legacy
        // caption underneath XAML without a subsequent WM_ERASEBKGND.
        if (message is 0x0086 or 0x000c or 0x0080) // WM_NCACTIVATE, WM_SETTEXT, WM_SETICON
        {
            var result = DefSubclassProc(hwnd, message, wParam, message == 0x0086 ? -1 : lParam);
            ClearBackingStore(hwnd);
            return result;
        }
        if (message == 0x0024 && data == 0) // WM_GETMINMAXINFO for fixed-size widgets
        {
            // The default minimum tracking width would stretch a 36 DIP handle.
            var result = DefSubclassProc(hwnd, message, wParam, lParam);
            var limits = Marshal.PtrToStructure<MinMaxInfo>(lParam);
            limits.MinWidth = limits.MinHeight = 1;
            Marshal.StructureToPtr(limits, lParam, false);
            return result;
        }
        if (message == 0x0084 && data != 0)
        {
            int grip = ResizeGrip(hwnd, lParam);
            if (grip != 0) return grip;
        }
        // The XAML surface covers the interior. Clear the native backing pixels
        // to zero alpha so the rounded cutouts can show the desktop.
        if (message == 0x0014 && Clear(hwnd, (nint)wParam)) return 1; // WM_ERASEBKGND
        if (message == 0x031e) EnableRedirectedAlpha(hwnd); // WM_DWMCOMPOSITIONCHANGED
        if (message == 0x0082) RemoveWindowSubclass(hwnd, backgroundProc, BackgroundSubclassId); // WM_NCDESTROY
        return DefSubclassProc(hwnd, message, wParam, lParam);
    }

    private static int ResizeGrip(nint hwnd, nint point)
    {
        if (IsZoomed(hwnd) || !GetWindowRect(hwnd, out var rect)) return 0;
        int x = (short)point, y = (short)(point >> 16);
        double scale = GetDpiForWindow(hwnd) / 96d;
        // Match the visible arc while keeping all caption buttons outside the grip.
        int left = x - rect.Left, top = y - rect.Top;
        int right = rect.Right - 1 - x, bottom = rect.Bottom - 1 - y;
        double dx = Math.Max(0, MainRadius - Math.Min(left, right) / scale);
        double dy = Math.Max(0, MainRadius - Math.Min(top, bottom) / scale);
        const int inner = MainRadius - GripWidth;
        if (dx * dx + dy * dy < inner * inner) return 0;
        if (3 * dx < dy) return top < bottom ? 12 : 15; // HTTOP / HTBOTTOM
        if (3 * dy < dx) return left < right ? 10 : 11; // HTLEFT / HTRIGHT
        return top < bottom ? (left < right ? 13 : 14) : (left < right ? 16 : 17);
    }

    private static bool Clear(nint hwnd, nint dc) =>
        GetClientRect(hwnd, out var bounds) && FillRect(dc, in bounds, GetStockObject(4 /* BLACK_BRUSH */)) != 0;

    private static void ClearBackingStore(nint hwnd)
    {
        var dc = GetDC(hwnd);
        if (dc == 0) return;
        Clear(hwnd, dc);
        ReleaseDC(hwnd, dc);
    }

    internal static void UseCustomContour(nint hwnd, bool custom)
    {
        uint corner = custom ? 1u : 0u; // DWMWCP_DONOTROUND / DWMWCP_DEFAULT
        uint border = custom ? 0xfffffffeu : 0xffffffffu; // DWMWA_COLOR_NONE / DWMWA_COLOR_DEFAULT
        DwmSetWindowAttribute(hwnd, 33, ref corner, sizeof(uint));
        DwmSetWindowAttribute(hwnd, 34, ref border, sizeof(uint));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public int ReservedX, ReservedY, MaxWidth, MaxHeight, MaxX, MaxY, MinWidth, MinHeight, MaxTrackWidth, MaxTrackHeight;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins { public int Left, Right, Top, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlurBehind { public uint Flags; public int Enable; public nint Region; public int TransitionOnMaximized; }

    private delegate nint SubclassProc(nint hwnd, uint message, nuint wParam, nint lParam, nuint id, nuint data);
    [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(nint hwnd, SubclassProc callback, nuint id, nuint data);
    [DllImport("comctl32.dll")] private static extern bool RemoveWindowSubclass(nint hwnd, SubclassProc callback, nuint id);
    [DllImport("comctl32.dll")] private static extern nint DefSubclassProc(nint hwnd, uint message, nuint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool IsZoomed(nint hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Rect bounds);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint hwnd, out Rect bounds);
    [DllImport("user32.dll")] private static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("user32.dll")] private static extern int FillRect(nint dc, in Rect bounds, nint brush);
    [DllImport("gdi32.dll")] private static extern nint GetStockObject(int kind);
    [DllImport("gdi32.dll")] private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(nint hwnd, in Margins margins);
    [DllImport("dwmapi.dll")] private static extern int DwmEnableBlurBehindWindow(nint hwnd, in BlurBehind settings);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, uint attribute, ref uint value, int size);
}
