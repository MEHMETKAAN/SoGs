using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SoGs.Ui;

public sealed class ColorWheelControl : FrameworkElement
{
    private const int BitmapSize = 180;
    private WriteableBitmap? _wheelBitmap;
    private double _hue = 42.0;
    private double _saturation = 0.73;
    private double _brightness = 0.96;
    private bool _dragging;

    public double Hue => _hue;
    public double Saturation => _saturation;
    public double Brightness => _brightness;

    /// <summary>Fires with (color, changedHueOrSat). Brightness slider changes pass changedHueOrSat=false.</summary>
    public event Action<Color, bool>? ColorChanged;

    public ColorWheelControl()
    {
        Width = 156;
        Height = 156;
        Cursor = Cursors.Cross;
        RedrawBitmap();
    }

    public void SetColor(Color color)
    {
        var (h, s, v) = ColorMath.RgbToHsv(color.R, color.G, color.B);
        _hue = h;
        _saturation = s;
        _brightness = Math.Max(0.45, v);
        RedrawBitmap();
        InvalidateVisual();
    }

    public void SetBrightness(double value01)
    {
        _brightness = Math.Clamp(value01, 0.45, 1.0);
        RedrawBitmap();
        InvalidateVisual();
        EmitColor(changedHueOrSat: false);
    }

    private void RedrawBitmap()
    {
        _wheelBitmap ??= new WriteableBitmap(BitmapSize, BitmapSize, 96, 96, PixelFormats.Bgra32, null);
        var pixels = new byte[BitmapSize * BitmapSize * 4];
        double r = BitmapSize / 2.0;

        for (int y = 0; y < BitmapSize; y++)
        {
            for (int x = 0; x < BitmapSize; x++)
            {
                double dx = x - r + 0.5;
                double dy = y - r + 0.5;
                double dist = Math.Sqrt(dx * dx + dy * dy);
                int idx = (y * BitmapSize + x) * 4;

                if (dist <= r)
                {
                    double angle = Math.Atan2(dy, dx) * (180.0 / Math.PI) + 90.0;
                    if (angle < 0) angle += 360.0;
                    double sat = Math.Min(1.0, dist / r);
                    var (cr, cg, cb) = ColorMath.HsvToRgb(angle, sat, _brightness);
                    byte alpha = dist > r - 1.5
                        ? (byte)Math.Clamp(Math.Round((r - dist) / 1.5 * 255.0), 0, 255)
                        : (byte)255;

                    pixels[idx] = cb;
                    pixels[idx + 1] = cg;
                    pixels[idx + 2] = cr;
                    pixels[idx + 3] = alpha;
                }
            }
        }

        _wheelBitmap.WritePixels(new Int32Rect(0, 0, BitmapSize, BitmapSize), pixels, BitmapSize * 4, 0);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (_wheelBitmap is null) return;

        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0) return;

        dc.DrawImage(_wheelBitmap, new Rect(0, 0, size, size));

        // Subtle outer rim (theme-aware so it stays crisp on Light Mode too)
        double radius = size / 2.0;
        var rimColor = ThemeEngine.IsDark ? Color.FromArgb(65, 255, 255, 255) : Color.FromArgb(55, 0, 0, 0);
        var rimPen = new Pen(new SolidColorBrush(rimColor), 1.0);
        rimPen.Freeze();
        dc.DrawEllipse(null, rimPen, new Point(radius, radius), radius - 0.5, radius - 0.5);

        // Selection cursor dot
        double rad = (_hue - 90.0) * (Math.PI / 180.0);
        double dist = _saturation * (radius - 5.0);
        double cx = radius + Math.Cos(rad) * dist;
        double cy = radius + Math.Sin(rad) * dist;

        var (cr, cg, cb) = ColorMath.HsvToRgb(_hue, _saturation, _brightness);
        var fill = new SolidColorBrush(Color.FromRgb(cr, cg, cb));
        var outerShadow = new Pen(new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)), 4.0);
        var whiteRing = new Pen(Brushes.White, 2.2);
        fill.Freeze(); outerShadow.Freeze(); whiteRing.Freeze();

        dc.DrawEllipse(null, outerShadow, new Point(cx, cy), 7.0, 7.0);
        dc.DrawEllipse(fill, whiteRing, new Point(cx, cy), 7.0, 7.0);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _dragging = true;
        CaptureMouse();
        UpdateFromPoint(e.GetPosition(this));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging) UpdateFromPoint(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_dragging)
        {
            _dragging = false;
            ReleaseMouseCapture();
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _dragging = false;
    }

    private void UpdateFromPoint(Point pt)
    {
        double radius = Math.Min(ActualWidth, ActualHeight) / 2.0;
        if (radius <= 1) return;

        double dx = pt.X - radius;
        double dy = pt.Y - radius;
        double dist = Math.Min(radius, Math.Sqrt(dx * dx + dy * dy));

        double angle = Math.Atan2(dy, dx) * (180.0 / Math.PI) + 90.0;
        if (angle < 0) angle += 360.0;

        _hue = angle;
        _saturation = Math.Clamp(dist / radius, 0.0, 1.0);
        InvalidateVisual();
        EmitColor(changedHueOrSat: true);
    }

    private void EmitColor(bool changedHueOrSat)
    {
        var (r, g, b) = ColorMath.HsvToRgb(_hue, _saturation, _brightness);
        ColorChanged?.Invoke(Color.FromRgb(r, g, b), changedHueOrSat);
    }
}
