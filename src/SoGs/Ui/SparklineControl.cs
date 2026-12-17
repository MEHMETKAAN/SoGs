using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using SoGs.Core;

namespace SoGs.Ui;

/// <summary>
/// Interactive 24-hour battery sparkline with hover scrub crosshair and floating time/percent badge.
/// </summary>
public sealed class SparklineControl : FrameworkElement
{
    private const double PadX = 6;
    private const double PadTop = 24;
    private const double PadBottom = 6;

    private int? _hoverIndex;
    private List<Point> _lastPoints = new();

    public IReadOnlyList<HistorySample> Samples
    {
        get => (IReadOnlyList<HistorySample>)GetValue(SamplesProperty);
        set => SetValue(SamplesProperty, value);
    }

    public Color StrokeColor
    {
        get => (Color)GetValue(StrokeColorProperty);
        set => SetValue(StrokeColorProperty, value);
    }

    public static readonly DependencyProperty SamplesProperty = DependencyProperty.Register(
        nameof(Samples), typeof(IReadOnlyList<HistorySample>), typeof(SparklineControl),
        new FrameworkPropertyMetadata(Array.Empty<HistorySample>(), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeColorProperty = DependencyProperty.Register(
        nameof(StrokeColor), typeof(Color), typeof(SparklineControl),
        new FrameworkPropertyMetadata(ColorMath.FromHex("#F5BE41"), FrameworkPropertyMetadataOptions.AffectsRender));

    public SparklineControl()
    {
        Cursor = Cursors.Cross;
        SnapsToDevicePixels = false;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_lastPoints.Count < 2) return;

        double mx = e.GetPosition(this).X;
        int bestIdx = FindNearestIndex(_lastPoints, mx);
        if (_hoverIndex != bestIdx)
        {
            _hoverIndex = bestIdx;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverIndex.HasValue)
        {
            _hoverIndex = null;
            InvalidateVisual();
        }
    }

    internal static int FindNearestIndex(IReadOnlyList<Point> points, double mouseX)
    {
        int best = 0;
        double bestDist = double.MaxValue;
        for (int i = 0; i < points.Count; i++)
        {
            double dist = Math.Abs(points[i].X - mouseX);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = i;
            }
        }
        return best;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 16 || h <= 34) return;

        // Transparent hit-test surface across the entire control so hover works smoothly anywhere in the chart area.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

        var samples = Samples;
        if (samples is null || samples.Count < 2)
        {
            _lastPoints = new List<Point>();
            return;
        }

        double plotW = w - PadX * 2;
        double plotH = h - PadTop - PadBottom;
        if (plotW <= 4 || plotH <= 6) return;

        // Subtle horizontal 50% reference hairline (theme-aware for Light & Dark modes)
        var gridColor = ThemeEngine.IsDark ? Color.FromArgb(24, 255, 255, 255) : Color.FromArgb(26, 0, 0, 0);
        var gridPen = new Pen(new SolidColorBrush(gridColor), 1);
        gridPen.Freeze();
        dc.DrawLine(gridPen, new Point(PadX, PadTop + plotH * 0.5), new Point(w - PadX, PadTop + plotH * 0.5));

        var tMin = samples[0].TimestampUtc;
        var tMax = samples[^1].TimestampUtc;
        double spanSec = Math.Max(1.0, (tMax - tMin).TotalSeconds);

        var pts = new List<Point>(samples.Count);
        for (int i = 0; i < samples.Count; i++)
        {
            double xFrac = samples.Count > 1 && spanSec > 1.0
                ? Math.Clamp((samples[i].TimestampUtc - tMin).TotalSeconds / spanSec, 0.0, 1.0)
                : (double)i / (samples.Count - 1);
            double x = PadX + xFrac * plotW;
            double y = PadTop + (1.0 - Math.Clamp(samples[i].Percent, 0, 100) / 100.0) * plotH;
            pts.Add(new Point(x, y));
        }
        _lastPoints = pts;

        var lineGeom = new StreamGeometry();
        using (var ctx = lineGeom.Open())
        {
            ctx.BeginFigure(pts[0], isFilled: false, isClosed: false);
            for (int i = 1; i < pts.Count; i++)
                ctx.LineTo(pts[i], isStroked: true, isSmoothJoin: true);
        }
        lineGeom.Freeze();

        var fillGeom = new StreamGeometry();
        using (var ctx = fillGeom.Open())
        {
            ctx.BeginFigure(new Point(pts[0].X, h - PadBottom), isFilled: true, isClosed: true);
            for (int i = 0; i < pts.Count; i++)
                ctx.LineTo(pts[i], isStroked: false, isSmoothJoin: false);
            ctx.LineTo(new Point(pts[^1].X, h - PadBottom), isStroked: false, isSmoothJoin: false);
        }
        fillGeom.Freeze();

