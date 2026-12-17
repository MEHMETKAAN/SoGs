using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using SoGs.Core;

namespace SoGs.Ui;

public partial class PanelWindow : Window
{
    private readonly Settings _settings;
    private readonly Func<HistoryStore> _historyProvider;
    private IReadOnlyList<MergedDevice> _devices = Array.Empty<MergedDevice>();
    private IReadOnlyList<OtherDeviceInfo> _otherDevices = Array.Empty<OtherDeviceInfo>();
    private UpdateReleaseInfo? _availableUpdate;
    private bool _updateStaged;
    private bool _updateDismissed;
    private bool _othersExpanded;
    private DateTime? _lastReadUtc;
    private string? _expandedKey;
    private string? _pendingFocusRenameKey;
    private string? _justExpandedKey;
    private BlurUnderlay? _blur;
    private IntPtr _hwnd;
    private bool _suppressDeactivate;
    private bool _hasOpenPopup;
    private bool _cardsDirty = true;
    private bool _peekMode;
    private bool _tourMode;
    private string? _tourHighlight;
    private bool _isClosing;
    private int _animSeq;
    private long _lastDeactivateHideTick;
    private MonitorArea? _activeMonitor;
    private Rect _activeWorkArea = SystemParameters.WorkArea;
    private HashSet<string> _renderedKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _peekTimer = new() { Interval = TimeSpan.FromSeconds(4.8) };
    private readonly Action _onThemeChanged;

    public IntPtr WindowHandle => _hwnd;

    public event Action? RefreshRequested;
    public event Action? SettingsRequested;
    public event Action? DeviceSettingsChanged;
    public event Action<string>? DeviceHidden;
    public event Action<string>? PermissionGranted;
    public event Action? PanelShown;
    public event Action? ReportDeviceRequested;
    public event Action<UpdateReleaseInfo>? UpdateInstallRequested;

