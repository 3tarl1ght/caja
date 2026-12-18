using System.Runtime.InteropServices;

namespace Caja.Windows;

// The main window's transparent custom contour disables the DWM frame shadow.
// An owned, hit-transparent surface lets the halo extend past the HWND bounds.
internal sealed class WindowShadow(nint owner) : IDisposable
{
    const int Padding = 30;
    const uint LayeredToolWindow = 0x080800a0; // NOACTIVATE | LAYERED | TOOLWINDOW | TRANSPARENT
    const uint MoveOnly = 0x0015; // NOACTIVATE | NOZORDER | NOSIZE
    nint window;
    Size rendered;
    uint renderedDpi;

    internal void Update(bool visible)
    {
        if (!visible || !IsWindowVisible(owner) || !GetWindowRect(owner, out var bounds))
        {
            if (window != 0) ShowWindow(window, 0);
            return;
        }

        uint dpi = GetDpiForWindow(owner);
        double scale = dpi / 96d;
        if (scale <= 0) return;
        int pad = (int)Math.Ceiling(Padding * scale);
        var size = new Size(bounds.Right - bounds.Left + 2 * pad, bounds.Bottom - bounds.Top + 2 * pad);
        var position = new Point(bounds.Left - pad, bounds.Top - pad);
        if (window == 0)
            window = CreateWindowExW(LayeredToolWindow, "STATIC", "", 0x80000000, // WS_POPUP
                position.X, position.Y, size.Width, size.Height, owner, 0, 0, 0);
        if (window == 0) return;

        if (size != rendered || dpi != renderedDpi)
        {
            if (!Paint(position, size, scale, pad))
            {
                ShowWindow(window, 0);
                return;
            }
            rendered = size;
            renderedDpi = dpi;
        }
        else SetWindowPos(window, 0, position.X, position.Y, 0, 0, MoveOnly);
        if (!IsWindowVisible(window)) ShowWindow(window, 4); // SW_SHOWNOACTIVATE
    }

    bool Paint(Point position, Size size, double scale, int pad)
    {
        if (size.Width <= 2 * pad || size.Height <= 2 * pad || (long)size.Width * size.Height > 32_000_000)
            return false;
        var info = new BitmapHeader { HeaderSize = 40, Width = size.Width, Height = -size.Height, Planes = 1, BitsPerPixel = 32 };
        nint dc = CreateCompatibleDC(0);
        if (dc == 0) return false;
        nint bitmap = CreateDIBSection(dc, in info, 0, out var pixels, 0, 0);
        nint previous = 0;
        try
        {
            if (bitmap == 0 || pixels == 0) return false;
            previous = SelectObject(dc, bitmap);
            if (previous == 0 || previous == -1) return false;
            double halfX = (size.Width / 2d - pad) / scale;
            double halfY = (size.Height / 2d - pad) / scale;
            int strip = Math.Min(size.Width, pad + (int)Math.Ceiling(WindowCorners.MainRadius * scale));
            var row = new int[size.Width];

            int Pixel(int x, double y)
            {
                double dx = Math.Abs((x + .5 - size.Width / 2d) / scale) - halfX + WindowCorners.MainRadius;
                double distance = Distance(dx, y, halfY);
                if (distance <= -.5 / scale) return 0;
                double ambient = Math.Max(0, distance);
                double below = Math.Max(0, Distance(dx, y - 4, halfY));
                double alpha = 25 * Math.Exp(-ambient * ambient / 180) + 19 * Math.Exp(-below * below / 75);
                return (int)Math.Round(alpha * Math.Clamp(distance * scale + .5, 0, 1)) << 24;
            }

            for (int y = 0; y < size.Height; y++)
            {
                double relativeY = (y + .5 - size.Height / 2d) / scale;
                var line = pixels + y * size.Width * sizeof(int);
                if (Math.Abs(relativeY) >= halfY - 1 || strip >= size.Width / 2)
                {
                    for (int x = 0; x < size.Width; x++) row[x] = Pixel(x, relativeY);
                    Marshal.Copy(row, 0, line, size.Width);
                }
                else
                {
                    // DIB bits start zero. Fill only the two sides of interior rows.
                    for (int x = 0; x < strip; x++) row[x] = Pixel(x, relativeY);
                    Marshal.Copy(row, 0, line, strip);
                    for (int x = 0; x < strip; x++) row[x] = Pixel(size.Width - strip + x, relativeY);
                    Marshal.Copy(row, 0, line + (size.Width - strip) * sizeof(int), strip);
                }
            }
            return UpdateLayeredWindow(window, 0, in position, in size, dc, default, 0, new Blend { Alpha = 255, Format = 1 }, 2);
        }
        finally
        {
            if (previous != 0 && previous != -1) SelectObject(dc, previous);
            if (bitmap != 0) DeleteObject(bitmap);
            DeleteDC(dc);
        }
    }

    static double Distance(double dx, double y, double halfHeight)
    {
        double dy = Math.Abs(y) - halfHeight + WindowCorners.MainRadius;
        double xOutside = Math.Max(dx, 0), yOutside = Math.Max(dy, 0);
        return Math.Sqrt(xOutside * xOutside + yOutside * yOutside) + Math.Min(Math.Max(dx, dy), 0) - WindowCorners.MainRadius;
    }

    public void Dispose()
    {
        if (window == 0) return;
        DestroyWindow(window);
        window = 0;
    }

    [StructLayout(LayoutKind.Sequential)] readonly record struct Point(int X, int Y);
    [StructLayout(LayoutKind.Sequential)] readonly record struct Size(int Width, int Height);
    [StructLayout(LayoutKind.Sequential)] struct Bounds { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct Blend { public byte Operation, Flags, Alpha, Format; }
    [StructLayout(LayoutKind.Sequential)] struct BitmapHeader
    {
        public uint HeaderSize;
        public int Width, Height;
        public ushort Planes, BitsPerPixel;
        public uint Compression, ImageSize;
        public int XResolution, YResolution;
        public uint ColorsUsed, ImportantColors;
    }

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    static extern nint CreateWindowExW(uint exStyle, string className, string title, uint style, int x, int y, int width, int height,
        nint owner, nint menu, nint instance, nint param);
    [DllImport("user32.dll")] static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint hwnd, out Bounds bounds);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindow(nint hwnd, int command);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(nint hwnd, nint destination, in Point position, in Size size,
        nint source, in Point origin, uint colorKey, in Blend blend, uint flags);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] static extern nint CreateDIBSection(nint dc, in BitmapHeader info, uint colorUse, out nint bits, nint section, uint offset);
    [DllImport("gdi32.dll")] static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
}