        var fillBrush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
        };
        fillBrush.GradientStops.Add(new GradientStop(ColorMath.WithAlpha(StrokeColor, 82), 0));
        fillBrush.GradientStops.Add(new GradientStop(ColorMath.WithAlpha(StrokeColor, 6), 1));
        fillBrush.Freeze();

        var pen = new Pen(new SolidColorBrush(StrokeColor), 2.0)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        pen.Freeze();

        dc.DrawGeometry(fillBrush, null, fillGeom);
        dc.DrawGeometry(null, pen, lineGeom);

        int activeIdx = _hoverIndex.HasValue && _hoverIndex.Value >= 0 && _hoverIndex.Value < pts.Count
            ? _hoverIndex.Value
            : pts.Count - 1;

        if (_hoverIndex.HasValue && activeIdx < pts.Count)
        {
            var pt = pts[activeIdx];
            var sample = samples[activeIdx];

            // Vertical crosshair hairline
            var crossPen = new Pen(new SolidColorBrush(ColorMath.WithAlpha(StrokeColor, 130)), 1.0)
            {
                DashStyle = new DashStyle(new double[] { 3, 2.5 }, 0),
            };
            crossPen.Freeze();
            dc.DrawLine(crossPen, new Point(pt.X, PadTop - 3), new Point(pt.X, h - PadBottom));

            // Glowing active dot on hovered sample
            var haloBrush = new SolidColorBrush(ColorMath.WithAlpha(StrokeColor, 95));
            var dotBrush = new SolidColorBrush(ColorMath.Lighten(StrokeColor, 0.50));
            haloBrush.Freeze();
            dotBrush.Freeze();
            dc.DrawEllipse(haloBrush, null, pt, 6.5, 6.5);
            dc.DrawEllipse(dotBrush, pen, pt, 3.4, 3.4);

            // Floating time + percent pill badge above the curve (auto-clamped within bounds)
            string label = FormatSampleTooltip(sample);
            double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var typeface = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            var textBrush = new SolidColorBrush(ThemeEngine.IsDark ? Colors.White : Color.FromRgb(22, 22, 26));
            textBrush.Freeze();
            var ft = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 11.0, textBrush, ppd);

            double pillW = ft.Width + 14;
            double pillH = 19;
            double pillX = Math.Clamp(pt.X - pillW / 2.0, 2, Math.Max(2, w - pillW - 2));
            double pillY = 1;

            var pillBg = new SolidColorBrush(ThemeEngine.IsDark ? Color.FromArgb(236, 20, 18, 24) : Color.FromArgb(242, 248, 248, 250));
            var pillBorder = new Pen(new SolidColorBrush(ColorMath.WithAlpha(StrokeColor, 170)), 1.0);
            pillBg.Freeze();
            pillBorder.Freeze();

            dc.DrawRoundedRectangle(pillBg, pillBorder, new Rect(pillX, pillY, pillW, pillH), 6, 6);
            dc.DrawText(ft, new Point(pillX + 7, pillY + (pillH - ft.Height) / 2.0 - 0.5));
        }
        else
        {
            var last = pts[^1];
            var haloBrush = new SolidColorBrush(ColorMath.WithAlpha(StrokeColor, 70));
            var dotBrush = new SolidColorBrush(ColorMath.Lighten(StrokeColor, 0.45));
            haloBrush.Freeze();
            dotBrush.Freeze();
            dc.DrawEllipse(haloBrush, null, last, 5.5, 5.5);
            dc.DrawEllipse(dotBrush, pen, last, 3.0, 3.0);
        }
    }

    internal static string FormatSampleTooltip(HistorySample sample, DateTime? referenceLocalNow = null)
    {
        var local = sample.TimestampUtc.ToLocalTime();
        var today = (referenceLocalNow ?? DateTime.Now).Date;
        string timePart = local.Date == today
            ? local.ToString("HH:mm", CultureInfo.CurrentCulture)
            : local.Date == today.AddDays(-1)
                ? $"{L.T("history.yesterday")} {local:HH:mm}"
                : local.ToString("dd.MM HH:mm", CultureInfo.CurrentCulture);
        string pctPart = L.FormatPercent(sample.Percent);
        return sample.IsCharging ? $"{timePart} · {pctPart} ⚡" : $"{timePart} · {pctPart}";
    }
}
