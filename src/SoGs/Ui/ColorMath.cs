using System.Windows.Media;

namespace SoGs.Ui;

public static class ColorMath
{
    public static bool TryParseHex(string? hex, out (byte R, byte G, byte B) rgb)
    {
        rgb = (245, 190, 65);
        if (string.IsNullOrWhiteSpace(hex)) return false;
        string s = hex.Trim();
        if (s.StartsWith('#')) s = s[1..];
        if (s.Length != 6 || !s.All(Uri.IsHexDigit)) return false;

        rgb = (
            Convert.ToByte(s[..2], 16),
            Convert.ToByte(s[2..4], 16),
            Convert.ToByte(s[4..6], 16)
        );
        return true;
    }

    public static Color FromHex(string hex, byte alpha = 255)
    {
        if (!TryParseHex(hex, out var rgb))
            rgb = (245, 190, 65);
        return Color.FromArgb(alpha, rgb.R, rgb.G, rgb.B);
    }

    public static string ToHex(byte r, byte g, byte b) => $"#{r:X2}{g:X2}{b:X2}";

    public static string ToHex(Color c) => ToHex(c.R, c.G, c.B);

    public static (byte R, byte G, byte B) HsvToRgb(double h, double s, double v)
    {
        h = ((h % 360.0) + 360.0) % 360.0;
        s = Math.Clamp(s, 0.0, 1.0);
        v = Math.Clamp(v, 0.0, 1.0);

        double c = v * s;
        double x = c * (1.0 - Math.Abs(((h / 60.0) % 2.0) - 1.0));
        double m = v - c;

        (double r1, double g1, double b1) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };

        return (
            (byte)Math.Clamp(Math.Round((r1 + m) * 255.0), 0, 255),
            (byte)Math.Clamp(Math.Round((g1 + m) * 255.0), 0, 255),
            (byte)Math.Clamp(Math.Round((b1 + m) * 255.0), 0, 255)
        );
    }

    public static (double H, double S, double V) RgbToHsv(byte r, byte g, byte b)
    {
        double rd = r / 255.0, gd = g / 255.0, bd = b / 255.0;
        double max = Math.Max(rd, Math.Max(gd, bd));
        double min = Math.Min(rd, Math.Min(gd, bd));
        double d = max - min;

        double h = 0.0;
        if (d > 0.00001)
        {
            if (max == rd) h = 60.0 * (((gd - bd) / d) % 6.0);
            else if (max == gd) h = 60.0 * (((bd - rd) / d) + 2.0);
            else h = 60.0 * (((rd - gd) / d) + 4.0);
            if (h < 0) h += 360.0;
        }
        double s = max <= 0.00001 ? 0.0 : d / max;
        return (h, s, max);
    }

    public static Color Lighten(Color c, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return Color.FromArgb(
            c.A,
            (byte)Math.Clamp(Math.Round(c.R + (255 - c.R) * amount), 0, 255),
            (byte)Math.Clamp(Math.Round(c.G + (255 - c.G) * amount), 0, 255),
            (byte)Math.Clamp(Math.Round(c.B + (255 - c.B) * amount), 0, 255));
    }

    public static Color Darken(Color c, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return Color.FromArgb(
            c.A,
            (byte)Math.Clamp(Math.Round(c.R * (1.0 - amount)), 0, 255),
            (byte)Math.Clamp(Math.Round(c.G * (1.0 - amount)), 0, 255),
            (byte)Math.Clamp(Math.Round(c.B * (1.0 - amount)), 0, 255));
    }

    public static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
}
