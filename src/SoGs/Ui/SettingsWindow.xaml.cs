using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SoGs.Core;
using SoGs.Interop;

namespace SoGs.Ui;

public partial class SettingsWindow : Window
{
    private readonly Settings _settings;
    private BlurUnderlay? _blur;
    private bool _loading;
    private bool _suppressFullRebuild;
    private bool _recordingHotkey;
    private IReadOnlyList<MergedDevice> _liveDevices = Array.Empty<MergedDevice>();
    private readonly DispatcherTimer _copyResetTimer = new() { Interval = TimeSpan.FromSeconds(2.5) };
    private readonly DispatcherTimer _saveDebounce = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private bool _pendingSave;
    private bool _pendingAppearanceBroadcast;
    private bool _pendingGeneralBroadcast;

    public event Action? AppearanceChanged;
    public event Action? GeneralSettingsChanged;
    public event Action<bool>? AutostartChanged;
    public event Action<string>? DeviceUnhidden;
    public event Action<bool>? HotkeyRecordingChanged;
    public Func<string, bool>? HotkeyChangeRequested;

    public SettingsWindow(Settings settings)
    {
        _settings = settings;
        InitializeComponent();

        _copyResetTimer.Tick += (_, _) =>
        {
            _copyResetTimer.Stop();
            CopiedNotice.Visibility = Visibility.Collapsed;
        };
        _saveDebounce.Tick += (_, _) => FlushPendingSave();

        ColorWheel.ColorChanged += OnWheelColorChanged;
        SourceInitialized += (_, _) =>
        {
            _blur = BlurUnderlay.Attach(this);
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
        Deactivated += (_, _) => StopHotkeyRecording();
        PreviewKeyDown += OnWindowPreviewKeyDown;
        ThemeEngine.Changed += () => Dispatcher.Invoke(() =>
        {
            SyncChrome();
            if (_suppressFullRebuild)
            {
                RenderLivePreviewCard();
            }
            else
            {
                RefreshPreviewAndSelectors();
            }
        });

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

    public void FlushPendingSave()
    {
        _saveDebounce.Stop();
        if (!_pendingSave) return;
        _pendingSave = false;
        bool app = _pendingAppearanceBroadcast;
        bool gen = _pendingGeneralBroadcast;
        _pendingAppearanceBroadcast = false;
        _pendingGeneralBroadcast = false;
        _settings.Save();
        if (app)
        {
            RefreshPreviewAndSelectors();
            AppearanceChanged?.Invoke();
        }
        if (gen) GeneralSettingsChanged?.Invoke();
    }

    public void OpenAndFocus()
    {
        SyncFromSettings();
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        SyncChrome();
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

            LangAuto.IsChecked = _settings.Language == "auto";
            LangTr.IsChecked = _settings.Language == "tr";
            LangEn.IsChecked = _settings.Language == "en";

            ChkAutostart.IsChecked = Autostart.IsEnabled();
            UpdateHotkeyUi();
            ChkWidgetEnabled.IsChecked = _settings.WidgetEnabled;
            ChkWidgetAutoHide.IsChecked = _settings.WidgetAutoHide;
            SideLeft.IsChecked = _settings.WidgetSide == "left";
            SideRight.IsChecked = _settings.WidgetSide != "left";

            LowThresholdSlider.Value = _settings.LowBatteryThreshold;
            LowThresholdText.Text = L.FormatPercent(_settings.LowBatteryThreshold);
            NotifyWidget.IsChecked = _settings.NotifyPlace == "widget";
            NotifyWindows.IsChecked = _settings.NotifyPlace == "windows";
            NotifyOff.IsChecked = _settings.NotifyPlace == "off";
            ChkNotifyFull.IsChecked = _settings.NotifyFullCharge;
            ChkNotifySound.IsChecked = _settings.NotifySound;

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
        NavAppearance.Content = L.T("settings.tab.appearance");
        NavGeneral.Content = L.T("settings.tab.general");
        PreviewHeading.Text = L.T("appearance.preview");

        LblThemes.Text = L.T("appearance.themes");
        LblCustomWheel.Text = L.T("appearance.customWheel");
        LblBrightness.Text = L.T("appearance.brightness");
        LblSelectedColor.Text = L.T("appearance.selectedColor");
        LblLogo.Text = L.T("appearance.logo");
        LblSurface.Text = L.T("appearance.surface");
        SurfGlass.Content = L.T("appearance.surface.glass");
        SurfSystem.Content = L.T("appearance.surface.system");
        SurfSolid.Content = L.T("appearance.surface.solid");
        LblBlur.Text = L.T("appearance.blur");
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
        LangAuto.Content = L.T("general.lang.auto");
        LangTr.Content = L.T("general.lang.tr");
        LangEn.Content = L.T("general.lang.en");
        LblStartup.Text = L.T("general.startup");
        LblHotkey.Text = L.T("general.hotkey");
        LblHotkeyDesc.Text = L.T("general.hotkeyDesc");
        HotkeyResetBtn.Content = L.T("general.hotkeyReset");
        HotkeyClearBtn.Content = L.T("general.hotkeyClear");
        UpdateHotkeyUi();

        LblWidgetSec.Text = L.T("general.widget");
        LblWidgetEnable.Text = L.T("general.widgetEnable");
        LblWidgetAutoHide.Text = L.T("general.widgetAutoHide");
        LblWidgetSide.Text = L.T("general.widgetSide");
        SideLeft.Content = L.T("general.side.left");
        SideRight.Content = L.T("general.side.right");

        LblNotifySec.Text = L.T("general.notifications");
        LblLowThreshold.Text = L.T("general.lowThreshold");
        LblNotifyPlace.Text = L.T("general.notifyPlace");
        NotifyWidget.Content = L.T("general.notify.widget");
        NotifyWindows.Content = L.T("general.notify.windows");
        NotifyOff.Content = L.T("general.notify.off");
        LblNotifyFull.Text = L.T("general.notifyFull");
        LblNotifySound.Text = L.T("general.notifySound");

        LblHardwareSec.Text = L.T("general.refreshHardware");
        LblUsbInterval.Text = L.T("general.usbInterval");
        Int2.Content = L.F("general.interval.mins", 2);
        Int5.Content = L.F("general.interval.mins", 5);
        Int10.Content = L.F("general.interval.mins", 10);
        IntOff.Content = L.T("general.interval.off");
        LblDsWake.Text = L.T("general.dsAutoWake");
        LblDsWakeDesc.Text = L.T("general.dsAutoWakeDesc");

        LblHiddenSec.Text = L.T("general.hiddenDevices");
        LblDeviceSupport.Text = L.T("general.deviceSupport");
        LblDeviceSupportDesc.Text = L.T("general.deviceSupportDesc");
        CopyIdsBtn.Content = L.T("action.copyDeviceIds");
        CopiedNotice.Text = L.T("action.copied");
        BrightnessPctText.Text = L.FormatPercent((int)Math.Round(BrightnessSlider.Value));
        OpacityPctText.Text = L.FormatPercent(_settings.GlassOpacity);
        LowThresholdText.Text = L.FormatPercent(_settings.LowBatteryThreshold);
    }

    private void RefreshPreviewAndSelectors()
    {
        TitleLogoSlot.Content = Logos.Create(_settings.Logo, 18, ThemeEngine.AccentColor);
        RenderLivePreviewCard();
        BuildThemeSwatches();
        BuildLogoCards();
    }

    private void RenderLivePreviewCard()
    {
        PreviewLogoSlot.Content = Logos.Create(_settings.Logo, 18, ThemeEngine.AccentColor);
        PreviewBadgeSlot.Children.Clear();

        var live = _liveDevices.FirstOrDefault(d => d.IsConnected && !d.IsStaleCache)
                   ?? _liveDevices.FirstOrDefault();

        if (live is not null)
        {
            PreviewDeviceName.Text = live.DisplayName;
            PreviewPctText.Text = live.Reading.Percent.HasValue
                ? $"{live.Reading.Percent.Value}%"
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
            ApplyPreviewBarBrush(barCol);
        }
        else
        {
            PreviewDeviceName.Text = L.T("panel.emptyTitle");
            PreviewPctText.Text = "—";
            PreviewPctText.Foreground = (Brush)FindResource("Accent.Text");
            PreviewBarColFill.Width = new GridLength(65, GridUnitType.Star);
            PreviewBarColEmpty.Width = new GridLength(35, GridUnitType.Star);
            ApplyPreviewBarBrush(ThemeEngine.AccentColor);
        }
    }

    private void ApplyPreviewBarBrush(Color barCol)
    {
        var barGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        barGrad.GradientStops.Add(new GradientStop(ColorMath.Lighten(barCol, 0.34), 0));
        barGrad.GradientStops.Add(new GradientStop(barCol, 1));
        barGrad.Freeze();
        PreviewBarFill.Background = barGrad;
    }

    private void BuildThemeSwatches()
    {
        ThemeSwatchesPanel.Children.Clear();
        Color winAccent = ThemeEngine.ReadWindowsAccent(ThemeEngine.IsDark);
        Color customCol = ColorMath.FromHex(_settings.CustomHex);
        var items = ThemeEngine.Presets
            .Select(p => (p.Id, ColorMath.FromHex(p.Hex), L.T(p.NameKey), L.T(p.DescKey)))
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
                BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)),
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
                // Never overwrite CustomHex when switching to a preset so the user's saved custom color is always remembered.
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
        if (_settings.HiddenDevices.Count == 0)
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

        foreach (var entry in _settings.HiddenDevices.Values.OrderBy(e => e.FriendlyName, StringComparer.CurrentCultureIgnoreCase))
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
    }

