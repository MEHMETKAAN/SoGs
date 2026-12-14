using System.Runtime.InteropServices;
using System.Text;
using SoGs.Core;

namespace SoGs.Ui;

public enum FullscreenKind
{
    None,
    Borderless,
    Exclusive,
}

public enum HotkeyAction
{
    ToggleInteractive,
    PeekNoActivate,
    Ignore,
}

public readonly record struct NoticeDeliveryPlan(
    bool PlaySound,
    SoundCue? Cue,
    bool ShowVisual,
    bool UseWidgetToast,
    bool UseWindowsBalloon);

/// <summary>
/// Pure, deterministic zero-annoyance policy for fullscreen games & videos:
/// - Exclusive fullscreen: never show any visual popup or steal focus (0% Alt+Tab); still plays LowBattery audio chime.
/// - Borderless fullscreen: suppresses intrusive visual popups, still plays LowBattery audio chime,
///   and global hotkey opens a non-activating peek overlay without stealing focus from the game.
/// - Desktop: full interactive flyout + themed edge toast or Windows notification as configured.
/// </summary>
public static class FullscreenPolicy
{
    public static HotkeyAction ResolveHotkey(FullscreenKind fs) => fs switch
    {
        FullscreenKind.Exclusive => HotkeyAction.Ignore,
        FullscreenKind.Borderless => HotkeyAction.PeekNoActivate,
        _ => HotkeyAction.ToggleInteractive,
    };

    public static NoticeDeliveryPlan ResolveNotice(
        FullscreenKind fs,
        NoticeKind kind,
        Settings settings,
        bool canShowWidgetNotice)
    {
        SoundCue cue = kind switch
        {
            NoticeKind.LowBattery => SoundCue.LowBattery,
            NoticeKind.FullCharge => SoundCue.FullCharge,
            NoticeKind.Disconnected => SoundCue.Disconnected,
            _ => SoundCue.Connected,
        };

        if (fs != FullscreenKind.None)
        {
            // Never open windows, toasts, or Windows balloons over fullscreen games/videos (0% Alt+Tab).
            // Still deliver the unmistakable LowBattery audio chime so the user hears it in their headset mid-game.
            bool playLowInFs = settings.NotifySound && kind == NoticeKind.LowBattery;
            return new NoticeDeliveryPlan(
                PlaySound: playLowInFs,
                Cue: playLowInFs ? SoundCue.LowBattery : null,
                ShowVisual: false,
                UseWidgetToast: false,
                UseWindowsBalloon: false);
        }

        bool playSound = settings.NotifySound;
        string place = (settings.NotifyPlace ?? "widget").ToLowerInvariant();
        if (place == "widget" && canShowWidgetNotice)
        {
            return new NoticeDeliveryPlan(playSound, playSound ? cue : null, ShowVisual: true, UseWidgetToast: true, UseWindowsBalloon: false);
        }
        if (place == "windows" || (place == "widget" && !canShowWidgetNotice))
        {
            return new NoticeDeliveryPlan(playSound, playSound ? cue : null, ShowVisual: true, UseWidgetToast: false, UseWindowsBalloon: true);
        }

        return new NoticeDeliveryPlan(playSound, playSound ? cue : null, ShowVisual: false, UseWidgetToast: false, UseWindowsBalloon: false);
    }
}

internal static class FullscreenDetector
{
    private const int QUNS_BUSY = 2;
    private const int QUNS_RUNNING_D3D_FULL_SCREEN = 3;
    private const int QUNS_PRESENTATION_MODE = 4;
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const int GWL_STYLE = -16;
    private const int WS_CAPTION = 0x00C00000;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT rect, int cbSize);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder buf, int maxCount);

    public static FullscreenKind GetState(IntPtr ownHwnd1 = default, IntPtr ownHwnd2 = default)
    {
        try
        {
            if (SHQueryUserNotificationState(out int state) == 0)
            {
                if (state == QUNS_RUNNING_D3D_FULL_SCREEN)
                    return FullscreenKind.Exclusive;
                if (state is QUNS_BUSY or QUNS_PRESENTATION_MODE)
                    return FullscreenKind.Borderless;
            }

            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == ownHwnd1 || fg == ownHwnd2)
                return FullscreenKind.None;

            var cls = new StringBuilder(64);
            GetClassName(fg, cls, cls.Capacity);
            string className = cls.ToString();
            if (className is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
                return FullscreenKind.None;

            // Normal maximized desktop windows with a title bar are NOT fullscreen games (even with auto-hide taskbar).
            int style = GetWindowLong(fg, GWL_STYLE);
            if (IsZoomed(fg) && (style & WS_CAPTION) == WS_CAPTION)
                return FullscreenKind.None;

            RECT r;
            if (DwmGetWindowAttribute(fg, DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf<RECT>()) != 0)
            {
                if (!GetWindowRect(fg, out r)) return FullscreenKind.None;
            }

            var screen = System.Windows.Forms.Screen.FromHandle(fg);
            var b = screen.Bounds;

            return (r.Left <= b.Left && r.Top <= b.Top && r.Right >= b.Right && r.Bottom >= b.Bottom)
                ? FullscreenKind.Borderless
                : FullscreenKind.None;
        }
        catch
        {
            return FullscreenKind.None;
        }
    }

    public static bool IsFullscreenActive(IntPtr ownHwnd1 = default, IntPtr ownHwnd2 = default) =>
        GetState(ownHwnd1, ownHwnd2) != FullscreenKind.None;
}
