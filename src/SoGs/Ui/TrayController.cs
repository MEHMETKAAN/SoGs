using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Threading;
using SoGs.Core;

namespace SoGs.Ui;

public sealed class TrayController : IDisposable
{
    private readonly Settings _settings;
    private readonly NotifyIcon _tray;
    private readonly ContextMenuStrip _menu;
    private readonly FluentTrayMenuRenderer _renderer = new();
    private readonly Font _menuFont = new("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
    private readonly ToolStripMenuItem _miUpdate;
    private readonly ToolStripSeparator _sepUpdate;
    private readonly ToolStripMenuItem _miOpen;
    private readonly ToolStripMenuItem _miRefresh;
    private readonly ToolStripMenuItem _miWidget;
    private readonly ToolStripMenuItem _miDnd;
    private readonly ToolStripMenuItem _miSettings;
    private readonly ToolStripMenuItem _miAutostart;
    private readonly ToolStripMenuItem _miExit;
    private UpdateReleaseInfo? _availableUpdate;
    private bool _updateStaged;
    private Icon? _currentIcon;
    private HwndSource? _shellBroadcastWindow;
    private int _taskbarCreatedMsg;
    private DispatcherTimer? _bootTrayReattachTimer;
    private int _bootRetryCount;
    private bool _disposed;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegisterWindowMessage(string lpString);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

    public event Action? TogglePanelRequested;
    public event Action? RefreshRequested;
    public event Action<bool>? WidgetToggled;
    public event Action<bool>? DndToggled;
    public event Action? SettingsRequested;
    public event Action<bool>? AutostartToggled;
    public event Action<UpdateReleaseInfo>? UpdateInstallRequested;
    public event Action? ExitRequested;

    public TrayController(Settings settings)
    {
        _settings = settings;
        _menu = new ContextMenuStrip
        {
            Renderer = _renderer,
            Font = _menuFont,
            ShowImageMargin = true,
            ShowCheckMargin = false,
            Padding = new Padding(5, 8, 5, 8),
        };
        _menu.HandleCreated += (_, _) => NativeWindow.ApplyDwmMenuChrome(_menu.Handle, ThemeEngine.IsDark);

        _miUpdate = CreateMenuItem();
        _miUpdate.Visible = false;
        _miUpdate.Click += (_, _) =>
        {
            if (_availableUpdate is not null)
                UpdateInstallRequested?.Invoke(_availableUpdate);
        };
        _sepUpdate = CreateSeparator();
        _sepUpdate.Visible = false;

        _miOpen = CreateMenuItem();
        _miOpen.Click += (_, _) => TogglePanelRequested?.Invoke();

        _miRefresh = CreateMenuItem();
        _miRefresh.Click += (_, _) => RefreshRequested?.Invoke();

        _miWidget = CreateMenuItem(checkOnClick: true);
        _miWidget.Checked = settings.WidgetEnabled;
        _miWidget.Click += (_, _) => WidgetToggled?.Invoke(_miWidget.Checked);

        _miDnd = CreateMenuItem(checkOnClick: true);
        _miDnd.Checked = false;
        _miDnd.Click += (_, _) => DndToggled?.Invoke(_miDnd.Checked);

        _miSettings = CreateMenuItem();
        _miSettings.Click += (_, _) => SettingsRequested?.Invoke();

        _miAutostart = CreateMenuItem(checkOnClick: true);
        _miAutostart.Checked = Autostart.IsEnabled();
        _miAutostart.Click += (_, _) =>
        {
            Autostart.SetEnabled(_miAutostart.Checked);
            bool actual = Autostart.IsEnabled();
            _miAutostart.Checked = actual;
            AutostartToggled?.Invoke(actual);
        };

        _miExit = CreateMenuItem();
        _miExit.Click += (_, _) => ExitRequested?.Invoke();

        _menu.Opening += (_, _) =>
        {
            _miAutostart.Checked = Autostart.IsEnabled();
            ApplyMenuTheme();
        };

        _menu.Items.Add(_miUpdate);
        _menu.Items.Add(_sepUpdate);
        _menu.Items.Add(_miOpen);
        _menu.Items.Add(_miRefresh);
        _menu.Items.Add(CreateSeparator());
        _menu.Items.Add(_miWidget);
        _menu.Items.Add(_miDnd);
        _menu.Items.Add(_miSettings);
        _menu.Items.Add(_miAutostart);
        _menu.Items.Add(CreateSeparator());
        _menu.Items.Add(_miExit);

        // Hook TaskbarCreated BEFORE creating NotifyIcon so early Windows boot / Fast Startup broadcasts are never missed.
        HookTaskbarCreatedWindow();

        bool taskbarAlreadyUp = FindWindow("Shell_TrayWnd", null) != IntPtr.Zero;

        _tray = new NotifyIcon
        {
            Visible = true,
            ContextMenuStrip = _menu,
            Text = "SoG's",
        };
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                TogglePanelRequested?.Invoke();
            else if (e.Button == MouseButtons.Middle)
                RefreshRequested?.Invoke();
        };

        ApplyLocalization();
        ApplyMenuTheme();
        UpdateVisuals(Array.Empty<MergedDevice>());
        if (!taskbarAlreadyUp)
            StartEarlyBootWaitForTaskbar();
    }

