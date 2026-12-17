using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using SoGs.Core;
using SoGs.Interop;

namespace SoGs.Ui;

public partial class DeviceReportWindow : Window
{
    private const int ListenDurationSeconds = 30;

    private readonly Settings _settings;
    private readonly Func<IReadOnlyList<MergedDevice>> _supportedDevicesProvider;
    private BlurUnderlay? _blur;
    private int _step = 1;
    private bool _useGithubMethod = true;
    private CancellationTokenSource? _listenCts;
    private readonly DispatcherTimer _countdownTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private int _secondsRemaining = ListenDurationSeconds;

    private readonly List<(TextBox ModelBox, TextBox PctBox)> _manualInputs = new();
    private List<SniffedHidDevice> _sniffedHid = new();
    private List<BluetoothBatteryDevice> _btDevices = new();
    private readonly HashSet<string> _selectedUnsupportedIds = new(StringComparer.OrdinalIgnoreCase);
    private string? _savedReportPath;
    private string? _savedReportContent;
    private readonly Action _onThemeChanged;

    public DeviceReportWindow(Settings settings, Func<IReadOnlyList<MergedDevice>> supportedDevicesProvider)
    {
        _settings = settings;
        _supportedDevicesProvider = supportedDevicesProvider;
        InitializeComponent();

        _countdownTimer.Tick += OnCountdownTick;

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
            });
        };
        ThemeEngine.Changed += _onThemeChanged;
        Closed += (_, _) =>
        {
            ThemeEngine.Changed -= _onThemeChanged;
            StopListening();
            _blur?.Sync();
        };

        ApplyLocalizedStrings();
        AddManualRow();
        GoToStep(1, animate: false);

        Opacity = 0;
        RootScale.ScaleX = 0.96;
        RootScale.ScaleY = 0.96;
        Loaded += (_, _) =>
        {
            FitToWorkArea();
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
            RootScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            RootScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
        };
    }

    private void FitToWorkArea()
    {
        try
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            var wa = PlacementMath.GetMonitorForCursor(dpi.DpiScaleX, dpi.DpiScaleY).WorkAreaDips;
            if (wa.Height < 200) wa = SystemParameters.WorkArea;
            Height = Math.Min(560, Math.Max(380, wa.Height - 24));
        }
        catch { }
    }

    private void SyncChrome()
    {
        NativeWindow.ApplyDwmChrome(this, ThemeEngine.IsDark, ThemeEngine.CurrentSurface);
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        _blur?.Update(16.0 * dpi, ThemeEngine.BlurActive ? 1.0 : 0.0);
    }

    private void ApplyLocalizedStrings()
    {
        Title = $"SoG's — {L.T("report.title")}";
        HeaderLogoSlot.Content = Logos.Create(_settings.Logo, 20, ThemeEngine.AccentColor);
        CancelTopBtn.Content = L.T("wizard.cancel");
        BackBtn.Content = L.T("wizard.back");

        LblS1Title.Text = L.T("report.title");
        LblS1Body.Text = L.T("report.step1Body");
        LblMissingTitle.Text = L.T("report.missingLabel");
        LblMissingOpt.Text = L.T("report.optional");
        LblAddRow.Text = L.T("report.addAnother");
        LblTipPowerTitle.Text = L.T("report.tipPowerTitle");
        LblTipPowerBody.Text = L.T("report.tipPowerBody");
        LblTipSwTitle.Text = L.T("report.tipSoftwareTitle");
        LblTipSwBody.Text = L.T("report.tipSoftwareBody");

        LblS2Title.Text = L.T("report.step2Title");
        LblS2Body.Text = L.T("report.step2Body");
        LblSecondsUnit.Text = L.T("report.secondsUnit");
        LblHintMouse.Text = L.T("report.hintMouse");
        LblHintKeys.Text = L.T("report.hintKeys");
        LblHintHeadset.Text = L.T("report.hintHeadset");
        LblPasswordWarn.Text = L.T("report.passwordWarn");

        HintMouseIcon.Content = DeviceIcons.CreateDeviceIcon(DeviceKind.Mouse, 18, (Brush)FindResource("Text.Secondary"));
        HintKeysIcon.Content = DeviceIcons.CreateDeviceIcon(DeviceKind.Keyboard, 18, (Brush)FindResource("Text.Secondary"));
        HintHeadsetIcon.Content = DeviceIcons.CreateDeviceIcon(DeviceKind.Headset, 18, (Brush)FindResource("Text.Secondary"));

        LblS3Title.Text = L.T("report.step3Title");
        LblS3Body.Text = L.T("report.step3Body");
        LblSupportedHeading.Text = L.T("report.supported");
        LblUnsupportedHeading.Text = L.T("report.unsupported");
        LblLegendSent.Text = L.T("report.legendSent");
        LblLegendNone.Text = L.T("report.legendNone");
        LblNoTrafficWarn.Text = L.T("report.noTrafficWarn");
        LblS3Footnote.Text = L.T("report.step3Footnote");

        LblS4Title.Text = L.T("report.step4Title");
        LblS4Includes.Text = L.T("report.step4Includes");
        LblIncPackets.Text = L.T("report.incPackets");
        LblIncVersions.Text = L.T("report.incVersions");
        LblStrippedTitle.Text = L.T("report.strippedTitle");
        LblStripSerial.Text = $"—  {L.T("report.strippedSerial")}";
        LblStripBtAddr.Text = $"—  {L.T("report.strippedBtAddr")}";
        LblStripPc.Text = $"—  {L.T("report.strippedPc")}";
        LblStripUser.Text = $"—  {L.T("report.strippedUser")}";
        LblStripNonPeriph.Text = $"—  {L.T("report.strippedNonPeriph")}";
        LblOpenNotepad.Text = L.T("report.openNotepad");
        LblSimilarIssues.Text = L.T("report.similarRequests");
        LblMethodHeading.Text = L.T("report.methodHeading");
        LblMethodGithub.Text = L.T("report.methodGithub");
        LblMethodGithubDesc.Text = L.T("report.methodGithubDesc");
        LblMethodLocal.Text = L.T("report.methodLocal");
        LblMethodLocalDesc.Text = L.T("report.methodLocalDesc");
        LblNoGithubFallback.Text = L.T("report.noGithubFallback");
        LblEmailDesc.Text = L.T("report.emailDesc");
        BtnOpenGmail.Content = L.T("report.openGmail");
        BtnOpenOutlook.Content = L.T("report.openOutlook");
        BtnOpenMailApp.Content = L.T("report.openMailApp");
        BtnOpenFolderEmail.Content = L.T("report.openFolder");
        EmailFallbackWrap.Visibility = string.IsNullOrWhiteSpace(AppPaths.ContactEmail) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void AddManualRow()
    {
        if (_manualInputs.Count >= 4) return;

        var grid = new Grid { Margin = new Thickness(0, 0, 0, 7) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });

        var modelBox = CreatePlaceholderTextBox(L.T("report.modelPlaceholder"));
        var pctBox = CreatePlaceholderTextBox(L.T("report.pctPlaceholder"));

        Grid.SetColumn(modelBox.Container, 0);
        Grid.SetColumn(pctBox.Container, 1);
        pctBox.Container.Margin = new Thickness(8, 0, 0, 0);

        grid.Children.Add(modelBox.Container);
        grid.Children.Add(pctBox.Container);

        ManualRowsHost.Children.Add(grid);
        _manualInputs.Add((modelBox.Input, pctBox.Input));
    }

    private (Grid Container, TextBox Input) CreatePlaceholderTextBox(string placeholder)
    {
        var wrap = new Grid();
        var tb = new TextBox
        {
            Style = (Style)FindResource("RoundedTextBox"),
            FontSize = 12.5,
            Height = 36,
        };
        var hint = new TextBlock
        {
            Text = placeholder,
            FontSize = 12.5,
            Foreground = (Brush)FindResource("Text.Tertiary"),
            Margin = new Thickness(11, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        tb.TextChanged += (_, _) => hint.Visibility = string.IsNullOrEmpty(tb.Text) ? Visibility.Visible : Visibility.Collapsed;
        wrap.Children.Add(tb);
        wrap.Children.Add(hint);
        return (wrap, tb);
    }

    private void GoToStep(int step, bool animate = true, bool forward = true)
    {
        _step = step;
        Step1Panel.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        Step2Panel.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        Step3Panel.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;
        Step4Panel.Visibility = step == 4 ? Visibility.Visible : Visibility.Collapsed;
        StepScroll.ScrollToTop();

        BackBtn.Visibility = step is 3 or 4 ? Visibility.Visible : Visibility.Collapsed;
        SecondaryActionBtn.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;
        SecondaryActionBtn.Content = L.T("report.relisten");

        PrimaryActionBtn.Content = step switch
        {
            1 => L.T("report.startListen"),
            2 => L.T("report.stopListen"),
            3 => L.T("wizard.continue"),
            _ => _useGithubMethod ? L.T("report.submitGithub") : L.T("report.submitLocal"),
        };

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
            UiMotion.StaggerPanelChildren(activePanel, offsetY: 10, stepDelayMs: 36, durationMs: 240);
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

    private async Task StartPassiveListenAsync()
    {
        StopListening();
        _listenCts = new CancellationTokenSource();
        var token = _listenCts.Token;

        _secondsRemaining = ListenDurationSeconds;
        CountdownNumber.Text = _secondsRemaining.ToString();
        TrafficStatusText.Text = L.T("report.noTrafficYet");
        ListenProgFill.Width = new GridLength(2, GridUnitType.Star);
        ListenProgRest.Width = new GridLength(98, GridUnitType.Star);
        ListenProgBar.Background = ThemeEngine.CreateBatteryBarBrush(ThemeEngine.AccentColor);

        _countdownTimer.Start();

        try
        {
            var btTask = Task.Run(BluetoothPnp.Collect, CancellationToken.None);
            var hidTask = HidPassiveSniffer.ListenAsync(
                TimeSpan.FromSeconds(ListenDurationSeconds),
                count => Dispatcher.BeginInvoke(() => TrafficStatusText.Text = L.F("report.trafficCount", count)),
                token);

            _sniffedHid = await hidTask;
            _btDevices = await btTask;
        }
        catch (Exception ex)
        {
            Log.Error("DeviceReportWindow.Listen", ex);
        }
        finally
        {
            _countdownTimer.Stop();
        }

        if (!IsVisible) return;
        PopulateStep3();
        GoToStep(3, animate: true, forward: true);
    }

    private void StopListening()
    {
        _countdownTimer.Stop();
        try { _listenCts?.Cancel(); } catch { }
        try { _listenCts?.Dispose(); } catch { }
        _listenCts = null;
    }

    private void OnCountdownTick(object? sender, EventArgs e)
    {
        _secondsRemaining = Math.Max(0, _secondsRemaining - 1);
        CountdownNumber.Text = _secondsRemaining.ToString();
        double elapsedPct = Math.Clamp((ListenDurationSeconds - _secondsRemaining) * 100.0 / ListenDurationSeconds, 2, 100);
        ListenProgFill.Width = new GridLength(elapsedPct, GridUnitType.Star);
        ListenProgRest.Width = new GridLength(Math.Max(0.01, 100 - elapsedPct), GridUnitType.Star);
    }

    private void PopulateStep3()
    {
        SupportedListHost.Children.Clear();
        UnsupportedListHost.Children.Clear();
        _selectedUnsupportedIds.Clear();

        var supported = _supportedDevicesProvider().Where(d => d.IsConnected && !d.IsStaleCache).ToList();
        var supportedHwIds = new HashSet<string>(supported.Select(d => d.HardwareId), StringComparer.OrdinalIgnoreCase);

        if (supported.Count == 0)
        {
            SupportedListHost.Children.Add(new TextBlock
            {
                Text = "—",
                FontSize = 12,
                Foreground = (Brush)FindResource("Text.Tertiary"),
            });
        }
        else
        {
            foreach (var d in supported)
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 7) };
                string pct = d.Reading.Percent.HasValue
                    ? L.FormatPercent(d.Reading.Percent.Value)
                    : d.Reading.Coarse.HasValue ? L.CoarseLabel(d.Reading.Coarse.Value) : L.T("status.wired");
                var pctTb = new TextBlock
                {
                    Text = pct,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource("Text.Primary"),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                DockPanel.SetDock(pctTb, Dock.Right);
                row.Children.Add(pctTb);

                var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                left.Children.Add(new TextBlock
                {
                    Text = "✓",
                    Foreground = (Brush)FindResource("Accent.Text"),
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(0, 0, 10, 0),
                });
                left.Children.Add(new TextBlock
                {
                    Text = d.DisplayName,
                    Foreground = (Brush)FindResource("Text.Primary"),
                });
                row.Children.Add(left);
                SupportedListHost.Children.Add(row);
            }
        }

        var unsupported = _sniffedHid
            .Where(h => !supportedHwIds.Contains(h.HardwareId))
            .OrderByDescending(h => h.HasTraffic)
            .ThenBy(h => h.ProductName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        if (unsupported.Count == 0)
        {
            UnsupportedListHost.Children.Add(new TextBlock
            {
                Text = "—",
                FontSize = 12,
                Foreground = (Brush)FindResource("Text.Tertiary"),
            });
        }
        else
        {
            foreach (var h in unsupported)
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };

                var dot = new Ellipse
                {
                    Width = 8,
                    Height = 8,
                    VerticalAlignment = VerticalAlignment.Center,
                    Fill = h.HasTraffic ? (Brush)FindResource("Accent") : Brushes.Transparent,
                    Stroke = h.HasTraffic ? (Brush)FindResource("Accent") : (Brush)FindResource("Text.Tertiary"),
                    StrokeThickness = 1.3,
                };
                DockPanel.SetDock(dot, Dock.Right);
                row.Children.Add(dot);

                var cb = new CheckBox
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 10, 0),
                    Cursor = Cursors.Hand,
                };
                string hwCopy = h.HardwareId;
                cb.Checked += (_, _) => { _selectedUnsupportedIds.Add(hwCopy); UpdateNoTrafficWarning(); };
                cb.Unchecked += (_, _) => { _selectedUnsupportedIds.Remove(hwCopy); UpdateNoTrafficWarning(); };
                DockPanel.SetDock(cb, Dock.Left);
                row.Children.Add(cb);

                var info = new StackPanel();
                info.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(h.ProductName) ? h.HardwareId : h.ProductName,
                    FontSize = 13,
                    Foreground = (Brush)FindResource("Text.Primary"),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
                info.Children.Add(new TextBlock
                {
                    Text = $"{L.T("report.usbReceiver")} · {h.HardwareId}",
                    FontSize = 11.5,
                    Foreground = (Brush)FindResource("Text.Tertiary"),
                });
                row.Children.Add(info);

                UnsupportedListHost.Children.Add(row);
            }
        }

        UpdateNoTrafficWarning();
    }

    private void UpdateNoTrafficWarning()
    {
        bool selectedWithoutTraffic = _selectedUnsupportedIds.Count > 0
                                      && _selectedUnsupportedIds.All(id => _sniffedHid.FirstOrDefault(h => h.HardwareId == id)?.HasTraffic != true);
        NoTrafficWarnBox.Visibility = selectedWithoutTraffic ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BuildAndSaveReportForStep4()
    {
        var hints = _manualInputs
            .Select(x => new ManualDeviceHint(x.ModelBox.Text.Trim(), x.PctBox.Text.Trim()))
            .Where(h => !string.IsNullOrWhiteSpace(h.BrandModel))
            .ToList();

        var supported = _supportedDevicesProvider();
        _savedReportContent = DeviceReportBuilder.BuildSanitizedReport(hints, supported, _sniffedHid, _selectedUnsupportedIds, _btDevices);
        _savedReportPath = DeviceReportBuilder.SaveReportFile(_savedReportContent);

        int totalCount = supported.Count(d => d.IsConnected && !d.IsStaleCache) + _sniffedHid.Count;
        LblIncDevices.Text = L.F("report.incDevices", totalCount);
        DoneStatusText.Visibility = Visibility.Collapsed;
        UpdateMethodCardStyles();
    }

    private void UpdateMethodCardStyles()
    {
        MethodGithubCard.Background = _useGithubMethod ? (Brush)FindResource("Accent.Soft") : (Brush)FindResource("Card.Fill");
        MethodGithubCard.BorderBrush = _useGithubMethod ? (Brush)FindResource("Accent") : (Brush)FindResource("Card.Stroke");
        MethodGithubCard.BorderThickness = new Thickness(_useGithubMethod ? 1.4 : 1);

        MethodLocalCard.Background = !_useGithubMethod ? (Brush)FindResource("Accent.Soft") : (Brush)FindResource("Card.Fill");
        MethodLocalCard.BorderBrush = !_useGithubMethod ? (Brush)FindResource("Accent") : (Brush)FindResource("Card.Stroke");
        MethodLocalCard.BorderThickness = new Thickness(!_useGithubMethod ? 1.4 : 1);

        if (_step == 4)
            PrimaryActionBtn.Content = _useGithubMethod ? L.T("report.submitGithub") : L.T("report.submitLocal");
    }

    private void OnSelectGithubMethod(object sender, MouseButtonEventArgs e)
    {
        _useGithubMethod = true;
        UpdateMethodCardStyles();
    }

    private void OnSelectLocalMethod(object sender, MouseButtonEventArgs e)
    {
        _useGithubMethod = false;
        UpdateMethodCardStyles();
    }

    private void OnOpenNotepadClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_savedReportPath)) return;
        try
        {
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{_savedReportPath}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Error("DeviceReportWindow.OpenNotepad", ex);
        }
    }

    private string ResolvePrimaryDeviceQuery()
    {
        string? typed = _manualInputs.Select(x => x.ModelBox.Text.Trim()).FirstOrDefault(s => !string.IsNullOrEmpty(s));
        if (!string.IsNullOrEmpty(typed)) return typed;
        var selected = _sniffedHid.FirstOrDefault(h => _selectedUnsupportedIds.Contains(h.HardwareId));
        return selected is not null && !string.IsNullOrWhiteSpace(selected.ProductName)
            ? selected.ProductName
            : (selected?.HardwareId ?? "");
    }

    private (string Subject, string ShortBody) BuildEmailDraft()
    {
        string dev = ResolvePrimaryDeviceQuery();
        string subject = string.IsNullOrWhiteSpace(dev) ? "[SoG's Device Report]" : $"[SoG's Device Report] {dev}";
        string excerpt = _savedReportContent ?? "";
        if (excerpt.Length > 1500) excerpt = excerpt[..1500] + "\n...(truncated - please attach the saved .txt report file)";
        string body = $"Device: {dev}\n\n{excerpt}";
        return (subject, body);
    }

    private void OnSimilarIssuesClick(object sender, RoutedEventArgs e)
    {
        try
        {
            string url = DeviceReportBuilder.BuildSimilarIssuesUrl(ResolvePrimaryDeviceQuery());
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Error("DeviceReportWindow.SimilarIssues", ex);
        }
    }

    private void OnToggleEmailFallbackClick(object sender, RoutedEventArgs e)
    {
        EmailOptionsCard.Visibility = EmailOptionsCard.Visibility == Visibility.Visible
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private void OpenEmailUrl(string url)
    {
        if (!string.IsNullOrEmpty(_savedReportContent))
        {
            try { Clipboard.SetText(_savedReportContent); } catch { }
        }
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Error("DeviceReportWindow.Email", ex); }
        DoneStatusText.Text = L.T("report.doneNotice");
        DoneStatusText.Visibility = Visibility.Visible;
    }

    private void OnOpenGmailClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(AppPaths.ContactEmail)) return;
        var (sub, body) = BuildEmailDraft();
        OpenEmailUrl(DeviceReportBuilder.BuildGmailComposeUrl(AppPaths.ContactEmail, sub, body));
    }

    private void OnOpenOutlookClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(AppPaths.ContactEmail)) return;
        var (sub, body) = BuildEmailDraft();
        OpenEmailUrl(DeviceReportBuilder.BuildOutlookComposeUrl(AppPaths.ContactEmail, sub, body));
    }

    private void OnOpenMailAppClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(AppPaths.ContactEmail)) return;
        var (sub, body) = BuildEmailDraft();
        OpenEmailUrl(DeviceReportBuilder.BuildMailtoUrl(AppPaths.ContactEmail, sub, body));
    }

    private void OnOpenReportFolderClick(object sender, RoutedEventArgs e)
    {
        try
        {
            AppPaths.EnsureDir(System.IO.Path.Combine(AppPaths.ReportsDir, "x"));
            Process.Start(new ProcessStartInfo("explorer.exe", AppPaths.ReportsDir) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Error("DeviceReportWindow.OpenFolder", ex);
        }
    }

    private void OnAddManualRowClick(object sender, RoutedEventArgs e) => AddManualRow();

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        if (_step == 3) GoToStep(1, animate: true, forward: false);
        else if (_step == 4) GoToStep(3, animate: true, forward: false);
    }

    private async void OnSecondaryActionClick(object sender, RoutedEventArgs e)
    {
        if (_step == 3)
        {
            GoToStep(2, animate: true, forward: false);
            await StartPassiveListenAsync();
        }
    }

    private async void OnPrimaryActionClick(object sender, RoutedEventArgs e)
    {
        if (_step == 1)
        {
            GoToStep(2, animate: true, forward: true);
            await StartPassiveListenAsync();
        }
        else if (_step == 2)
        {
            StopListening();
        }
        else if (_step == 3)
        {
            BuildAndSaveReportForStep4();
            GoToStep(4, animate: true, forward: true);
        }
        else if (_step == 4)
        {
            if (!string.IsNullOrEmpty(_savedReportContent))
            {
                try { Clipboard.SetText(_savedReportContent); } catch { }
            }

            try
            {
                if (_useGithubMethod)
                {
                    Process.Start(new ProcessStartInfo(AppPaths.NewDeviceIssueUrl) { UseShellExecute = true });
                }
                else
                {
                    AppPaths.EnsureDir(System.IO.Path.Combine(AppPaths.ReportsDir, "x"));
                    Process.Start(new ProcessStartInfo("explorer.exe", AppPaths.ReportsDir) { UseShellExecute = true });
                }
            }
            catch (Exception ex)
            {
                Log.Error("DeviceReportWindow.Submit", ex);
            }

            DoneStatusText.Text = L.T("report.doneNotice");
            DoneStatusText.Visibility = Visibility.Visible;
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        StopListening();
        Close();
    }

    private void OnDragWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }
}
