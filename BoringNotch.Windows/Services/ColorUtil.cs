using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BoringNotch;

internal static class ColorUtil
{
    /// <summary>Saturation-weighted average colour of an image, lifted so it is always readable on black.</summary>
    public static Color Accent(BitmapSource? src)
    {
        if (src == null || src.PixelWidth <= 0 || src.PixelHeight <= 0) return Colors.White;
        try
        {
            var scaled = new TransformedBitmap(src, new ScaleTransform(16.0 / src.PixelWidth, 16.0 / src.PixelHeight));
            var conv = new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);
            int w = conv.PixelWidth, h = conv.PixelHeight;
            var buf = new byte[w * h * 4];
            conv.CopyPixels(buf, w * 4, 0);

            double r = 0, g = 0, b = 0, total = 0;
            for (int i = 0; i < buf.Length; i += 4)
            {
                double pb = buf[i], pg = buf[i + 1], pr = buf[i + 2];
                double max = Math.Max(pr, Math.Max(pg, pb));
                double min = Math.Min(pr, Math.Min(pg, pb));
                double weight = 0.1 + (max - min) / 255.0;
                r += pr * weight; g += pg * weight; b += pb * weight; total += weight;
            }
            if (total <= 0) return Colors.White;
            r /= total; g /= total; b /= total;

            double peak = Math.Max(r, Math.Max(g, b));
            if (peak < 150 && peak > 0)
            {
                double k = 150 / peak;
                r = Math.Min(255, r * k); g = Math.Min(255, g * k); b = Math.Min(255, b * k);
            }
            else if (peak == 0)
            {
                return Colors.White;
            }
            return Color.FromRgb((byte)r, (byte)g, (byte)b);
        }
        catch
        {
            return Colors.White;
        }
    }

    public static SolidColorBrush Brush(byte r, byte g, byte b)
    {
        var br = new SolidColorBrush(Color.FromRgb(r, g, b));
        br.Freeze();
        return br;
    }
}
