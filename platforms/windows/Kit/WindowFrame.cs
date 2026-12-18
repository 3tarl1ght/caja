using Microsoft.UI.Composition;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Hosting;
using System.Numerics;
using Microsoft.UI.Windowing;
using System.Runtime.InteropServices;
using global::Windows.Foundation;
using global::Windows.Graphics;

namespace Caja.Windows;

internal static class WindowFrame
{
    internal static bool TryUseClearBackdrop(Window window, nint hwnd, bool resizable)
    {
        if (!WindowCorners.TryEnableAlpha(hwnd, resizable)) return false;
        try
        {
            window.SystemBackdrop = new ClearBackdrop();
            return true;
        }
        catch (Exception error) when (error is COMException or UnauthorizedAccessException)
        {
            WindowCorners.DisableAlpha(hwnd);
            return false;
        }
    }

    internal static void Attach(Window window, Grid root, FrameworkElement drag, StackPanel captions)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        var presenter = (OverlappedPresenter)window.AppWindow.Presenter;
        presenter.SetBorderAndTitleBar(true, false);
        // Hide the native frame border: it is drawn outside the 26 DIP content
        // clip and would otherwise leave a light line at each rounded corner.
        WindowCorners.Apply(hwnd, hideBorder: true);
        bool customCorners = TryUseClearBackdrop(window, hwnd, resizable: true);
        var shadow = customCorners ? new WindowShadow(hwnd) : null;
        void SyncShadow() => shadow?.Update(presenter.State == OverlappedPresenterState.Restored && window.AppWindow.IsVisible);

        void Caption(string glyph, string name, Action action)
        {
            var button = Hit(new FontIcon { FontFamily = new("Segoe Fluent Icons"), Glyph = glyph, FontSize = 10, IsHitTestVisible = false },
                action, name, glassAtRest: true);
            button.Width = button.Height = 25;
            button.CornerRadius = new(13);
            ToolTipService.SetToolTip(button, name);
            captions.Children.Add(button);
        }

        Caption("\uE921", "最小化", () => presenter.Minimize());
        Caption("\uE922", "最大化", () =>
        {
            if (presenter.State == OverlappedPresenterState.Maximized) presenter.Restore();
            else presenter.Maximize();
        });
        Caption("\uE8BB", "关闭", () => PostMessage(hwnd, 0x0010, 0, 0)); // WM_CLOSE

        var maximize = (Button)captions.Children[1];
        var input = InputNonClientPointerSource.GetForWindowId(window.AppWindow.Id);
        XamlRoot? host = null;
        CompositionRoundedRectangleGeometry? contour = null;
        CompositionGeometricClip? clip = null;
        Visual? visual = null;
        bool customContourActive = false;
        void Layout()
        {
            if (host == null || drag.ActualWidth == 0 || drag.ActualHeight == 0) return;
            if (contour != null && visual != null)
            {
                contour.Size = new Vector2((float)root.ActualWidth, (float)root.ActualHeight);
                bool round = presenter.State == OverlappedPresenterState.Restored;
                if (round != customContourActive)
                {
                    customContourActive = round;
                    visual.Clip = round ? clip : null;
                    WindowCorners.UseCustomContour(hwnd, round);
                }
            }
            var bounds = drag.TransformToVisual(root).TransformBounds(new Rect(0, 0, drag.ActualWidth, drag.ActualHeight));
            double scale = host.RasterizationScale;
            int left = (int)Math.Round(bounds.Left * scale), top = (int)Math.Round(bounds.Top * scale);
            int right = (int)Math.Round(bounds.Right * scale), bottom = (int)Math.Round(bounds.Bottom * scale);
            if (customCorners)
            {
                // The XAML island covers the client area. Route its perimeter
                // to the native frame, including the diagonal resize grips.
                int w = (int)Math.Round(root.ActualWidth * scale), h = (int)Math.Round(root.ActualHeight * scale);
                int edge = (int)Math.Ceiling(WindowCorners.GripWidth * scale), corner = (int)Math.Round(12 * scale);
                void Border(NonClientRegionKind kind, params RectInt32[] areas)
                {
                    if (!customContourActive) input.ClearRegionRects(kind);
                    else if (!input.GetRegionRects(kind).SequenceEqual(areas)) input.SetRegionRects(kind, areas);
                }
                Border(NonClientRegionKind.LeftBorder, new RectInt32(0, corner, edge, h - 2 * corner));
                Border(NonClientRegionKind.RightBorder, new RectInt32(w - edge, corner, edge, h - 2 * corner));
                Border(NonClientRegionKind.TopBorder, new(0, 0, w, edge),
                    new(0, edge, corner, corner - edge), new(w - corner, edge, corner, corner - edge));
                Border(NonClientRegionKind.BottomBorder, new(0, h - edge, w, edge),
                    new(0, h - corner, corner, corner - edge), new(w - corner, h - corner, corner, corner - edge));
                if (customContourActive) top = Math.Max(top, edge);
            }
            input.SetRegionRects(NonClientRegionKind.Caption, [new(left, top, right - left, bottom - top)]);
        }

