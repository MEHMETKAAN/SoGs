using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows;
using SoGs.Core;

namespace SoGs.Ui;

public sealed record TrayBatterySummary(int? NumericPercent, bool AnyLow, bool AllFull, int ActiveCount);

public static class TrayIconRenderer
{
    public static TrayBatterySummary SelectSummary(IReadOnlyList<MergedDevice> devices, Settings settings)
    {
        var active = devices.Where(d => d.IsConnected && !d.IsStaleCache && d.Reading.HasLevel).ToList();
        if (active.Count == 0)
            return new TrayBatterySummary(null, false, false, 0);

        bool anyLow = active.Any(d => d.Reading.IsLow(d.EffectiveLowThreshold(settings.LowBatteryThreshold)));
        bool allFull = active.All(d => d.Reading.IsFull || d.Reading.Percent >= 100);

        var percentDevices = active.Where(d => d.Reading.Percent.HasValue).ToList();
        int? lowest = percentDevices.Count > 0
            ? percentDevices.Min(d => d.Reading.Percent!.Value)
            : active.Min(d => d.Reading.DisplayFractionPercent());

        return new TrayBatterySummary(lowest, anyLow, allFull, active.Count);
    }

    public static Icon CreateIcon(Settings settings, IReadOnlyList<MergedDevice> devices)
    {
        var summary = SelectSummary(devices, settings);
        var accentWpf = ThemeEngine.AccentColor;
        var accent = Color.FromArgb(255, accentWpf.R, accentWpf.G, accentWpf.B);
        var alert = Color.FromArgb(255, 255, 107, 122);
        var full = Color.FromArgb(255, 158, 227, 107);
        var primaryColor = summary.AnyLow ? alert : (summary.AllFull ? full : accent);

        const int size = 32;
        using var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            if (string.Equals(settings.TrayMode, "pct", StringComparison.OrdinalIgnoreCase) && summary.NumericPercent.HasValue)
            {
                DrawPercentIcon(g, size, summary.NumericPercent.Value, primaryColor);
            }
            else if (string.Equals(settings.TrayMode, "ring", StringComparison.OrdinalIgnoreCase) && summary.NumericPercent.HasValue)
            {
                DrawRingIcon(g, size, summary.NumericPercent.Value, primaryColor);
            }
            else
            {
                DrawLogoIcon(g, size, settings.Logo, accent, summary);
            }
        }

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            NativeWindow.DestroyIcon(hIcon);
        }
    }

    private static void DrawPercentIcon(Graphics g, int size, int pct, Color color)
    {
        string text = pct >= 100 ? "100" : pct.ToString();
        float fontSize = pct >= 100 ? 11.5f : 16.5f;
        using var font = new Font("Segoe UI", fontSize, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(color);
        using var shadow = new SolidBrush(Color.FromArgb(165, 0, 0, 0));
        var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        var rectShadow = new RectangleF(1, 1.5f, size, size);
        var rect = new RectangleF(0, 0.5f, size, size);
        g.DrawString(text, font, shadow, rectShadow, fmt);
        g.DrawString(text, font, brush, rect, fmt);
    }

    private static void DrawRingIcon(Graphics g, int size, int pct, Color color)
    {
        var rect = new RectangleF(4, 4, size - 8, size - 8);
        using var track = new Pen(Color.FromArgb(80, 255, 255, 255), 3.6f);
        g.DrawEllipse(track, rect);

        using var arc = new Pen(color, 3.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float sweep = Math.Clamp(pct, 0, 100) * 3.6f;
        g.DrawArc(arc, rect, -90f, Math.Max(8f, sweep));
    }

    private static void DrawLogoIcon(Graphics g, int size, string logoId, Color accent, TrayBatterySummary summary)
    {
        if (string.Equals(logoId, "pixel", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var uri = new Uri("pack://application:,,,/SoGs;component/Assets/original-bolt.png", UriKind.Absolute);
                var sri = Application.GetResourceStream(uri);
                if (sri is not null)
                {
                    using var raw = new Bitmap(sri.Stream);
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(raw, new Rectangle(2, 2, size - 4, size - 4));
                }
            }
            catch
            {
                DrawVectorBolt(g, size, accent);
            }
        }
        else
        {
            DrawVectorBolt(g, size, accent);
        }

        if (summary.AnyLow || summary.AllFull)
        {
            var dotColor = summary.AnyLow ? Color.FromArgb(255, 255, 107, 122) : Color.FromArgb(255, 158, 227, 107);
            using var border = new SolidBrush(Color.FromArgb(235, 14, 14, 16));
            using var dot = new SolidBrush(dotColor);
            g.FillEllipse(border, size - 12, size - 12, 11, 11);
            g.FillEllipse(dot, size - 10.5f, size - 10.5f, 8, 8);
        }
    }

    private static void DrawVectorBolt(Graphics g, int size, Color accent)
    {
        float s = size / 32f;
        var pts = new[]
        {
            new PointF(21.5f * s, 3.5f * s),
            new PointF(7.2f * s, 16.6f * s),
            new PointF(15.2f * s, 16.6f * s),
            new PointF(10.4f * s, 28.5f * s),
            new PointF(24.8f * s, 15.0f * s),
            new PointF(17.0f * s, 15.0f * s),
        };
        using var path = new GraphicsPath();
        path.AddPolygon(pts);
        using var brush = new LinearGradientBrush(
            new PointF(21 * s, 3 * s),
            new PointF(10 * s, 29 * s),
            Color.FromArgb(255, Math.Min(255, accent.R + 70), Math.Min(255, accent.G + 70), Math.Min(255, accent.B + 70)),
            Color.FromArgb(255, (int)(accent.R * 0.72), (int)(accent.G * 0.72), (int)(accent.B * 0.72)));
        g.FillPath(brush, path);
    }
}
