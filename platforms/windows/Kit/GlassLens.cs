using System.Numerics;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Caja.Windows;

// Samples only the application's own color rails. The bitmap is premultiplied
// so the clear part of the lens still shows the live card underneath.
internal sealed class GlassLens(int width, int height, int padding, int density)
{
    readonly int w = (width + 2 * padding) * density;
    readonly int h = (height + 2 * padding) * density;
    readonly byte[] pixels = new byte[(width + 2 * padding) * (height + 2 * padding) * density * density * 4];
    WriteableBitmap? bitmap;

    public static Vector3 ColorOf(string hex)
    {
        var color = Rgb(hex);
        return new Vector3(color.R, color.G, color.B) / 255f;
    }

    public static float Sat(float value) => Math.Clamp(value, 0, 1);
    static float Bell(float value) => MathF.Exp(-value * value);

    public WriteableBitmap Render(Func<Vector2, Vector4> sample, bool dark, float zoom, float bendStrength, float dispersion)
    {
        float radius = height / 2f, flat = (width - height) / 2f;
        for (int j = 0; j < h; j++)
        for (int i = 0; i < w; i++)
        {
            var p = new Vector2((i + .5f - w / 2f) / density, (j + .5f - h / 2f) / density);
            var q = p - new Vector2(Math.Clamp(p.X, -flat, flat), 0);
            float distance = q.Length(), edge = radius - distance;
            var normal = q / MathF.Max(distance, .001f);
            float cover = Sat(.5f + edge * density);
            float shadow = (dark ? .16f : .08f) * Bell(MathF.Max(0, (q - .6f * Vector2.UnitY).Length() - radius) / 2.55f);
            var color = Vector3.Zero;
            float alpha = 0;
            if (cover > 0)
            {
                float rim = Sat(1 - edge / 7);
                float bend = bendStrength * rim * rim * (.47f + .5f * normal.X * normal.X);
                var point = p / zoom - normal * bend;
                var spread = normal * (dispersion * (.17f + .68f * rim * rim));
                var red = sample(point - spread);
                var green = sample(point);
                var blue = sample(point + spread);
                color = new(red.X, green.Y, blue.Z);
                alpha = MathF.Max(red.W, MathF.Max(green.W, blue.W));
                float light = Vector2.Dot(normal, new(-.46f, -.888f));
                float shine = Bell((edge - 1.1f) / .72f) * (.06f + .23f * MathF.Pow(MathF.Abs(light), 4));
                float gloss = Sat((dark ? .065f : .11f) + shine);
                color *= 1 - (.065f - .03f * light) * Bell((edge - 2.2f) / 1.5f);
                color = Vector3.Lerp(color, Vector3.One, gloss) * (cover * (1 - .08f * Bell(edge / .46f)));
                alpha = (alpha + (1 - alpha) * gloss) * cover;
            }
            int index = (j * w + i) * 4;
            pixels[index] = (byte)(255 * color.Z);
            pixels[index + 1] = (byte)(255 * color.Y);
            pixels[index + 2] = (byte)(255 * color.X);
            pixels[index + 3] = (byte)(255 * (alpha + shadow * (1 - cover)));
        }
        bitmap ??= new(w, h);
        using (var stream = bitmap.PixelBuffer.AsStream()) stream.Write(pixels);
        bitmap.Invalidate();
        return bitmap;
    }
}
