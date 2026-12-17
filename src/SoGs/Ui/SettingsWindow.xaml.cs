using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using SoGs.Core;

namespace SoGs.Ui;

public partial class SettingsWindow : Window
{
    private readonly Settings _settings;
    private BlurUnderlay? _blur;
    private bool _loading;
    private bool _suppressFullRebuild;
    private bool _recordingHotkey;
    private bool _showingAbout;
    private IReadOnlyList<MergedDevice> _liveDevices = Array.Empty<MergedDevice>();
    private readonly DispatcherTimer _saveDebounce = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private bool _pendingSave;
    private bool _pendingAppearanceBroadcast;
    private bool _pendingGeneralBroadcast;
    private readonly Action _onThemeChanged;

    public event Action? AppearanceChanged;
    public event Action? GeneralSettingsChanged;
    public event Action<bool>? AutostartChanged;
    public event Action<string>? DeviceUnhidden;
    public event Action<bool>? HotkeyRecordingChanged;
    public event Action<string>? PreviewNotificationRequested;
    public event Action? ReportDeviceRequested;
    public event Action? ReplayTourRequested;
    public event Action? CheckUpdatesRequested;
    public event Action<UpdateReleaseInfo>? UpdateInstallRequested;
    public event Action? AutoStageEnabledRequested;
    public Func<string, bool>? HotkeyChangeRequested;
    private UpdateReleaseInfo? _availableUpdate;
    private bool _updateStaged;

    public SettingsWindow(Settings settings)
    {
        _settings = settings;
        // Guard XAML InitializeComponent so initial slider Value="62" / Value="20" NEVER overwrite loaded user settings!
        _loading = true;
        try
        {
            InitializeComponent();
        }
        finally
        {
            _loading = false;
        }

        _saveDebounce.Tick += (_, _) => FlushPendingSave();

        ColorWheel.ColorChanged += OnWheelColorChanged;
        HandleColorWheel.ColorChanged += OnHandleWheelColorChanged;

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
        Closing += (_, e) =>
        {
            // Closing Settings hides the window without exiting SoG's in the tray.
            StopHotkeyRecording();
            FlushPendingSave();
            e.Cancel = true;
            Hide();
            _blur?.Sync();
        };
        Closed += (_, _) =>
        {
            ThemeEngine.Changed -= _onThemeChanged;
            _saveDebounce.Stop();
        };
        Deactivated += (_, _) => StopHotkeyRecording();
        PreviewKeyDown += OnWindowPreviewKeyDown;
        _onThemeChanged = () =>
        {
            if (Dispatcher.HasShutdownStarted) return;
            Dispatcher.BeginInvoke(() =>
            {
                if (Dispatcher.HasShutdownStarted) return;
                SyncChrome();
                UpdateGlassControlsVisibility();
                if (_suppressFullRebuild)
                {
                    RenderLivePreviewCard();
                }
                else
                {
                    RefreshPreviewAndSelectors();
                }
            });
        };
        ThemeEngine.Changed += _onThemeChanged;

        SyncFromSettings();
    }

    public void UpdateLivePreview(IReadOnlyList<MergedDevice> devices)
    {
        _liveDevices = devices;
        if (Dispatcher.CheckAccess()) RenderLivePreviewCard();
        else Dispatcher.Invoke(RenderLivePreviewCard);
    }

    private void ScheduleDebouncedSave(bool broadcastAppearance = false, bool broadcastGeneral = false)
    {
        _pendingSave = true;
        _pendingAppearanceBroadcast |= broadcastAppearance;
        _pendingGeneralBroadcast |= broadcastGeneral;
        _saveDebounce.Stop();
        _saveDebounce.Start();
    }

    public void FlushPendingSave(bool broadcast = true)
    {
        _saveDebounce.Stop();
        if (!_pendingSave) return;
        _pendingSave = false;
        bool app = _pendingAppearanceBroadcast;
        bool gen = _pendingGeneralBroadcast;
        _pendingAppearanceBroadcast = false;
        _pendingGeneralBroadcast = false;
        _settings.Save();
        if (!broadcast) return;
        if (app)
        {
            RefreshPreviewAndSelectors();
            AppearanceChanged?.Invoke();
        }
        if (gen) GeneralSettingsChanged?.Invoke();
    }