    public PanelWindow(Settings settings, Func<HistoryStore> historyProvider)
    {
        _settings = settings;
        _historyProvider = historyProvider;
        InitializeComponent();

        _peekTimer.Tick += (_, _) =>
        {
            _peekTimer.Stop();
            if (_peekMode && IsVisible && !_isClosing && !IsMouseOver)
                HideFlyout();
        };

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            NativeWindow.ApplyToolWindowStyle(this, noActivate: _peekMode);
            HwndSource.FromHwnd(_hwnd)?.AddHook((IntPtr _, int msg, IntPtr _, IntPtr _, ref bool handled) =>
            {
                if (msg == NativeWindow.WM_MOUSEACTIVATE && _peekMode)
                {
                    handled = true;
                    return NativeWindow.MA_NOACTIVATE;
                }
                return IntPtr.Zero;
            });
            _blur = BlurUnderlay.Attach(this);
            SyncChrome();
        };
        MouseEnter += (_, _) =>
        {
            if (_peekMode) _peekTimer.Stop();
        };
        MouseLeave += (_, _) =>
        {
            if (_peekMode && IsVisible && !_isClosing)
            {
                _peekTimer.Interval = TimeSpan.FromMilliseconds(1600);
                _peekTimer.Start();
            }
        };
        SizeChanged += (_, _) =>
        {
            if (IsVisible && !_isClosing) PositionBottomRight();
            _blur?.Sync();
        };
        DpiChanged += (_, _) =>
        {
            SyncChrome();
            if (IsVisible && !_isClosing)
            {
                ApplyMonitorConstraints();
                PositionBottomRight();
            }
        };
        Deactivated += (_, _) =>
        {
            if (!_suppressDeactivate && !_tourMode && !_peekMode && IsVisible && !_isClosing)
            {
                _lastDeactivateHideTick = Environment.TickCount64;
                HideFlyout();
            }
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && !_tourMode)
            {
                HideFlyout();
                e.Handled = true;
            }
        };
        _onThemeChanged = () =>
        {
            if (Dispatcher.HasShutdownStarted) return;
            Dispatcher.BeginInvoke(RefreshVisuals);
        };
        ThemeEngine.Changed += _onThemeChanged;
        Closed += (_, _) =>
        {
            ThemeEngine.Changed -= _onThemeChanged;
            _peekTimer.Stop();
        };

        RefreshVisuals();
    }

    public void UpdateDevices(
        IReadOnlyList<MergedDevice> devices,
        DateTime? lastReadUtc,
        IReadOnlyList<OtherDeviceInfo>? otherDevices = null)
    {
        _devices = devices;
        _lastReadUtc = lastReadUtc;
        if (otherDevices is not null) _otherDevices = otherDevices;
        if (Dispatcher.CheckAccess())
            RenderCards();
        else
            Dispatcher.Invoke(RenderCards);
    }

    public void SetAvailableUpdate(UpdateReleaseInfo? info, bool isStaged = false)
    {
        _availableUpdate = info;
        _updateStaged = isStaged;
        if (info is not null) _updateDismissed = false;
        void Apply()
        {
            if (_availableUpdate is not null && !_updateDismissed && !_tourMode)
            {
                UpdateBannerText.Text = _updateStaged
                    ? L.F("update.stagedReady", _availableUpdate.Version)
                    : L.F("update.bannerTitle", _availableUpdate.Version);
                UpdateInstallBtn.Content = _updateStaged
                    ? L.T("update.applyNowBtn")
                    : L.T("update.installBtn");
                UpdateInstallBtn.IsEnabled = true;
                UpdateInstallBtn.Visibility = Visibility.Visible;
                UpdateDismissBtn.Visibility = Visibility.Visible;
                UpdateBanner.Visibility = Visibility.Visible;
            }
            else
            {
                UpdateBanner.Visibility = Visibility.Collapsed;
            }
        }
        if (Dispatcher.CheckAccess()) Apply();
        else Dispatcher.Invoke(Apply);
    }

    public void SetUpdateProgress(string statusText, bool busy)
    {
        void Apply()
        {
            UpdateBanner.Visibility = Visibility.Visible;
            UpdateBannerText.Text = statusText;
            UpdateInstallBtn.IsEnabled = !busy;
            UpdateInstallBtn.Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
            UpdateDismissBtn.Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
        }
        if (Dispatcher.CheckAccess()) Apply();
        else Dispatcher.Invoke(Apply);
    }

    public void SetTourMode(bool active, string? highlightTarget = null)
    {
        _tourMode = active;
        _tourHighlight = active ? highlightTarget : null;
        ApplyTourHighlightChrome();
        if (active)
        {
            if (!IsVisible || _isClosing) ShowFlyout(activateWindow: false);
            else RenderCards();
        }
        else
        {
            HideFlyout();
        }
    }

    public void ShowFlyout(bool activateWindow = true, bool peekNoActivate = false)
    {
        _animSeq++;
        _isClosing = false;
        _peekMode = peekNoActivate;
        _hasOpenPopup = false;
        _peekTimer.Stop();

        var dpiInit = VisualTreeHelper.GetDpi(this);
        _activeMonitor = _tourMode
            ? PlacementMath.SelectSavedOrPrimary(PlacementMath.GetCurrentMonitors(dpiInit.DpiScaleX, dpiInit.DpiScaleY), null)
            : PlacementMath.GetMonitorForCursor(dpiInit.DpiScaleX, dpiInit.DpiScaleY);
        _activeWorkArea = _activeMonitor.WorkAreaDips;
        ApplyMonitorConstraints();

        RefreshVisuals(forceRender: true);
        UpdateLayout();
        PositionBottomRight();

        BeginAnimation(OpacityProperty, null);
        ShellTranslate.BeginAnimation(TranslateTransform.YProperty, null);
        ShellScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        ShellScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);

        Opacity = 0;
        ShellTranslate.Y = 18;
        ShellScale.ScaleX = 0.965;
        ShellScale.ScaleY = 0.965;

        bool shouldActivate = activateWindow && !peekNoActivate;
        ShowActivated = shouldActivate;
        NativeWindow.SetNoActivate(this, !shouldActivate);

        if (!IsVisible) Show();
        if (shouldActivate)
            Activate();
        else
            NativeWindow.EnsureTopMostNoActivate(this);

        // Re-apply physical pixel placement after Show() so PerMonitorV2 DPI switch settles accurately.
        UpdateLayout();
        PositionBottomRight();
        NativeWindow.ApplyDwmChrome(this, ThemeEngine.IsDark, ThemeEngine.CurrentSurface);

        var dpi = VisualTreeHelper.GetDpi(this);
        if (ThemeEngine.BlurActive)
            _blur?.AnimateIn(16.0 * dpi.DpiScaleX, 0, 18.0 * dpi.DpiScaleY, 245);
        else
            _blur?.HideImmediate();

        var easeOut = UiMotion.EaseOut;
        var quintOut = UiMotion.QuintOut;

        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(225)) { EasingFunction = easeOut });
        ShellTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(255)) { EasingFunction = quintOut });
        ShellScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.965, 1.0, TimeSpan.FromMilliseconds(250)) { EasingFunction = quintOut });
        ShellScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.965, 1.0, TimeSpan.FromMilliseconds(250)) { EasingFunction = quintOut });

        if (_peekMode)
        {
            _peekTimer.Interval = TimeSpan.FromSeconds(4.8);
            _peekTimer.Start();
        }

        if (!_tourMode)
            PanelShown?.Invoke();
    }

    public void HideFlyout()
    {
        _suppressDeactivate = false;
        _hasOpenPopup = false;
        _peekTimer.Stop();
        if (!IsVisible || _isClosing) return;

        _isClosing = true;
        int seq = ++_animSeq;

        // Animate blur underlay down & out in exact lockstep with the panel.
        var dpi = VisualTreeHelper.GetDpi(this);
        if (ThemeEngine.BlurActive)
            _blur?.AnimateOut(0, 14.0 * dpi.DpiScaleY, 185);
        else
            _blur?.HideImmediate();

        var easeOut = UiMotion.EaseOut;
        var fadeOut = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(185)) { EasingFunction = easeOut };
        var slideOut = new DoubleAnimation(ShellTranslate.Y, 14, TimeSpan.FromMilliseconds(185)) { EasingFunction = easeOut };
        var scaleOut = new DoubleAnimation(ShellScale.ScaleX, 0.97, TimeSpan.FromMilliseconds(185)) { EasingFunction = easeOut };

        fadeOut.Completed += (_, _) =>
        {
            if (seq != _animSeq || !_isClosing) return;
            _isClosing = false;
            _peekMode = false;
            _blur?.HideImmediate();
            Hide();
            // Clear HoldEnd clocks before resetting local properties so next reveal never inherits Opacity=0.
            BeginAnimation(OpacityProperty, null);
            ShellTranslate.BeginAnimation(TranslateTransform.YProperty, null);
            ShellScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            ShellScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            Opacity = 1;
            ShellTranslate.Y = 0;
            ShellScale.ScaleX = 1;
            ShellScale.ScaleY = 1;
            // Release any forever charging shimmer animations while panel is hidden.
            CardsHost.Children.Clear();
            _cardsDirty = true;
        };

        BeginAnimation(OpacityProperty, fadeOut);
        ShellTranslate.BeginAnimation(TranslateTransform.YProperty, slideOut);
        ShellScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleOut);
        ShellScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleOut);
    }

    public void ToggleFlyout()
    {
        if (IsVisible && !_isClosing)
        {
            HideFlyout();
            return;
        }
        // Prevent tray icon left-click bounce: Deactivated closes the open panel on mouse-down,
        // then NotifyIcon.MouseClick fires ToggleFlyout() on mouse-up ~80-180ms later.
        if (Environment.TickCount64 - _lastDeactivateHideTick < 260)
            return;
        ShowFlyout();
    }

    public void ToggleFromHotkey(FullscreenKind fs)
    {
        if (IsVisible && !_isClosing)
        {
            HideFlyout();
            return;
        }

        switch (FullscreenPolicy.ResolveHotkey(fs))
        {
            case HotkeyAction.Ignore:
                return;
            case HotkeyAction.PeekNoActivate:
                ShowFlyout(activateWindow: false, peekNoActivate: true);
                break;
            default:
                ShowFlyout(activateWindow: true, peekNoActivate: false);
                break;
        }
    }

    public void RefreshVisuals() => RefreshVisuals(forceRender: false);

    private void RefreshVisuals(bool forceRender)
    {
        LogoSlot.Content = Logos.Create(_settings.Logo, 20, ThemeEngine.AccentColor);
        RefreshBtn.ToolTip = L.T("tooltip.refresh");
        SettingsBtn.ToolTip = L.T("tooltip.settings");
        if (_availableUpdate is not null && !_updateDismissed && !_tourMode && UpdateInstallBtn.IsEnabled)
        {
            UpdateBannerText.Text = _updateStaged
                ? L.F("update.stagedReady", _availableUpdate.Version)
                : L.F("update.bannerTitle", _availableUpdate.Version);
            UpdateInstallBtn.Content = _updateStaged
                ? L.T("update.applyNowBtn")
                : L.T("update.installBtn");
        }
        SyncChrome();
        ApplyTourHighlightChrome();
        RenderCards(forceRender);
    }

    private void ApplyTourHighlightChrome()
    {
        bool hlRefresh = string.Equals(_tourHighlight, "refresh", StringComparison.OrdinalIgnoreCase)
                         || string.Equals(_tourHighlight, "panel", StringComparison.OrdinalIgnoreCase);
        bool hlSettings = string.Equals(_tourHighlight, "settings", StringComparison.OrdinalIgnoreCase);
        ApplyPulseRing(RefreshTourRing, hlRefresh);
        ApplyPulseRing(SettingsTourRing, hlSettings);
    }

    private static void ApplyPulseRing(Border ring, bool on)
    {
        ring.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on)
        {
            var pulse = new DoubleAnimation(0.32, 1.0, TimeSpan.FromMilliseconds(750))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            ring.BeginAnimation(OpacityProperty, pulse);
        }
        else
        {
            ring.BeginAnimation(OpacityProperty, null);
            ring.Opacity = 1;
        }
    }

    private void SyncChrome()
    {
        NativeWindow.ApplyDwmChrome(this, ThemeEngine.IsDark, ThemeEngine.CurrentSurface);
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        _blur?.Update(16.0 * dpi, ThemeEngine.BlurActive ? 1.0 : 0.0);
    }

    private void ApplyMonitorConstraints()
    {
        double availH = (_activeWorkArea.Height > 120) ? _activeWorkArea.Height : SystemParameters.WorkArea.Height;
        double maxWinH = Math.Min(620, Math.Max(300, availH - 24));
        MaxHeight = maxWinH;
        CardsScroll.MaxHeight = Math.Max(150, maxWinH - 138);
    }

    private void PositionBottomRight()
    {
        double h = ActualHeight > 20 ? ActualHeight : 320;
        double w = ActualWidth > 20 ? ActualWidth : Width;
        if (_hwnd != IntPtr.Zero && _activeMonitor?.WorkAreaPx is Rect waPx && waPx.Width > 50 && waPx.Height > 50)
        {
            var (xPx, yPx) = PlacementMath.PlaceFlyoutPx(waPx, w, h, _activeMonitor.DpiScaleX, _activeMonitor.DpiScaleY, dipMargin: 12);
            NativeWindow.MoveWindowPx(_hwnd, xPx, yPx);
            return;
        }

        var wa = (_activeWorkArea.Width > 50 && _activeWorkArea.Height > 50)
            ? _activeWorkArea
            : SystemParameters.WorkArea;
        var pt = PlacementMath.PlaceFlyout(wa, w, h, margin: 12);
        Left = pt.X;
        Top = pt.Y;
    }

    internal static string? BuildLowBatterySummaryText(IReadOnlyList<MergedDevice> devices, Settings settings)
    {
        var lowDevices = devices
            .Where(d => d.IsConnected && !d.IsStaleCache && !d.NeedsPermission
                        && d.Reading.IsLow(d.EffectiveLowThreshold(settings.LowBatteryThreshold)))
            .ToList();

        if (lowDevices.Count == 0) return null;

        string names = string.Join(", ", lowDevices.Select(d => d.DisplayName));
        int threshold = lowDevices.Count == 1
            ? lowDevices[0].EffectiveLowThreshold(settings.LowBatteryThreshold)
            : settings.LowBatteryThreshold;

        return L.F("panel.lowSummary", names, L.FormatPercent(threshold));
    }

    private void RenderCards(bool force = false)
    {
        // Skip visual tree rebuilds (and infinite 60 FPS charging shimmer animations) while panel is hidden.
        if (!force && !IsVisible && !_tourMode)
        {
            _cardsDirty = true;
            return;
        }
        // Avoid tearing down an open ComboBox/ContextMenu or an active inline rename TextBox mid-interaction.
        if (!force && (_hasOpenPopup || (Keyboard.FocusedElement is TextBox tb && tb.IsDescendantOf(CardsHost))))
        {
            _cardsDirty = true;
            return;
        }

        _cardsDirty = false;
        _suppressDeactivate = false;
        CardsHost.Children.Clear();

        LastReadText.Text = _lastReadUtc.HasValue
            ? L.F("panel.lastReading", _lastReadUtc.Value.ToLocalTime().ToString("HH:mm"))
            : L.T("panel.neverRead");

        string? lowSummary = BuildLowBatterySummaryText(_devices, _settings);
        if (!string.IsNullOrEmpty(lowSummary))
        {
            LowBatteryBannerText.Text = lowSummary;
            LowBatteryBanner.Visibility = Visibility.Visible;
        }
        else
        {
            LowBatteryBanner.Visibility = Visibility.Collapsed;
        }

        if (_devices.Count == 0)
        {
            _renderedKeys.Clear();
            CardsHost.Children.Add(BuildEmptyState());
            if (!_tourMode && _otherDevices.Count > 0)
                CardsHost.Children.Add(BuildOtherDevicesDrawer());
            return;
        }

        var history = _historyProvider();
        var now = DateTime.UtcNow;
        var nextKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool animateNew = IsVisible && _renderedKeys.Count > 0;

        for (int idx = 0; idx < _devices.Count; idx++)
        {
            var d = _devices[idx];
            nextKeys.Add(d.CanonicalKey);
            bool isNewlyAdded = animateNew && !_renderedKeys.Contains(d.CanonicalKey);
            bool highlightCard = idx == 0 && (string.Equals(_tourHighlight, "card", StringComparison.OrdinalIgnoreCase)
                                              || string.Equals(_tourHighlight, "panel", StringComparison.OrdinalIgnoreCase));

            var card = d.NeedsPermission
                ? BuildPermissionCard(d)
                : BuildDeviceCard(d, history, now, highlightCard);

            if (isNewlyAdded && card is FrameworkElement fe)
                AnimateEntrance(fe, offsetY: 8, durationMs: 185);

            CardsHost.Children.Add(card);
        }

        if (!_tourMode && _otherDevices.Count > 0)
            CardsHost.Children.Add(BuildOtherDevicesDrawer());

        _renderedKeys = nextKeys;
        _justExpandedKey = null;
    }

    private UIElement BuildOtherDevicesDrawer()
    {
        var wrap = new StackPanel { Margin = new Thickness(0, 4, 0, 2) };

        var toggleRow = new DockPanel();
        var chevron = new TextBlock
        {
            Text = _othersExpanded ? "▴" : "▾",
            FontSize = 11.5,
            Foreground = (Brush)FindResource("Text.Tertiary"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        DockPanel.SetDock(chevron, Dock.Right);
        toggleRow.Children.Add(chevron);

        toggleRow.Children.Add(new TextBlock
        {
            Text = L.F("other.drawerTitle", _otherDevices.Count),
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            Foreground = (Brush)FindResource("Text.Tertiary"),
            VerticalAlignment = VerticalAlignment.Center,
        });

        var headerBtn = new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(10, 7, 10, 7),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = toggleRow,
        };
        headerBtn.MouseEnter += (_, _) => headerBtn.Background = (Brush)FindResource("Card.Fill");
        headerBtn.MouseLeave += (_, _) => headerBtn.Background = Brushes.Transparent;
        headerBtn.MouseLeftButtonUp += (_, e) =>
        {
            _othersExpanded = !_othersExpanded;
            RenderCards();
            e.Handled = true;
        };
        wrap.Children.Add(headerBtn);

        if (_othersExpanded)
        {
            var listStack = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            foreach (var other in _otherDevices)
            {
                var row = new DockPanel();
                if (other.Connection != ConnectionKind.Bluetooth)
                {
                    var repBtn = new Button
                    {
                        Content = L.T("other.reportBtn"),
                        Style = (Style)FindResource("SmallActionBtn"),
                        Padding = new Thickness(8, 3, 8, 3),
                        FontSize = 11,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(6, 0, 0, 0),
                    };
                    repBtn.Click += (_, _) =>
                    {
                        HideFlyout();
                        ReportDeviceRequested?.Invoke();
                    };
                    DockPanel.SetDock(repBtn, Dock.Right);
                    row.Children.Add(repBtn);
                }

                var iconBox = new Border
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(7),
                    Margin = new Thickness(0, 0, 9, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Background = (Brush)FindResource("Badge.Fill"),
                    BorderBrush = (Brush)FindResource("Badge.Stroke"),
                    BorderThickness = new Thickness(1),
                    Child = DeviceIcons.CreateDeviceIcon(other.Kind, 14, (Brush)FindResource("Text.Tertiary")),
                };
                DockPanel.SetDock(iconBox, Dock.Left);
                row.Children.Add(iconBox);

                var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                info.Children.Add(new TextBlock
                {
                    Text = other.DisplayName,
                    FontSize = 12.5,
                    FontWeight = FontWeights.Medium,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = (Brush)FindResource("Text.Secondary"),
                });
                info.Children.Add(new TextBlock
                {
                    Text = $"{L.ConnectionLabel(other.Connection)} · {L.T(other.ReasonKey)}",
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = (Brush)FindResource("Text.Tertiary"),
                });
                row.Children.Add(info);

                listStack.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 0, 0, 6),
                    Background = (Brush)FindResource("Card.Fill"),
                    BorderBrush = (Brush)FindResource("Card.Stroke"),
                    BorderThickness = new Thickness(1),
                    Opacity = 0.80,
                    Child = row,
                });
            }
            wrap.Children.Add(listStack);
        }

        return wrap;
    }

    private static void AnimateEntrance(FrameworkElement element, double offsetY, int durationMs)
    {
        var translate = new TranslateTransform(0, offsetY);
        element.RenderTransform = translate;
        element.Opacity = 0;

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = ease });
        translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(offsetY, 0, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = ease });
    }

    private UIElement BuildEmptyState()
    {
        var stack = new StackPanel { Margin = new Thickness(8, 28, 8, 28), HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(new TextBlock
        {
            Text = L.T("panel.emptyTitle"),
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = (Brush)FindResource("Text.Primary"),
        });
        stack.Children.Add(new TextBlock
        {
            Text = L.T("panel.emptyBody"),
            FontSize = 12,
            Margin = new Thickness(0, 6, 0, 0),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)FindResource("Text.Tertiary"),
        });
        return stack;
    }

    private UIElement BuildPermissionCard(MergedDevice d)
    {
        Color accent = ThemeEngine.AccentColor;
        var cardBorder = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 11, 12, 11),
            Margin = new Thickness(0, 0, 0, 9),
            Background = (Brush)FindResource("Card.Fill"),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(ColorMath.WithAlpha(accent, 95)),
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var tile = new Border
        {
            Width = 36,
            Height = 36,
            CornerRadius = new CornerRadius(9),
            Margin = new Thickness(0, 0, 11, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(ColorMath.WithAlpha(accent, 32)),
            BorderBrush = new SolidColorBrush(ColorMath.WithAlpha(accent, 75)),
            BorderThickness = new Thickness(1),
            Child = DeviceIcons.CreateDeviceIcon(d.Kind, 18, (Brush)FindResource("Text.Primary")),
        };
        Grid.SetColumn(tile, 0);
        grid.Children.Add(tile);

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        info.Children.Add(new TextBlock
        {
            Text = d.DisplayName,
            FontSize = 13.5,
            FontWeight = FontWeights.Medium,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = (Brush)FindResource("Text.Primary"),
        });
        info.Children.Add(new TextBlock
        {
            Text = L.T("panel.permissionDesc"),
            FontSize = 11.5,
            Margin = new Thickness(0, 3, 0, 0),
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)FindResource("Text.Tertiary"),
        });
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);

        var allowBtn = new Button
        {
            Content = L.T("panel.permissionAllow"),
            Style = (Style)FindResource("AllowPrimaryBtn"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        string? vendor = d.VendorHex;
        allowBtn.Click += (_, _) =>
        {
            if (!string.IsNullOrEmpty(vendor))
                PermissionGranted?.Invoke(vendor);
        };
        Grid.SetColumn(allowBtn, 2);
        grid.Children.Add(allowBtn);

        cardBorder.Child = grid;
        return cardBorder;
    }

    private UIElement BuildDeviceCard(MergedDevice d, HistoryStore history, DateTime now, bool highlightForTour)
    {
        bool expanded = string.Equals(_expandedKey, d.CanonicalKey, StringComparison.OrdinalIgnoreCase);
        bool isLow = !d.IsStaleCache && d.Reading.IsLow(d.EffectiveLowThreshold(_settings.LowBatteryThreshold));
        Color barColor = ThemeEngine.ResolveBatteryColor(d, _settings, ThemeEngine.AccentColor, ThemeEngine.IsDark);

        var cardBorder = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 11, 12, 11),
            Margin = new Thickness(0, 0, 0, 9),
            Background = (Brush)FindResource("Card.Fill"),
            BorderThickness = new Thickness(highlightForTour ? 1.8 : 1),
            BorderBrush = highlightForTour
                ? (Brush)FindResource("Accent")
                : isLow
                    ? new SolidColorBrush(ColorMath.WithAlpha(barColor, 115))
                    : (Brush)FindResource("Card.Stroke"),
            Opacity = d.IsStaleCache ? 0.68 : 1.0,
        };

        if (highlightForTour)
        {
            var pulseBrush = new SolidColorBrush(ThemeEngine.AccentColor);
            cardBorder.BorderBrush = pulseBrush;
            pulseBrush.BeginAnimation(Brush.OpacityProperty, new DoubleAnimation(0.35, 1.0, TimeSpan.FromMilliseconds(750))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            });
        }

        var root = new StackPanel();
        cardBorder.Child = root;

        // Clickable header region toggles sparkline + quick editor
        var headerArea = new Grid
        {
            Cursor = Cursors.Hand,
            Background = Brushes.Transparent,
            ToolTip = L.T("tooltip.cardExpand"),
        };
        headerArea.MouseLeftButtonUp += (_, e) =>
        {
            _expandedKey = expanded ? null : d.CanonicalKey;
            _justExpandedKey = _expandedKey;
            RenderCards();
            e.Handled = true;
        };

        headerArea.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerArea.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerArea.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Device Icon Tile
        var tile = new Border
        {
            Width = 36,
            Height = 36,
            CornerRadius = new CornerRadius(9),
            Margin = new Thickness(0, 0, 11, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(ColorMath.WithAlpha(barColor, d.IsStaleCache ? (byte)22 : (byte)36)),
            BorderBrush = new SolidColorBrush(ColorMath.WithAlpha(barColor, d.IsStaleCache ? (byte)45 : (byte)75)),
            BorderThickness = new Thickness(1),
            Child = DeviceIcons.CreateDeviceIcon(d.Kind, 18, (Brush)FindResource("Text.Primary")),
        };
        Grid.SetColumn(tile, 0);
        headerArea.Children.Add(tile);

        // Name + Meta row (use Grid instead of horizontal StackPanel so TextTrimming actually truncates)
        var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var titleRow = new Grid();
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (d.IsPinned)
        {
            var star = new TextBlock
            {
                Text = "★ ",
                FontSize = 11.5,
                Foreground = (Brush)FindResource("Accent.Text"),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(star, 0);
            titleRow.Children.Add(star);
        }
        var nameBlock = new TextBlock
        {
            Text = d.DisplayName,
            FontSize = 13.5,
            FontWeight = FontWeights.Medium,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = (Brush)FindResource("Text.Primary"),
        };
        Grid.SetColumn(nameBlock, 1);
        titleRow.Children.Add(nameBlock);
        infoStack.Children.Add(titleRow);

        var samples = history.GetLast24Hours(d.CanonicalKey, now);
        var eta = !d.IsStaleCache ? EtaCalculator.Estimate(samples, now) : null;
        infoStack.Children.Add(BuildMetaRow(d, barColor, eta, now));

        Grid.SetColumn(infoStack, 1);
        headerArea.Children.Add(infoStack);

        // Percentage / Level Readout (strictly omitted for offline/disconnected devices so stale percentages never linger)
        if (!d.IsStaleCache)
        {
            var pctPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
            };
            if (d.Reading.Percent.HasValue)
            {
                pctPanel.Children.Add(new TextBlock
                {
                    Text = d.Reading.Percent.Value.ToString(),
                    FontSize = 19,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = isLow ? new SolidColorBrush(barColor) : (Brush)FindResource("Text.Primary"),
                });
                pctPanel.Children.Add(new TextBlock
                {
                    Text = "%",
                    FontSize = 12,
                    Margin = new Thickness(1, 5, 0, 0),
                    Foreground = (Brush)FindResource("Text.Tertiary"),
                });
            }
            else if (d.Reading.Coarse.HasValue)
            {
                pctPanel.Children.Add(new TextBlock
                {
                    Text = L.CoarseLabel(d.Reading.Coarse.Value),
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = isLow ? new SolidColorBrush(barColor) : (Brush)FindResource("Text.Primary"),
                });
            }
            else if (d.Reading.Kind == ReadingKind.WiredNoBattery)
            {
                pctPanel.Children.Add(new TextBlock
                {
                    Text = d.SecondaryNote ?? L.T("status.wired"),
                    FontSize = 13,
                    FontWeight = FontWeights.Medium,
                    Foreground = (Brush)FindResource("Text.Secondary"),
                });
            }
            Grid.SetColumn(pctPanel, 2);
            headerArea.Children.Add(pctPanel);
        }

        root.Children.Add(headerArea);

        // Battery Progress Bar (6px height preserved, luminous left-white-to-color gradient + charging shimmer)
        if (ShouldShowBatteryBar(d))
        {
            root.Children.Add(BuildBatteryBar(d, barColor));
        }

        // Expandable 24h Sparkline + Quick Per-Device Personalization
        if (expanded)
        {
            var details = BuildExpandedDetails(d, samples, barColor);
            if (string.Equals(_justExpandedKey, d.CanonicalKey, StringComparison.OrdinalIgnoreCase) && details is FrameworkElement fe)
                AnimateEntrance(fe, offsetY: -6, durationMs: 165);
            root.Children.Add(details);
        }

        cardBorder.ContextMenu = BuildCardContextMenu(d);
        cardBorder.MouseEnter += (_, _) => cardBorder.Background = (Brush)FindResource("Card.FillHover");
        cardBorder.MouseLeave += (_, _) => cardBorder.Background = (Brush)FindResource("Card.Fill");

        return cardBorder;
    }

    private UIElement BuildBatteryBar(MergedDevice d, Color barColor)
    {
        var barTrack = new Grid { Height = 6, Margin = new Thickness(0, 10, 0, 0) };
        barTrack.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(3),
            Background = (Brush)FindResource("Level.Track"),
        });

        double frac = Math.Clamp(d.Reading.DisplayFractionPercent() / 100.0, 0.04, 1.0);
        Brush fillBrush = d.IsStaleCache
            ? new SolidColorBrush(barColor)
            : ThemeEngine.CreateBatteryBarBrush(barColor);

        var fillGrid = new Grid();
        fillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(frac, GridUnitType.Star) });
        fillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, 1.0 - frac), GridUnitType.Star) });

        var fillBar = new Border
        {
            CornerRadius = new CornerRadius(3),
            Background = fillBrush,
            ClipToBounds = true,
        };

        // Smooth left-to-right luminous shimmer sweep while actively charging (runs on compositor Transform).
        if (d.Reading.IsCharging && !d.Reading.IsFull && !d.IsStaleCache)
        {
            var shimmerTranslate = new TranslateTransform { X = -0.65 };
            var shimmerBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 0),
                RelativeTransform = shimmerTranslate,
            };
            shimmerBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.0));
            shimmerBrush.GradientStops.Add(new GradientStop(Color.FromArgb(165, 255, 255, 255), 0.5));
            shimmerBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0));

            fillBar.Child = new Rectangle { Fill = shimmerBrush, RadiusX = 3, RadiusY = 3 };

            var sweep = new DoubleAnimation(-0.75, 1.35, TimeSpan.FromMilliseconds(1650))
            {
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            shimmerTranslate.BeginAnimation(TranslateTransform.XProperty, sweep);
        }

        Grid.SetColumn(fillBar, 0);
        fillGrid.Children.Add(fillBar);
        barTrack.Children.Add(fillGrid);
        return barTrack;
    }

    private ContextMenu BuildCardContextMenu(MergedDevice d)
    {
        var menu = new ContextMenu
        {
            Style = (Style)FindResource("FluentContextMenu"),
        };
        menu.Opened += (_, _) => { _suppressDeactivate = true; _hasOpenPopup = true; };
        menu.Closed += (_, _) =>
        {
            _suppressDeactivate = false;
            _hasOpenPopup = false;
            if (_cardsDirty && IsVisible) Dispatcher.BeginInvoke(() => RenderCards());
        };

        var itemStyle = (Style)FindResource("FluentMenuItem");

        var miPin = new MenuItem { Header = d.IsPinned ? L.T("action.unpin") : L.T("action.pin"), Style = itemStyle };
        miPin.Click += (_, _) =>
        {
            var ov = GetOrCreateOverride(d.CanonicalKey);
            ov.Pinned = !ov.Pinned;
            _settings.Save();
            DeviceSettingsChanged?.Invoke();
        };

        var miRename = new MenuItem { Header = L.T("action.rename"), Style = itemStyle };
        miRename.Click += (_, _) =>
        {
            _expandedKey = d.CanonicalKey;
            _justExpandedKey = d.CanonicalKey;
            _pendingFocusRenameKey = d.CanonicalKey;
            RenderCards();
        };

        var miHide = new MenuItem { Header = L.T("action.hide"), Style = itemStyle };
        miHide.Click += (_, _) =>
        {
            if (string.Equals(_expandedKey, d.CanonicalKey, StringComparison.OrdinalIgnoreCase))
                _expandedKey = null;
            DeviceHidden?.Invoke(d.CanonicalKey);
        };

        var miRefresh = new MenuItem { Header = L.T("action.refresh"), Style = itemStyle };
        miRefresh.Click += (_, _) => RefreshRequested?.Invoke();

        menu.Items.Add(miPin);
        menu.Items.Add(miRename);
        menu.Items.Add(miHide);
        menu.Items.Add(new Separator { Style = (Style)FindResource("FluentMenuSeparator") });
        menu.Items.Add(miRefresh);
        return menu;
    }

    private UIElement BuildMetaRow(MergedDevice d, Color barColor, EtaResult? eta, DateTime now)
    {
        bool usePill = string.Equals(_settings.BadgeStyle, "pill", StringComparison.OrdinalIgnoreCase);
        string connText = L.ConnectionLabel(d.Reading.Connection);
        string? statusText = GetMeaningfulStatus(d, now);
        bool isChargingActive = !d.IsStaleCache && d.Reading.IsCharging && !d.Reading.IsFull;
        bool showLiveBadge = ShouldShowLiveBadge(d) && string.IsNullOrEmpty(statusText);
        string? etaText = eta is not null ? L.FormatEta(eta) : null;

        var wrap = new WrapPanel { Margin = new Thickness(0, 4, 0, 0), VerticalAlignment = VerticalAlignment.Center };

        if (usePill)
        {
            wrap.Children.Add(BuildPill(connText, DeviceIcons.CreateConnectionIcon(d.Reading.Connection, 10, (Brush)FindResource("Text.Secondary")),
                isChargingActive ? ColorMath.WithAlpha(barColor, 90) : (Color?)null));

            if (!string.IsNullOrEmpty(statusText))
            {
                UIElement statusIcon = isChargingActive
                    ? DeviceIcons.CreateChargingBoltIcon(10, new SolidColorBrush(barColor))
                    : new Ellipse { Width = 6, Height = 6, Fill = new SolidColorBrush(barColor), Margin = new Thickness(0, 0, 5, 0) };
                wrap.Children.Add(BuildPill(statusText, statusIcon, ColorMath.WithAlpha(barColor, 95)));
            }
            else if (showLiveBadge)
            {
                var liveDot = new Ellipse
                {
                    Width = 6,
                    Height = 6,
                    Fill = new SolidColorBrush(ThemeEngine.AccentColor),
                    Margin = new Thickness(0, 0, 5, 0),
                };
                wrap.Children.Add(BuildPill(L.T("status.live"), liveDot, ColorMath.WithAlpha(ThemeEngine.AccentColor, 80)));
            }

            if (!string.IsNullOrEmpty(etaText))
            {
                wrap.Children.Add(new TextBlock
                {
                    Text = etaText,
                    FontSize = 11.5,
                    Margin = new Thickness(2, 2, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = (Brush)FindResource("Text.Tertiary"),
                });
            }
        }
        else
        {
            var parts = new List<string> { connText };
            if (!string.IsNullOrEmpty(statusText))
                parts.Add(isChargingActive ? $"⚡ {statusText}" : statusText);
            else if (showLiveBadge)
                parts.Add(L.T("status.live"));
            if (!string.IsNullOrEmpty(etaText)) parts.Add(etaText);
            wrap.Children.Add(new TextBlock
            {
                Text = string.Join(" · ", parts),
                FontSize = 12,
                Foreground = (Brush)FindResource("Text.Tertiary"),
            });
        }

        return wrap;
    }

    private Border BuildPill(string text, UIElement? icon, Color? accentBorder)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (icon is not null)
        {
            if (icon is FrameworkElement fe && fe.Margin == new Thickness(0))
                fe.Margin = new Thickness(0, 0, 5, 0);
            row.Children.Add(icon);
        }
        row.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 11.5,
            FontWeight = FontWeights.Medium,
            Foreground = (Brush)FindResource("Text.Secondary"),
            VerticalAlignment = VerticalAlignment.Center,
        });

        return new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 2.5, 9, 2.5),
            Margin = new Thickness(0, 0, 6, 2),
            Background = (Brush)FindResource("Badge.Fill"),
            BorderBrush = accentBorder.HasValue ? new SolidColorBrush(accentBorder.Value) : (Brush)FindResource("Badge.Stroke"),
            BorderThickness = new Thickness(1),
            Child = row,
        };
    }

    internal static bool ShouldShowLiveBadge(MergedDevice d) =>
        d.IsConnected && !d.IsStaleCache && d.IsLive;

    internal static bool ShouldShowBatteryBar(MergedDevice d) =>
        !d.IsStaleCache && d.Reading.HasLevel;

    internal static string? FormatReadoutSummary(MergedDevice d)
    {
        if (d.IsStaleCache) return null;
        if (d.Reading.Percent.HasValue) return L.FormatPercent(d.Reading.Percent.Value);
        if (d.Reading.Coarse.HasValue) return L.CoarseLabel(d.Reading.Coarse.Value);
        if (d.Reading.Kind == ReadingKind.WiredNoBattery) return d.SecondaryNote ?? L.T("status.wired");
        return null;
    }

    private string? GetMeaningfulStatus(MergedDevice d, DateTime now)
    {
        if (d.IsStaleCache)
        {
            if (d.LastSeenUtc > DateTime.MinValue)
                return $"{L.T("status.offline")} · {L.FormatAge(now - d.LastSeenUtc)}";
            return L.T("panel.offlineStandby");
        }
        if (d.Reading.IsFull)
            return L.T("status.full");
        if (d.Reading.IsCharging)
            return L.T("status.charging");
        if (d.Reading.IsLow(d.EffectiveLowThreshold(_settings.LowBatteryThreshold)))
            return L.T("status.low");
        return null;
    }

    private UIElement BuildExpandedDetails(MergedDevice d, IReadOnlyList<HistorySample> samples, Color barColor)
    {
        var container = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        container.Children.Add(new Border { Height = 1, Background = (Brush)FindResource("Divider"), Margin = new Thickness(0, 0, 0, 8) });

        // 24h Sparkline (live exact % devices, or offline devices that still have recent 24h samples)
        if ((!d.IsStaleCache && d.Reading.Percent.HasValue) || samples.Count >= 2)
        {
            container.Children.Add(new TextBlock
            {
                Text = L.T("history.title"),
                FontSize = 12,
                Foreground = (Brush)FindResource("Text.Tertiary"),
                Margin = new Thickness(0, 0, 0, 4),
            });

            if (samples.Count >= 2)
            {
                container.Children.Add(new SparklineControl
                {
                    Samples = samples,
                    StrokeColor = barColor,
                    Height = 68,
                    Margin = new Thickness(0, 0, 0, 8),
                });
            }
            else
            {
                container.Children.Add(new TextBlock
                {
                    Text = L.T("history.empty"),
                    FontSize = 11.5,
                    Margin = new Thickness(0, 2, 0, 10),
                    Foreground = (Brush)FindResource("Text.Tertiary"),
                });
            }
        }

        // Rename Row
        var renameGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        renameGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        renameGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var nameBox = new TextBox
        {
            Text = d.DisplayName,
            FontSize = 12,
            Style = (Style)FindResource("RoundedTextBox"),
        };

        if (string.Equals(_pendingFocusRenameKey, d.CanonicalKey, StringComparison.OrdinalIgnoreCase))
        {
            _pendingFocusRenameKey = null;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
            {
                nameBox.Focus();
                nameBox.SelectAll();
            });
        }

        void CommitRename()
        {
            var ov = GetOrCreateOverride(d.CanonicalKey);
            string trimmed = nameBox.Text.Trim();
            ov.CustomName = string.IsNullOrEmpty(trimmed) || trimmed.Equals(d.DefaultName, StringComparison.OrdinalIgnoreCase)
                ? null
                : trimmed;
            _settings.Save();
            Keyboard.ClearFocus();
            DeviceSettingsChanged?.Invoke();
        }

        nameBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                CommitRename();
                e.Handled = true;
            }
        };

        var saveNameBtn = new Button
        {
            Content = L.T("action.save"),
            Style = (Style)FindResource("SmallActionBtn"),
            Margin = new Thickness(6, 0, 0, 0),
        };
        saveNameBtn.Click += (_, _) => CommitRename();

        Grid.SetColumn(nameBox, 0);
        Grid.SetColumn(saveNameBtn, 1);
        renameGrid.Children.Add(nameBox);
        renameGrid.Children.Add(saveNameBtn);
        container.Children.Add(renameGrid);

        // Quick Actions Row: WrapPanel prevents collisions across all 7 languages (TR/DE/ES/FR/PT/RU/EN).
        var actionsRow = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        var thresholdCombo = new ComboBox
        {
            FontSize = 12,
            MinWidth = 118,
            Margin = new Thickness(0, 0, 6, 4),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = L.T("panel.lowAlertLabel"),
            Style = (Style)FindResource("FluentComboBox"),
        };
        thresholdCombo.DropDownOpened += (_, _) => { _suppressDeactivate = true; _hasOpenPopup = true; };
        thresholdCombo.DropDownClosed += (_, _) =>
        {
            _suppressDeactivate = false;
            _hasOpenPopup = false;
            if (_cardsDirty && IsVisible) Dispatcher.BeginInvoke(() => RenderCards());
        };

        var choices = new (int? Val, string Label)[]
        {
            (null, L.F("panel.useGlobal", _settings.LowBatteryThreshold)),
            (5, L.FormatPercent(5)),
            (10, L.FormatPercent(10)),
            (15, L.FormatPercent(15)),
            (20, L.FormatPercent(20)),
            (25, L.FormatPercent(25)),
            (30, L.FormatPercent(30)),
            (40, L.FormatPercent(40)),
            (50, L.FormatPercent(50)),
        };
        int selectedIdx = 0;
        for (int i = 0; i < choices.Length; i++)
        {
            thresholdCombo.Items.Add(choices[i].Label);
            if (choices[i].Val == d.CustomLowThreshold) selectedIdx = i;
        }
        thresholdCombo.SelectedIndex = selectedIdx;
        thresholdCombo.SelectionChanged += (_, _) =>
        {
            if (thresholdCombo.SelectedIndex < 0) return;
            var ov = GetOrCreateOverride(d.CanonicalKey);
            ov.LowBatteryThreshold = choices[thresholdCombo.SelectedIndex].Val;
            _settings.Save();
            DeviceSettingsChanged?.Invoke();
        };
        actionsRow.Children.Add(thresholdCombo);

        var pinBtn = new Button
        {
            Content = d.IsPinned ? L.T("action.unpin") : L.T("action.pin"),
            Style = (Style)FindResource("SmallActionBtn"),
            Margin = new Thickness(0, 0, 6, 4),
        };
        pinBtn.Click += (_, _) =>
        {
            var ov = GetOrCreateOverride(d.CanonicalKey);
            ov.Pinned = !ov.Pinned;
            _settings.Save();
            DeviceSettingsChanged?.Invoke();
        };
        actionsRow.Children.Add(pinBtn);

        var hideBtn = new Button
        {
            Content = L.T("action.hide"),
            Style = (Style)FindResource("SmallActionBtn"),
            Margin = new Thickness(0, 0, 0, 4),
        };
        hideBtn.Click += (_, _) =>
        {
            _expandedKey = null;
            DeviceHidden?.Invoke(d.CanonicalKey);
        };
        actionsRow.Children.Add(hideBtn);

        container.Children.Add(actionsRow);
        return container;
    }

    private DeviceOverride GetOrCreateOverride(string canonicalKey)
    {
        lock (_settings.SyncLock)
        {
            if (!_settings.Devices.TryGetValue(canonicalKey, out var ov) || ov is null)
            {
                ov = new DeviceOverride();
                _settings.Devices[canonicalKey] = ov;
            }
            return ov;
        }
    }

    private void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        var spin = new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(460))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        RefreshSpin.BeginAnimation(RotateTransform.AngleProperty, spin);
        if (!_tourMode)
            RefreshRequested?.Invoke();
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        if (_tourMode) return;
        HideFlyout();
        SettingsRequested?.Invoke();
    }

    private void OnUpdateInstallClick(object sender, RoutedEventArgs e)
    {
        if (_availableUpdate is not null)
            UpdateInstallRequested?.Invoke(_availableUpdate);
    }

    private void OnUpdateDismissClick(object sender, RoutedEventArgs e)
    {
        _updateDismissed = true;
        UpdateBanner.Visibility = Visibility.Collapsed;
    }
}