        // WinUI refreshes its own non-client regions after showing, activating
        // or sizing a window. Reconcile the borders after that update.
        bool pending = false;
        void RegionsChanged(InputNonClientPointerSource sender, NonClientRegionsChangedEventArgs args)
        {
            if (pending || !customContourActive || !args.ChangedRegions.Any(r =>
                r is NonClientRegionKind.TopBorder or NonClientRegionKind.BottomBorder or
                    NonClientRegionKind.LeftBorder or NonClientRegionKind.RightBorder)) return;
            pending = root.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                pending = false;
                Layout();
            });
        }
        void Resize(object sender, SizeChangedEventArgs args) => Layout();
        void Metrics(XamlRoot sender, XamlRootChangedEventArgs args) { Layout(); SyncShadow(); }
        void Changed(AppWindow sender, AppWindowChangedEventArgs args)
        {
            bool zoomed = presenter.State == OverlappedPresenterState.Maximized;
            var label = zoomed ? "还原" : "最大化";
            ((FontIcon)maximize.Content).Glyph = zoomed ? "\uE923" : "\uE922";
            AutomationProperties.SetName(maximize, label);
            ToolTipService.SetToolTip(maximize, label);
            if (args.DidSizeChange || args.DidPresenterChange) Layout();
            if (args.DidSizeChange || args.DidPositionChange || args.DidPresenterChange || args.DidVisibilityChange)
                SyncShadow();
        }
        root.Loaded += (_, _) =>
        {
            if (host != null) return;
            host = root.XamlRoot;
            if (customCorners)
            {
                visual = ElementCompositionPreview.GetElementVisual(root);
                contour = visual.Compositor.CreateRoundedRectangleGeometry();
                contour.CornerRadius = new Vector2(WindowCorners.MainRadius);
                clip = visual.Compositor.CreateGeometricClip(contour);
                input.RegionsChanged += RegionsChanged;
            }
            host.Changed += Metrics;
            root.SizeChanged += Resize;
            drag.SizeChanged += Resize;
            window.AppWindow.Changed += Changed;
            Layout();
            SyncShadow();
        };
        window.Closed += (_, _) =>
        {
            if (host != null) host.Changed -= Metrics;
            if (customCorners) input.RegionsChanged -= RegionsChanged;
            host = null;
            root.SizeChanged -= Resize;
            drag.SizeChanged -= Resize;
            window.AppWindow.Changed -= Changed;
            shadow?.Dispose();
        };
    }

    private sealed class ClearBackdrop : SystemBackdrop
    {
        // The system backdrop uses the Windows compositor and its own queue.
        // Keep the queue controller alive for this UI thread.
        static global::Windows.System.DispatcherQueueController? systemQueue;
        readonly global::Windows.UI.Composition.Compositor compositor;

        internal ClearBackdrop()
        {
            if (systemQueue == null && global::Windows.System.DispatcherQueue.GetForCurrentThread() == null)
            {
                var options = new QueueOptions { Size = Marshal.SizeOf<QueueOptions>(), ThreadType = 2 };
                Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(options, out var controller));
                try { systemQueue = WinRT.MarshalInterface<global::Windows.System.DispatcherQueueController>.FromAbi(controller); }
                finally { Marshal.Release(controller); }
            }
            compositor = new();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct QueueOptions { public int Size, ThreadType, ApartmentType; }

        [DllImport("CoreMessaging.dll")]
        private static extern int CreateDispatcherQueueController(QueueOptions options, out nint controller);

        protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop target, XamlRoot root) =>
            target.SystemBackdrop = compositor.CreateColorBrush(Microsoft.UI.Colors.Transparent);

        protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop target) =>
            target.SystemBackdrop = null;
    }

    [DllImport("user32.dll")]
    private static extern bool PostMessage(nint hwnd, uint message, nint wParam, nint lParam);
}
