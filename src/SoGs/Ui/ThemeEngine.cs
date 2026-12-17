using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using SoGs.Core;

namespace SoGs.Ui;

public enum SurfaceMode { Glass, System, Solid }

public sealed record ThemePreset(
    string Id,
    string Hex,
    string GlowHex,
    string NameKey,
    string DescKey,
    string DarkGlassHex,
    ThemeCatalogEntry? Source = null)
{
    public string ResolveName(string? lang = null)
    {
        if (Source is not null) return Source.ResolveName(lang);
        string text = L.T(NameKey);
        return string.Equals(text, NameKey, StringComparison.Ordinal) ? Id : text;
    }

    public string ResolveDescription(string? lang = null)
    {
        if (Source is not null) return Source.ResolveDescription(lang);
        string text = L.T(DescKey);
        return string.Equals(text, DescKey, StringComparison.Ordinal) ? string.Empty : text;
    }
}

public static class ThemeEngine
{
    private static readonly ThemePreset FallbackOlympus = new(
        "olympus", "#F5BE41", "#E87E2A", "theme.olympus.name", "theme.olympus.desc", "#16110D");

    private static readonly object PresetLock = new();
    private static IReadOnlyList<ThemePreset>? _presets;

    static ThemeEngine()
    {
        ThemeCatalog.Reloaded += _ =>
        {
            lock (PresetLock) _presets = null;
        };
    }

    public static IReadOnlyList<ThemePreset> Presets
    {
        get
        {
            lock (PresetLock)
            {
                if (_presets is not null) return _presets;
                var list = ThemeCatalog.Current.Themes
                    .Select(t => new ThemePreset(t.Id, t.Hex, t.GlowHex, t.NameKey, t.DescKey, t.DarkGlassHex, t))
                    .ToArray();
                _presets = list.Length > 0 ? list : new[] { FallbackOlympus };
                return _presets;
            }
        }
    }

    public static SurfaceMode CurrentSurface { get; private set; } = SurfaceMode.Glass;
    public static bool IsDark { get; private set; } = true;
    public static bool TaskbarIsDark { get; private set; } = true;
    public static bool TransparencyEnabled { get; private set; } = true;
    public static bool BlurActive { get; private set; }
    public static Color AccentColor { get; private set; } = ColorMath.FromHex("#F5BE41");
    public static Color GlowColor { get; private set; } = ColorMath.FromHex("#E87E2A");

    public static event Action? Changed;

    public static Color ResolveAccent(Settings s, out Color glow, out Color darkTintBase)
    {
        if (string.Equals(s.ThemeId, "windows", StringComparison.OrdinalIgnoreCase))
        {
            var win = ReadWindowsAccent(IsDark);
            glow = ColorMath.Darken(win, 0.25);
            darkTintBase = BlendDarkGlassBase(win);
            return win;
        }
        if (string.Equals(s.ThemeId, "custom", StringComparison.OrdinalIgnoreCase))
        {
            var custom = ColorMath.FromHex(s.CustomHex);
            glow = ColorMath.Darken(custom, 0.28);
            darkTintBase = BlendDarkGlassBase(custom);
            return custom;
        }

        var preset = Presets.FirstOrDefault(p => p.Id.Equals(s.ThemeId, StringComparison.OrdinalIgnoreCase)) ?? Presets[0];
        var baseCol = ColorMath.FromHex(preset.Hex);
        glow = ColorMath.FromHex(preset.GlowHex);
        darkTintBase = BlendDarkGlassBase(baseCol);
        return baseCol;
    }

    private static Color BlendDarkGlassBase(Color accent)
    {
        // Rich obsidian backdrop subtly tinted by the active accent so all themes and custom colors transition seamlessly.
        byte r = (byte)Math.Clamp(Math.Round(12 + accent.R * 0.055), 10, 32);
        byte g = (byte)Math.Clamp(Math.Round(11 + accent.G * 0.045), 10, 30);
        byte b = (byte)Math.Clamp(Math.Round(12 + accent.B * 0.055), 10, 32);
        return Color.FromRgb(r, g, b);
    }

