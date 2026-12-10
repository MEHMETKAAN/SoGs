using System.IO.Pipes;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using SoGs.Core;
using SoGs.Interop;
using SoGs.Providers;
using SoGs.Ui;

namespace SoGs;

public partial class App : Application
{
    private Settings _settings = null!;
    private ReadingCache _cache = null!;
    private HistoryStore _history = null!;
    private ReadingService _readingService = null!;
    private NotificationManager _notifications = null!;
    private PanelWindow _panel = null!;
    private SettingsWindow _settingsWindow = null!;
    private WidgetWindow _widget = null!;
    private TrayController _tray = null!;
    private GlobalHotkey? _hotkey;
    private HwndSource? _deviceWatchSource;
    private readonly DispatcherTimer _btTimer = new() { Interval = TimeSpan.FromSeconds(60) };
    private readonly DispatcherTimer _usbTimer = new();
    private CancellationTokenSource? _pipeCts;
    private bool _demoMode;
    private bool _hasInitialSnapshot;
    private IReadOnlyList<MergedDevice> _demoDevices = Array.Empty<MergedDevice>();
    private HistoryStore _demoHistory = new();

    public void Configure(bool demoMode, string pipeName)
    {
        _demoMode = demoMode;
        Startup += (_, _) => OnAppStart(pipeName);
        Exit += (_, _) => OnAppExit();
    }

    private void OnAppStart(string pipeName)
    {
        _settings = Settings.Load();
        L.SetLanguage(_settings.Language);
        ThemeEngine.Apply(_settings);

        _cache = ReadingCache.Load();
        _history = HistoryStore.Load();

        var registry = new ProviderRegistry(new IStandaloneProvider[]
        {
            new SteelSeriesProvider(),
            new DualSenseProvider(),
            new BluetoothProvider(),
            new XInputProvider(),
        });

        _readingService = new ReadingService(registry, _settings, _cache, _history);
        _notifications = new NotificationManager(_settings, DeliverNotice);

        _panel = new PanelWindow(_settings, () => _demoMode ? _demoHistory : _readingService.History);
        _settingsWindow = new SettingsWindow(_settings);
        _widget = new WidgetWindow(_settings);
        _tray = new TrayController(_settings);
        _hotkey = new GlobalHotkey();

        WireEvents();
        _hotkey.Apply(_settings.PanelHotkey);
        StartDeviceWatcher();
        StartWakePipeListener(pipeName);
        ConfigureTimers();

        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        if (_demoMode)
        {
            (_demoDevices, _demoHistory) = DemoData.Build(_settings);
            PushDevicesToUi(_demoDevices, DateTime.UtcNow, evaluateAlerts: false);
            _widget.ApplySettingsAndVisibility();
            _panel.ShowFlyout();
        }
        else
        {
            _widget.ApplySettingsAndVisibility();
            _ = _readingService.RefreshFullAsync(force: true);
        }
    }

