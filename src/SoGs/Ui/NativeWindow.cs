using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace SoGs.Ui;

internal static class NativeWindow
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

    private const int DWMWCP_DONOTROUND = 1;
    private const int DWMWCP_ROUND = 2;
    private const int DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);
    private const int DWMSBT_AUTO = 0;
    private const int DWMSBT_NONE = 1;
    private const int DWMSBT_MAINWINDOW = 2; // Mica

    public const int WM_DEVICECHANGE = 0x0219;
    public const int WM_MOUSEACTIVATE = 0x0021;
    public static readonly IntPtr MA_NOACTIVATE = new(3);

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;

    [StructLayout(LayoutKind.Sequential)]
    public struct RectPx { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr hwndInsertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool GetWindowRect(IntPtr hwnd, out RectPx rect);

    public static bool MoveWindowPx(IntPtr hwnd, int x, int y)
    {
        if (hwnd == IntPtr.Zero) return false;
        return SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    public static string TruncateSurrogateSafe(string? value, int maxChars)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= maxChars) return value ?? string.Empty;
        if (maxChars <= 0) return string.Empty;
        int len = maxChars;
        if (char.IsHighSurrogate(value[len - 1]))
            len--;
        return len > 0 ? value[..len] : string.Empty;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool DestroyIcon(IntPtr hIcon);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int Size;
        public IntPtr Window;
        public uint Id;
        public uint Flags;
        public uint CallbackMessage;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State;
        public uint StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint TimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid Item;
        public IntPtr BalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(uint message, ref NotifyIconData data);

    /// <summary>
    /// Displays a Windows tray notification with NIIF_NOSOUND so Windows never plays its own
    /// notification chime on top of SoG's sounds (or while notification sounds are muted).
    /// </summary>
    public static bool ShowSilentBalloon(System.Windows.Forms.NotifyIcon icon, string title, string text, bool warning)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        try
        {
            const System.Reflection.BindingFlags Flags =
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var fields = typeof(System.Windows.Forms.NotifyIcon).GetFields(Flags);
            var window = fields.Select(f => f.GetValue(icon)).OfType<System.Windows.Forms.NativeWindow>().FirstOrDefault();
            var idField = fields.FirstOrDefault(f =>
                (f.FieldType == typeof(uint) || f.FieldType == typeof(int))
                && f.Name.TrimStart('_').Equals("id", StringComparison.OrdinalIgnoreCase));
            if (window is null || window.Handle == IntPtr.Zero || idField is null)
                return false;

            var data = new NotifyIconData
            {
                Size = Marshal.SizeOf<NotifyIconData>(),
                Window = window.Handle,
                Id = Convert.ToUInt32(idField.GetValue(icon)),
                Flags = 0x10u, // NIF_INFO
                Tip = "",
                Info = TruncateSurrogateSafe(text, 255),
                InfoTitle = TruncateSurrogateSafe(title ?? string.Empty, 63),
                InfoFlags = (warning ? 2u : 1u) | 0x10u, // NIIF_WARNING/NIIF_INFO | NIIF_NOSOUND
                TimeoutOrVersion = 4000u,
            };
            return Shell_NotifyIcon(1u, ref data); // NIM_MODIFY
        }
        catch (Exception ex)
        {
            SoGs.Core.Log.Error("NativeWindow.ShowSilentBalloon", ex);
            return false;
        }
    }

    public static void ApplyToolWindowStyle(Window window, bool noActivate)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
        ex |= WS_EX_TOOLWINDOW;
        if (noActivate) ex |= WS_EX_NOACTIVATE;
        else ex &= ~WS_EX_NOACTIVATE;
        SetWindowLong(hwnd, GWL_EXSTYLE, ex);
    }

    public static void SetNoActivate(Window window, bool noActivate)
    {
        ApplyToolWindowStyle(window, noActivate);
    }

    public static void EnsureTopMostNoActivate(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    public static void ApplyDwmChrome(Window window, bool dark, SurfaceMode surface)
    {
        _ = surface;
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        int darkVal = dark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkVal, sizeof(int));

        // DWMWA_WINDOW_CORNER_PREFERENCE (33), DWMWA_BORDER_COLOR (34), and DWMWA_SYSTEMBACKDROP_TYPE (38)
        // are Windows 11+ (build 22000+) only.
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            return;

        // AllowsTransparency WPF windows (WS_EX_LAYERED) draw their own crisp CornerRadius + BlurUnderlay clip.
        // Using DWMWCP_DONOTROUND + DWMWA_COLOR_NONE + DWMSBT_NONE prevents Windows 11 from drawing a lingering
        // native rounded border/shadow frame or corrupting layered Mica corners.
        int corner = DWMWCP_DONOTROUND;
        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

        int noBorder = DWMWA_COLOR_NONE;
        DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref noBorder, sizeof(int));

        int backdrop = DWMSBT_NONE;
        DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
    }

    public static void ApplyDwmMenuChrome(IntPtr hwnd, bool dark)
    {
        if (hwnd == IntPtr.Zero) return;
        int darkVal = dark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkVal, sizeof(int));
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            int corner = DWMWCP_ROUND;
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
        }
    }
}