    public static Color ResolveHandleColor(Settings s) => (s.WidgetHandleColor ?? "theme").ToLowerInvariant() switch
    {
        "ice" => ColorMath.FromHex("#38BDF8"),
        "white" => ColorMath.FromHex("#F4F4F7"),
        "gray" => ColorMath.FromHex("#8E8E98"),
        "custom" => ColorMath.FromHex(s.WidgetHandleCustomHex),
        _ => AccentColor,
    };

    /// <summary>
    /// Luminous left-white-to-rich-color gradient brush for battery bars (both theme colors and low-battery red).
    /// </summary>
    public static LinearGradientBrush CreateBatteryBarBrush(Color barColor)
    {
        var grad = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0.5),
            EndPoint = new Point(1, 0.5),
        };
        grad.GradientStops.Add(new GradientStop(ColorMath.Lighten(barColor, 0.90), 0.0));
        grad.GradientStops.Add(new GradientStop(ColorMath.Lighten(barColor, 0.36), 0.28));
        grad.GradientStops.Add(new GradientStop(barColor, 0.84));
        grad.GradientStops.Add(new GradientStop(ColorMath.Darken(barColor, 0.12), 1.0));
        grad.Freeze();
        return grad;
    }

    public static Color ResolveBatteryColor(MergedDevice device, Settings settings, Color accent, bool isDark)
    {
        if (device.IsStaleCache)
            return isDark ? Color.FromArgb(140, 255, 255, 255) : Color.FromArgb(140, 0, 0, 0);

        if (device.Reading.IsLow(device.EffectiveLowThreshold(settings.LowBatteryThreshold)))
            return isDark ? Color.FromRgb(0xFF, 0x54, 0x66) : Color.FromRgb(0xC4, 0x2B, 0x1C);

        if (device.Reading.IsFull)
            return isDark ? Color.FromRgb(0x9E, 0xE3, 0x6B) : Color.FromRgb(0x3B, 0x7A, 0x1E);

        if (string.Equals(settings.ColorMode, "dynamic", StringComparison.OrdinalIgnoreCase))
        {
            int pct = device.Reading.DisplayFractionPercent();
            if (pct >= 70) return isDark ? Color.FromRgb(0x4A, 0xDE, 0x80) : Color.FromRgb(0x16, 0xA3, 0x4A);
            if (pct >= 30) return isDark ? Color.FromRgb(0xFB, 0xBF, 0x24) : Color.FromRgb(0xD9, 0x77, 0x06);
            return isDark ? Color.FromRgb(0xFF, 0x54, 0x66) : Color.FromRgb(0xC4, 0x2B, 0x1C);
        }

        return accent;
    }

    internal static byte ComputeGlassTintAlpha(int glassOpacityPct, bool blurActive, bool isDark)
    {
        // Always let GlassOpacity (20..95%) smoothly control translucency whether blur is on or off.
        _ = blurActive;
        _ = isDark;
        return (byte)Math.Round(Math.Clamp(glassOpacityPct, 20, 95) * 2.55);
    }

    internal static (SurfaceMode Surface, bool BlurActive) ResolveEffectiveSurface(
        string? requestedSurface,
        bool glassBlurEnabled,
        bool transparencyEnabled,
        bool hostBackdropSupported,
        bool highContrast)
    {
        var requested = requestedSurface switch
        {
            "system" => SurfaceMode.System,
            "solid" => SurfaceMode.Solid,
            _ => SurfaceMode.Glass,
        };

        // When Windows Transparency Effects are turned OFF or High Contrast mode is active,
        // fall back cleanly to Solid so Glass/System windows never become unreadable clear overlays.
        if (!transparencyEnabled || highContrast)
            return (SurfaceMode.Solid, false);

        bool blur = hostBackdropSupported && (requested == SurfaceMode.System || (requested == SurfaceMode.Glass && glassBlurEnabled));
        return (requested, blur);
    }

    public static void Apply(Settings s)
    {
        IsDark = ReadDword(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0) != 1;
        TaskbarIsDark = ReadDword(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", IsDark ? 0 : 1) != 1;
        TransparencyEnabled = ReadDword(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1) == 1;

        bool highContrast = false;
        try { highContrast = SystemParameters.HighContrast; } catch { }

        (CurrentSurface, BlurActive) = ResolveEffectiveSurface(
            s.Surface,
            s.GlassBlur,
            TransparencyEnabled,
            BlurUnderlay.IsHostBackdropSupported,
            highContrast);

        AccentColor = ResolveAccent(s, out var glow, out var darkTintBase);
        GlowColor = glow;

        var res = Application.Current?.Resources;
        if (res is null)
        {
            Changed?.Invoke();
            return;
        }

        byte glassAlpha = ResolveEffectiveGlassAlpha(s);

        Color winTint = CurrentSurface switch
        {
            SurfaceMode.Glass => IsDark
                ? ColorMath.WithAlpha(darkTintBase, glassAlpha)
                : Color.FromArgb(glassAlpha, 248, 248, 250),
            SurfaceMode.System => IsDark
                ? Color.FromArgb(BlurActive ? (byte)204 : (byte)238, 28, 28, 34)
                : Color.FromArgb(BlurActive ? (byte)214 : (byte)242, 244, 244, 248),
            _ => IsDark ? Color.FromRgb(22, 20, 24) : Color.FromRgb(245, 245, 247),
        };

        SetBrush(res, "Window.Tint", winTint);
        SetBrush(res, "Window.SolidBg", IsDark ? Color.FromRgb(20, 18, 23) : Color.FromRgb(246, 246, 248));
        SetBrush(res, "Window.Stroke", IsDark ? ColorMath.WithAlpha(AccentColor, 58) : Color.FromArgb(36, 0, 0, 0));
        SetBrush(res, "Card.Fill", IsDark ? Color.FromArgb(16, 255, 255, 255) : Color.FromArgb(182, 255, 255, 255));
        SetBrush(res, "Card.FillHover", IsDark ? Color.FromArgb(28, 255, 255, 255) : Color.FromArgb(228, 255, 255, 255));
        SetBrush(res, "Card.Stroke", IsDark ? Color.FromArgb(22, 255, 255, 255) : Color.FromArgb(26, 0, 0, 0));
        SetBrush(res, "Tile.Fill", IsDark ? ColorMath.WithAlpha(AccentColor, 34) : ColorMath.WithAlpha(AccentColor, 28));
        SetBrush(res, "Tile.Stroke", IsDark ? ColorMath.WithAlpha(AccentColor, 72) : ColorMath.WithAlpha(AccentColor, 64));
        SetBrush(res, "Badge.Fill", IsDark ? Color.FromArgb(18, 255, 255, 255) : Color.FromArgb(16, 0, 0, 0));
        SetBrush(res, "Badge.Stroke", IsDark ? Color.FromArgb(32, 255, 255, 255) : Color.FromArgb(28, 0, 0, 0));
        SetBrush(res, "Text.Primary", IsDark ? Color.FromRgb(255, 255, 255) : Color.FromRgb(22, 22, 26));
        SetBrush(res, "Text.Secondary", IsDark ? Color.FromArgb(200, 255, 255, 255) : Color.FromArgb(185, 0, 0, 0));
        SetBrush(res, "Text.Tertiary", IsDark ? Color.FromArgb(145, 255, 255, 255) : Color.FromArgb(135, 0, 0, 0));
        SetBrush(res, "Divider", IsDark ? Color.FromArgb(24, 255, 255, 255) : Color.FromArgb(24, 0, 0, 0));
        SetBrush(res, "Level.Track", IsDark ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(32, 0, 0, 0));
        SetBrush(res, "Level.Alert", IsDark ? Color.FromRgb(0xFF, 0x54, 0x66) : Color.FromRgb(0xC4, 0x2B, 0x1C));
        SetBrush(res, "Level.Full", IsDark ? Color.FromRgb(0x9E, 0xE3, 0x6B) : Color.FromRgb(0x3B, 0x7A, 0x1E));
        SetBrush(res, "Button.Fill", IsDark ? Color.FromArgb(20, 255, 255, 255) : Color.FromArgb(188, 255, 255, 255));
        SetBrush(res, "Button.Hover", IsDark ? Color.FromArgb(36, 255, 255, 255) : Color.FromArgb(232, 240, 240, 244));
        SetBrush(res, "Selection.Stroke", IsDark ? Colors.White : Color.FromRgb(28, 28, 36));
        SetBrush(res, "Accent", AccentColor);
        SetBrush(res, "Accent.Soft", ColorMath.WithAlpha(AccentColor, IsDark ? (byte)42 : (byte)32));
        SetBrush(res, "Accent.Text", IsDark ? AccentColor : ColorMath.Darken(AccentColor, 0.30));
        SetBrush(res, "Accent.Foreground", IsLightColor(AccentColor) ? Color.FromRgb(20, 18, 16) : Colors.White);

        var topGlow = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0),
        };
        topGlow.GradientStops.Add(new GradientStop(ColorMath.WithAlpha(AccentColor, 0), 0));
        topGlow.GradientStops.Add(new GradientStop(AccentColor, 0.5));
        topGlow.GradientStops.Add(new GradientStop(ColorMath.WithAlpha(AccentColor, 0), 1));
        topGlow.Freeze();
        res["TopGlow"] = topGlow;

        res["Accent.Ember"] = CreateBatteryBarBrush(AccentColor);

        // Subtle warm top-left radial theme sheen for smoked-glass modals (Settings, Onboarding, Device Report).
        var modalGlow = new RadialGradientBrush
        {
            Center = new Point(0.14, 0.08),
            GradientOrigin = new Point(0.14, 0.08),
            RadiusX = 0.72,
            RadiusY = 0.65,
        };
        modalGlow.GradientStops.Add(new GradientStop(ColorMath.WithAlpha(AccentColor, IsDark ? (byte)26 : (byte)16), 0.0));
        modalGlow.GradientStops.Add(new GradientStop(ColorMath.WithAlpha(AccentColor, 0), 1.0));
        modalGlow.Freeze();
        res["Modal.AmbientGlow"] = modalGlow;

        Changed?.Invoke();
    }

    private static byte ResolveEffectiveGlassAlpha(Settings s)
    {
        byte glassAlpha = ComputeGlassTintAlpha(s.GlassOpacity, BlurActive, IsDark);
        // On Windows 10 (HostBackdrop unavailable) when user wants frosted glass, enforce a readable tinted floor
        // so desktop text behind the window does not bleed through unblurred glass.
        if (!BlurActive && s.GlassBlur && !BlurUnderlay.IsHostBackdropSupported)
            return Math.Max(glassAlpha, (byte)224);
        return glassAlpha;
    }

    /// <summary>
    /// Fast-path update for dragging the Glass Opacity slider at 60 FPS without rebuilding visual trees.
    /// </summary>
    public static void ApplyGlassOpacityOnly(Settings s)
    {
        var res = Application.Current?.Resources;
        if (res is null || CurrentSurface != SurfaceMode.Glass) return;

        ResolveAccent(s, out _, out var darkTintBase);
        byte glassAlpha = ResolveEffectiveGlassAlpha(s);
        Color winTint = IsDark
            ? ColorMath.WithAlpha(darkTintBase, glassAlpha)
            : Color.FromArgb(glassAlpha, 248, 248, 250);
        SetBrush(res, "Window.Tint", winTint);
    }

    private static void SetBrush(ResourceDictionary res, string key, Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        res[key] = b;
    }

    private static bool IsLightColor(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) > 155;

    private static int ReadDword(string subKey, string valueName, int fallback)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(subKey);
            return k?.GetValue(valueName) is int v ? v : fallback;
        }
        catch { return fallback; }
    }

    internal static Color ReadWindowsAccent(bool isDark)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
            if (k?.GetValue("AccentColor") is int abgr)
            {
                byte r = (byte)(abgr & 0xFF);
                byte g = (byte)((abgr >> 8) & 0xFF);
                byte b = (byte)((abgr >> 16) & 0xFF);
                var c = Color.FromRgb(r, g, b);
                return isDark ? ColorMath.Lighten(c, 0.20) : c;
            }
        }
        catch { }
        return ColorMath.FromHex("#60A5FA");
    }
}
