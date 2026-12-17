using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using SoGs.Core;

namespace SoGs.Ui;

public partial class WidgetWindow : Window
{
    private readonly Settings _settings;
    private IReadOnlyList<MergedDevice> _devices = Array.Empty<MergedDevice>();
    private IReadOnlyList<MergedDevice>? _tourDevices;
    private DateTime? _lastReadUtc;
    private BlurUnderlay? _blur;
    private IntPtr _hwnd;
    private bool _expanded;
    private bool _revealed;
    private bool _fullscreenHidden;
    private bool _dragging;
    private bool _showingToast;
    private bool _temporaryToastOnly;
    private bool _tourDemoActive;
    private bool _wasHandleOnly = true;
    private bool _wasExpanded;
    private bool _animatingOut;
    private int _animSeq;
    private System.Drawing.Point _dragStartCursorPhys;
    private NativeWindow.RectPx _dragStartWinRectPhys;
    private readonly Action _onThemeChanged;

    // Deliberate 2-stage hover timings: Stage 1 compact rings hold 680ms before Stage 2 full card opens.
    private readonly DispatcherTimer _expandDelay = new() { Interval = TimeSpan.FromMilliseconds(680) };
    private readonly DispatcherTimer _collapseDelay = new() { Interval = TimeSpan.FromMilliseconds(460) };
    private readonly DispatcherTimer _fullscreenPoll = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(3.4) };

    public event Action? OpenPanelRequested;
    public event Action? RefreshRequested;
    public event Action? ExpandedHoverTriggered;
    public event Action? PositionChanged;

    public IntPtr WindowHandle => _hwnd;
    public bool CanShowWidgetNotice => !_fullscreenHidden && !FullscreenDetector.IsFullscreenActive(_hwnd, default, _hwnd);

    public WidgetWindow(Settings settings)
    {
        _settings = settings;
        InitializeComponent();

        _expandDelay.Tick += (_, _) =>
        {
            _expandDelay.Stop();
            if (IsMouseOver && !_expanded && !_showingToast && !_dragging)
            {
                _expanded = true;
                RenderState();
                ExpandedHoverTriggered?.Invoke();
            }
        };
        _collapseDelay.Tick += (_, _) =>
        {
            _collapseDelay.Stop();
            if (!IsMouseOver && !_dragging && !_showingToast)
            {
                if (_settings.WidgetAutoHide && _revealed)
                {
                    AnimateCollapseToHandle();
                }
                else if (_expanded)
                {
                    _expanded = false;
                    RenderState();
                }
            }
        };
        _fullscreenPoll.Tick += (_, _) => CheckFullscreen();
        _noticeTimer.Tick += (_, _) =>
        {
            _noticeTimer.Stop();
            DismissToastAnimated();
        };

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            NativeWindow.ApplyToolWindowStyle(this, noActivate: true);
            HwndSource.FromHwnd(_hwnd)?.AddHook((IntPtr _, int msg, IntPtr _, IntPtr _, ref bool handled) =>
            {
                if (msg == NativeWindow.WM_MOUSEACTIVATE)
                {
                    handled = true;
                    return NativeWindow.MA_NOACTIVATE;
                }
                return IntPtr.Zero;
            });
            _blur = BlurUnderlay.Attach(this);
            SyncChrome();
            Place();
            _fullscreenPoll.Start();
        };
        SizeChanged += (_, _) => { if (!_dragging) Place(); _blur?.Sync(); };
        DpiChanged += (_, _) => { if (!_dragging) Place(); SyncChrome(); };
        CardBorder.LostMouseCapture += (_, _) => { if (_dragging) FinishDrag(); };
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        _onThemeChanged = () =>
        {
            if (Dispatcher.HasShutdownStarted) return;
            Dispatcher.BeginInvoke(RefreshVisuals);
        };
        ThemeEngine.Changed += _onThemeChanged;
        Closed += (_, _) =>
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            ThemeEngine.Changed -= _onThemeChanged;
            _fullscreenPoll.Stop();
            _expandDelay.Stop();
            _collapseDelay.Stop();
            _noticeTimer.Stop();
        };

        MouseEnter += (_, _) =>
        {
            _collapseDelay.Stop();
            if (_showingToast)
            {
                _noticeTimer.Stop();
                return;
            }

            // Cancel any in-flight slide-back collapse cleanly so hover never catches a half-faded card.
            if (_animatingOut)
            {
                _animSeq++;
                _animatingOut = false;
                CardBorder.BeginAnimation(OpacityProperty, null);
                CardTranslate.BeginAnimation(TranslateTransform.XProperty, null);
                CardBorder.Opacity = 1;
                CardTranslate.X = 0;
                SyncChrome();
            }

            if (_settings.WidgetAutoHide && !_revealed)
            {
                _animSeq++;
                _revealed = true;
                _expanded = false;
                RenderState();
            }
            if (!_expanded)
                _expandDelay.Start();
        };
        MouseLeave += (_, _) =>
        {
            _expandDelay.Stop();
            if (_showingToast)
            {
                _noticeTimer.Interval = TimeSpan.FromMilliseconds(1200);
                _noticeTimer.Start();
                return;
            }
            if (!_dragging)
                _collapseDelay.Start();
        };

        RefreshVisuals();
    }

    public void UpdateDevices(IReadOnlyList<MergedDevice> devices, DateTime? lastReadUtc = null)
    {
        _devices = devices;
        if (lastReadUtc.HasValue) _lastReadUtc = lastReadUtc;
        // Skip visual tree rebuilds when widget is completely hidden and not displaying a toast/demo.
        if (!_settings.WidgetEnabled && !_showingToast && !_tourDemoActive) return;
        if (Dispatcher.CheckAccess()) RenderState();
        else Dispatcher.Invoke(RenderState);
    }

    public void SetTourDemoMode(bool active, IReadOnlyList<MergedDevice>? demoDevices = null)
    {
        _tourDemoActive = active;
        _tourDevices = active ? demoDevices : null;
        if (active)
        {
            _showingToast = false;
            _temporaryToastOnly = false;
            _revealed = true;
            _expanded = false;
            RefreshVisuals();
            if (!IsVisible) Show();
            Place();
            SyncChrome();
        }
        else
        {
            ApplySettingsAndVisibility();
        }
    }

    public void ApplySettingsAndVisibility()
    {
        if (_tourDemoActive) return;

        if (!_settings.WidgetEnabled)
        {
            if (!_temporaryToastOnly)
            {
                Hide();
                _blur?.Sync();
            }
            return;
        }

        _fullscreenHidden = FullscreenDetector.IsFullscreenActive(_hwnd, default, _hwnd);
        if (_fullscreenHidden)
        {
            Hide();
            _blur?.Sync();
            return;
        }

        _temporaryToastOnly = false;
        RefreshVisuals();
        if (!IsVisible) Show();
        Place();
        SyncChrome();
    }

    public void RefreshVisuals()
    {
        WidgetLogoSlot.Content = Logos.Create(_settings.Logo, 15, ThemeEngine.AccentColor);
        WidgetRefreshBtn.ToolTip = L.T("tooltip.refresh");
        WidgetDragHeader.ToolTip = L.T("tooltip.widgetDrag");
        OpenPanelBtnText.Text = L.T("action.openPanel");
        OpenPanelBtn.ToolTip = L.T("tooltip.openPanel");
        UpdateHandleAppearance();
        SyncChrome();
        RenderState();
    }

    public void UpdateHandleAppearance()
    {
        Color handleColor = ThemeEngine.ResolveHandleColor(_settings);
        AutoHideHandle.Background = new SolidColorBrush(handleColor);
    }

    /// <summary>
    /// Displays a sleek single-row compact horizontal toast card at the screen edge (no stacked rail beneath)
    /// that glides out smoothly, holds ~3.4s, and glides gracefully back into the edge.
    /// </summary>
    public void ShowToast(AppNotice notice)
    {
        if (!notice.IsPreview && !CanShowWidgetNotice) return;

        Dispatcher.Invoke(() =>
        {
            _animSeq++;
            _expandDelay.Stop();
            _collapseDelay.Stop();

            _temporaryToastOnly = !_settings.WidgetEnabled;
            _showingToast = true;

            Color ringCol = notice.Kind switch
            {
                NoticeKind.LowBattery => ThemeEngine.IsDark ? Color.FromRgb(0xFF, 0x54, 0x66) : Color.FromRgb(0xC4, 0x2B, 0x1C),
                NoticeKind.FullCharge => ThemeEngine.IsDark ? Color.FromRgb(0x9E, 0xE3, 0x6B) : Color.FromRgb(0x3B, 0x7A, 0x1E),
                NoticeKind.Disconnected => ThemeEngine.IsDark ? Color.FromArgb(165, 195, 195, 208) : Color.FromArgb(165, 95, 95, 110),
                _ => ThemeEngine.AccentColor,
            };

            ToastCard.BorderBrush = new SolidColorBrush(ColorMath.WithAlpha(ringCol, 120));
            ToastRingHost.Children.Clear();
            ToastRingHost.Children.Add(new RingArc
            {
                Fraction = notice.Percent.HasValue ? Math.Clamp(notice.Percent.Value / 100.0, 0.06, 1.0) : 0.0,
                RingColor = ringCol,
                StrokeWidth = 2.5,
            });
            var icon = DeviceIcons.CreateDeviceIcon(notice.DeviceKind, 14, (Brush)FindResource("Text.Primary"));
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            ToastRingHost.Children.Add(icon);

            ToastTitle.Text = notice.Title;
            ToastBody.Text = notice.Body;

            AutoHideHandle.Visibility = Visibility.Collapsed;
            CardBorder.Visibility = Visibility.Collapsed;
            ToastCard.Visibility = Visibility.Visible;

            if (!IsVisible) Show();
            NativeWindow.EnsureTopMostNoActivate(this);
            UpdateLayout();
            Place();
            NativeWindow.ApplyDwmChrome(this, ThemeEngine.IsDark, ThemeEngine.CurrentSurface);

            double edgeShift = IsLeftSide ? -26 : 26;
            double dpiX = VisualTreeHelper.GetDpi(this).DpiScaleX;
            if (ThemeEngine.BlurActive)
                _blur?.AnimateIn(13.0 * dpiX, edgeShift * dpiX, 0, 250);
            else
                _blur?.HideImmediate();

            ToastCard.BeginAnimation(OpacityProperty, null);
            ToastTranslate.BeginAnimation(TranslateTransform.XProperty, null);
            ToastCard.Opacity = 0;
            ToastTranslate.X = edgeShift;
            ToastCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = UiMotion.EaseOut });
            ToastTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(edgeShift, 0, TimeSpan.FromMilliseconds(255)) { EasingFunction = UiMotion.QuintOut });

            _noticeTimer.Stop();
            _noticeTimer.Interval = TimeSpan.FromSeconds(notice.IsPreview ? 3.4 : 3.6);
            _noticeTimer.Start();
        });
    }

    private void DismissToastAnimated()
    {
        if (!_showingToast) return;
        int seq = ++_animSeq;
        double edgeShift = IsLeftSide ? -24 : 24;

        double dpiX = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (ThemeEngine.BlurActive)
            _blur?.AnimateOut(edgeShift * dpiX, 0, 200);
        else
            _blur?.HideImmediate();

        var fadeOut = new DoubleAnimation(ToastCard.Opacity, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = UiMotion.EaseOut };
        var slideOut = new DoubleAnimation(ToastTranslate.X, edgeShift, TimeSpan.FromMilliseconds(210)) { EasingFunction = UiMotion.EaseOut };
        fadeOut.Completed += (_, _) =>
        {
            if (seq != _animSeq) return;
            _showingToast = false;
            _blur?.HideImmediate();
            ToastCard.BeginAnimation(OpacityProperty, null);
            ToastTranslate.BeginAnimation(TranslateTransform.XProperty, null);
            ToastCard.Visibility = Visibility.Collapsed;
            ToastCard.Opacity = 1;
            ToastTranslate.X = 0;

            if (_temporaryToastOnly)
            {
                _temporaryToastOnly = false;
                Hide();
                return;
            }

            if (!IsMouseOver && _settings.WidgetAutoHide)
            {
                _revealed = false;
                _expanded = false;
            }
            RenderState();
        };

        ToastCard.BeginAnimation(OpacityProperty, fadeOut);
        ToastTranslate.BeginAnimation(TranslateTransform.XProperty, slideOut);
    }

    private void AnimateCollapseToHandle()
    {
        int seq = ++_animSeq;
        _animatingOut = true;
        double edgeShift = IsLeftSide ? -18 : 18;

        double dpiX = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (ThemeEngine.BlurActive)
            _blur?.AnimateOut(edgeShift * dpiX, 0, 190);
        else
            _blur?.HideImmediate();

        var fadeOut = new DoubleAnimation(CardBorder.Opacity, 0, TimeSpan.FromMilliseconds(185)) { EasingFunction = UiMotion.EaseOut };
        var slideOut = new DoubleAnimation(CardTranslate.X, edgeShift, TimeSpan.FromMilliseconds(195)) { EasingFunction = UiMotion.EaseOut };
        fadeOut.Completed += (_, _) =>
        {
            if (seq != _animSeq) return;
            _animatingOut = false;
            _expanded = false;
            _revealed = false;
            _blur?.HideImmediate();
            CardBorder.BeginAnimation(OpacityProperty, null);
            CardTranslate.BeginAnimation(TranslateTransform.XProperty, null);
            CardBorder.Opacity = 1;
            CardTranslate.X = 0;
            RenderState();
        };
        CardBorder.BeginAnimation(OpacityProperty, fadeOut);
        CardTranslate.BeginAnimation(TranslateTransform.XProperty, slideOut);
    }

    private bool IsLeftSide => string.Equals(_settings.WidgetSide, "left", StringComparison.OrdinalIgnoreCase);

    private void CheckFullscreen()
    {
        if ((!_settings.WidgetEnabled && !_showingToast) || _tourDemoActive) return;
        bool fs = FullscreenDetector.IsFullscreenActive(_hwnd, default, _hwnd);
        if (fs == _fullscreenHidden && !(fs && _showingToast)) return;
        _fullscreenHidden = fs;
        if (fs)
        {
            if (_showingToast)
            {
                _animSeq++;
                _noticeTimer.Stop();
                _showingToast = false;
                _temporaryToastOnly = false;
                ToastCard.BeginAnimation(OpacityProperty, null);
                ToastTranslate.BeginAnimation(TranslateTransform.XProperty, null);
                ToastCard.Visibility = Visibility.Collapsed;
                ToastCard.Opacity = 1;
                ToastTranslate.X = 0;
            }
            _blur?.HideImmediate();
            Hide();
        }
        else if (_settings.WidgetEnabled)
        {
            if (!IsVisible) Show();
            NativeWindow.EnsureTopMostNoActivate(this);
            Place();
            SyncChrome();
        }
    }

    private void RenderState()
    {
        if (_showingToast) return;

        UpdateHandleAppearance();

        bool showHandleOnly = !_tourDemoActive
                              && !_temporaryToastOnly
                              && _settings.WidgetAutoHide
                              && !_revealed;

        ToastCard.Visibility = Visibility.Collapsed;
        AutoHideHandle.Visibility = showHandleOnly ? Visibility.Visible : Visibility.Collapsed;
        CardBorder.Visibility = showHandleOnly ? Visibility.Collapsed : Visibility.Visible;

        if (!showHandleOnly)
        {
            bool showExpanded = _expanded && !_tourDemoActive;
            CollapsedPanel.Visibility = showExpanded ? Visibility.Collapsed : Visibility.Visible;
            ExpandedPanel.Visibility = showExpanded ? Visibility.Visible : Visibility.Collapsed;

            if (showExpanded)
            {
                WidgetLastReadText.Text = _lastReadUtc.HasValue
                    ? L.FormatAge(DateTime.UtcNow - _lastReadUtc.Value)
                    : "";
                BuildExpandedRows();
                if (!_wasExpanded)
                {
                    ExpandedPanel.Opacity = 0;
                    ExpandedPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(210))
                    {
                        EasingFunction = UiMotion.EaseOut,
                    });
                }
            }
            else
            {
                BuildCollapsedRings();
            }

            _wasExpanded = showExpanded;
        }
        else
        {
            _wasExpanded = false;
        }

        UpdateLayout();
        if (!_dragging) Place();

        bool revealAnimate = !showHandleOnly && _wasHandleOnly;
        _wasHandleOnly = showHandleOnly;

        if (revealAnimate)
            AnimateEdgeSlideIn();
        else
            SyncChrome();
    }

    private void AnimateEdgeSlideIn()
    {
        double startX = IsLeftSide ? -18 : 18;
        NativeWindow.ApplyDwmChrome(this, ThemeEngine.IsDark, ThemeEngine.CurrentSurface);
        double dpiX = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (ThemeEngine.BlurActive)
            _blur?.AnimateIn(14.0 * dpiX, startX * dpiX, 0, 240);
        else
            _blur?.HideImmediate();

        CardBorder.BeginAnimation(OpacityProperty, null);
        CardTranslate.BeginAnimation(TranslateTransform.XProperty, null);
        CardBorder.Opacity = 0;
        CardTranslate.X = startX;
        CardBorder.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = UiMotion.EaseOut });
        CardTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(startX, 0, TimeSpan.FromMilliseconds(245)) { EasingFunction = UiMotion.QuintOut });
    }

    private IReadOnlyList<MergedDevice> ActiveDisplayDevices =>
        _tourDemoActive && _tourDevices is not null ? _tourDevices : _devices;

    internal static string? FormatDeviceLevel(MergedDevice d) =>
        d.IsStaleCache
            ? null
            : d.Reading.Percent.HasValue
                ? L.FormatPercent(d.Reading.Percent.Value)
                : d.Reading.Coarse.HasValue
                    ? L.CoarseLabel(d.Reading.Coarse.Value)
                    : L.T("status.wired");

    private void BuildCollapsedRings()
    {
        CollapsedPanel.Children.Clear();
        var items = ActiveDisplayDevices.Where(d => !d.NeedsPermission).Take(6).ToList();
        if (items.Count == 0)
        {
            CollapsedPanel.Children.Add(Logos.Create(_settings.Logo, 22, ThemeEngine.AccentColor));
            return;
        }

        foreach (var d in items)
        {
            Color c = ThemeEngine.ResolveBatteryColor(d, _settings, ThemeEngine.AccentColor, ThemeEngine.IsDark);
            string tipStatus = FormatDeviceLevel(d) ?? L.T("status.offline");
            var cell = new Grid
            {
                Width = 34,
                Height = 34,
                Margin = new Thickness(0, 3, 0, 3),
                Background = Brushes.Transparent,
                ToolTip = $"{d.DisplayName} · {tipStatus}",
            };
            cell.Children.Add(new RingArc
            {
                Fraction = (!d.IsStaleCache && d.Reading.HasLevel) ? d.Reading.DisplayFractionPercent() / 100.0 : 0.0,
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
        var items = ActiveDisplayDevices.Where(d => !d.NeedsPermission).Take(6).ToList();
        if (items.Count == 0)
        {
            ExpandedRows.Children.Add(new TextBlock
            {
                Text = L.T("panel.emptyTitle"),
                FontSize = 11.5,
                Margin = new Thickness(4, 4, 4, 4),
                Foreground = (Brush)FindResource("Text.Tertiary"),
            });
            return;
        }

        foreach (var d in items)
        {
            Color c = ThemeEngine.ResolveBatteryColor(d, _settings, ThemeEngine.AccentColor, ThemeEngine.IsDark);
            bool isLow = !d.IsStaleCache && d.Reading.IsLow(d.EffectiveLowThreshold(_settings.LowBatteryThreshold));

            var row = new DockPanel { Opacity = d.IsStaleCache ? 0.65 : 1.0 };

            var ringCell = new Grid { Width = 30, Height = 30, Margin = new Thickness(0, 0, 9, 0) };
            ringCell.Children.Add(new RingArc
            {
                Fraction = (!d.IsStaleCache && d.Reading.HasLevel) ? d.Reading.DisplayFractionPercent() / 100.0 : 0.0,
                RingColor = c,
                StrokeWidth = 2.4,
            });
            var icon = DeviceIcons.CreateDeviceIcon(d.Kind, 13, (Brush)FindResource("Text.Primary"));
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            ringCell.Children.Add(icon);
            DockPanel.SetDock(ringCell, Dock.Left);
            row.Children.Add(ringCell);

            string? valueLabel = FormatDeviceLevel(d);
            if (!string.IsNullOrEmpty(valueLabel))
            {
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
            }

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
            if (d.Reading.IsCharging && !d.IsStaleCache) sub += " · " + L.T("status.charging");
            else if (d.IsStaleCache)
                sub += " · " + (d.LastSeenUtc > DateTime.MinValue
                    ? $"{L.T("status.offline")} · {L.FormatAge(DateTime.UtcNow - d.LastSeenUtc)}"
                    : L.T("panel.offlineStandby"));
            nameStack.Children.Add(new TextBlock
            {
                Text = sub,
                FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = (Brush)FindResource("Text.Tertiary"),
            });
            row.Children.Add(nameStack);

            // Interactive hover highlight pill + informative tooltip for every device row
            var rowWrap = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(6, 5, 7, 5),
                Margin = new Thickness(0, 0, 0, 3),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = $"{d.DisplayName} · {valueLabel ?? L.T("status.offline")}",
                Child = row,
            };
            rowWrap.MouseEnter += (_, _) => rowWrap.Background = (Brush)FindResource("Card.FillHover");
            rowWrap.MouseLeave += (_, _) => rowWrap.Background = Brushes.Transparent;

            ExpandedRows.Children.Add(rowWrap);
        }
    }

    private void Place()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var monitors = PlacementMath.GetCurrentMonitors(dpi.DpiScaleX, dpi.DpiScaleY);
        double w = ActualWidth > 4 ? ActualWidth : 52;
        double h = ActualHeight > 4 ? ActualHeight : 140;
        double inset = AutoHideHandle.Visibility == Visibility.Visible ? 2 : 6;
        if (_hwnd != IntPtr.Zero)
        {
            var mon = PlacementMath.SelectSavedOrPrimary(monitors, _settings.WidgetMonitor);
            var (xPx, yPx) = PlacementMath.PlaceEdgeWidgetPx(mon, _settings.WidgetSide, _settings.WidgetOffset, w, h, dipEdgeInset: inset);
            NativeWindow.MoveWindowPx(_hwnd, xPx, yPx);
            return;
        }
        var pt = PlacementMath.PlaceEdgeWidget(monitors, _settings.WidgetMonitor, _settings.WidgetSide, _settings.WidgetOffset, w, h, edgeInset: inset);
        Left = pt.X;
        Top = pt.Y;
    }

    private void SyncChrome()
    {
        NativeWindow.ApplyDwmChrome(this, ThemeEngine.IsDark, ThemeEngine.CurrentSurface);
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        bool showBlur = ThemeEngine.BlurActive && (CardBorder.Visibility == Visibility.Visible || ToastCard.Visibility == Visibility.Visible);
        double corner = ToastCard.Visibility == Visibility.Visible ? 13.0 : 14.0;
        _blur?.Update(corner * dpi, showBlur ? 1.0 : 0.0);
    }

    private void OnDisplayChanged(object? sender, EventArgs e)
    {
        if (Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (Dispatcher.HasShutdownStarted) return;
            Place();
            SyncChrome();
        });
    }

    private void OnCardMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_temporaryToastOnly || _tourDemoActive || _showingToast) return;
        if (e.OriginalSource is FrameworkElement fe && fe.TemplatedParent is Button) return;
        _dragging = true;
        _expandDelay.Stop();
        _collapseDelay.Stop();
        _dragStartCursorPhys = System.Windows.Forms.Cursor.Position;
        if (_hwnd != IntPtr.Zero && NativeWindow.GetWindowRect(_hwnd, out var rect))
        {
            _dragStartWinRectPhys = rect;
        }
        else
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            _dragStartWinRectPhys = new NativeWindow.RectPx
            {
                Left = (int)Math.Round(Left * dpi.DpiScaleX),
                Top = (int)Math.Round(Top * dpi.DpiScaleY),
            };
        }
        CardBorder.CaptureMouse();
    }

    private void OnCardMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        var cur = System.Windows.Forms.Cursor.Position;
        int newX = _dragStartWinRectPhys.Left + (cur.X - _dragStartCursorPhys.X);
        int newY = _dragStartWinRectPhys.Top + (cur.Y - _dragStartCursorPhys.Y);
        // Move in physical screen pixels so dragging across mixed-DPI monitor seams never jumps or oscillates.
        if (_hwnd != IntPtr.Zero)
        {
            NativeWindow.MoveWindowPx(_hwnd, newX, newY);
            _blur?.Sync();
        }
    }

    private void OnCardMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        FinishDrag();
    }

    private void FinishDrag()
    {
        if (!_dragging) return;
        _dragging = false;
        if (CardBorder.IsMouseCaptured)
            CardBorder.ReleaseMouseCapture();

        var cur = System.Windows.Forms.Cursor.Position;
        var monitors = PlacementMath.GetCurrentMonitors();
        // Hit-test monitor physical BoundsPx so releasing over a secondary monitor's taskbar keeps it on that display.
        var mon = PlacementMath.SelectMonitorForPointPx(monitors, cur.X, cur.Y);
        if (mon is not null)
        {
            _settings.WidgetMonitor = mon.DeviceName;
            Rect waPx = mon.WorkAreaPx ?? mon.BoundsPx ?? mon.WorkAreaDips;
            double midX = waPx.Left + waPx.Width / 2.0;

            double centerWidgetX = cur.X;
            double winTop = cur.Y;
            double winH = Math.Max(40.0, ActualHeight * mon.DpiScaleY);
            if (_hwnd != IntPtr.Zero && NativeWindow.GetWindowRect(_hwnd, out var rect))
            {
                centerWidgetX = (rect.Left + rect.Right) / 2.0;
                winTop = rect.Top;
                winH = Math.Max(40.0, rect.Bottom - rect.Top);
            }

            _settings.WidgetSide = centerWidgetX < midX ? "left" : "right";
            double maxY = Math.Max(1.0, waPx.Height - winH);
            _settings.WidgetOffset = Math.Clamp((winTop - waPx.Top) / maxY, 0.0, 1.0);
            _settings.Save();
            PositionChanged?.Invoke();
        }
        Place();
        SyncChrome();
    }

    private void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        var spin = new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(480))
        {
            EasingFunction = UiMotion.EaseOut,
        };
        WidgetRefreshSpin.BeginAnimation(RotateTransform.AngleProperty, spin);
        RefreshRequested?.Invoke();
    }

    private void OnOpenPanelClick(object sender, RoutedEventArgs e) => OpenPanelRequested?.Invoke();
}
