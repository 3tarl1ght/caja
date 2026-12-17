using System.Runtime.InteropServices;
using global::Windows.Graphics;
namespace Caja.Windows;

// The icon is only installed while a timer or desktop window needs the host.
internal sealed class Tray : IDisposable
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct IconData
    {
        public uint Size;
        public nint Window;
        public uint Id, Flags, Callback;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, Mask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Timeout;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid Guid;
        public nint BalloonIcon;
    }
    delegate nint WindowProc(nint window, uint message, nuint w, nint l, nuint id, nuint data);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIconW(uint operation, ref IconData icon);
    [DllImport("comctl32")] static extern bool SetWindowSubclass(nint window, WindowProc proc, nuint id, nuint data);
    [DllImport("comctl32")] static extern bool RemoveWindowSubclass(nint window, WindowProc proc, nuint id);
    [DllImport("comctl32")] static extern nint DefSubclassProc(nint window, uint message, nuint w, nint l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string message);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint LoadImageW(nint h, string file, uint type, int cx, int cy, uint flags);
    [DllImport("user32")] static extern bool DestroyIcon(nint icon);
    [DllImport("user32")] static extern bool GetCursorPos(out PointInt32 p);

    readonly WindowProc callback;
    readonly Microsoft.UI.Dispatching.DispatcherQueue queue;
    readonly uint restart = RegisterWindowMessageW("TaskbarCreated");
    readonly Action show, exit, settings;
    IconData icon;
    bool ready, installed;
    const uint Click = 0x8000 + 191;
    public Tray(Window owner, Action show, Action settings, Action exit)
    {
        this.show = show; this.settings = settings; this.exit = exit;
        queue = owner.DispatcherQueue;
        callback = Handle;
        icon = new IconData
        {
            Window = WinRT.Interop.WindowNative.GetWindowHandle(owner),
            Size = (uint)Marshal.SizeOf<IconData>(),
            Id = 1,
            Flags = 7,
            Callback = Click,
            Tip = "Caja  ·  点击打开工作台",
            Icon = LoadImageW(0, IconKit.ShellIcon, 1, 32, 32, 0x10),
            Info = "",
            InfoTitle = ""
        };
        ready = SetWindowSubclass(icon.Window, callback, 1, 0);
    }
    public bool Install()
    {
        if (!installed && ready && icon.Icon != 0) installed = Shell_NotifyIconW(0, ref icon);
        return installed;
    }
    public void Alert(string message)
    {
        if (!installed) return;
        var balloon = icon; balloon.Flags = 16; balloon.InfoTitle = "Caja  ·  专注计划"; balloon.Info = message; balloon.InfoFlags = 1 | 0x10;
        Shell_NotifyIconW(1, ref balloon);
    }
    public void Remove()
    {
        WidgetMenu.DismissFor(icon.Window);
        if (installed) Shell_NotifyIconW(2, ref icon);
        installed = false;
    }
    nint Handle(nint hwnd, uint message, nuint w, nint l, nuint id, nuint data)
    {
        if (message == restart && installed)
        {
            installed = false;
            if (!Install()) show();
        }
        if (message != Click) return DefSubclassProc(hwnd, message, w, l);
        switch ((uint)l)
        {
            case 0x202: case 0x400: case 0x401: case 0x405: show(); break;
            case 0x205: case 0x7B:
                GetCursorPos(out var p);
                queue.TryEnqueue(() =>
                {
                    if (!installed) return;
                    WidgetMenu.Show(hwnd, p, [
                        new("打开 Caja", "home", show),
                        new("管理桌面组件", "widgets", settings),
                        null,
                        new("退出 Caja", "close", exit)
                    ]);
                });
                break;
        }
        return 0;
    }
    public void Dispose()
    {
        Remove();
        if (ready) RemoveWindowSubclass(icon.Window, callback, 1);
        if (icon.Icon != 0) DestroyIcon(icon.Icon);
        ready = false; icon.Icon = 0;
    }
}