    private void OnWheelColorChanged(Color color, bool changedHueOrSat)
    {
        if (_loading) return;
        _ = changedHueOrSat;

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

    private void OnLanguageChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.Language = LangTr.IsChecked == true ? "tr" : LangEn.IsChecked == true ? "en" : "auto";
        L.SetLanguage(_settings.Language);
        _settings.Save();
        ApplyLocalizedText();
        RefreshPreviewAndSelectors();
        BuildHiddenList();
        AppearanceChanged?.Invoke();
        GeneralSettingsChanged?.Invoke();
    }

    private void OnAutostartToggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool on = ChkAutostart.IsChecked == true;
        Autostart.SetEnabled(on);
        AutostartChanged?.Invoke(on);
    }

    private void OnThresholdChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || LowThresholdText is null) return;
        int val = (int)Math.Round(e.NewValue);
        LowThresholdText.Text = L.FormatPercent(val);
        _settings.LowBatteryThreshold = val;
        ScheduleDebouncedSave(broadcastGeneral: true);
    }

    private void OnGeneralOptionChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.WidgetEnabled = ChkWidgetEnabled.IsChecked == true;
        _settings.WidgetAutoHide = ChkWidgetAutoHide.IsChecked == true;
        _settings.WidgetSide = SideLeft.IsChecked == true ? "left" : "right";
        _settings.NotifyPlace = NotifyWindows.IsChecked == true ? "windows" : NotifyOff.IsChecked == true ? "off" : "widget";
        _settings.NotifyFullCharge = ChkNotifyFull.IsChecked == true;
        _settings.NotifySound = ChkNotifySound.IsChecked == true;
        _settings.UsbRefreshMinutes = Int2.IsChecked == true ? 2 : Int10.IsChecked == true ? 10 : IntOff.IsChecked == true ? 0 : 5;
        _settings.DualSenseBtAutoWake = ChkDsWake.IsChecked == true;

        _settings.Save();
        GeneralSettingsChanged?.Invoke();
    }

    private async void OnCopyDeviceIdsClick(object sender, RoutedEventArgs e)
    {
        CopyIdsBtn.IsEnabled = false;
        try
        {
            string report = await Task.Run(DeviceIdExporter.CaptureAndFormat);
            Clipboard.SetText(report);
            CopiedNotice.Visibility = Visibility.Visible;
            _copyResetTimer.Stop();
            _copyResetTimer.Start();
        }
        catch (Exception ex)
        {
            Log.Error("SettingsWindow.CopyDeviceIds", ex);
        }
        finally
        {
            CopyIdsBtn.IsEnabled = true;
        }
    }

    private void OnNavChanged(object sender, RoutedEventArgs e)
    {
        if (AppearanceTab is null || GeneralTab is null) return;
        StopHotkeyRecording();
        bool showAppearance = NavAppearance.IsChecked == true;
        AppearanceTab.Visibility = showAppearance ? Visibility.Visible : Visibility.Collapsed;
        GeneralTab.Visibility = showAppearance ? Visibility.Collapsed : Visibility.Visible;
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

        if (key == Key.Back && Keyboard.Modifiers == ModifierKeys.None)
        {
            StopHotkeyRecording();
            CommitHotkey("");
            return;
        }

        bool winPressed = Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin);
        if (!HotkeySpec.TryFromWpfKey(Keyboard.Modifiers, key, winPressed, out var spec))
        {
            // Distinguish blocked system combo vs plain unmodified key press.
            bool hasMod = Keyboard.Modifiers != ModifierKeys.None || winPressed;
            if (hasMod)
                UpdateHotkeyUi("general.hotkeyBlocked");
            return;
        }

        _recordingHotkey = false;
        CommitHotkey(spec.CanonicalText);
    }

    private void CommitHotkey(string canonical)
    {
        string previous = _settings.PanelHotkey;
        bool ok = HotkeyChangeRequested?.Invoke(canonical) ?? true;
        if (ok)
        {
            _settings.PanelHotkey = canonical;
            _settings.Save();
            UpdateHotkeyUi();
        }
        else
        {
            // Restore previous working shortcut if Windows refused the new one due to another app conflict.
            _settings.PanelHotkey = previous;
            HotkeyChangeRequested?.Invoke(previous);
            UpdateHotkeyUi("general.hotkeyConflict");
        }
    }

    private void OnTitleBarDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        StopHotkeyRecording();
        FlushPendingSave();
        Hide();
        _blur?.Sync();
    }
}
