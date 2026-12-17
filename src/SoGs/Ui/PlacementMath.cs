using System.Runtime.InteropServices;
using System.Windows;

namespace SoGs.Ui;

public sealed record MonitorArea(
    string DeviceName,
    Rect WorkAreaDips,
    bool IsPrimary,
    Rect? BoundsDips = null,
    double DpiScaleX = 1.0,
    double DpiScaleY = 1.0,
    Rect? WorkAreaPx = null,
    Rect? BoundsPx = null);

public static class PlacementMath
{
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const int MDT_EFFECTIVE_DPI = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct PointPx { public int X, Y; }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(PointPx pt, uint flags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    public static (double ScaleX, double ScaleY) GetMonitorDpiScaleForPointPx(int physX, int physY, double fallbackX = 1.0, double fallbackY = 1.0)
    {
        try
        {
            IntPtr hmon = MonitorFromPoint(new PointPx { X = physX, Y = physY }, MONITOR_DEFAULTTONEAREST);
            if (hmon != IntPtr.Zero && GetDpiForMonitor(hmon, MDT_EFFECTIVE_DPI, out uint dx, out uint dy) == 0 && dx > 0 && dy > 0)
                return (dx / 96.0, dy / 96.0);
        }
        catch { }
        return (fallbackX > 0 ? fallbackX : 1.0, fallbackY > 0 ? fallbackY : 1.0);
    }

    public static Point PlaceFlyout(Rect workArea, double width, double height, double margin = 12)
    {
        double x = workArea.Right - width - margin;
        double y = workArea.Bottom - height - margin;
        x = Math.Clamp(x, workArea.Left + margin, Math.Max(workArea.Left + margin, workArea.Right - width - margin));
        y = Math.Clamp(y, workArea.Top + margin, Math.Max(workArea.Top + margin, workArea.Bottom - height - margin));
        return new Point(x, y);
    }

    /// <summary>
    /// Computes exact physical-pixel coordinates for a flyout on a target monitor with its own Per-Monitor DPI,
    /// immune to mixed-DPI cross-monitor jump artifacts when a hidden WPF window moves between displays.
    /// </summary>
    public static (int X, int Y) PlaceFlyoutPx(Rect workAreaPx, double dipWidth, double dipHeight, double targetDpiX, double targetDpiY, double dipMargin = 12)
    {
        double sx = targetDpiX > 0 ? targetDpiX : 1.0;
        double sy = targetDpiY > 0 ? targetDpiY : 1.0;
        double wPx = Math.Max(1.0, dipWidth * sx);
        double hPx = Math.Max(1.0, dipHeight * sy);
        double mX = dipMargin * sx;
        double mY = dipMargin * sy;

        double minX = workAreaPx.Left + mX;
        double maxX = Math.Max(minX, workAreaPx.Right - wPx - mX);
        double minY = workAreaPx.Top + mY;
        double maxY = Math.Max(minY, workAreaPx.Bottom - hPx - mY);

        int x = (int)Math.Round(Math.Clamp(workAreaPx.Right - wPx - mX, minX, maxX));
        int y = (int)Math.Round(Math.Clamp(workAreaPx.Bottom - hPx - mY, minY, maxY));
        return (x, y);
    }

    public static (int X, int Y) PlaceEdgeWidgetPx(
        MonitorArea mon,
        string side,
        double offset01,
        double dipWidth,
        double dipHeight,
        double dipEdgeInset = 0)
    {
        double sx = mon.DpiScaleX > 0 ? mon.DpiScaleX : 1.0;
        double sy = mon.DpiScaleY > 0 ? mon.DpiScaleY : 1.0;
        Rect waPx = mon.WorkAreaPx ?? new Rect(
            mon.WorkAreaDips.Left * sx,
            mon.WorkAreaDips.Top * sy,
            mon.WorkAreaDips.Width * sx,
            mon.WorkAreaDips.Height * sy);

        double wPx = Math.Max(1.0, dipWidth * sx);
        double hPx = Math.Max(1.0, dipHeight * sy);
        double insetPx = dipEdgeInset * sx;
        double clampedOffset = double.IsFinite(offset01) ? Math.Clamp(offset01, 0.0, 1.0) : 0.44;

        double x = string.Equals(side, "left", StringComparison.OrdinalIgnoreCase)
            ? waPx.Left + insetPx
            : waPx.Right - wPx - insetPx;

        double maxY = Math.Max(waPx.Top, waPx.Bottom - hPx);
        double y = waPx.Top + clampedOffset * (maxY - waPx.Top);

        x = Math.Clamp(x, waPx.Left, Math.Max(waPx.Left, waPx.Right - wPx));
        y = Math.Clamp(y, waPx.Top, maxY);
        return ((int)Math.Round(x), (int)Math.Round(y));
    }

    public static Point PlaceEdgeWidget(
        IReadOnlyList<MonitorArea> monitors,
        string? savedMonitorName,
        string side,
        double offset01,
        double width,
        double height,
        double edgeInset = 0)
    {
        var mon = SelectSavedOrPrimary(monitors, savedMonitorName);
        var wa = mon.WorkAreaDips;
        double clampedOffset = double.IsFinite(offset01) ? Math.Clamp(offset01, 0.0, 1.0) : 0.44;

        double x = string.Equals(side, "left", StringComparison.OrdinalIgnoreCase)
            ? wa.Left + edgeInset
            : wa.Right - width - edgeInset;

        double maxY = Math.Max(wa.Top, wa.Bottom - height);
        double y = wa.Top + clampedOffset * (maxY - wa.Top);

        x = Math.Clamp(x, wa.Left, Math.Max(wa.Left, wa.Right - width));
        y = Math.Clamp(y, wa.Top, maxY);
        return new Point(x, y);
    }

    public static MonitorArea SelectSavedOrPrimary(IReadOnlyList<MonitorArea> monitors, string? savedMonitorName) =>
        (!string.IsNullOrWhiteSpace(savedMonitorName)
            ? monitors.FirstOrDefault(m => m.DeviceName.Equals(savedMonitorName, StringComparison.OrdinalIgnoreCase))
            : null)
        ?? monitors.FirstOrDefault(m => m.IsPrimary)
        ?? (monitors.Count > 0 ? monitors[0] : new MonitorArea("PRIMARY", new Rect(0, 0, 1920, 1040), true));

    public static Rect SelectWorkAreaForPoint(IReadOnlyList<MonitorArea> monitors, Point cursorDips)
    {
        if (monitors.Count == 0) return new Rect(0, 0, 1920, 1040);
        var hit = monitors.FirstOrDefault(m => m.WorkAreaDips.Contains(cursorDips))
                  ?? monitors.FirstOrDefault(m => (m.BoundsDips ?? m.WorkAreaDips).Contains(cursorDips));
        if (hit is not null) return hit.WorkAreaDips;
        var primary = monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];
        return primary.WorkAreaDips;
    }