    private void WireEvents()
    {
        _readingService.Updated += devices =>
        {
            if (Dispatcher.HasShutdownStarted) return;
            _ = Dispatcher.InvokeAsync(() =>
            {
                if (Dispatcher.HasShutdownStarted) return;
                bool initial = !_hasInitialSnapshot;
                _hasInitialSnapshot = true;
                PushDevicesToUi(devices, _readingService.LastReadUtc ?? DateTime.UtcNow, evaluateAlerts: true, isInitial: initial);
            });
        };

        _tray.TogglePanelRequested += () => _panel.ToggleFlyout();
        _tray.RefreshRequested += () => TriggerManualRefresh();
        _tray.SettingsRequested += () => _settingsWindow.OpenAndFocus();
        _tray.WidgetToggled += on =>
        {
            _settings.WidgetEnabled = on;
            _settings.Save();
            _widget.ApplySettingsAndVisibility();
            _settingsWindow.SyncWidgetToggle(on);
        };
        _tray.AutostartToggled += on => _settingsWindow.SyncAutostartToggle(on);
        _tray.ExitRequested += () => Shutdown();

        if (_hotkey is not null)
            _hotkey.Pressed += () => Dispatcher.Invoke(() => _panel.ToggleFlyout());

        _settingsWindow.HotkeyRecordingChanged += recording =>
        {
            if (_hotkey is null) return;
            if (recording) _hotkey.Unregister();
            else _hotkey.Apply(_settings.PanelHotkey);
        };
        _settingsWindow.HotkeyChangeRequested = combo => _hotkey?.Apply(combo) ?? true;

        _panel.RefreshRequested += () => TriggerManualRefresh();
        _panel.SettingsRequested += () => _settingsWindow.OpenAndFocus();
        _panel.PanelShown += () =>
        {
            if (!_demoMode) _ = _readingService.OnPanelOpenedAsync();
        };
        _panel.DeviceSettingsChanged += () =>
        {
            if (_demoMode)
            {
                (_demoDevices, _demoHistory) = DemoData.Build(_settings);
                PushDevicesToUi(_demoDevices, DateTime.UtcNow, evaluateAlerts: false);
            }
            else
            {
                _readingService.ReprojectFromSettings();
            }
        };
        _panel.DeviceHidden += key =>
        {
            if (_demoMode)
            {
                var found = _demoDevices.FirstOrDefault(d => d.CanonicalKey == key);
                if (found is not null)
                {
                    _settings.HiddenDevices[key] = new HiddenDeviceEntry(key, found.DisplayName, found.Kind, DateTime.UtcNow);
                    _settings.Save();
                    (_demoDevices, _demoHistory) = DemoData.Build(_settings);
                    PushDevicesToUi(_demoDevices, DateTime.UtcNow, evaluateAlerts: false);
                }
            }
            else
            {
                _readingService.HideDevice(key);
            }
            _settingsWindow.RefreshHiddenList();
        };

        _widget.OpenPanelRequested += () => _panel.ShowFlyout();
        _widget.RefreshRequested += () => TriggerManualRefresh();
        _widget.ExpandedHoverTriggered += () =>
        {
            if (!_demoMode) _ = _readingService.OnWidgetExpandedAsync();
        };

        _settingsWindow.AppearanceChanged += () =>
        {
            _panel.RefreshVisuals();
            _widget.RefreshVisuals();
            _tray.ApplyLocalization();
            _tray.UpdateVisuals(_demoMode ? _demoDevices : _readingService.Current);
        };
        _settingsWindow.GeneralSettingsChanged += () =>
        {
            _tray.ApplyLocalization();
            _tray.SyncChecks(_settings.WidgetEnabled, Autostart.IsEnabled());
            _widget.ApplySettingsAndVisibility();
            ConfigureTimers();
            _panel.RefreshVisuals();
        };
        _settingsWindow.AutostartChanged += on => _tray.SyncChecks(_settings.WidgetEnabled, on);
        _settingsWindow.DeviceUnhidden += key =>
        {
            if (_demoMode)
            {
                _settings.HiddenDevices.Remove(key);
                _settings.Save();
                (_demoDevices, _demoHistory) = DemoData.Build(_settings);
                PushDevicesToUi(_demoDevices, DateTime.UtcNow, evaluateAlerts: false);
            }
            else
            {
                _ = _readingService.UnhideDeviceAsync(key);
            }
        };
    }

    private void PushDevicesToUi(IReadOnlyList<MergedDevice> devices, DateTime? lastReadUtc, bool evaluateAlerts, bool isInitial = false)
    {
        _panel.UpdateDevices(devices, lastReadUtc);
        _widget.UpdateDevices(devices);
        _settingsWindow.UpdateLivePreview(devices);
        _tray.UpdateVisuals(devices);
        if (evaluateAlerts)
            _notifications.Evaluate(devices, isInitial);
    }

