using global::Windows.Graphics;
using global::Windows.Graphics.Imaging;

namespace Caja.Windows;

// An immutable, downsampled copy of a local wallpaper. Only desk stickers need this.
// The cache is in memory and is never persisted, uploaded or used for screen capture.
internal sealed class TileWallpaper(int imageWidth, int imageHeight, byte[] pixels)
{
    internal sealed record Surface(int Width, int Height, byte[] Data, bool White);

    private static bool IsLocalFile(string path)
    {
        // Reject network drives (checked by TileDesktop), redirected directories,
        // cloud placeholders and known sync roots before opening any file.
        if (!TileDesktop.HasFixedRoot(path) || path != Path.GetFullPath(path) || path.AsSpan(3).Contains(':')) return false;
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is not (".jpg" or ".jpeg" or ".png" or ".jfif" or ".bmp")
            && !Path.GetFileName(path).Equals("TranscodedWallpaper", StringComparison.OrdinalIgnoreCase)) return false;
        foreach (var key in new[] { "OneDrive", "OneDriveCommercial", "OneDriveConsumer" })
        {
            var root = Environment.GetEnvironmentVariable(key);
            if (!string.IsNullOrEmpty(root) && path.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                return false;
        }
        const FileAttributes remote = FileAttributes.ReparsePoint | FileAttributes.Offline |
            (FileAttributes)0x40000 /* RECALL_ON_OPEN */ | (FileAttributes)0x400000 /* RECALL_ON_DATA_ACCESS */;
        string current = path[..3];
        foreach (var name in path[3..].Split('\\'))
        {
            if (name.StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase)) return false;
            current = Path.Combine(current, name);
            if ((File.GetAttributes(current) & remote) != 0) return false;
        }
        return new FileInfo(path).Length is > 0 and <= 64 * 1024 * 1024;
    }

    internal static async Task<TileWallpaper?> LoadAsync(string path)
    {
        try
        {
            if (!await Task.Run(() => IsLocalFile(path))) return null;
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, 8192, FileOptions.Asynchronous | FileOptions.SequentialScan);
            using var stream = file.AsRandomAccessStream();
            var decoder = await BitmapDecoder.CreateAsync(stream);
            uint w = decoder.PixelWidth, h = decoder.PixelHeight;
            if (w == 0 || h == 0 || (long)w * h > 64_000_000) return null;
            double reduction = Math.Min(1, 3200d / Math.Max(w, h));
            var transform = new BitmapTransform
            {
                ScaledWidth = (uint)Math.Max(1, w * reduction),
                ScaledHeight = (uint)Math.Max(1, h * reduction),
                InterpolationMode = BitmapInterpolationMode.Linear
            };
            var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, transform,
                ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
            return new((int)transform.ScaledWidth, (int)transform.ScaledHeight, data.DetachPixelData());
        }
        catch (Exception)
        {
            // An unsupported image, a racing wallpaper change or an access denial
            // must not prevent the user from using the timer and task list.
            return null;
        }
    }

    internal Surface Render(TileMonitor monitor, RectInt32 bounds, int width, int height, int cornerRadius, WidgetAppearance style)
    {
        // Approximate the system's centered Fill placement, including negative monitor coordinates.
        var screen = monitor.Screen;
        double scale = Math.Min(monitor.Scale, 2);
        int w = (int)Math.Round(width * scale), h = (int)Math.Round(height * scale);
        double fit = Math.Max(screen.Width / (double)imageWidth, screen.Height / (double)imageHeight);
        double left = imageWidth * .5 + (bounds.X - screen.X - screen.Width * .5) / fit;
        double top = imageHeight * .5 + (bounds.Y - screen.Y - screen.Height * .5) / fit;
        var source = new byte[w * h * 4];
        double average = 0;
        for (int y = 0; y < h; y++)
        {
            int row = Math.Clamp((int)(top + (y + .5) * bounds.Height / (fit * h)), 0, imageHeight - 1);
            for (int x = 0; x < w; x++)
            {
                int col = Math.Clamp((int)(left + (x + .5) * bounds.Width / (fit * w)), 0, imageWidth - 1);
                int dest = 4 * (y * w + x), src = 4 * (row * imageWidth + col);
                source[dest] = pixels[src];
                source[dest + 1] = pixels[src + 1];
                source[dest + 2] = pixels[src + 2];
                average += .0722 * pixels[src] + .7152 * pixels[src + 1] + .2126 * pixels[src + 2];
            }
        }
        average /= w * h;
        bool white = style.Ink == "auto" ? average < 147 : style.Ink != "dark";
        double frost = Math.Clamp(style.Frost * .01, 0, 1.8);
        var sharp = Blur(source, w, h, (int)Math.Round(1.25 * frost * scale), 1);
        var soft = Blur(sharp, w, h, (int)Math.Round(3.9 * frost * scale), 3);
        var output = new byte[source.Length];

        // The optical rim and the window clip share one radius in DIPs.
        double strength = Math.Clamp(style.Refraction * .01, 0, 1.8);
        double spread = Math.Clamp(style.Dispersion * .0055, 0, 1);
        double shine = Math.Clamp(style.Shine * .01, 0, 1.8);
        double radius = cornerRadius * scale;
        double zoom = 1 - 1 / (1 + .055 * strength);
        double shade = white ? Math.Clamp(.09 + (average - 93) * .0029, .09, .56)
                             : Math.Clamp(.07 + (170 - average) * .0027, .07, .53);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double px = x + .5, py = y + .5;
                double dx = px - Math.Clamp(px, radius, w - radius);
                double dy = py - Math.Clamp(py, radius, h - radius);
                double distance = Math.Sqrt(dx * dx + dy * dy);
                double depth = (radius - distance) / scale;
                double bezel = Math.Clamp(1 - depth / Math.Min(11, cornerRadius), 0, 1);
                double nx = distance > 0 ? dx / distance : 0, ny = distance > 0 ? dy / distance : 0;
                double bend = 16 * scale * strength * bezel * bezel;
                // Grazing reflections follow the surface normal. The key light
                // falls off along each side, with a softer return at the far corner.
                double light = 0, shadow = 0;
                if (bezel > 0 && shine > 0)
                {
                    double facing = -(.56 * nx + .83 * ny);
                    double travel = .5 * (px / w + py / h);
                    double key = Math.Max(0, facing) * (1 - travel);
                    double bounce = Math.Max(0, -facing) * travel;
                    double glint = Math.Pow(Math.Abs(facing), 10);
                    // Center the highlight on the first visible pixel. A peak
                    // on the mathematical boundary disappears at 100% scale.
                    double edge = depth - .5 / scale;
                    double lip = Math.Exp(-edge * edge * 1.35);
                    light = shine * ((.48 * key + .25 * bounce + .19 * glint + .036) * lip
                        + (.07 * key + .04 * bounce) * bezel * bezel);
                    double inside = (depth - 2.4) / 2.1;
                    shadow = shine * (.035 + .10 * bounce + .04 * key) * Math.Exp(-inside * inside);
                }
                int p = 4 * (w * y + x);
                for (int c = 0; c < 3; c++)
                {
                    double chroma = (c - 1) * spread;
                    double lens = zoom * (1 + .8 * chroma);
                    double offset = bend * (1 + .25 * chroma);
                    double sx = x - (px - w * .5) * lens - nx * offset;
                    double sy = y - (py - h * .5) * lens - ny * offset;
                    double color = Sample(soft, w, h, sx, sy, c);
                    if (bezel > 0) color += (Sample(sharp, w, h, sx, sy, c) - color) * bezel;
                    double body = (color * (1 - shade) + (white ? 0 : 255 * shade)) * (1 - shadow);
                    output[p + c] = (byte)Math.Clamp(body + (255 - body) * light, 0, 255);
                }
                output[p + 3] = 255;
            }
        return new(w, h, output, white);
    }

    private static double Sample(byte[] source, int width, int height, double x, double y, int channel)
    {
        x = Math.Clamp(x, 0, width - 1);
        y = Math.Clamp(y, 0, height - 1);
        int i = (int)x, j = (int)y;
        double u = x - i, v = y - j;
        int p = 4 * (j * width + i) + channel;
        int offX = i < width - 1 ? 4 : 0, offY = j < height - 1 ? width * 4 : 0;
        double a = source[p] * (1 - u) + source[p + offX] * u;
        double b = source[p + offY] * (1 - u) + source[p + offX + offY] * u;
        return a * (1 - v) + b * v;
    }

    // A moving sum keeps the cost linear in image area regardless of the frost setting.
    private static byte[] Blur(byte[] source, int w, int h, int radius, int passes)
    {
        if (radius == 0) return source;
        var temp = new byte[source.Length];
        var target = new byte[source.Length];
        int count = 2 * radius + 1;
        void Pass(byte[] src, byte[] dst, int lines, int length, int pitch, int step)
        {
            for (int line = 0; line < lines; line++)
                for (int c = 0; c < 3; c++)
                {
                    int start = line * pitch + c;
                    int sum = 0;
                    for (int i = -radius; i <= radius; i++)
                        sum += src[start + Math.Clamp(i, 0, length - 1) * step];
                    for (int i = 0; i < length; i++)
                    {
                        dst[start + i * step] = (byte)((sum + radius) / count);
                        sum += src[start + Math.Min(length - 1, i + radius + 1) * step]
                             - src[start + Math.Max(0, i - radius) * step];
                    }
                }
        }
        for (int i = 0; i < passes; i++)
        {
            Pass(i == 0 ? source : target, temp, h, w, 4 * w, 4);
            Pass(temp, target, w, h, 4, w * 4);
        }
        return target;
    }
}
