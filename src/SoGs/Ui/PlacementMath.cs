using System.Windows;

namespace SoGs.Ui;

public sealed record MonitorArea(string DeviceName, Rect WorkAreaDips, bool IsPrimary);

public static class PlacementMath
{
    public static Point PlaceFlyout(Rect workArea, double width, double height, double margin = 12)
    {
        double x = workArea.Right - width - margin;
        double y = workArea.Bottom - height - margin;
        x = Math.Clamp(x, workArea.Left + margin, Math.Max(workArea.Left + margin, workArea.Right - width - margin));
        y = Math.Clamp(y, workArea.Top + margin, Math.Max(workArea.Top + margin, workArea.Bottom - height - margin));
        return new Point(x, y);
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
        var mon = (!string.IsNullOrWhiteSpace(savedMonitorName)
                      ? monitors.FirstOrDefault(m => m.DeviceName.Equals(savedMonitorName, StringComparison.OrdinalIgnoreCase))
                      : null)
                  ?? monitors.FirstOrDefault(m => m.IsPrimary)
                  ?? (monitors.Count > 0 ? monitors[0] : new MonitorArea("PRIMARY", new Rect(0, 0, 1920, 1040), true));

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

    public static Rect SelectWorkAreaForPoint(IReadOnlyList<MonitorArea> monitors, Point cursorDips)
    {
        if (monitors.Count == 0) return new Rect(0, 0, 1920, 1040);
        var hit = monitors.FirstOrDefault(m => m.WorkAreaDips.Contains(cursorDips));
        if (hit is not null) return hit.WorkAreaDips;
        var primary = monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];
        return primary.WorkAreaDips;
    }

    public static Rect GetWorkAreaForCursor(double dpiScaleX = 1.0, double dpiScaleY = 1.0)
    {
        try
        {
            double sx = dpiScaleX > 0 ? dpiScaleX : 1.0;
            double sy = dpiScaleY > 0 ? dpiScaleY : 1.0;
            var pos = System.Windows.Forms.Cursor.Position;
            var screen = System.Windows.Forms.Screen.FromPoint(pos);
            var wa = screen.WorkingArea;
            return new Rect(wa.Left / sx, wa.Top / sy, wa.Width / sx, wa.Height / sy);
        }
        catch
        {
            return SystemParameters.WorkArea;
        }
    }

    public static List<MonitorArea> GetCurrentMonitors(double dpiScaleX = 1.0, double dpiScaleY = 1.0)
    {
        var list = new List<MonitorArea>();
        double sx = dpiScaleX > 0 ? dpiScaleX : 1.0;
        double sy = dpiScaleY > 0 ? dpiScaleY : 1.0;
        foreach (var screen in System.Windows.Forms.Screen.AllScreens)
        {
            var wa = screen.WorkingArea;
            list.Add(new MonitorArea(
                screen.DeviceName,
                new Rect(wa.Left / sx, wa.Top / sy, wa.Width / sx, wa.Height / sy),
                screen.Primary));
        }
        return list;
    }
}
