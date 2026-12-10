using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace SoGs.Ui;

public static class Logos
{
    private const string OlimposVectorPathData =
        "M21.8,3.2 L7.2,16.3 C6.6,16.8 7.0,17.8 7.8,17.8 L15.2,17.8 L10.4,28.4 C10.0,29.2 11.0,29.9 11.7,29.3 L25.4,16.4 C26.0,15.8 25.6,14.8 24.8,14.8 L17.5,14.8 L22.9,4.2 C23.3,3.4 22.4,2.7 21.8,3.2 Z";

    private const string SharpMinimalPathData =
        "M22.5,2.5 L6.5,17.5 L15.5,17.5 L9.5,29.5 L25.5,14.5 L16.5,14.5 Z";

    private static BitmapImage? _originalBoltCache;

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

    public static FrameworkElement Create(string logoId, double size, Color accent)
    {
        if (string.Equals(logoId, "pixel", StringComparison.OrdinalIgnoreCase))
        {
            var image = new Image
            {
                Source = GetOriginalPixelBolt(),
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                SnapsToDevicePixels = true,
            };
            // Preserve the user's original pixel-art lightning badge pixel-for-pixel without blurring.
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
            return image;
        }

        if (string.Equals(logoId, "minimal", StringComparison.OrdinalIgnoreCase))
        {
            var p = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(SharpMinimalPathData),
                Fill = new SolidColorBrush(accent),
                Stroke = new SolidColorBrush(ColorMath.Lighten(accent, 0.45)),
                StrokeThickness = 1.0,
                Stretch = Stretch.Uniform,
                Width = size,
                Height = size,
            };
            return p;
        }

        // Default: Olimpos Vektör
        var grad = new LinearGradientBrush
        {
            StartPoint = new Point(0.7, 0.05),
            EndPoint = new Point(0.3, 0.95),
        };
        grad.GradientStops.Add(new GradientStop(ColorMath.Lighten(accent, 0.72), 0.0));
        grad.GradientStops.Add(new GradientStop(accent, 0.38));
        grad.GradientStops.Add(new GradientStop(ColorMath.Darken(accent, 0.32), 1.0));
        grad.Freeze();

        return new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(OlimposVectorPathData),
            Fill = grad,
            Stroke = new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)),
            StrokeThickness = 0.85,
            StrokeLineJoin = PenLineJoin.Round,
            Stretch = Stretch.Uniform,
            Width = size,
            Height = size,
        };
    }
}