    public void OpenAndFocus()
    {
        _showingAbout = false;
        SyncFromSettings();
        ShowActiveTab(animate: false);
        FitToWorkArea();

        if (!IsVisible)
        {
            // Clear any HoldEnd clocks before starting the entrance animation so window never flashes opaque first.
            BeginAnimation(OpacityProperty, null);
            RootScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            RootScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            Opacity = 0;
            RootScale.ScaleX = 0.97;
            RootScale.ScaleY = 0.97;
            Show();
            FitToWorkArea();
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(175)) { EasingFunction = ease });
            RootScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.97, 1.0, TimeSpan.FromMilliseconds(185)) { EasingFunction = ease });
            RootScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.97, 1.0, TimeSpan.FromMilliseconds(185)) { EasingFunction = ease });
        }
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        SyncChrome();
    }

    private void FitToWorkArea()
    {
        try
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            var mon = PlacementMath.GetMonitorForCursor(dpi.DpiScaleX, dpi.DpiScaleY);
            var wa = mon.WorkAreaDips;
            if (wa.Width < 200 || wa.Height < 200) wa = SystemParameters.WorkArea;
            double targetH = Math.Min(600, Math.Max(440, wa.Height - 24));
            double targetW = Math.Min(770, Math.Max(640, wa.Width - 24));
            if (Math.Abs(Height - targetH) > 1) Height = targetH;
            if (Math.Abs(Width - targetW) > 1) Width = targetW;
            if (!IsVisible)
            {
                Left = Math.Clamp(wa.Left + (wa.Width - targetW) / 2.0, wa.Left + 8, Math.Max(wa.Left + 8, wa.Right - targetW - 8));
                Top = Math.Clamp(wa.Top + (wa.Height - targetH) / 2.0, wa.Top + 8, Math.Max(wa.Top + 8, wa.Bottom - targetH - 8));
            }
        }
        catch { }
    }

    public void RefreshHiddenList()
    {
        if (Dispatcher.CheckAccess()) BuildHiddenList();
        else Dispatcher.Invoke(BuildHiddenList);
    }

    public void SyncAutostartToggle(bool enabled)
    {
        _loading = true;
        ChkAutostart.IsChecked = enabled;
        _loading = false;
    }

    public void SyncWidgetSide(string side)
    {
        _loading = true;
        SideLeft.IsChecked = string.Equals(side, "left", StringComparison.OrdinalIgnoreCase);
        SideRight.IsChecked = !string.Equals(side, "left", StringComparison.OrdinalIgnoreCase);
        _loading = false;
    }

    public void SyncWidgetToggle(bool enabled)
    {
        _loading = true;
        ChkWidgetEnabled.IsChecked = enabled;
        _loading = false;
    }

    private void SyncChrome()
    {
        NativeWindow.ApplyDwmChrome(this, ThemeEngine.IsDark, ThemeEngine.CurrentSurface);
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        _blur?.Update(16.0 * dpi, ThemeEngine.BlurActive ? 1.0 : 0.0);
    }

    private void SyncFromSettings()
    {
        _loading = true;
        try
        {
            ApplyLocalizedText();

            Color wheelColor = ColorMath.FromHex(_settings.CustomHex);
            ColorWheel.SetColor(wheelColor);
            int brightPct = (int)Math.Round(ColorWheel.Brightness * 100);
            BrightnessSlider.Value = brightPct;
            BrightnessPctText.Text = L.FormatPercent(brightPct);
            HexSwatch.Background = new SolidColorBrush(wheelColor);
            UpdateCustomWheelVisibility();

            SurfGlass.IsChecked = _settings.Surface == "glass";
            SurfSystem.IsChecked = _settings.Surface == "system";
            SurfSolid.IsChecked = _settings.Surface == "solid";
            ChkGlassBlur.IsChecked = _settings.GlassBlur;
            OpacitySlider.Value = _settings.GlassOpacity;
            OpacityPctText.Text = L.FormatPercent(_settings.GlassOpacity);
            UpdateGlassControlsVisibility();

            BadgePill.IsChecked = _settings.BadgeStyle == "pill";
            BadgePlain.IsChecked = _settings.BadgeStyle == "plain";

            ColorTheme.IsChecked = _settings.ColorMode == "theme";
            ColorDynamic.IsChecked = _settings.ColorMode == "dynamic";

            TrayLogo.IsChecked = _settings.TrayMode == "logo";
            TrayPct.IsChecked = _settings.TrayMode == "pct";
            TrayRing.IsChecked = _settings.TrayMode == "ring";

            BuildLanguageSelector();

            ChkAutostart.IsChecked = Autostart.IsEnabled();
            UpdateAutostartHint();
            ChkAutoUpdates.IsChecked = _settings.AutoCheckUpdates;
            ChkAutoStageUpdates.IsChecked = _settings.AutoStageUpdates;
            UpdateAutoStageRowState();
            UpdateHotkeyUi();
            ChkWidgetEnabled.IsChecked = _settings.WidgetEnabled;
            SideLeft.IsChecked = _settings.WidgetSide == "left";
            SideRight.IsChecked = _settings.WidgetSide != "left";
            VisAlways.IsChecked = !_settings.WidgetAutoHide;
            VisAutoHide.IsChecked = _settings.WidgetAutoHide;

            Color handleCustom = ColorMath.FromHex(_settings.WidgetHandleCustomHex);
            HandleColorWheel.SetColor(handleCustom);
            HandleCustomSwatch.Background = new SolidColorBrush(handleCustom);
            UpdateHandleColorSection();

            LowThresholdSlider.Value = _settings.LowBatteryThreshold;
            LowThresholdText.Text = L.FormatPercent(_settings.LowBatteryThreshold);
            NotifyWidget.IsChecked = _settings.NotifyPlace == "widget";
            NotifyWindows.IsChecked = _settings.NotifyPlace == "windows";
            NotifyOff.IsChecked = _settings.NotifyPlace == "off";
            ChkNotifyLow.IsChecked = _settings.NotifyLowBattery;
            ChkNotifyFull.IsChecked = _settings.NotifyFullCharge;
            ChkNotifySound.IsChecked = _settings.NotifySound;
            SoundVolumeSlider.Value = _settings.NotifySoundVolume;
            SoundVolumeText.Text = L.FormatPercent(_settings.NotifySoundVolume);
            Sounds.VolumePercent = _settings.NotifySoundVolume;
            UpdateSoundPreviewVisibility();

            Int2.IsChecked = _settings.UsbRefreshMinutes == 2;
            Int5.IsChecked = _settings.UsbRefreshMinutes == 5;
            Int10.IsChecked = _settings.UsbRefreshMinutes == 10;
            IntOff.IsChecked = _settings.UsbRefreshMinutes == 0;
            ChkDsWake.IsChecked = _settings.DualSenseBtAutoWake;

            RefreshPreviewAndSelectors();
            BuildHiddenList();
        }
        finally
        {
            _loading = false;
        }
    }

    private void ApplyLocalizedText()
    {
        Title = L.T("settings.title");
        TitleText.Text = L.T("settings.title");
        FooterVersionText.Text = $"SoG's {AppPaths.AppVersion}";
        NavGeneral.Content = L.T("settings.tab.general");
        NavAppearance.Content = L.T("settings.tab.appearance");
        PreviewHeading.Text = L.T("appearance.preview");

        LblThemes.Text = L.T("appearance.themes");
        LblCustomWheel.Text = L.T("appearance.customWheel");
        LblBrightness.Text = L.T("appearance.brightness");
        LblSelectedColor.Text = L.T("appearance.selectedColor");
        LblHandleSelected.Text = L.T("appearance.selectedColor");
        LblLogo.Text = L.T("appearance.logo");
        LblSurface.Text = L.T("appearance.surface");
        SurfGlass.Content = L.T("appearance.surface.glass");
        SurfSystem.Content = L.T("appearance.surface.system");
        SurfSolid.Content = L.T("appearance.surface.solid");
        LblBlur.Text = L.T("appearance.blur");
        LblBlurDisabledHint.Text = L.T("appearance.blurNeedsWinTransparency");
        LblOpenWinColors.Text = L.T("appearance.openWinColors");
        LblOpacity.Text = L.T("appearance.opacity");
        LblBadgeStyle.Text = L.T("appearance.badgeStyle");
        BadgePill.Content = L.T("appearance.badge.pill");
        BadgePlain.Content = L.T("appearance.badge.plain");
        LblColorMode.Text = L.T("appearance.colorMode");
        ColorTheme.Content = L.T("appearance.colorMode.theme");
        ColorDynamic.Content = L.T("appearance.colorMode.dynamic");
        LblTrayMode.Text = L.T("appearance.trayMode");
        TrayLogo.Content = L.T("appearance.tray.logo");
        TrayPct.Content = L.T("appearance.tray.pct");
        TrayRing.Content = L.T("appearance.tray.ring");

        LblLanguage.Text = L.T("general.language");
        BuildLanguageSelector();
        LblStartup.Text = L.T("general.startup");
        LblUpdatesSec.Text = L.T("update.sectionTitle");
        LblAutoUpdates.Text = L.T("update.autoTitle");
        LblAutoUpdatesDesc.Text = L.T("update.autoDesc");
        LblAutoStageUpdates.Text = L.T("update.autoStageTitle");
        LblAutoStageUpdatesDesc.Text = L.T("update.autoStageDesc");
        LblHotkey.Text = L.T("general.hotkey");
        LblHotkeyDesc.Text = L.T("general.hotkeyDesc");
        HotkeyResetBtn.Content = L.T("general.hotkeyReset");
        HotkeyClearBtn.Content = L.T("general.hotkeyClear");
        UpdateHotkeyUi();

        LblWidgetSec.Text = L.T("general.widget");
        LblWidgetEnable.Text = L.T("general.widgetEnable");
        LblWidgetEnableDesc.Text = L.T("general.widgetEnableDesc");
        LblWidgetSide.Text = L.T("general.widgetSide");
        SideLeft.Content = L.T("general.side.left");
        SideRight.Content = L.T("general.side.right");
        LblWidgetVisibility.Text = L.T("general.widgetVisibility");
        VisAlways.Content = L.T("general.widgetAlways");
        VisAutoHide.Content = L.T("general.widgetAutoHide");
        LblHandleColor.Text = L.T("general.widgetHandleColor");

        LblNotifySec.Text = L.T("general.notifications");
        LblLowThreshold.Text = L.T("general.lowThreshold");
        LblLowThresholdDesc.Text = L.T("general.lowThresholdDesc");
        LblNotifyPlace.Text = L.T("general.notifyPlace");
        LblNotifyPlaceDesc.Text = L.T("general.notifyPlaceDesc");
        NotifyWidget.Content = L.T("general.notify.widget");
        NotifyWindows.Content = L.T("general.notify.windows");
        NotifyOff.Content = L.T("general.notify.off");
        LblNotifyLow.Text = L.T("general.notifyLow");
        LblNotifyLowDesc.Text = L.T("general.notifyLowDesc");
        LblNotifyFull.Text = L.T("general.notifyFull");
        LblNotifySound.Text = L.T("general.notifySound");
        LblNotifySoundDesc.Text = L.T("general.notifySoundDesc");
        LblSoundVolume.Text = L.T("general.soundVolume");
        SoundVolumeText.Text = L.FormatPercent(_settings.NotifySoundVolume);
        BtnSoundConnected.Content = L.T("general.soundPreview.connected");
        BtnSoundDisconnected.Content = L.T("general.soundPreview.disconnected");
        BtnSoundLow.Content = L.T("general.soundPreview.low");
        BtnSoundFull.Content = L.T("general.soundPreview.full");

        LblHardwareSec.Text = L.T("general.refreshHardware");
        LblUsbInterval.Text = L.T("general.usbInterval");
        Int2.Content = L.F("general.interval.mins", 2);
        Int5.Content = L.F("general.interval.mins", 5);
        Int10.Content = L.F("general.interval.mins", 10);
        IntOff.Content = L.T("general.interval.off");
        LblDsWake.Text = L.T("general.dsAutoWake");
        LblDsWakeDesc.Text = L.T("general.dsAutoWakeDesc");

        LblHiddenSec.Text = L.T("general.hiddenDevices");

        LblAdvancedSec.Text = L.T("general.advanced");
        LblReportDevice.Text = L.T("general.reportDevice");
        LblReportDeviceDesc.Text = L.T("general.reportDeviceDesc");
        LblOpenDataFolder.Text = L.T("general.openDataFolder");
        LblOpenDataFolderDesc.Text = L.T("general.openDataFolderDesc");
        LblAboutLicenses.Text = L.T("general.aboutLicenses");
        LblAboutLicensesDesc.Text = L.T("general.aboutLicensesDesc");

        LblAboutBack.Text = L.T("about.back");
        LblAboutTitle.Text = L.T("about.title");
        LblAboutAppVer.Text = $"SoG's {AppPaths.AppVersion} ({AppPaths.CurrentEdition})";
        LblAboutSubtitle.Text = L.T("about.subtitle");
        var cat = DeviceCatalog.Current;
        int modelCount = cat.SteelSeriesByPid.Count + cat.LogitechReceivers.Count + cat.LogitechHeadsetsByPid.Count;
        LblAboutCatalog.Text = L.F("update.catalogInfo", cat.CatalogVersion, modelCount, L.CatalogVersion, ThemeCatalog.Current.CatalogVersion);
        LblAboutCheckUpdates.Text = _availableUpdate is not null
            ? (_updateStaged
                ? $"{L.F("update.stagedReady", _availableUpdate.Version)} — {L.T("update.applyNowBtn")}"
                : $"{L.F("update.bannerTitle", _availableUpdate.Version)} — {L.T("update.installBtn")}")
            : L.T("update.checkNow");
        if (string.IsNullOrEmpty(LblAboutUpdateStatus.Text))
            LblAboutUpdateStatus.Text = L.T("update.upToDate");
        LblAboutGithub.Text = L.T("about.viewGithub");
        LblAboutReleases.Text = L.T("about.viewReleases");
        LblAboutReleasesDesc.Text = L.T("about.viewReleasesDesc");
        LblAboutTour.Text = L.T("about.replayTour");
        LblAboutTourDesc.Text = L.T("about.replayTourDesc");
        LblAboutComponents.Text = L.T("about.components");
        LblCompDotnet.Text = L.T("about.compDotnet");
        LblCompDotnetDesc.Text = L.T("about.compDotnetDesc");
        LblCompNative.Text = L.T("about.compNative");
        LblCompNativeDesc.Text = L.T("about.compNativeDesc");
        LblAboutProtocols.Text = L.T("about.protocols");
        LblProtoRival.Text = L.T("about.protoRival");
        LblProtoHeadset.Text = L.T("about.protoHeadset");
        LblProtoSony.Text = L.T("about.protoSony");
        LblProtoWin.Text = L.T("about.protoWin");

        BrightnessPctText.Text = L.FormatPercent((int)Math.Round(BrightnessSlider.Value));
        OpacityPctText.Text = L.FormatPercent(_settings.GlassOpacity);
        LowThresholdText.Text = L.FormatPercent(_settings.LowBatteryThreshold);
    }

    private void RefreshPreviewAndSelectors()
    {
        TitleLogoSlot.Content = Logos.Create(_settings.Logo, 18, ThemeEngine.AccentColor);
        AboutLogoSlot.Content = Logos.Create(_settings.Logo, 26, ThemeEngine.AccentColor);
        RenderLivePreviewCard();
        BuildThemeSwatches();
        BuildLogoCards();
        BuildHandleColorDots();
    }

    private void RenderLivePreviewCard()
    {
        PreviewLogoSlot.Content = Logos.Create(_settings.Logo, 18, ThemeEngine.AccentColor);
        PreviewBadgeSlot.Children.Clear();

        var live = _liveDevices.FirstOrDefault(d => d.IsConnected && !d.IsStaleCache && !d.NeedsPermission);

        if (live is not null)
        {
            PreviewDeviceName.Text = live.DisplayName;
            PreviewPctText.Text = live.Reading.Percent.HasValue
                ? L.FormatPercent(live.Reading.Percent.Value)
                : live.Reading.Coarse.HasValue
                    ? L.CoarseLabel(live.Reading.Coarse.Value)
                    : (live.SecondaryNote ?? L.T("status.wired"));

            string connLabel = L.ConnectionLabel(live.Reading.Connection);
            if (_settings.BadgeStyle == "pill")
            {
                var pillRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                pillRow.Children.Add(DeviceIcons.CreateConnectionIcon(live.Reading.Connection, 10, (Brush)FindResource("Text.Secondary")));
                pillRow.Children.Add(new TextBlock
                {
                    Text = connLabel,
                    FontSize = 11,
                    FontWeight = FontWeights.Medium,
                    Margin = new Thickness(4, 0, 0, 0),
                    Foreground = (Brush)FindResource("Text.Secondary"),
                    VerticalAlignment = VerticalAlignment.Center,
                });
                PreviewBadgeSlot.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(8, 2, 9, 2),
                    Background = (Brush)FindResource("Badge.Fill"),
                    BorderBrush = (Brush)FindResource("Badge.Stroke"),
                    BorderThickness = new Thickness(1),
                    Child = pillRow,
                });
            }
            else
            {
                PreviewBadgeSlot.Children.Add(new TextBlock
                {
                    Text = connLabel,
                    FontSize = 11.5,
                    Foreground = (Brush)FindResource("Text.Tertiary"),
                });
            }

            double fill = live.Reading.HasLevel ? Math.Clamp(live.Reading.DisplayFractionPercent(), 4, 100) : 100;
            PreviewBarColFill.Width = new GridLength(fill, GridUnitType.Star);
            PreviewBarColEmpty.Width = new GridLength(Math.Max(0.01, 100 - fill), GridUnitType.Star);

            Color barCol = ThemeEngine.ResolveBatteryColor(live, _settings, ThemeEngine.AccentColor, ThemeEngine.IsDark);
            bool isLow = !live.IsStaleCache && live.Reading.IsLow(live.EffectiveLowThreshold(_settings.LowBatteryThreshold));
            PreviewPctText.Foreground = isLow ? new SolidColorBrush(barCol) : (Brush)FindResource("Accent.Text");
            PreviewBarFill.Background = live.IsStaleCache
                ? new SolidColorBrush(barCol)
                : ThemeEngine.CreateBatteryBarBrush(barCol);
        }
        else
        {
            PreviewDeviceName.Text = L.T("panel.emptyTitle");
            PreviewPctText.Text = "—";
            PreviewPctText.Foreground = (Brush)FindResource("Accent.Text");
            PreviewBarColFill.Width = new GridLength(65, GridUnitType.Star);
            PreviewBarColEmpty.Width = new GridLength(35, GridUnitType.Star);
            PreviewBarFill.Background = ThemeEngine.CreateBatteryBarBrush(ThemeEngine.AccentColor);
        }
    }

    private void UpdateHandleColorSection()
    {
        bool autoHide = _settings.WidgetAutoHide;
        HandleColorSection.IsEnabled = autoHide;
        HandleColorSection.Opacity = autoHide ? 1.0 : 0.42;

        HandleColorValueText.Text = (_settings.WidgetHandleColor ?? "theme").ToLowerInvariant() switch
        {
            "ice" => L.T("general.handle.ice"),
            "white" => L.T("general.handle.white"),
            "gray" => L.T("general.handle.gray"),
            "custom" => L.T("general.handle.custom"),
            _ => L.T("general.handle.theme"),
        };

        HandleCustomWheelWrap.Visibility = autoHide && string.Equals(_settings.WidgetHandleColor, "custom", StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible
            : Visibility.Collapsed;

        BuildHandleColorDots();
    }

    private void BuildHandleColorDots()
    {
        if (HandleColorDotsHost is null) return;
        HandleColorDotsHost.Children.Clear();

        var options = new (string Id, Brush Fill)[]
        {
            ("theme", new SolidColorBrush(ThemeEngine.AccentColor)),
            ("ice", new SolidColorBrush(ColorMath.FromHex("#38BDF8"))),
            ("white", new SolidColorBrush(ColorMath.FromHex("#F4F4F7"))),
            ("gray", new SolidColorBrush(ColorMath.FromHex("#8E8E98"))),
            ("custom", BuildRainbowBrush()),
        };

        foreach (var (id, fill) in options)
        {
            bool selected = string.Equals(_settings.WidgetHandleColor, id, StringComparison.OrdinalIgnoreCase);
            var ring = new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(15),
                Margin = new Thickness(0, 0, 9, 0),
                Padding = new Thickness(2.5),
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(selected ? 2 : 1),
                BorderBrush = selected
                    ? (Brush)FindResource("Selection.Stroke")
                    : (Brush)FindResource("Badge.Stroke"),
                Background = Brushes.Transparent,
                Child = new Ellipse { Fill = fill },
            };

            string idCopy = id;
            ring.MouseLeftButtonUp += (_, _) =>
            {
                _settings.WidgetHandleColor = idCopy;
                _settings.Save();
                UpdateHandleColorSection();
                GeneralSettingsChanged?.Invoke();
            };

            HandleColorDotsHost.Children.Add(ring);
        }
    }

    private static Brush BuildRainbowBrush()
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        g.GradientStops.Add(new GradientStop(Color.FromRgb(255, 195, 45), 0.0));
        g.GradientStops.Add(new GradientStop(Color.FromRgb(56, 217, 150), 0.35));
        g.GradientStops.Add(new GradientStop(Color.FromRgb(56, 189, 248), 0.68));
        g.GradientStops.Add(new GradientStop(Color.FromRgb(192, 102, 255), 1.0));
        g.Freeze();
        return g;
    }

    private void OnHandleWheelColorChanged(Color color, bool _)
    {
        if (_loading) return;
        _settings.WidgetHandleColor = "custom";
        _settings.WidgetHandleCustomHex = ColorMath.ToHex(color);
        HandleCustomSwatch.Background = new SolidColorBrush(color);
        ScheduleDebouncedSave(broadcastGeneral: true);
    }

    private void BuildThemeSwatches()
    {
        ThemeSwatchesPanel.Children.Clear();
        Color winAccent = ThemeEngine.ReadWindowsAccent(ThemeEngine.IsDark);
        Color customCol = ColorMath.FromHex(_settings.CustomHex);
        var items = ThemeEngine.Presets
            .Select(p => (p.Id, ColorMath.FromHex(p.Hex), p.ResolveName(), p.ResolveDescription()))
            .Append(("windows", winAccent, L.T("theme.windows.name"), L.T("theme.windows.desc")))
            .Append(("custom", customCol, L.T("theme.custom.name"), L.T("theme.custom.desc")));

        foreach (var (id, col, name, desc) in items)
        {
            bool active = _settings.ThemeId.Equals(id, StringComparison.OrdinalIgnoreCase);
            Color dotCol = col;
            var row = new DockPanel();
            var dot = new Border
            {
                Width = 16,
                Height = 16,
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 9, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(dotCol),
                BorderBrush = (Brush)FindResource("Badge.Stroke"),
                BorderThickness = new Thickness(1),
            };
            DockPanel.SetDock(dot, Dock.Left);
            row.Children.Add(dot);

            var txtStack = new StackPanel();
            txtStack.Children.Add(new TextBlock
            {
                Text = name,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("Text.Primary"),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            txtStack.Children.Add(new TextBlock
            {
                Text = desc,
                FontSize = 11,
                Foreground = (Brush)FindResource("Text.Tertiary"),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            row.Children.Add(txtStack);

            var card = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 8, 8),
                Cursor = Cursors.Hand,
                Background = active ? new SolidColorBrush(ColorMath.WithAlpha(dotCol, 34)) : (Brush)FindResource("Badge.Fill"),
                BorderBrush = active ? new SolidColorBrush(dotCol) : (Brush)FindResource("Badge.Stroke"),
                BorderThickness = new Thickness(1),
                Child = row,
            };
            card.MouseLeftButtonUp += (_, _) =>
            {
                _settings.ThemeId = id;
                _settings.Save();
                UpdateCustomWheelVisibility();
                ThemeEngine.Apply(_settings);
                if (id == "custom") SyncColorWheelToCustomHex();
                AppearanceChanged?.Invoke();
            };
            ThemeSwatchesPanel.Children.Add(card);
        }
    }

    private void BuildLogoCards()
    {
        LogoCardsGrid.Children.Clear();
        var options = new[]
        {
            ("vector", L.T("appearance.logo.vector")),
            ("pixel", L.T("appearance.logo.pixel")),
            ("minimal", L.T("appearance.logo.minimal")),
        };

        foreach (var (id, label) in options)
        {
            bool active = _settings.Logo.Equals(id, StringComparison.OrdinalIgnoreCase);
            var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var iconBox = new Border
            {
                Width = 44,
                Height = 44,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(190, 18, 16, 22)),
                BorderBrush = (Brush)FindResource("Badge.Stroke"),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 6),
                Child = Logos.Create(id, 28, ThemeEngine.AccentColor),
            };
            stack.Children.Add(iconBox);
            stack.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 11.5,
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                Foreground = (Brush)FindResource("Text.Primary"),
            });

            var card = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 10, 8, 10),
                Margin = new Thickness(0, 0, 8, 0),
                Cursor = Cursors.Hand,
                Background = active ? (Brush)FindResource("Accent.Soft") : (Brush)FindResource("Badge.Fill"),
                BorderBrush = active ? (Brush)FindResource("Accent") : (Brush)FindResource("Badge.Stroke"),
                BorderThickness = new Thickness(1),
                Child = stack,
            };
            card.MouseLeftButtonUp += (_, _) =>
            {
                _settings.Logo = id;
                _settings.Save();
                RefreshPreviewAndSelectors();
                AppearanceChanged?.Invoke();
            };
            LogoCardsGrid.Children.Add(card);
        }
    }

    private void BuildHiddenList()
    {
        HiddenDevicesHost.Children.Clear();
        List<HiddenDeviceEntry> hidden;
        lock (_settings.SyncLock)
            hidden = _settings.HiddenDevices.Values.OrderBy(e => e.FriendlyName, StringComparer.CurrentCultureIgnoreCase).ToList();

        if (hidden.Count == 0)
        {
            HiddenDevicesHost.Children.Add(new TextBlock
            {
                Text = L.T("general.hiddenEmpty"),
                FontSize = 12,
                Foreground = (Brush)FindResource("Text.Tertiary"),
                TextWrapping = TextWrapping.Wrap,
            });
            return;
        }

        foreach (var entry in hidden)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var restoreBtn = new Button
            {
                Content = L.T("action.restore"),
                Style = (Style)FindResource("SoftBtn"),
            };
            string keyCopy = entry.CanonicalKey;
            restoreBtn.Click += (_, _) =>
            {
                DeviceUnhidden?.Invoke(keyCopy);
                BuildHiddenList();
            };
            DockPanel.SetDock(restoreBtn, Dock.Right);
            row.Children.Add(restoreBtn);

            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(DeviceIcons.CreateDeviceIcon(entry.Kind, 15, (Brush)FindResource("Text.Secondary")));
            left.Children.Add(new TextBlock
            {
                Text = entry.FriendlyName,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)FindResource("Text.Primary"),
            });
            row.Children.Add(left);

            HiddenDevicesHost.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 6),
                Background = (Brush)FindResource("Badge.Fill"),
                BorderBrush = (Brush)FindResource("Badge.Stroke"),
                BorderThickness = new Thickness(1),
                Child = row,
            });
        }
    }

    private void UpdateCustomWheelVisibility()
    {
        CustomWheelCard.Visibility = string.Equals(_settings.ThemeId, "custom", StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void SyncColorWheelToCustomHex()
    {
        _loading = true;
        var custom = ColorMath.FromHex(_settings.CustomHex);
        ColorWheel.SetColor(custom);
        int brightPct = (int)Math.Round(ColorWheel.Brightness * 100);
        BrightnessSlider.Value = brightPct;
        BrightnessPctText.Text = L.FormatPercent(brightPct);
        HexSwatch.Background = new SolidColorBrush(custom);
        _loading = false;
    }

    private void UpdateGlassControlsVisibility()
    {
        var vis = _settings.Surface == "glass" ? Visibility.Visible : Visibility.Collapsed;
        GlassBlurRow.Visibility = vis;
        GlassOpacityRow.Visibility = vis;

        bool winTrans = ThemeEngine.TransparencyEnabled;
        ChkGlassBlur.IsEnabled = winTrans;
        ChkGlassBlur.Opacity = winTrans ? 1.0 : 0.45;
        GlassBlurNotice.Visibility = (!winTrans && _settings.Surface == "glass") ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnOpenWinColorsClick(object sender, RoutedEventArgs e) => OpenExternalUrl("ms-settings:colors");

    private void OnWheelColorChanged(Color color, bool _)
    {
        if (_loading) return;

        _settings.ThemeId = "custom";
        _settings.CustomHex = ColorMath.ToHex(color);
        HexSwatch.Background = new SolidColorBrush(color);

        _suppressFullRebuild = true;
        try
        {
            ThemeEngine.Apply(_settings);
        }
        finally
        {
            _suppressFullRebuild = false;
        }
        TitleLogoSlot.Content = Logos.Create(_settings.Logo, 18, ThemeEngine.AccentColor);
        ScheduleDebouncedSave(broadcastAppearance: true);
    }

    private void OnBrightnessChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || BrightnessPctText is null) return;
        BrightnessPctText.Text = L.FormatPercent((int)Math.Round(e.NewValue));
        ColorWheel.SetBrightness(e.NewValue / 100.0);
    }

    private void OnOpacityChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || OpacityPctText is null) return;
        int val = (int)Math.Round(e.NewValue);
        OpacityPctText.Text = L.FormatPercent(val);
        _settings.GlassOpacity = val;
        ThemeEngine.ApplyGlassOpacityOnly(_settings);
        ScheduleDebouncedSave(broadcastAppearance: false);
    }

    private void OnAppearanceOptionChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.Surface = SurfSystem.IsChecked == true ? "system" : SurfSolid.IsChecked == true ? "solid" : "glass";
        _settings.GlassBlur = ChkGlassBlur.IsChecked == true;
        _settings.BadgeStyle = BadgePlain.IsChecked == true ? "plain" : "pill";
        _settings.ColorMode = ColorDynamic.IsChecked == true ? "dynamic" : "theme";
        _settings.TrayMode = TrayPct.IsChecked == true ? "pct" : TrayRing.IsChecked == true ? "ring" : "logo";

        UpdateGlassControlsVisibility();
        _settings.Save();
        ThemeEngine.Apply(_settings);
        RefreshPreviewAndSelectors();
        AppearanceChanged?.Invoke();
    }

    private void BuildLanguageSelector()
    {
        if (LanguageButtonsHost is null) return;
        bool prevLoading = _loading;
        _loading = true;
        try
        {
            LanguageButtonsHost.Children.Clear();
            var entries = new List<(string Code, string Label)>
            {
                ("auto", L.T("general.lang.auto")),
            };
            foreach (var lang in L.AvailableLanguages)
                entries.Add((lang.Code, lang.NativeName));

            LanguageButtonsHost.Columns = Math.Clamp(entries.Count, 2, 4);
            var style = (Style)FindResource("SegBtn");
            foreach (var (code, label) in entries)
            {
                var rb = new RadioButton
                {
                    Style = style,
                    GroupName = "LangGrp",
                    Content = label,
                    Tag = code,
                    IsChecked = string.Equals(_settings.Language, code, StringComparison.OrdinalIgnoreCase),
                };
                rb.Checked += OnLanguageChanged;
                LanguageButtonsHost.Children.Add(rb);
            }
        }
        finally
        {
            _loading = prevLoading;
        }
    }

    private void UpdateAutoStageRowState()
    {
        if (AutoStageRow is null) return;
        bool on = _settings.AutoCheckUpdates;
        AutoStageRow.IsEnabled = on;
        AutoStageRow.Opacity = on ? 1.0 : 0.42;
    }

    public void RefreshCatalogDrivenUi()
    {
        void Apply()
        {
            ApplyLocalizedText();
            UpdateHandleColorSection();
            RefreshPreviewAndSelectors();
            BuildHiddenList();
        }
        if (Dispatcher.CheckAccess()) Apply();
        else Dispatcher.Invoke(Apply);
    }

    private void OnLanguageChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        string code = sender is RadioButton { Tag: string tag } ? tag : "auto";
        _settings.Language = code;
        L.SetLanguage(_settings.Language);
        _settings.Save();
        ApplyLocalizedText();
        UpdateHandleColorSection();
        RefreshPreviewAndSelectors();
        BuildHiddenList();
        AppearanceChanged?.Invoke();
        GeneralSettingsChanged?.Invoke();
    }

    private void UpdateSoundPreviewVisibility()
    {
        if (SoundPreviewRow is null) return;
        SoundPreviewRow.Visibility = _settings.NotifySound ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnPreviewSoundClick(object sender, RoutedEventArgs e)
    {
        string tag = sender is Button { Tag: string t } ? t : "low";
        var cue = tag switch
        {
            "connected" => SoundCue.Connected,
            "disconnected" => SoundCue.Disconnected,
            "full" => SoundCue.FullCharge,
            _ => SoundCue.LowBattery,
        };
        Sounds.Play(cue);
    }

    private void OnAutostartToggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool on = ChkAutostart.IsChecked == true;
        Autostart.SetEnabled(on);
        bool actual = Autostart.IsEnabled();
        if (actual != on)
        {
            _loading = true;
            ChkAutostart.IsChecked = actual;
            _loading = false;
        }
        UpdateAutostartHint();
        AutostartChanged?.Invoke(actual);
    }

    private void UpdateAutostartHint()
    {
        if (AutostartHintText is null) return;
        string? hint = null;
        bool isTr = string.Equals(L.CurrentLanguage, "tr", StringComparison.OrdinalIgnoreCase);

        if (Autostart.IsInsideTempDirectory(Environment.ProcessPath))
        {
            hint = isTr
                ? "SoG's şu an geçici (ZIP) klasörden çalışıyor. Windows ile başlaması için önce kalıcı bir klasöre çıkarın."
                : "SoG's is running from a temporary/ZIP folder. Extract it to a permanent folder to enable autostart.";
        }
        else if (Autostart.GetStatus() == AutostartStatus.DisabledByWindows)
        {
            hint = isTr
                ? "Windows Görev Yöneticisi (Başlangıç uygulamaları) SoG's'u devre dışı bırakmış. Tekrar açmak için yukarıdaki anahtarı etkinleştirin."
                : "Windows Task Manager (Startup apps) disabled SoG's. Toggle the switch above to re-enable it.";
        }
        else if (Autostart.IsEnabled() && Autostart.IsRunningElevated())
        {
            hint = isTr
                ? "Uygulama şu an Yönetici olarak çalışıyor. Windows UAC, yönetici uygulamaların açılışta otomatik başlamasını engelleyebilir."
                : "Running as Administrator. Windows UAC may block elevated apps from starting automatically at sign-in.";
        }

        AutostartHintText.Text = hint ?? string.Empty;
        AutostartHintText.Visibility = string.IsNullOrEmpty(hint) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnSoundVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || SoundVolumeText is null) return;
        int val = (int)Math.Round(e.NewValue);
        SoundVolumeText.Text = L.FormatPercent(val);
        _settings.NotifySoundVolume = val;
        Sounds.VolumePercent = val;
        ScheduleDebouncedSave(broadcastGeneral: false);
    }

    private void OnThresholdChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || LowThresholdText is null) return;
        int val = (int)Math.Round(e.NewValue);
        LowThresholdText.Text = L.FormatPercent(val);
        _settings.LowBatteryThreshold = val;
        ScheduleDebouncedSave(broadcastGeneral: true);
    }

    private void OnNotifyPlaceClicked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        string place = NotifyWindows.IsChecked == true ? "windows" : NotifyOff.IsChecked == true ? "off" : "widget";
        _settings.NotifyPlace = place;
        _settings.Save();
        GeneralSettingsChanged?.Invoke();

        // Fire an instant live preview toast/balloon whenever the user selects Widget or Windows!
        if (place is "widget" or "windows")
            PreviewNotificationRequested?.Invoke(place);
    }

    private void OnGeneralOptionChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool wasAutoStage = _settings.AutoStageUpdates;
        _settings.WidgetEnabled = ChkWidgetEnabled.IsChecked == true;
        _settings.AutoCheckUpdates = ChkAutoUpdates.IsChecked == true;
        _settings.AutoSyncCatalog = ChkAutoUpdates.IsChecked == true;
        _settings.AutoStageUpdates = ChkAutoStageUpdates.IsChecked == true;
        _settings.WidgetSide = SideLeft.IsChecked == true ? "left" : "right";
        _settings.WidgetAutoHide = VisAutoHide.IsChecked == true;
        _settings.NotifyLowBattery = ChkNotifyLow.IsChecked == true;
        _settings.NotifyFullCharge = ChkNotifyFull.IsChecked == true;
        _settings.NotifySound = ChkNotifySound.IsChecked == true;
        _settings.UsbRefreshMinutes = Int2.IsChecked == true ? 2 : Int10.IsChecked == true ? 10 : IntOff.IsChecked == true ? 0 : 5;
        _settings.DualSenseBtAutoWake = ChkDsWake.IsChecked == true;

        UpdateAutoStageRowState();
        UpdateSoundPreviewVisibility();
        UpdateHandleColorSection();
        _settings.Save();
        GeneralSettingsChanged?.Invoke();

        if (!wasAutoStage && _settings.AutoStageUpdates && _settings.AutoCheckUpdates && _availableUpdate is not null && !_updateStaged)
            AutoStageEnabledRequested?.Invoke();
    }

    private void OnReportDeviceClick(object sender, RoutedEventArgs e) => ReportDeviceRequested?.Invoke();

    private void OnOpenDataFolderClick(object sender, RoutedEventArgs e)
    {
        try
        {
            AppPaths.EnsureDir();
            Process.Start(new ProcessStartInfo("explorer.exe", AppPaths.DataDir) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Error("SettingsWindow.OpenDataFolder", ex);
        }
    }

    private void OnOpenAboutClick(object sender, RoutedEventArgs e)
    {
        _showingAbout = true;
        ShowActiveTab(animate: true, slideFromX: 16);
    }

    private void OnAboutBackClick(object sender, RoutedEventArgs e)
    {
        _showingAbout = false;
        ShowActiveTab(animate: true, slideFromX: -12);
    }

    public void SetUpdateStatus(UpdateReleaseInfo? info, string statusText, bool busy = false, bool isStaged = false)
    {
        void Apply()
        {
            _availableUpdate = info;
            _updateStaged = isStaged;
            CheckUpdatesNowBtn.IsEnabled = !busy;
            LblAboutCheckUpdates.Text = info is not null
                ? (_updateStaged
                    ? $"{L.F("update.stagedReady", info.Version)} — {L.T("update.applyNowBtn")}"
                    : $"{L.F("update.bannerTitle", info.Version)} — {L.T("update.installBtn")}")
                : L.T("update.checkNow");
            LblAboutUpdateStatus.Text = statusText;
            var cat = DeviceCatalog.Current;
            int modelCount = cat.SteelSeriesByPid.Count + cat.LogitechReceivers.Count + cat.LogitechHeadsetsByPid.Count;
            LblAboutCatalog.Text = L.F("update.catalogInfo", cat.CatalogVersion, modelCount, L.CatalogVersion, ThemeCatalog.Current.CatalogVersion);
        }
        if (Dispatcher.CheckAccess()) Apply();
        else Dispatcher.Invoke(Apply);
    }

    private void OnCheckUpdatesNowClick(object sender, RoutedEventArgs e)
    {
        if (_availableUpdate is not null)
        {
            UpdateInstallRequested?.Invoke(_availableUpdate);
            return;
        }
        SetUpdateStatus(null, L.T("update.checking"), busy: true);
        CheckUpdatesRequested?.Invoke();
    }

    private void OnOpenGithubClick(object sender, RoutedEventArgs e) => OpenExternalUrl(AppPaths.RepoUrl);

    private void OnOpenReleasesClick(object sender, RoutedEventArgs e) => OpenExternalUrl(AppPaths.ReleasesUrl);

    private void OnReplayTourClick(object sender, RoutedEventArgs e) => ReplayTourRequested?.Invoke();

    private static void OpenExternalUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Error("SettingsWindow.OpenUrl", ex);
        }
    }

    private void OnNavChanged(object sender, RoutedEventArgs e)
    {
        if (AppearanceTab is null || GeneralTab is null || AboutTab is null) return;
        StopHotkeyRecording();
        _showingAbout = false;
        ShowActiveTab(animate: true, slideFromY: 8);
    }

    private void ShowActiveTab(bool animate, double slideFromX = 0, double slideFromY = 0)
    {
        if (AppearanceTab is null || GeneralTab is null || AboutTab is null) return;

        bool showAppearance = !_showingAbout && NavAppearance.IsChecked == true;
        GeneralTab.Visibility = !_showingAbout && !showAppearance ? Visibility.Visible : Visibility.Collapsed;
        AppearanceTab.Visibility = showAppearance ? Visibility.Visible : Visibility.Collapsed;
        AboutTab.Visibility = _showingAbout ? Visibility.Visible : Visibility.Collapsed;
        ContentScroll?.ScrollToTop();

        if (!animate || ContentStage is null || ContentSlide is null) return;

        var ease = UiMotion.EaseOut;
        var quint = UiMotion.QuintOut;
        ContentStage.Opacity = 0;
        ContentSlide.X = slideFromX;
        ContentSlide.Y = slideFromY;
        ContentStage.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(210)) { EasingFunction = ease });
        if (Math.Abs(slideFromX) > 0.1)
            ContentSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(slideFromX, 0, TimeSpan.FromMilliseconds(240)) { EasingFunction = quint });
        if (Math.Abs(slideFromY) > 0.1)
            ContentSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(slideFromY, 0, TimeSpan.FromMilliseconds(230)) { EasingFunction = quint });
    }

    private void UpdateHotkeyUi(string? warningKey = null)
    {
        if (HotkeyDisplayText is null || HotkeyRecordBtn is null) return;
        if (_recordingHotkey)
        {
            HotkeyDisplayText.Text = L.T("general.hotkeyPrompt");
            HotkeyDisplayText.Foreground = (Brush)FindResource("Accent.Text");
            HotkeyRecordBtn.BorderBrush = (Brush)FindResource("Accent");
        }
        else if (HotkeySpec.TryParse(_settings.PanelHotkey, out var spec))
        {
            HotkeyDisplayText.Text = spec.DisplayText;
            HotkeyDisplayText.Foreground = (Brush)FindResource("Text.Primary");
            HotkeyRecordBtn.BorderBrush = (Brush)FindResource("Badge.Stroke");
        }
        else
        {
            HotkeyDisplayText.Text = L.T("general.hotkeyOff");
            HotkeyDisplayText.Foreground = (Brush)FindResource("Text.Tertiary");
            HotkeyRecordBtn.BorderBrush = (Brush)FindResource("Badge.Stroke");
        }

        if (!string.IsNullOrEmpty(warningKey))
        {
            HotkeyStatusText.Text = L.T(warningKey);
            HotkeyStatusText.Visibility = Visibility.Visible;
        }
        else
        {
            HotkeyStatusText.Visibility = Visibility.Collapsed;
        }
    }

    private void StopHotkeyRecording(string? warningKey = null)
    {
        if (!_recordingHotkey) return;
        _recordingHotkey = false;
        HotkeyRecordingChanged?.Invoke(false);
        UpdateHotkeyUi(warningKey);
    }

    private void OnHotkeyRecordClick(object sender, RoutedEventArgs e)
    {
        if (_recordingHotkey)
        {
            StopHotkeyRecording();
            return;
        }
        _recordingHotkey = true;
        HotkeyRecordingChanged?.Invoke(true);
        UpdateHotkeyUi();
    }

    private void OnHotkeyClearClick(object sender, RoutedEventArgs e)
    {
        StopHotkeyRecording();
        CommitHotkey("");
    }

    private void OnHotkeyResetClick(object sender, RoutedEventArgs e)
    {
        StopHotkeyRecording();
        CommitHotkey(HotkeySpec.DefaultHotkey);
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_recordingHotkey) return;

        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        e.Handled = true;

        if (key == Key.Escape)
        {
            StopHotkeyRecording();
            return;
        }

        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.None)
            return;

        bool winPressed = Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin);
        if (!HotkeySpec.TryFromWpfKey(Keyboard.Modifiers, key, winPressed, out var spec))
        {
            if (Keyboard.Modifiers != ModifierKeys.None || winPressed)
                StopHotkeyRecording("general.hotkeyBlocked");
            return;
        }

        _recordingHotkey = false;
        CommitHotkey(spec.CanonicalText);
    }

    private void CommitHotkey(string combo)
    {
        string previous = _settings.PanelHotkey;
        bool ok = HotkeyChangeRequested?.Invoke(combo) ?? true;
        if (!ok)
        {
            HotkeyChangeRequested?.Invoke(previous);
            UpdateHotkeyUi("general.hotkeyConflict");
            return;
        }

        _settings.PanelHotkey = combo;
        _settings.Save();
        UpdateHotkeyUi();
    }

    private void OnTitleBarDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
