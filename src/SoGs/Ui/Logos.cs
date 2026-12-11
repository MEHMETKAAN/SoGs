using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace SoGs.Ui;

public static class Logos
{
    private const string OlimposVectorPathData =
        "M21.8,3.2 L7.2,16.3 C6.6,16.8 7.0,17.8 7.8,17.8 L15.2,17.8 L10.4,28.4 C10.0,29.2 11.0,29.9 11.7,29.3 L25.4,16.4 C26.0,15.8 25.6,14.8 24.8,14.8 L17.5,14.8 L22.9,4.2 C23.3,3.4 22.4,2.7 21.8,3.2 Z";

    private const string SharpMinimalPathData =
        "M22.5,2.5 L6.5,17.5 L15.5,17.5 L9.5,29.5 L25.5,14.5 L16.5,14.5 Z";

    private static readonly Color OriginalOlympusGold = Color.FromRgb(0xF5, 0xBE, 0x41);
    private static BitmapImage? _originalBoltCache;
    private static readonly Dictionary<uint, BitmapSource> TintedPixelCache = new();

    public static BitmapImage GetOriginalPixelBolt()
    {
        if (_originalBoltCache is not null) return _originalBoltCache;
        var img = new BitmapImage();
        img.BeginInit();
        img.UriSource = new Uri("pack://application:,,,/SoGs;component/Assets/original-bolt.png", UriKind.Absolute);
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.EndInit();
        img.Freeze();
        _originalBoltCache = img;
        return img;
    }

    public static bool IsOriginalOlympusGold(Color accent) =>
        Math.Abs(accent.R - OriginalOlympusGold.R)
        + Math.Abs(accent.G - OriginalOlympusGold.G)
        + Math.Abs(accent.B - OriginalOlympusGold.B) <= 9;

    /// <summary>
    /// Recolors a single pixel of the original pixel-art lightning badge to match the active theme
    /// while preserving crisp black outlines, specular highlights, and per-pixel bevel shading.
    /// Returns the original pixel byte-for-byte when the active theme is Olympus Gold.
    /// </summary>
    internal static (byte A, byte R, byte G, byte B) RecolorPixel(byte a, byte r, byte g, byte b, Color targetAccent)
    {
        if (a < 10 || IsOriginalOlympusGold(targetAccent))
            return (a, r, g, b);

        var (_, ps, pv) = ColorMath.RgbToHsv(r, g, b);

        // Preserve crisp black pixel outline verbatim.
        if (pv < 0.24)
            return (a, r, g, b);

        // Preserve bright cream/white specular highlights with a gentle tint of the active theme.
        if (ps < 0.30 && pv >= 0.76)
        {
            var hi = ColorMath.Lighten(targetAccent, 0.80);
            return (a, hi.R, hi.G, hi.B);
        }

        // Map body and shaded gold pixels to target theme hue while retaining pixel depth/bevel.
        var (th, ts, tv) = ColorMath.RgbToHsv(targetAccent.R, targetAccent.G, targetAccent.B);
        double newS = ts < 0.08 ? ts : Math.Clamp(ts * (0.76 + 0.32 * ps), 0.18, 1.0);
        double newV = Math.Clamp(pv * (0.64 + 0.42 * tv), 0.20, 1.0);
        var (nr, ng, nb) = ColorMath.HsvToRgb(th, newS, newV);
        return (a, nr, ng, nb);
    }

    public static BitmapSource GetPixelBoltForAccent(Color accent)
    {
        var original = GetOriginalPixelBolt();
        if (IsOriginalOlympusGold(accent))
            return original;

        uint key = ((uint)accent.R << 16) | ((uint)accent.G << 8) | accent.B;
        if (TintedPixelCache.TryGetValue(key, out var cached))
            return cached;

        var bgra = new FormatConvertedBitmap(original, PixelFormats.Bgra32, null, 0);
        int w = bgra.PixelWidth;
        int h = bgra.PixelHeight;
        int stride = w * 4;
        var pixels = new byte[stride * h];
        bgra.CopyPixels(pixels, stride, 0);

        for (int i = 0; i < pixels.Length; i += 4)
        {
            byte pb = pixels[i];
            byte pg = pixels[i + 1];
            byte pr = pixels[i + 2];
            byte pa = pixels[i + 3];
            var (na, nr, ng, nb) = RecolorPixel(pa, pr, pg, pb, accent);
            pixels[i] = nb;
            pixels[i + 1] = ng;
            pixels[i + 2] = nr;
            pixels[i + 3] = na;
        }

        var wb = BitmapSource.Create(w, h, original.DpiX, original.DpiY, PixelFormats.Bgra32, null, pixels, stride);
        wb.Freeze();
        if (TintedPixelCache.Count > 32) TintedPixelCache.Clear();
        TintedPixelCache[key] = wb;
        return wb;
    }

    public static FrameworkElement Create(string logoId, double size, Color accent)
    {
        if (string.Equals(logoId, "pixel", StringComparison.OrdinalIgnoreCase))
        {
            var image = new Image
            {
                Source = GetPixelBoltForAccent(accent),
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                SnapsToDevicePixels = true,
            };
            // Always render pixel-art with NearestNeighbor so every edge stays crisp and unblurred.
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
            return image;
        }

        if (string.Equals(logoId, "minimal", StringComparison.OrdinalIgnoreCase))
        {
            var minGrad = new LinearGradientBrush { StartPoint = new Point(0.8, 0.0), EndPoint = new Point(0.2, 1.0) };
            minGrad.GradientStops.Add(new GradientStop(ColorMath.Lighten(accent, 0.60), 0.0));
            minGrad.GradientStops.Add(new GradientStop(accent, 0.55));
            minGrad.GradientStops.Add(new GradientStop(ColorMath.Darken(accent, 0.22), 1.0));
            minGrad.Freeze();

            return new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(SharpMinimalPathData),
                Fill = minGrad,
                Stroke = new SolidColorBrush(ColorMath.Lighten(accent, 0.45)),
                StrokeThickness = 0.9,
                Stretch = Stretch.Uniform,
                Width = size,
                Height = size,
            };
        }

        // Default: Olimpos Vektör — rich luminous multi-stop gradient + soft cohesive accent aura.
        var grad = new LinearGradientBrush
        {
            StartPoint = new Point(0.72, 0.02),
            EndPoint = new Point(0.28, 0.98),
        };
        grad.GradientStops.Add(new GradientStop(ColorMath.Lighten(accent, 0.85), 0.0));
        grad.GradientStops.Add(new GradientStop(ColorMath.Lighten(accent, 0.30), 0.26));
        grad.GradientStops.Add(new GradientStop(accent, 0.62));
        grad.GradientStops.Add(new GradientStop(ColorMath.Darken(accent, 0.34), 1.0));
        grad.Freeze();

        var path = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(OlimposVectorPathData),
            Fill = grad,
            Stroke = new SolidColorBrush(Color.FromArgb(145, 255, 255, 255)),
            StrokeThickness = 0.8,
            StrokeLineJoin = PenLineJoin.Round,
            Stretch = Stretch.Uniform,
            Width = size,
            Height = size,
        };

        if (size >= 18)
        {
            path.Effect = new DropShadowEffect
            {
                Color = accent,
                BlurRadius = Math.Clamp(size * 0.38, 6, 14),
                ShadowDepth = 0,
                Opacity = 0.52,
            };
        }

        return path;
    }
}
