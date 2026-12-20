using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using global::Windows.Graphics;

namespace Caja.Windows;

// XAML uses DIPs, but all window positioning and clipping APIs use device pixels.
internal readonly record struct TileMonitor(string Device, RectInt32 Screen, RectInt32 Work, double Scale)
{
    public int Pixels(double value) => Math.Max(1, (int)Math.Round(value * Scale));

    public RectInt32 Bounds(WidgetSpec tile)
    {
        var (width, height) = tile.Size;
        int w = Pixels(width), h = Pixels(height);
        double x = tile.Fold switch { "L" => 0, "R" => 1, _ => tile.X };
        double y = tile.Fold switch { "T" => 0, "B" => 1, _ => tile.Y };
        return new RectInt32(
            Work.X + (int)Math.Round(x * Math.Max(0, Work.Width - w)),
            Work.Y + (int)Math.Round(y * Math.Max(0, Work.Height - h)), w, h);
    }

    public void Place(WidgetSpec tile, int x, int y, bool snap)
    {
        var (width, height) = tile.Size;
        int spaceX = Math.Max(1, Work.Width - Pixels(width));
        int spaceY = Math.Max(1, Work.Height - Pixels(height));
        int left = Math.Clamp(x - Work.X, 0, spaceX), top = Math.Clamp(y - Work.Y, 0, spaceY);
        tile.Screen = Device;
        tile.X = left / (double)spaceX;
        tile.Y = top / (double)spaceY;
        tile.Fold = "";
        if (!snap || !tile.Tuck) return;
        int near = Math.Min(Math.Min(left, spaceX - left), Math.Min(top, spaceY - top));
        if (near <= Pixels(10))
            tile.Fold = near == left ? "L" : near == spaceX - left ? "R" : near == top ? "T" : "B";
    }
}

internal static class TileDesktop
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds
    {
        public int Left, Top, Right, Bottom;
        public readonly RectInt32 ToRect() => new(Left, Top, Right - Left, Bottom - Top);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size;
        public Bounds Screen, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
    }

    private delegate bool MonitorCallback(nint monitor, nint dc, nint rc, nint data);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(nint dc, nint rc, MonitorCallback callback, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SystemParametersInfo(uint action, uint size, StringBuilder value, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern uint GetDriveType(string root);

    public static TileMonitor[] Screens()
    {
        var screens = new List<TileMonitor>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>(), Name = "" };
            if (!GetMonitorInfo(monitor, ref info)) return true;
            double scale = GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 && dpi > 0 ? dpi / 96.0 : 1;
            var screen = new TileMonitor(info.Name, info.Screen.ToRect(), info.Work.ToRect(), scale);
            if ((info.Flags & 1) != 0) screens.Insert(0, screen); else screens.Add(screen);
            return true;
        }, 0);
        if (screens.Count == 0)
        {
            var area = Microsoft.UI.Windowing.DisplayArea.Primary;
            screens.Add(new("", area.OuterBounds, area.WorkArea, 1));
        }
        return screens.ToArray();
    }

    public static TileMonitor At(TileMonitor[] screens, double x, double y)
    {
        // A gap between two uneven displays belongs to the nearer monitor.
        return screens.MinBy(m =>
        {
            var s = m.Screen;
            var dx = x - Math.Clamp(x, s.X, s.X + s.Width);
            var dy = y - Math.Clamp(y, s.Y, s.Y + s.Height);
            return dx * dx + dy * dy;
        });
    }

    public static void Lower(nint hwnd) =>
        SetWindowPos(hwnd, 1 /* HWND_BOTTOM */, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);

    internal static bool HasLiveWallpaper()
    {
        foreach (var name in new[] { "wallpaper32", "wallpaper64", "Lively" })
        {
            var processes = System.Diagnostics.Process.GetProcessesByName(name);
            foreach (var process in processes) process.Dispose();
            if (processes.Length > 0) return true;
        }
        return false;
    }

    public static string? WallpaperPath()
    {
        var buffer = new StringBuilder(2048);
        if (!SystemParametersInfo(0x0073 /* SPI_GETDESKWALLPAPER */, (uint)buffer.Capacity, buffer, 0)) return null;
        var path = buffer.ToString();
        return HasFixedRoot(path) ? path : null;
    }

    internal static bool HasFixedRoot(string path) =>
        path.Length > 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\'
        && GetDriveType(path[..3]) == 3 /* DRIVE_FIXED */;
}

