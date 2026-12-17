using System.Windows;
using System.Windows.Media;

namespace SoGs.Ui;

public sealed class RingArc : FrameworkElement
{
    public double Fraction
    {
        get => (double)GetValue(FractionProperty);
        set => SetValue(FractionProperty, value);
    }

    public Color RingColor
    {
        get => (Color)GetValue(RingColorProperty);
        set => SetValue(RingColorProperty, value);
    }

    public double StrokeWidth
    {
        get => (double)GetValue(StrokeWidthProperty);
        set => SetValue(StrokeWidthProperty, value);
    }

    public static readonly DependencyProperty FractionProperty = DependencyProperty.Register(
        nameof(Fraction), typeof(double), typeof(RingArc),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RingColorProperty = DependencyProperty.Register(
        nameof(RingColor), typeof(Color), typeof(RingArc),
        new FrameworkPropertyMetadata(ColorMath.FromHex("#F5BE41"), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeWidthProperty = DependencyProperty.Register(
        nameof(StrokeWidth), typeof(double), typeof(RingArc),
        new FrameworkPropertyMetadata(2.6, FrameworkPropertyMetadataOptions.AffectsRender));

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 4) return;

        double stroke = StrokeWidth;
        double radius = (size - stroke) / 2.0;
        var center = new Point(ActualWidth / 2.0, ActualHeight / 2.0);

        var trackColor = ThemeEngine.IsDark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(34, 0, 0, 0);
        var trackPen = new Pen(new SolidColorBrush(trackColor), stroke);
        trackPen.Freeze();
        dc.DrawEllipse(null, trackPen, center, radius, radius);

        double frac = Math.Clamp(Fraction, 0.0, 1.0);
        if (frac <= 0.001) return;

        var arcPen = new Pen(new SolidColorBrush(RingColor), stroke)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        arcPen.Freeze();

        if (frac >= 0.999)
        {
            dc.DrawEllipse(null, arcPen, center, radius, radius);
            return;
        }

        double startAngle = -Math.PI / 2.0;
        double endAngle = startAngle + frac * 2.0 * Math.PI;
        var p0 = new Point(center.X + radius * Math.Cos(startAngle), center.Y + radius * Math.Sin(startAngle));
        var p1 = new Point(center.X + radius * Math.Cos(endAngle), center.Y + radius * Math.Sin(endAngle));
        bool isLarge = frac > 0.5;

        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(p0, isFilled: false, isClosed: false);
            ctx.ArcTo(p1, new Size(radius, radius), 0, isLarge, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
        }
        geom.Freeze();
        dc.DrawGeometry(null, arcPen, geom);
    }
}