    public static MonitorArea SelectMonitorForPointPx(IReadOnlyList<MonitorArea> monitors, int physX, int physY)
    {
        if (monitors.Count == 0) return new MonitorArea("PRIMARY", new Rect(0, 0, 1920, 1040), true);
        var pt = new Point(physX, physY);
        var hit = monitors.FirstOrDefault(m => m.BoundsPx.HasValue && m.BoundsPx.Value.Contains(pt))
                  ?? monitors.FirstOrDefault(m => m.WorkAreaPx.HasValue && m.WorkAreaPx.Value.Contains(pt));
        return hit ?? monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];
    }

    public static MonitorArea GetMonitorForCursor(double fallbackDpiX = 1.0, double fallbackDpiY = 1.0)
    {
        try
        {
            var pos = System.Windows.Forms.Cursor.Position;
            var screen = System.Windows.Forms.Screen.FromPoint(pos);
            return BuildMonitorArea(screen, fallbackDpiX, fallbackDpiY);
        }
        catch
        {
            var wa = SystemParameters.WorkArea;
            return new MonitorArea("PRIMARY", wa, true, wa, fallbackDpiX, fallbackDpiY);
        }
    }

    public static Rect GetWorkAreaForCursor(double dpiScaleX = 1.0, double dpiScaleY = 1.0)
        => GetMonitorForCursor(dpiScaleX, dpiScaleY).WorkAreaDips;

    public static List<MonitorArea> GetCurrentMonitors(double fallbackDpiX = 1.0, double fallbackDpiY = 1.0)
    {
        var list = new List<MonitorArea>();
        foreach (var screen in System.Windows.Forms.Screen.AllScreens)
            list.Add(BuildMonitorArea(screen, fallbackDpiX, fallbackDpiY));
        return list;
    }

    private static MonitorArea BuildMonitorArea(System.Windows.Forms.Screen screen, double fallbackDpiX, double fallbackDpiY)
    {
        var b = screen.Bounds;
        var wa = screen.WorkingArea;
        var (sx, sy) = GetMonitorDpiScaleForPointPx(b.Left + b.Width / 2, b.Top + b.Height / 2, fallbackDpiX, fallbackDpiY);
        var waPx = new Rect(wa.Left, wa.Top, wa.Width, wa.Height);
        var bPx = new Rect(b.Left, b.Top, b.Width, b.Height);
        var waDips = new Rect(wa.Left / sx, wa.Top / sy, wa.Width / sx, wa.Height / sy);
        var bDips = new Rect(b.Left / sx, b.Top / sy, b.Width / sx, b.Height / sy);
        return new MonitorArea(screen.DeviceName, waDips, screen.Primary, bDips, sx, sy, waPx, bPx);
    }
}
