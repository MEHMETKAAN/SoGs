using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows;
using SoGs.Core;

namespace SoGs.Ui;

public sealed record TrayBatterySummary(int? NumericPercent, bool AnyLow, bool AllFull, int ActiveCount);

public static class TrayIconRenderer
{
    private static readonly object PixelCacheLock = new();
    private static (System.Windows.Media.Color Accent, bool Idle)? _cachedPixelKey;
    private static Bitmap? _cachedPixelBitmap;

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
        bool taskbarDark = ThemeEngine.TaskbarIsDark;
        var accentWpf = ThemeEngine.AccentColor;
        var effectiveWpf = taskbarDark ? accentWpf : ColorMath.Darken(accentWpf, 0.24);
        var accent = Color.FromArgb(255, effectiveWpf.R, effectiveWpf.G, effectiveWpf.B);
        var alert = taskbarDark ? Color.FromArgb(255, 255, 84, 102) : Color.FromArgb(255, 196, 43, 28);
        var full = taskbarDark ? Color.FromArgb(255, 158, 227, 107) : Color.FromArgb(255, 52, 128, 28);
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
                DrawPercentIcon(g, size, summary.NumericPercent.Value, primaryColor, taskbarDark);
            }
            else if (string.Equals(settings.TrayMode, "ring", StringComparison.OrdinalIgnoreCase) && summary.NumericPercent.HasValue)
            {
                DrawRingIcon(g, size, summary.NumericPercent.Value, primaryColor, taskbarDark);
            }
            else
            {
                DrawLogoIcon(g, size, settings.Logo, accentWpf, accent, summary, taskbarDark);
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

    private static void DrawPercentIcon(Graphics g, int size, int pct, Color color, bool taskbarDark)
    {
        string text = pct >= 100 ? "100" : pct.ToString();
        float fontSize = pct >= 100 ? 12.5f : 17.5f;
        using var font = new Font("Segoe UI", fontSize, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(color);
        using var shadow = new SolidBrush(taskbarDark ? Color.FromArgb(165, 0, 0, 0) : Color.FromArgb(95, 255, 255, 255));
        using var fmt = new StringFormat(StringFormatFlags.NoWrap | StringFormatFlags.NoClip)
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
        };
        var rectShadow = new RectangleF(1, 1.5f, size, size);
        var rect = new RectangleF(0, 0.5f, size, size);
        g.DrawString(text, font, shadow, rectShadow, fmt);
        g.DrawString(text, font, brush, rect, fmt);
    }

    private static void DrawRingIcon(Graphics g, int size, int pct, Color color, bool taskbarDark)
    {
        var rect = new RectangleF(4, 4, size - 8, size - 8);
        var trackColor = taskbarDark ? Color.FromArgb(80, 255, 255, 255) : Color.FromArgb(85, 0, 0, 0);
        using var track = new Pen(trackColor, 3.6f);
        g.DrawEllipse(track, rect);

        using var arc = new Pen(color, 3.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float sweep = Math.Clamp(pct, 0, 100) * 3.6f;
        g.DrawArc(arc, rect, -90f, Math.Max(8f, sweep));
    }

    private static void DrawLogoIcon(Graphics g, int size, string logoId, System.Windows.Media.Color accentWpf, Color accent, TrayBatterySummary summary, bool taskbarDark)
    {
        bool hasActive = summary.ActiveCount > 0;

        if (string.Equals(logoId, "pixel", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                lock (PixelCacheLock)
                {
                    var key = (accentWpf, !hasActive);
                    if (_cachedPixelBitmap is null || _cachedPixelKey != key)
                    {
                        var uri = new Uri("pack://application:,,,/SoGs;component/Assets/original-bolt.png", UriKind.Absolute);
                        var sri = Application.GetResourceStream(uri);
                        if (sri is not null)
                        {
                            using var stream = sri.Stream;
                            using var raw = new Bitmap(stream);
                            var next = RecolorPixelBitmap(raw, accentWpf, idleHollow: !hasActive);
                            _cachedPixelBitmap?.Dispose();
                            _cachedPixelBitmap = next;
                            _cachedPixelKey = key;
                        }
                    }

                    if (_cachedPixelBitmap is not null)
                    {
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(_cachedPixelBitmap, new Rectangle(2, 2, size - 4, size - 4));
                    }
                    else
                    {
                        DrawVectorBolt(g, size, accent, isMinimal: false, hasActive: hasActive);
                    }
                }
            }
            catch
            {
                DrawVectorBolt(g, size, accent, isMinimal: false, hasActive: hasActive);
            }
        }
        else
        {
            bool isMinimal = string.Equals(logoId, "minimal", StringComparison.OrdinalIgnoreCase);
            DrawVectorBolt(g, size, accent, isMinimal: isMinimal, hasActive: hasActive);
        }

        if (summary.AnyLow || summary.AllFull)
        {
            var dotColor = summary.AnyLow
                ? (taskbarDark ? Color.FromArgb(255, 255, 84, 102) : Color.FromArgb(255, 196, 43, 28))
                : (taskbarDark ? Color.FromArgb(255, 158, 227, 107) : Color.FromArgb(255, 52, 128, 28));
            using var border = new SolidBrush(taskbarDark ? Color.FromArgb(235, 14, 14, 16) : Color.FromArgb(235, 245, 245, 248));
            using var dot = new SolidBrush(dotColor);
            g.FillEllipse(border, size - 12, size - 12, 11, 11);
            g.FillEllipse(dot, size - 10.5f, size - 10.5f, 8, 8);
        }
    }

    private static Bitmap RecolorPixelBitmap(Bitmap source, System.Windows.Media.Color accentWpf, bool idleHollow)
    {
        var dst = new Bitmap(source.Width, source.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        for (int y = 0; y < source.Height; y++)
        {
            for (int x = 0; x < source.Width; x++)
            {
                var px = source.GetPixel(x, y);
                if (px.A < 10) continue;

                var (na, nr, ng, nb) = Logos.RecolorPixel(px.A, px.R, px.G, px.B, accentWpf);
                if (idleHollow)
                {
                    // When zero devices are connected, keep outline clear and gently dim interior pixels.
                    int lum = (nr * 3 + ng * 6 + nb) / 10;
                    bool isOutline = lum < 55;
                    byte finalA = isOutline ? (byte)Math.Round(na * 0.85) : (byte)Math.Round(na * 0.42);
                    dst.SetPixel(x, y, Color.FromArgb(finalA, isOutline ? nr : (byte)((nr + lum) / 2), isOutline ? ng : (byte)((ng + lum) / 2), isOutline ? nb : (byte)((nb + lum) / 2)));
                }
                else
                {
                    dst.SetPixel(x, y, Color.FromArgb(na, nr, ng, nb));
                }
            }
        }
        return dst;
    }

    private static void DrawVectorBolt(Graphics g, int size, Color accent, bool isMinimal, bool hasActive)
    {
        float s = size / 32f;
        var pts = isMinimal
            ? new[]
            {
                new PointF(22.2f * s, 2.8f * s),
                new PointF(6.8f * s, 17.2f * s),
                new PointF(15.4f * s, 17.2f * s),
                new PointF(9.8f * s, 29.2f * s),
                new PointF(25.2f * s, 14.8f * s),
                new PointF(16.6f * s, 14.8f * s),
            }
            : new[]
            {
                new PointF(21.5f * s, 3.2f * s),
                new PointF(7.2f * s, 16.5f * s),
                new PointF(15.2f * s, 16.5f * s),
                new PointF(10.3f * s, 28.8f * s),
                new PointF(24.8f * s, 15.0f * s),
                new PointF(17.0f * s, 15.0f * s),
            };

        using var path = new GraphicsPath();
        path.AddPolygon(pts);

        if (!hasActive)
        {
            // Idle / 0 connected devices: clean hollow outline bolt so connected state pops immediately.
            using var softFill = new SolidBrush(Color.FromArgb(26, accent.R, accent.G, accent.B));
            g.FillPath(softFill, path);
            using var outlinePen = new Pen(Color.FromArgb(195, Math.Min(255, accent.R + 55), Math.Min(255, accent.G + 55), Math.Min(255, accent.B + 55)), 2.0f * s)
            {
                LineJoin = LineJoin.Round,
            };
            g.DrawPath(outlinePen, path);
            return;
        }

        // Connected: subtle ambient luminous halo + rich 3-stop white-tip-to-accent gradient fill.
        using (var haloPath = new GraphicsPath())
        {
            haloPath.AddEllipse(2 * s, 2 * s, 28 * s, 28 * s);
            using var pgb = new PathGradientBrush(haloPath)
            {
                CenterColor = Color.FromArgb(88, accent.R, accent.G, accent.B),
                SurroundColors = new[] { Color.FromArgb(0, accent.R, accent.G, accent.B) },
            };
            g.FillPath(pgb, haloPath);
        }

        using var brush = new LinearGradientBrush(
            new PointF(21 * s, 3 * s),
            new PointF(10 * s, 29 * s),
            Color.FromArgb(255, Math.Min(255, accent.R + 95), Math.Min(255, accent.G + 95), Math.Min(255, accent.B + 95)),
            Color.FromArgb(255, (int)(accent.R * 0.68), (int)(accent.G * 0.68), (int)(accent.B * 0.68)));
        brush.InterpolationColors = new ColorBlend
        {
            Colors = new[]
            {
                Color.FromArgb(255, Math.Min(255, accent.R + 115), Math.Min(255, accent.G + 115), Math.Min(255, accent.B + 115)),
                accent,
                Color.FromArgb(255, (int)(accent.R * 0.66), (int)(accent.G * 0.66), (int)(accent.B * 0.66)),
            },
            Positions = new[] { 0.0f, 0.48f, 1.0f },
        };
        g.FillPath(brush, path);

        using var rim = new Pen(Color.FromArgb(120, 255, 255, 255), 0.85f * s) { LineJoin = LineJoin.Round };
        g.DrawPath(rim, path);
    }
}
