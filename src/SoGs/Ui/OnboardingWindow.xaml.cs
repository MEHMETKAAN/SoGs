using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using SoGs.Core;

namespace SoGs.Ui;

public partial class OnboardingWindow : Window
{
    private readonly Settings _settings;
    private readonly Func<IReadOnlyList<MergedDevice>> _devicesProvider;
    private readonly Func<Task> _rescanAsync;
    private BlurUnderlay? _blur;
    private int _step = 1;
    private readonly Action _onThemeChanged;

    /// <summary>
    /// Raised as steps change so App can show/hide the interactive sample panel & edge widget with pulsing highlights.
    /// Parameters: (showDemoOverlays, highlightTarget: "card" | "refresh" | "settings" | null).
    /// </summary>
    public event Action<bool, string?>? TourOverlayChanged;
    public event Action? OpenReportWizardRequested;
    public event Action? TourCompleted;

    public OnboardingWindow(
        Settings settings,
        Func<IReadOnlyList<MergedDevice>> devicesProvider,
        Func<Task> rescanAsync)
    {
        _settings = settings;
        _devicesProvider = devicesProvider;
        _rescanAsync = rescanAsync;
        InitializeComponent();

        SourceInitialized += (_, _) =>
        {
            _blur = BlurUnderlay.Attach(this);
            FitToWorkArea();
            SyncChrome();
        };
        DpiChanged += (_, _) =>
        {
            FitToWorkArea();
            SyncChrome();
        };
        _onThemeChanged = () =>
        {
            if (Dispatcher.HasShutdownStarted) return;
            Dispatcher.BeginInvoke(() =>
            {
                if (Dispatcher.HasShutdownStarted) return;
                ApplyLocalizedStrings();
                SyncChrome();
                if (_step == 2) RenderLiveDeviceCheck();
            });
        };
        ThemeEngine.Changed += _onThemeChanged;
        Closed += (_, _) =>
        {
            ThemeEngine.Changed -= _onThemeChanged;
            if (!_settings.OnboardingCompleted)
            {
                _settings.OnboardingCompleted = true;
                _settings.Save();
            }
            TourOverlayChanged?.Invoke(false, null);
            _blur?.Sync();
            TourCompleted?.Invoke();
        };

        ApplyLocalizedStrings();
        GoToStep(1, animate: false);

        Opacity = 0;
        RootScale.ScaleX = 0.96;
        RootScale.ScaleY = 0.96;
        Loaded += (_, _) =>
        {
            FitToWorkArea();
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(190)) { EasingFunction = ease });
            RootScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1.0, TimeSpan.FromMilliseconds(210)) { EasingFunction = ease });
            RootScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1.0, TimeSpan.FromMilliseconds(210)) { EasingFunction = ease });
        };
    }

    private void FitToWorkArea()
    {
        try
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            var wa = PlacementMath.GetMonitorForCursor(dpi.DpiScaleX, dpi.DpiScaleY).WorkAreaDips;
            if (wa.Height < 200) wa = SystemParameters.WorkArea;
            Height = Math.Min(458, Math.Max(340, wa.Height - 24));
        }
        catch { }
    }

    public void NotifyDevicesUpdated()
    {
        if (Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (_step == 2 && IsLoaded && IsVisible)
                RenderLiveDeviceCheck();
        });
    }

    private void SyncChrome()
    {
        NativeWindow.ApplyDwmChrome(this, ThemeEngine.IsDark, ThemeEngine.CurrentSurface);
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        _blur?.Update(16.0 * dpi, ThemeEngine.BlurActive ? 1.0 : 0.0);
    }

    private void ApplyLocalizedStrings()
    {
        Title = $"SoG's {AppPaths.AppVersion}";
        VersionPillText.Text = $"v{AppPaths.AppVersion}";
        HeroLogoSlot.Content = Logos.Create(_settings.Logo, 30, ThemeEngine.AccentColor);
        WelcomeAccentBar.Background = ThemeEngine.CreateBatteryBarBrush(ThemeEngine.AccentColor);

        SkipBtn.Content = L.T("wizard.skip");
        BackBtn.Content = L.T("wizard.back");

        LblWelcomeTitle.Text = L.T("tour.welcomeTitle");
        LblWelcomeBody.Text = L.T("tour.welcomeBody");
        LblOfflineTitle.Text = L.T("tour.offlineBadgeTitle");
        LblOfflineBody.Text = L.T("tour.offlineBadgeBody");

        LblTipConnectTitle.Text = L.T("tour.tipConnectTitle");
        LblTipConnectBody.Text = L.T("tour.tipConnectBody");
        LblTipReportTitle.Text = L.T("tour.tipReportTitle");
        LblTipReportBody.Text = L.T("tour.tipReportBody");
        RescanBtn.Content = L.T("wizard.rescan");
        OpenReportBtn.Content = L.T("general.reportDevice");

        LblPanelTourTitle.Text = L.T("tour.panelTitle");
        LblPanelTourBody.Text = L.T("tour.panelBody");
        LblPanelTip1.Text = L.T("tour.panelTip1");
        LblPanelTip2.Text = L.T("tour.panelTip2");

        LblReadyTitle.Text = L.T("tour.readyTitle");
        LblReadyBody.Text = L.T("tour.readyBody");
        LblReadyHint.Text = L.T("tour.readyHint");
    }

    private void GoToStep(int step, bool animate = true, bool forward = true)
    {
        _step = step;

        Step1Panel.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        Step2Panel.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        Step3Panel.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;
        Step4Panel.Visibility = step == 4 ? Visibility.Visible : Visibility.Collapsed;

        BackBtn.Visibility = step > 1 ? Visibility.Visible : Visibility.Collapsed;
        SkipBtn.Visibility = step < 4 ? Visibility.Visible : Visibility.Collapsed;

        if (step == 2)
        {
            RenderLiveDeviceCheck();
        }
        else if (step == 1)
        {
            NextBtn.Content = L.T("wizard.next");
        }
        else if (step == 3)
        {
            NextBtn.Content = L.T("wizard.next");
        }
        else
        {
            NextBtn.Content = L.T("wizard.start");
        }

        // Coordinate live sample panel + widget with pulsing accent highlights on steps 3 & 4!
        if (step == 3)
            TourOverlayChanged?.Invoke(true, "panel");
        else if (step == 4)
            TourOverlayChanged?.Invoke(true, "settings");
        else
            TourOverlayChanged?.Invoke(false, null);

        BuildStepDots();

        if (animate)
        {
            double fromX = forward ? 24 : -24;
            StepStage.Opacity = 0;
            StepSlide.X = fromX;
            StepStage.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = UiMotion.EaseOut });
            StepSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(fromX, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = UiMotion.QuintOut });

            StackPanel activePanel = step switch
            {
                1 => Step1Panel,
                2 => Step2Panel,
                3 => Step3Panel,
                _ => Step4Panel,
            };
            UiMotion.StaggerPanelChildren(activePanel, offsetY: 10, stepDelayMs: 42, durationMs: 250);
        }
    }

    private void RenderLiveDeviceCheck()
    {
        FoundDevicesHost.Children.Clear();
        var live = _devicesProvider()
            .Where(d => (d.IsConnected && !d.IsStaleCache) || (d.IsStaleCache && !d.Reading.HasLevel))
            .ToList();

        if (live.Count > 0)
        {
            LblDevicesTitle.Text = L.T("tour.devicesTitleFound");
            LblDevicesBody.Text = L.T("tour.devicesBodyFound");
            EmptyTipsHost.Visibility = Visibility.Collapsed;
            NextBtn.Content = L.T("wizard.next");

            foreach (var d in live.Take(4))
            {
                var row = new DockPanel();
                string rightText = d.NeedsPermission
                    ? L.T("panel.permissionAllow")
                    : d.IsStaleCache
                        ? L.T("panel.offlineStandby")
                        : d.Reading.Percent.HasValue
                            ? L.FormatPercent(d.Reading.Percent.Value)
                            : d.Reading.Coarse.HasValue ? L.CoarseLabel(d.Reading.Coarse.Value) : L.T("status.wired");

                var rightTb = new TextBlock
                {
                    Text = rightText,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource("Accent.Text"),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                DockPanel.SetDock(rightTb, Dock.Right);
                row.Children.Add(rightTb);

                var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                left.Children.Add(DeviceIcons.CreateDeviceIcon(d.Kind, 16, (Brush)FindResource("Text.Primary")));
                left.Children.Add(new TextBlock
                {
                    Text = d.DisplayName,
                    Margin = new Thickness(9, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = (Brush)FindResource("Text.Primary"),
                });
                row.Children.Add(left);

                FoundDevicesHost.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(11, 8, 11, 8),
                    Margin = new Thickness(0, 0, 0, 7),
                    Background = (Brush)FindResource("Card.Fill"),
                    BorderBrush = (Brush)FindResource("Card.Stroke"),
                    BorderThickness = new Thickness(1),
                    Child = row,
                });
            }
        }
        else
        {
            LblDevicesTitle.Text = L.T("tour.devicesTitleEmpty");
            LblDevicesBody.Text = L.T("tour.devicesBodyEmpty");
            EmptyTipsHost.Visibility = Visibility.Visible;
            NextBtn.Content = L.T("tour.continueWithout");
        }
    }

    private void BuildStepDots()
    {
        StepDotsHost.Children.Clear();
        for (int i = 1; i <= 4; i++)
        {
            bool active = i == _step;
            StepDotsHost.Children.Add(new Border
            {
                Width = active ? 22 : 7,
                Height = 7,
                CornerRadius = new CornerRadius(3.5),
                Margin = new Thickness(0, 0, 6, 0),
                Background = active ? (Brush)FindResource("Accent") : (Brush)FindResource("Badge.Stroke"),
            });
        }
    }

    private async void OnRescanClick(object sender, RoutedEventArgs e)
    {
        RescanBtn.IsEnabled = false;
        try
        {
            await _rescanAsync();
            // Guard against stale async completion overwriting Step 3/4 button copy if user clicked Next.
            if (_step == 2 && IsLoaded)
                RenderLiveDeviceCheck();
        }
        finally
        {
            RescanBtn.IsEnabled = true;
        }
    }

    private void OnOpenReportClick(object sender, RoutedEventArgs e) => OpenReportWizardRequested?.Invoke();

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        if (_step > 1) GoToStep(_step - 1, animate: true, forward: false);
    }

    private void OnNextClick(object sender, RoutedEventArgs e)
    {
        if (_step < 4)
        {
            GoToStep(_step + 1, animate: true, forward: true);
        }
        else
        {
            CompleteAndClose();
        }
    }

    private void OnSkipClick(object sender, RoutedEventArgs e) => CompleteAndClose();

    private void CompleteAndClose()
    {
        _settings.OnboardingCompleted = true;
        _settings.Save();
        Close();
    }

    private void OnDragWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }
}
