using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media.Imaging;
using global::Windows.Foundation;
using global::Windows.UI.ViewManagement;

namespace Caja.Windows;

// Resamples one app surface inside the circular pressure region.
internal sealed class LocalGlassWarp
{
    const int Density = 2, Halo = 12;
    static readonly AccessibilitySettings accessibility = new();
    static readonly UISettings settings = new();
    readonly FrameworkElement original;
    readonly Canvas output;
    readonly float radius;
    readonly Func<float, float, byte[]>? rasterFallback;
    readonly bool preserveCoverage;
    readonly Image image = new() { IsHitTestVisible = false, Stretch = Stretch.Fill };
    readonly DispatcherQueueTimer frame;
    byte[]? source, imageBytes;
    WriteableBitmap? bitmap;
    float scaleX, scaleY, strength;
    double opacity;
    long lastFrame;
    int revision, pixelWidth, pixelHeight, padX, padY;
    Vector2 center;
    Vector2 paintedAt;
    bool held, visible;

    public static bool Enabled => !accessibility.HighContrast && settings.AdvancedEffectsEnabled;

    public LocalGlassWarp(FrameworkElement original, Canvas output, float radius,
        Func<float, float, byte[]>? rasterFallback = null, bool preserveCoverage = false)
    {
        this.original = original;
        this.output = output;
        this.radius = radius;
        this.rasterFallback = rasterFallback;
        this.preserveCoverage = preserveCoverage;
        output.IsHitTestVisible = false;
        output.Visibility = Visibility.Collapsed;
        AutomationProperties.SetAccessibilityView(output, global::Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        output.Children.Add(image);
        frame = original.DispatcherQueue.CreateTimer();
        frame.Interval = TimeSpan.FromMilliseconds(16);
        frame.Tick += (_, _) => RenderFrame();
        original.Unloaded += (_, _) => Clear();
        original.SizeChanged += (_, _) => Clear();
    }

    public void Move(Point point)
    {
        var next = new Vector2((float)point.X, (float)point.Y);
        if (center == next) return;
        center = next;
        if (held && visible && !frame.IsRunning) StartFrames();
    }

    public async void Press(Point point)
    {
        if (held || !Enabled || original.ActualWidth < 1 || original.ActualHeight < 1) return;
        Move(point);
        held = true;
        if (visible)
        {
            StartFrames();
            return;
        }

        int ticket = ++revision;
        float width = (float)original.ActualWidth, height = (float)original.ActualHeight;
        int w = Math.Min(2048, (int)Math.Ceiling(width * Density));
        int h = Math.Min(768, (int)Math.Ceiling(height * Density));
        byte[]? pixels = null;
        try
        {
            var capture = new RenderTargetBitmap();
            await capture.RenderAsync(original, w, h);
            if (ticket != revision || !held) return;
            pixels = (await capture.GetPixelsAsync()).ToArray();
            if (capture.PixelWidth > 0 && capture.PixelHeight > 0)
            {
                w = capture.PixelWidth;
                h = capture.PixelHeight;
            }
        }
        catch (Exception error) when (error is COMException or InvalidOperationException) { }
        if (ticket != revision || !held || !original.IsLoaded) return;
        if (pixels == null || pixels.Length != w * h * 4 || !pixels.Any(channel => channel != 0))
        {
            pixels = rasterFallback?.Invoke(width, height);
            w = (int)Math.Ceiling(width * Density);
            h = (int)Math.Ceiling(height * Density);
            if (pixels == null || pixels.Length != w * h * 4) { Clear(); return; }
        }

        scaleX = w / width;
        scaleY = h / height;
        padX = (int)Math.Ceiling(Halo * scaleX);
        padY = (int)Math.Ceiling(Halo * scaleY);
        pixelWidth = w + 2 * padX;
        pixelHeight = h + 2 * padY;
        source = new byte[pixelWidth * pixelHeight * 4];
        imageBytes = new byte[source.Length];
        for (int row = 0; row < h; row++)
            Buffer.BlockCopy(pixels, row * w * 4, source, ((row + padY) * pixelWidth + padX) * 4, w * 4);
        bitmap = new WriteableBitmap(pixelWidth, pixelHeight);
        image.Source = bitmap;
        image.Width = pixelWidth / scaleX;
        image.Height = pixelHeight / scaleY;
        Canvas.SetLeft(image, -padX / scaleX);
        Canvas.SetTop(image, -padY / scaleY);

        strength = settings.AnimationsEnabled ? .18f : .41f;
        Paint();
        opacity = original.Opacity;
        if (!preserveCoverage) original.Opacity = 0;
        output.Visibility = Visibility.Visible;
        visible = true;
        StartFrames();
    }

    public void Release()
    {
        held = false;
        if (!visible || !settings.AnimationsEnabled) Clear();
        else StartFrames();
    }

    public void Clear()
    {
        revision++;
        held = false;
        frame.Stop();
        if (visible && !preserveCoverage) original.Opacity = opacity;
        visible = false;
        output.Visibility = Visibility.Collapsed;
        image.Source = null;
        bitmap = null;
        source = imageBytes = null;
        strength = 0;
    }

    void StartFrames()
    {
        lastFrame = Stopwatch.GetTimestamp();
        frame.Start();
    }

    void RenderFrame()
    {
        float seconds = (float)Stopwatch.GetElapsedTime(lastFrame).TotalSeconds;
        lastFrame = Stopwatch.GetTimestamp();
        float target = held ? .41f : 0;
        float next = settings.AnimationsEnabled
            ? strength + (target - strength) * (1 - MathF.Exp(-seconds / (held ? .039f : .053f)))
            : target;
        if (!held && next < .016f) { Clear(); return; }
        if (MathF.Abs(next - strength) < .001f && paintedAt == center)
        {
            frame.Stop();
            return;
        }
        strength = next;
        Paint();
    }

    void Paint()
    {
        if (bitmap == null || source == null || imageBytes == null) return;
        if (preserveCoverage) Array.Clear(imageBytes);
        else Buffer.BlockCopy(source, 0, imageBytes, 0, source.Length);
        float cx = padX + center.X * scaleX, cy = padY + center.Y * scaleY;
        float radiusX = radius * scaleX, radiusY = radius * scaleY;
        int left = Math.Max(0, (int)MathF.Floor(cx - radiusX));
        int right = Math.Min(pixelWidth - 1, (int)MathF.Ceiling(cx + radiusX));
        int top = Math.Max(0, (int)MathF.Floor(cy - radiusY));
        int bottom = Math.Min(pixelHeight - 1, (int)MathF.Ceiling(cy + radiusY));
        for (int y = top; y <= bottom; y++)
        for (int x = left; x <= right; x++)
        {
            float dx = x - cx, dy = y - cy;
            float normalized = dx * dx / (radiusX * radiusX) + dy * dy / (radiusY * radiusY);
            if (normalized >= 1) continue;
            float local = (1 - normalized) * (1 - normalized);
            float squeeze = strength * local;
            float offset = .04f * squeeze;
            int index = (pixelWidth * y + x) * 4;
            float alpha = Sample(x - dx * squeeze, y - dy * squeeze, 3);
            float glint = .24f * squeeze;
            float outputAlpha = alpha;
            if (preserveCoverage)
            {
                // Leave the live rim and acrylic in place. The additional
                // coverage only fills the outward displacement of the edge.
                float existing = source[index + 3];
                float added = alpha > existing ? (alpha - existing) * 255 / (255 - existing) : 0;
                outputAlpha = Math.Max(added, Math.Min(existing, alpha) * glint);
                if (outputAlpha < 1) continue;
            }
            for (int channel = 0; channel < 3; channel++)
            {
                float shifted = squeeze + (channel - 1) * offset;
                float value = Sample(x - dx * shifted, y - dy * shifted, channel);
                // The pressure glow belongs to occupied pixels. Transparent
                // parts of the circle never gain a rim or a separate bubble.
                value = Math.Clamp(value + (alpha - value) * glint, 0, alpha);
                imageBytes[index + channel] = (byte)(alpha > 0 ? value * outputAlpha / alpha : 0);
            }
            imageBytes[index + 3] = (byte)outputAlpha;
        }
        using (var stream = bitmap.PixelBuffer.AsStream()) stream.Write(imageBytes);
        bitmap.Invalidate();
        paintedAt = center;
    }

    float Sample(float x, float y, int channel)
    {
        x = Math.Clamp(x, 0, pixelWidth - 1);
        y = Math.Clamp(y, 0, pixelHeight - 1);
        int column = (int)x, row = (int)y;
        float u = x - column, v = y - row;
        int index = (row * pixelWidth + column) * 4 + channel;
        int right = column < pixelWidth - 1 ? 4 : 0;
        int down = row < pixelHeight - 1 ? pixelWidth * 4 : 0;
        var pixels = source!;
        float a = pixels[index] + (pixels[index + right] - pixels[index]) * u;
        float b = pixels[index + down] + (pixels[index + down + right] - pixels[index + down]) * u;
        return a + (b - a) * v;
    }
}