    private void HookTaskbarCreatedWindow()
    {
        try
        {
            _taskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");
            if (_taskbarCreatedMsg != 0)
            {
                // Top-level WS_POPUP hidden window with WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE receives
                // HWND_BROADCAST TaskbarCreated whenever explorer.exe starts or restarts (including Fast Startup logins).
                _shellBroadcastWindow = new HwndSource(new HwndSourceParameters("SoGsTrayShellWatch")
                {
                    WindowStyle = unchecked((int)0x80000000),
                    ExtendedWindowStyle = 0x08000080,
                    Width = 0,
                    Height = 0,
                });
                _shellBroadcastWindow.AddHook(ShellWndProc);
            }
        }
        catch (Exception ex)
        {
            Log.Error("TrayController.HookTaskbarCreated", ex);
        }
    }

    private void StartEarlyBootWaitForTaskbar()
    {
        // Note: Do NOT gate on Environment.TickCount64 because Windows Fast Startup preserves TickCount64 across shutdown!
        // Instead, poll briefly only when Shell_TrayWnd does not exist yet at startup, stopping as soon as Explorer appears.
        _bootRetryCount = 0;
        _bootTrayReattachTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _bootTrayReattachTimer.Tick += (_, _) =>
        {
            if (_disposed)
            {
                _bootTrayReattachTimer?.Stop();
                return;
            }
            if (FindWindow("Shell_TrayWnd", null) != IntPtr.Zero)
            {
                _bootTrayReattachTimer?.Stop();
                ReattachTrayIcon();
                return;
            }
            if (++_bootRetryCount >= 20)
                _bootTrayReattachTimer?.Stop();
        };
        _bootTrayReattachTimer.Start();
    }