    private void DeliverNotice(AppNotice notice)
    {
        if (FullscreenDetector.IsFullscreenActive()) return;

        if (_settings.NotifySound)
        {
            var cue = notice.Kind switch
            {
                NoticeKind.LowBattery => SoundCue.LowBattery,
                NoticeKind.FullCharge => SoundCue.FullCharge,
                _ => SoundCue.Connected,
            };
            Sounds.Play(cue);
        }

        if (_settings.NotifyPlace == "widget" && _widget.CanShowWidgetNotice)
        {
            _widget.ShowToast(notice);
        }
        else if (_settings.NotifyPlace == "windows" || (_settings.NotifyPlace == "widget" && !_widget.CanShowWidgetNotice))
        {
            var icon = notice.Kind == NoticeKind.LowBattery
                ? System.Windows.Forms.ToolTipIcon.Warning
                : System.Windows.Forms.ToolTipIcon.Info;
            _tray.ShowBalloon(notice.Title, notice.Body, icon);
        }
    }

    private void TriggerManualRefresh()
    {
        if (_demoMode)
        {
            (_demoDevices, _demoHistory) = DemoData.Build(_settings);
            PushDevicesToUi(_demoDevices, DateTime.UtcNow, evaluateAlerts: false);
            return;
        }
        _ = _readingService.RefreshFullAsync(force: true);
    }

    private void ConfigureTimers()
    {
        _btTimer.Stop();
        _btTimer.Tick -= OnBtTimerTick;
        _btTimer.Tick += OnBtTimerTick;
        if (!_demoMode) _btTimer.Start();

        _usbTimer.Stop();
        _usbTimer.Tick -= OnUsbTimerTick;
        if (!_demoMode && _settings.UsbRefreshMinutes > 0)
        {
            _usbTimer.Interval = TimeSpan.FromMinutes(_settings.UsbRefreshMinutes);
            _usbTimer.Tick += OnUsbTimerTick;
            _usbTimer.Start();
        }
    }

    private void OnBtTimerTick(object? sender, EventArgs e) => _ = _readingService.RefreshBluetoothOnlyAsync();
    private void OnUsbTimerTick(object? sender, EventArgs e) => _ = _readingService.RefreshFullAsync(force: true);

    private void StartDeviceWatcher()
    {
        if (_demoMode) return;
        // Invisible message-only top-level receiver (no WS_VISIBLE, WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE).
        _deviceWatchSource = new HwndSource(new HwndSourceParameters("SoGsDeviceWatch")
        {
            WindowStyle = 0,
            ExtendedWindowStyle = 0x08000080,
            Width = 0,
            Height = 0,
        });
        _deviceWatchSource.AddHook((IntPtr _, int msg, IntPtr _, IntPtr _, ref bool _) =>
        {
            if (msg == NativeWindow.WM_DEVICECHANGE)
                _ = _readingService.OnDeviceArrivalAsync();
            return IntPtr.Zero;
        });
    }

    private void StartWakePipeListener(string pipeName)
    {
        _pipeCts = new CancellationTokenSource();
        var ct = _pipeCts.Token;
        Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    using var server = new NamedPipeServerStream(pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                    Dispatcher.Invoke(() => _panel.ShowFlyout());
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    Log.Error("SingleInstance.Pipe", ex);
                    await Task.Delay(500, ct).ConfigureAwait(false);
                }
            }
        }, ct);
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (!_demoMode && e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.SessionLogon)
            _ = _readingService.RefreshFullAsync(force: true);
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General)
        {
            Dispatcher.Invoke(() =>
            {
                ThemeEngine.Apply(_settings);
                _tray.UpdateVisuals(_demoMode ? _demoDevices : _readingService.Current);
            });
        }
    }

    private void OnAppExit()
    {
        try { _settingsWindow?.FlushPendingSave(); } catch { }
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _btTimer.Stop();
        _usbTimer.Stop();
        try { _pipeCts?.Cancel(); } catch { }
        try { _hotkey?.Dispose(); } catch { }
        try { _deviceWatchSource?.Dispose(); } catch { }
        try { _tray?.Dispose(); } catch { }
    }
}
