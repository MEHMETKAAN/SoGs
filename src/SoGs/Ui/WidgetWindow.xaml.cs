using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using SoGs.Core;

namespace SoGs.Ui;

public partial class WidgetWindow : Window
{
    private readonly Settings _settings;
    private IReadOnlyList<MergedDevice> _devices = Array.Empty<MergedDevice>();
    private BlurUnderlay? _blur;
    private IntPtr _hwnd;
    private bool _expanded;
    private bool _revealed;
    private bool _fullscreenHidden;
    private bool _dragging;
    private Point _dragStartScreen;
    private double _dragStartTop;

    private readonly DispatcherTimer _expandDelay = new() { Interval = TimeSpan.FromMilliseconds(420) };
    private readonly DispatcherTimer _collapseDelay = new() { Interval = TimeSpan.FromMilliseconds(380) };
    private readonly DispatcherTimer _fullscreenPoll = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(4.5) };

    public event Action? OpenPanelRequested;
    public event Action? RefreshRequested;
    public event Action? ExpandedHoverTriggered;

    public bool CanShowWidgetNotice => _settings.WidgetEnabled && !_fullscreenHidden;

    public WidgetWindow(Settings settings)
    {
        _settings = settings;
        InitializeComponent();

        _expandDelay.Tick += (_, _) =>
        {
            _expandDelay.Stop();
            if (IsMouseOver && !_expanded)
            {
                _expanded = true;
                RenderState();
                ExpandedHoverTriggered?.Invoke();
            }
        };
        _collapseDelay.Tick += (_, _) =>
        {
            _collapseDelay.Stop();
            if (!IsMouseOver)
            {
                _expanded = false;
                _revealed = false;
                RenderState();
            }
        };
        _fullscreenPoll.Tick += (_, _) => CheckFullscreen();
        _noticeTimer.Tick += (_, _) =>
        {
            _noticeTimer.Stop();
            NoticeBanner.Visibility = Visibility.Collapsed;
            if (!IsMouseOver && _settings.WidgetAutoHide) _revealed = false;
            RenderState();
        };

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            NativeWindow.ApplyToolWindowStyle(this, noActivate: true);
            _blur = BlurUnderlay.Attach(this);
            SyncChrome();
            Place();
            _fullscreenPoll.Start();
        };
        SizeChanged += (_, _) => { Place(); _blur?.Sync(); };
        DpiChanged += (_, _) => { Place(); _blur?.Sync(); };
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        ThemeEngine.Changed += () => Dispatcher.Invoke(RefreshVisuals);
        Closed += (_, _) =>
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            _fullscreenPoll.Stop();
        };

        MouseEnter += (_, _) =>
        {
            _collapseDelay.Stop();
            if (_settings.WidgetAutoHide && !_revealed)
            {
                _revealed = true;
                RenderState();
            }
            _expandDelay.Start();
        };
        MouseLeave += (_, _) =>
        {
            _expandDelay.Stop();
            if (!_dragging) _collapseDelay.Start();
        };

        RefreshVisuals();
    }

    public void UpdateDevices(IReadOnlyList<MergedDevice> devices)
    {
        _devices = devices;
        if (Dispatcher.CheckAccess()) RenderState();
        else Dispatcher.Invoke(RenderState);
    }

    public void ApplySettingsAndVisibility()
    {
        if (!_settings.WidgetEnabled)
        {
            Hide();
            _blur?.Sync();
            return;
        }

        // Check fullscreen BEFORE Show() so the widget never flashes over a running fullscreen game on startup.
        _fullscreenHidden = FullscreenDetector.IsFullscreenActive(_hwnd);
        if (_fullscreenHidden)
        {
            Hide();
            _blur?.Sync();
            return;
        }

        RefreshVisuals();
        if (!IsVisible) Show();
        Place();
        SyncChrome();
    }

    public void RefreshVisuals()
    {
        WidgetLogoSlot.Content = Logos.Create(_settings.Logo, 15, ThemeEngine.AccentColor);
        WidgetRefreshText.Text = $"{L.T("action.refresh")} ↻";
        OpenPanelBtnText.Text = L.T("action.openPanel");
        SyncChrome();
        RenderState();
    }

    public void ShowToast(AppNotice notice)
    {
        if (!CanShowWidgetNotice) return;
        Dispatcher.Invoke(() =>
        {
            NoticeTitle.Text = notice.Title;
            NoticeBody.Text = notice.Body;
            NoticeBanner.Visibility = Visibility.Visible;
            _revealed = true;
            if (!IsVisible) Show();
            RenderState();
            _noticeTimer.Stop();
            _noticeTimer.Start();
        });
    }

    private void CheckFullscreen()
    {
        if (!_settings.WidgetEnabled) return;
        bool fs = FullscreenDetector.IsFullscreenActive(_hwnd);
        if (fs == _fullscreenHidden) return;
        _fullscreenHidden = fs;
        if (fs)
        {
            Hide();
            _blur?.Sync();
        }
        else if (_settings.WidgetEnabled)
        {
            Show();
            Place();
            SyncChrome();
        }
    }

    private void RenderState()
    {
        bool showHandleOnly = _settings.WidgetAutoHide && !_revealed && NoticeBanner.Visibility != Visibility.Visible;
        AutoHideHandle.Visibility = showHandleOnly ? Visibility.Visible : Visibility.Collapsed;
        CardBorder.Visibility = showHandleOnly ? Visibility.Collapsed : Visibility.Visible;

        if (!showHandleOnly)
        {
            bool showExpanded = _expanded;
            CollapsedPanel.Visibility = showExpanded ? Visibility.Collapsed : Visibility.Visible;
            ExpandedPanel.Visibility = showExpanded ? Visibility.Visible : Visibility.Collapsed;

            if (showExpanded) BuildExpandedRows();
            else BuildCollapsedRings();
        }

        UpdateLayout();
        Place();
        SyncChrome();
    }

    private void BuildCollapsedRings()
    {
        CollapsedPanel.Children.Clear();
        var items = _devices.Take(6).ToList();
        if (items.Count == 0)
        {
            CollapsedPanel.Children.Add(Logos.Create(_settings.Logo, 22, ThemeEngine.AccentColor));
            return;
        }

        foreach (var d in items)
        {
            Color c = ThemeEngine.ResolveBatteryColor(d, _settings, ThemeEngine.AccentColor, ThemeEngine.IsDark);
            var cell = new Grid { Width = 34, Height = 34, Margin = new Thickness(0, 3, 0, 3) };
            cell.Children.Add(new RingArc
            {
                Fraction = d.Reading.HasLevel ? d.Reading.DisplayFractionPercent() / 100.0 : 0.0,
                RingColor = c,
                StrokeWidth = 2.6,
            });
            var icon = DeviceIcons.CreateDeviceIcon(d.Kind, 14, (Brush)FindResource("Text.Primary"));
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.Opacity = d.IsStaleCache ? 0.55 : 1.0;
            cell.Children.Add(icon);
            CollapsedPanel.Children.Add(cell);
        }
    }

    private void BuildExpandedRows()
    {
        ExpandedRows.Children.Clear();
        var items = _devices.Take(6).ToList();
        if (items.Count == 0)
        {
            ExpandedRows.Children.Add(new TextBlock
            {
                Text = L.T("panel.emptyTitle"),
                FontSize = 11.5,
                Foreground = (Brush)FindResource("Text.Tertiary"),
            });
            return;
        }

        foreach (var d in items)
        {
            Color c = ThemeEngine.ResolveBatteryColor(d, _settings, ThemeEngine.AccentColor, ThemeEngine.IsDark);
            bool isLow = !d.IsStaleCache && d.Reading.IsLow(d.EffectiveLowThreshold(_settings.LowBatteryThreshold));

            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 7), Opacity = d.IsStaleCache ? 0.65 : 1.0 };

            var ringCell = new Grid { Width = 30, Height = 30, Margin = new Thickness(0, 0, 9, 0) };
            ringCell.Children.Add(new RingArc
            {
                Fraction = d.Reading.HasLevel ? d.Reading.DisplayFractionPercent() / 100.0 : 0.0,
                RingColor = c,
                StrokeWidth = 2.4,
            });
            var icon = DeviceIcons.CreateDeviceIcon(d.Kind, 13, (Brush)FindResource("Text.Primary"));
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            ringCell.Children.Add(icon);
            DockPanel.SetDock(ringCell, Dock.Left);
            row.Children.Add(ringCell);

            string valueLabel = d.Reading.Percent.HasValue
                ? $"{d.Reading.Percent.Value}%"
                : d.Reading.Coarse.HasValue
                    ? L.CoarseLabel(d.Reading.Coarse.Value)
                    : L.T("status.wired");

            var pctText = new TextBlock
            {
                Text = valueLabel,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0),
                Foreground = isLow ? new SolidColorBrush(c) : (Brush)FindResource("Text.Primary"),
            };
            DockPanel.SetDock(pctText, Dock.Right);
            row.Children.Add(pctText);

            var nameStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            nameStack.Children.Add(new TextBlock
            {
                Text = d.DisplayName,
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = (Brush)FindResource("Text.Primary"),
            });
            string sub = L.ConnectionLabel(d.Reading.Connection);
            if (d.Reading.IsCharging) sub += " · " + L.T("status.charging");
            else if (d.IsStaleCache)
                sub += " · " + (d.LastSeenUtc > DateTime.MinValue ? L.FormatAge(DateTime.UtcNow - d.LastSeenUtc) : L.T("panel.offlineCached"));
            nameStack.Children.Add(new TextBlock
            {
                Text = sub,
                FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = (Brush)FindResource("Text.Tertiary"),
            });
            row.Children.Add(nameStack);

            ExpandedRows.Children.Add(row);
        }
    }

    private void Place()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var monitors = PlacementMath.GetCurrentMonitors(dpi.DpiScaleX, dpi.DpiScaleY);
        double w = ActualWidth > 4 ? ActualWidth : 52;
        double h = ActualHeight > 4 ? ActualHeight : 140;
        var pt = PlacementMath.PlaceEdgeWidget(monitors, _settings.WidgetMonitor, _settings.WidgetSide, _settings.WidgetOffset, w, h, edgeInset: 6);
        Left = pt.X;
        Top = pt.Y;
    }

    private void SyncChrome()
    {
        NativeWindow.ApplyDwmChrome(this, ThemeEngine.IsDark, ThemeEngine.CurrentSurface);
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        bool showBlur = ThemeEngine.BlurActive && CardBorder.Visibility == Visibility.Visible;
        _blur?.Update(14.0 * dpi, showBlur ? 1.0 : 0.0);
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.Invoke(Place);

    private void OnCardMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement fe && fe.TemplatedParent is Button) return;
        _dragging = true;
        _dragStartScreen = PointToScreen(e.GetPosition(this));
        _dragStartTop = Top;
        CardBorder.CaptureMouse();
    }

    private void OnCardMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        var cur = PointToScreen(e.GetPosition(this));
        var dpi = VisualTreeHelper.GetDpi(this);
        double dy = (cur.Y - _dragStartScreen.Y) / dpi.DpiScaleY;
        Top = _dragStartTop + dy;
    }

    private void OnCardMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        CardBorder.ReleaseMouseCapture();

        var cur = PointToScreen(e.GetPosition(this));
        var dpi = VisualTreeHelper.GetDpi(this);
        var monitors = PlacementMath.GetCurrentMonitors(dpi.DpiScaleX, dpi.DpiScaleY);
        double dipX = cur.X / dpi.DpiScaleX;
        double dipY = cur.Y / dpi.DpiScaleY;

        var mon = monitors.FirstOrDefault(m => m.WorkAreaDips.Contains(new Point(dipX, dipY)))
                  ?? monitors.FirstOrDefault(m => m.IsPrimary);
        if (mon is not null)
        {
            _settings.WidgetMonitor = mon.DeviceName;
            double midX = mon.WorkAreaDips.Left + mon.WorkAreaDips.Width / 2.0;
            _settings.WidgetSide = dipX < midX ? "left" : "right";
            double maxY = Math.Max(1.0, mon.WorkAreaDips.Height - Math.Max(40, ActualHeight));
            _settings.WidgetOffset = Math.Clamp((Top - mon.WorkAreaDips.Top) / maxY, 0.0, 1.0);
            _settings.Save();
        }
        Place();
    }

    private void OnRefreshClick(object sender, RoutedEventArgs e) => RefreshRequested?.Invoke();

    private void OnOpenPanelClick(object sender, RoutedEventArgs e) => OpenPanelRequested?.Invoke();
}