    private IntPtr ShellWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == _taskbarCreatedMsg && _taskbarCreatedMsg != 0 && !_disposed)
            ReattachTrayIcon();
        return IntPtr.Zero;
    }

    private void ReattachTrayIcon()
    {
        if (_disposed) return;
        try
        {
            _tray.Visible = false;
            if (_currentIcon is not null)
                _tray.Icon = _currentIcon;
            _tray.Visible = true;
        }
        catch (Exception ex)
        {
            Log.Error("TrayController.ReattachTrayIcon", ex);
        }
    }

    private ToolStripMenuItem CreateMenuItem(bool checkOnClick = false) => new()
    {
        CheckOnClick = checkOnClick,
        Padding = new Padding(4, 6, 16, 6),
        Margin = new Padding(0, 1, 0, 1),
    };

    private static ToolStripSeparator CreateSeparator() => new()
    {
        Margin = new Padding(0, 4, 0, 4),
    };

    public void ApplyMenuTheme()
    {
        if (_disposed) return;
        bool dark = ThemeEngine.IsDark;
        var accent = ThemeEngine.AccentColor;
        var accentGdi = Color.FromArgb(accent.R, accent.G, accent.B);
        _renderer.UpdateTheme(dark, accentGdi);

        _menu.BackColor = dark ? Color.FromArgb(24, 22, 29) : Color.FromArgb(248, 248, 250);
        Color fg = dark ? Color.FromArgb(244, 244, 247) : Color.FromArgb(24, 24, 28);
        foreach (ToolStripItem item in _menu.Items)
            item.ForeColor = fg;

        if (_menu.IsHandleCreated)
            NativeWindow.ApplyDwmMenuChrome(_menu.Handle, dark);
    }

    public void ApplyLocalization()
    {
        _miOpen.Text = L.T("action.openPanel");
        _miRefresh.Text = L.T("action.refresh");
        _miWidget.Text = L.T("action.showWidget");
        _miDnd.Text = L.T("action.dnd");
        _miSettings.Text = L.T("action.settings");
        _miAutostart.Text = L.T("action.autostart");
        _miExit.Text = L.T("action.exit");
        SyncUpdateMenuItem();
    }

    public void SetAvailableUpdate(UpdateReleaseInfo? info, bool isStaged = false)
    {
        if (_disposed) return;
        _availableUpdate = info;
        _updateStaged = isStaged;
        SyncUpdateMenuItem();
    }

    private void SyncUpdateMenuItem()
    {
        if (_availableUpdate is not null)
        {
            _miUpdate.Text = _updateStaged
                ? L.F("action.updateReady", _availableUpdate.Version)
                : L.F("action.updateAvailable", _availableUpdate.Version);
            _miUpdate.Visible = true;
            _sepUpdate.Visible = true;
        }
        else
        {
            _miUpdate.Visible = false;
            _sepUpdate.Visible = false;
        }
    }

    public void SyncChecks(bool widgetEnabled, bool autostartEnabled)
    {
        _miWidget.Checked = widgetEnabled;
        _miAutostart.Checked = autostartEnabled;
    }

    public void UpdateVisuals(IReadOnlyList<MergedDevice> devices)
    {
        if (_disposed) return;

        var next = TrayIconRenderer.CreateIcon(_settings, devices);
        var prev = _currentIcon;
        _currentIcon = next;
        _tray.Icon = next;
        prev?.Dispose();

        _tray.Text = BuildTooltip(devices);
        ApplyMenuTheme();
    }

    public void ShowBalloon(string title, string body, ToolTipIcon icon = ToolTipIcon.Info, bool silent = true)
    {
        if (_disposed) return;
        try
        {
            if (silent && NativeWindow.ShowSilentBalloon(_tray, title, body, icon == ToolTipIcon.Warning))
                return;
            _tray.ShowBalloonTip(4000, title, body, icon);
        }
        catch (Exception ex)
        {
            Log.Error("TrayController.ShowBalloon", ex);
        }
    }

    internal static string BuildTooltip(IReadOnlyList<MergedDevice> devices)
    {
        var active = devices.Where(d => d.IsConnected && !d.IsStaleCache && d.Reading.HasLevel).Take(4).ToList();
        if (active.Count == 0) return "SoG's";

        var lines = new List<string>(active.Count);
        int currentLen = 0;

        foreach (var d in active)
        {
            string val = d.Reading.Percent.HasValue
                ? L.FormatPercent(d.Reading.Percent.Value)
                : d.Reading.Coarse.HasValue ? L.CoarseLabel(d.Reading.Coarse.Value) : "";
            string suffix = d.Reading.IsCharging && !d.Reading.IsFull ? " ⚡" : "";
            string name = d.DisplayName.Length > 24
                ? NativeWindow.TruncateSurrogateSafe(d.DisplayName, 23) + "…"
                : d.DisplayName;
            string line = $"{name}: {val}{suffix}".Trim();

            int added = (lines.Count > 0 ? 1 : 0) + line.Length;
            // WinForms NotifyIcon.Text hard limit is 127 characters (throws if >= 128).
            if (currentLen + added > 127)
                break;

            lines.Add(line);
            currentLen += added;
        }

        string tip = lines.Count > 0 ? string.Join("\n", lines) : "SoG's";
        return tip.Length <= 127 ? tip : NativeWindow.TruncateSurrogateSafe(tip, 124) + "...";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _bootTrayReattachTimer?.Stop(); } catch { }
        try
        {
            if (_shellBroadcastWindow is not null)
            {
                _shellBroadcastWindow.RemoveHook(ShellWndProc);
                _shellBroadcastWindow.Dispose();
                _shellBroadcastWindow = null;
            }
        }
        catch { }
        _tray.Visible = false;
        _tray.Dispose();
        _menu.Dispose();
        _menuFont.Dispose();
        _currentIcon?.Dispose();
    }

    /// <summary>
    /// Fluent dark/light renderer for the native system tray ContextMenuStrip
    /// with rounded hover pills, accent vector checkmarks, and seamless background.
    /// </summary>
    private sealed class FluentTrayMenuRenderer : ToolStripRenderer
    {
        private bool _dark = true;
        private Color _accent = Color.FromArgb(0xF5, 0xBE, 0x41);

        public void UpdateTheme(bool dark, Color accent)
        {
            _dark = dark;
            _accent = accent;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            Color bg = _dark ? Color.FromArgb(24, 22, 29) : Color.FromArgb(248, 248, 250);
            using var brush = new SolidBrush(bg);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            // Keep gutter seamless with menu background (no legacy light-blue WinForms strip).
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;

            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(4, 1, Math.Max(1, e.Item.Width - 8), Math.Max(1, e.Item.Height - 2));
            Color hover = _dark ? Color.FromArgb(44, 41, 52) : Color.FromArgb(230, 230, 236);
            using var path = RoundedRect(rect, 6);
            using var brush = new SolidBrush(hover);
            g.FillPath(brush, path);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = _dark ? Color.FromArgb(244, 244, 247) : Color.FromArgb(24, 24, 28);
            e.TextRectangle = new Rectangle(e.TextRectangle.X, 0, e.TextRectangle.Width, e.Item.Height);
            e.TextFormat = (e.TextFormat & ~(TextFormatFlags.Top | TextFormatFlags.Bottom)) | TextFormatFlags.VerticalCenter;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = Math.Clamp(g.DpiX / 96f, 1.0f, 2.5f);
            var r = e.ImageRectangle;
            float cx = r.Left + r.Width * 0.5f;
            float cy = r.Top + r.Height * 0.5f;

            using var pen = new Pen(_accent, 2.0f * scale)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round,
            };
            g.DrawLines(pen, new[]
            {
                new PointF(cx - 4.2f * scale, cy + 0.2f * scale),
                new PointF(cx - 1.2f * scale, cy + 3.4f * scale),
                new PointF(cx + 4.6f * scale, cy - 3.2f * scale),
            });
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            Color sep = _dark ? Color.FromArgb(32, 255, 255, 255) : Color.FromArgb(26, 0, 0, 0);
            using var pen = new Pen(sep, 1);
            e.Graphics.DrawLine(pen, 10, y, Math.Max(10, e.Item.Width - 10), y);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            // On Windows 11+, DWM DWMWCP_ROUND already draws the native rounded menu border;
            // drawing a square 1px GDI rectangle gets clipped at corners. Keep it on Windows 10 only.
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
                return;

            Color border = _dark
                ? Color.FromArgb(62, _accent.R, _accent.G, _accent.B)
                : Color.FromArgb(36, 0, 0, 0);
            var r = e.AffectedBounds;
            using var pen = new Pen(border, 1);
            e.Graphics.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
        }

        private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
