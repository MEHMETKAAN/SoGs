using System.IO.Pipes;
using System.Windows;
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
    private OnboardingWindow? _onboardingWindow;
    private DeviceReportWindow? _reportWindow;
    private DeviceWatcher? _deviceWatcher;
    private readonly DispatcherTimer _btTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private readonly DispatcherTimer _usbTimer = new();
    private readonly SemaphoreSlim _updateOpGate = new(1, 1);
    private CancellationTokenSource? _pipeCts;
    private bool _demoMode;
    private bool _startupCompleted;
    private bool _tourOverlayActive;
    private bool _hasInitialSnapshot;
    private bool _doNotDisturb;
    private bool _exited;
    private UpdateReleaseInfo? _latestAvailableUpdate;
    private IReadOnlyList<MergedDevice> _demoDevices = Array.Empty<MergedDevice>();
    private HistoryStore _demoHistory = new();

    public void Configure(bool demoMode, string pipeName)
    {
        _demoMode = demoMode;
        DispatcherUnhandledException += (_, e) =>
        {
            Log.Error("App.DispatcherUnhandled", e.Exception);
            if (!_startupCompleted)
            {
                // Never linger as an invisible zombie holding the single-instance mutex if startup failed!
                e.Handled = true;
                try { Shutdown(1); } catch { Environment.Exit(1); }
                return;
            }
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
                Log.Error("App.DomainUnhandled", ex);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error("App.UnobservedTask", e.Exception);
            e.SetObserved();
        };
        Startup += (_, _) => OnAppStart(pipeName);
        SessionEnding += (_, _) => OnAppExit();
        Exit += (_, _) => OnAppExit();
    }

    private void OnAppStart(string pipeName)
    {
        if (!_demoMode)
            Autostart.SyncOnStartup();

        _settings = Settings.Load();
        L.SetLanguage(_settings.Language);
        Sounds.VolumePercent = _settings.NotifySoundVolume;
        ThemeEngine.Apply(_settings);

        _cache = ReadingCache.Load();
        _history = HistoryStore.Load();

        var registry = new ProviderRegistry(new IStandaloneProvider[]
        {
            new SteelSeriesProvider(),
            new LogitechProvider(),
            new DualSenseProvider(),
            new BluetoothProvider(),
            new StandardHidBatteryProvider(),
            new XInputProvider(),
        });

        _readingService = new ReadingService(registry, _settings, _cache, _history);
        _notifications = new NotificationManager(_settings, DeliverNotice);

        _panel = new PanelWindow(_settings, () => (_demoMode || _tourOverlayActive) ? _demoHistory : _readingService.History);
        _settingsWindow = new SettingsWindow(_settings);
        _widget = new WidgetWindow(_settings);
        _tray = new TrayController(_settings);
        try { _hotkey = new GlobalHotkey(); }
        catch (Exception ex) { Log.Error("App.GlobalHotkeyInit", ex); }

        WireEvents();
        try { _hotkey?.Apply(_settings.PanelHotkey); }
        catch (Exception ex) { Log.Error("App.GlobalHotkeyApply", ex); }
        try { StartDeviceWatcher(); }
        catch (Exception ex) { Log.Error("App.DeviceWatcherInit", ex); }
        StartWakePipeListener(pipeName);
        ConfigureTimers();

        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        _startupCompleted = true;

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

            if (!_settings.OnboardingCompleted)
                OpenOnboardingTour();

            if (_settings.AutoCheckUpdates || _settings.AutoSyncCatalog)
                _ = RunStartupGithubSyncAsync();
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
                if (_tourOverlayActive) return;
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
        _tray.DndToggled += on => _doNotDisturb = on;
        _tray.UpdateInstallRequested += info => _ = InstallUpdateAsync(info);
        _tray.AutostartToggled += on => _settingsWindow.SyncAutostartToggle(on);
        _tray.ExitRequested += () => Shutdown();

        if (_hotkey is not null)
            _hotkey.Pressed += () => Dispatcher.Invoke(() =>
            {
                var fs = FullscreenDetector.GetState(_panel.WindowHandle, _widget.WindowHandle);
                _panel.ToggleFromHotkey(fs);
            });

        _settingsWindow.HotkeyRecordingChanged += recording =>
        {
            if (_hotkey is null) return;
            if (recording) _hotkey.Unregister();
            else _hotkey.Apply(_settings.PanelHotkey);
        };
        _settingsWindow.HotkeyChangeRequested = combo => _hotkey?.Apply(combo) ?? true;
        _settingsWindow.PreviewNotificationRequested += place => DeliverPreviewNotice(place);
        _settingsWindow.ReportDeviceRequested += () => OpenDeviceReportWizard();
        _settingsWindow.ReplayTourRequested += () => OpenOnboardingTour();
        _settingsWindow.CheckUpdatesRequested += () => _ = CheckUpdatesManualAsync();
        _settingsWindow.UpdateInstallRequested += info => _ = InstallUpdateAsync(info);
        _settingsWindow.AutoStageEnabledRequested += () =>
        {
            if (_latestAvailableUpdate is not null)
                _ = TryStageAvailableUpdateSilentlyAsync(_latestAvailableUpdate);
        };

        _panel.RefreshRequested += () => TriggerManualRefresh();
        _panel.SettingsRequested += () => _settingsWindow.OpenAndFocus();
        _panel.ReportDeviceRequested += () => OpenDeviceReportWizard();
        _panel.UpdateInstallRequested += info => _ = InstallUpdateAsync(info);
        _panel.PanelShown += () =>
        {
            if (!_demoMode && !_tourOverlayActive) _ = _readingService.OnPanelOpenedAsync();
        };
        _panel.PermissionGranted += vendorHex =>
        {
            _settings.AllowVendor(vendorHex);
            _settings.Save();
            if (!_demoMode) _ = _readingService.RefreshFullAsync(force: true);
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
        _widget.PositionChanged += () => _settingsWindow.SyncWidgetSide(_settings.WidgetSide);
        _widget.ExpandedHoverTriggered += () =>
        {
            if (!_demoMode && !_tourOverlayActive) _ = _readingService.OnWidgetExpandedAsync();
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
            _widget.UpdateHandleAppearance();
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

    private void OpenOnboardingTour()
    {
        if (_onboardingWindow is not null)
        {
            _onboardingWindow.Activate();
            return;
        }

        _onboardingWindow = new OnboardingWindow(
            _settings,
            () => _demoMode ? _demoDevices : _readingService.Current,
            () => _demoMode ? Task.CompletedTask : _readingService.RefreshFullAsync(force: true));

        _onboardingWindow.TourOverlayChanged += (show, highlightTarget) =>
        {
            _tourOverlayActive = show;
            if (show)
            {
                (_demoDevices, _demoHistory) = DemoData.Build(_settings);
                _panel.UpdateDevices(_demoDevices, DateTime.UtcNow);
                _panel.SetTourMode(true, highlightTarget);
                _widget.SetTourDemoMode(true, _demoDevices);
                _onboardingWindow?.Activate();
            }
            else
            {
                _panel.SetTourMode(false, null);
                _widget.SetTourDemoMode(false, null);
                if (!_demoMode)
                    PushDevicesToUi(_readingService.Current, _readingService.LastReadUtc ?? DateTime.UtcNow, evaluateAlerts: false);
            }
        };

        _onboardingWindow.OpenReportWizardRequested += () => OpenDeviceReportWizard();
        _onboardingWindow.TourCompleted += () =>
        {
            _tourOverlayActive = false;
            _onboardingWindow = null;
            _panel.SetTourMode(false, null);
            _widget.SetTourDemoMode(false, null);
            if (!_demoMode)
                PushDevicesToUi(_readingService.Current, _readingService.LastReadUtc ?? DateTime.UtcNow, evaluateAlerts: false);
        };

        _onboardingWindow.Show();
        _onboardingWindow.Activate();
    }

    private void OpenDeviceReportWizard()
    {
        if (_reportWindow is not null)
        {
            _reportWindow.Activate();
            return;
        }

        _reportWindow = new DeviceReportWindow(
            _settings,
            () => _demoMode ? _demoDevices : _readingService.Current);
        _reportWindow.Closed += (_, _) => _reportWindow = null;
        _reportWindow.Show();
        _reportWindow.Activate();
    }

    private void DeliverPreviewNotice(string place)
    {
        var devices = _demoMode ? _demoDevices : _readingService.Current;
        var sample = NotificationManager.BuildSampleNotice(devices);

        if (_settings.NotifySound)
            Sounds.Play(SoundCue.Connected);

        if (string.Equals(place, "widget", StringComparison.OrdinalIgnoreCase))
        {
            _widget.ShowToast(sample);
        }
        else if (string.Equals(place, "windows", StringComparison.OrdinalIgnoreCase))
        {
            _tray.ShowBalloon(sample.Title, sample.Body, System.Windows.Forms.ToolTipIcon.Info, silent: true);
        }
    }

    private void PushDevicesToUi(IReadOnlyList<MergedDevice> devices, DateTime? lastReadUtc, bool evaluateAlerts, bool isInitial = false)
    {
        var others = (_demoMode || _tourOverlayActive) ? Array.Empty<OtherDeviceInfo>() : _readingService.OtherDevices;
        _panel.UpdateDevices(devices, lastReadUtc, others);
        _widget.UpdateDevices(devices, lastReadUtc);
        _settingsWindow.UpdateLivePreview(devices);
        _onboardingWindow?.NotifyDevicesUpdated();
        _tray.UpdateVisuals(devices);
        if (evaluateAlerts)
            _notifications.Evaluate(devices, isInitial);
    }

    private async Task ApplyCatalogSyncEffectsAsync(CatalogSyncResult sync)
    {
        if (sync.DevicesChanged)
            await _readingService.RefreshFullAsync(force: true).ConfigureAwait(false);

        if (sync.LocalesChanged || sync.ThemesChanged)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                L.SetLanguage(_settings.Language);
                ThemeEngine.Apply(_settings);
                _settingsWindow.RefreshCatalogDrivenUi();
                _panel.RefreshVisuals();
                _widget.RefreshVisuals();
                _tray.ApplyLocalization();
                _tray.UpdateVisuals(_demoMode ? _demoDevices : _readingService.Current);
            });
        }
    }

    private async Task TryStageAvailableUpdateSilentlyAsync(UpdateReleaseInfo info)
    {
        if (!await _updateOpGate.WaitAsync(0).ConfigureAwait(false))
            return;
        try
        {
            var (ok, _, _) = await UpdateService.StageUpdateForNextLaunchAsync(info).ConfigureAwait(false);
            if (ok)
            {
                _panel.SetAvailableUpdate(info, isStaged: true);
                _settingsWindow.SetUpdateStatus(info, L.F("update.stagedReady", info.Version), busy: false, isStaged: true);
                await Dispatcher.InvokeAsync(() => _tray.SetAvailableUpdate(info, isStaged: true));
            }
        }
        finally
        {
            _updateOpGate.Release();
        }
    }

    private async Task PresentAvailableUpdateAsync(UpdateReleaseInfo info)
    {
        _latestAvailableUpdate = info;
        bool alreadyStaged = UpdateService.GetReadyStagedExeIfMatches(info) is not null;
        if (alreadyStaged)
        {
            _panel.SetAvailableUpdate(info, isStaged: true);
            _settingsWindow.SetUpdateStatus(info, L.F("update.stagedReady", info.Version), busy: false, isStaged: true);
            await Dispatcher.InvokeAsync(() => _tray.SetAvailableUpdate(info, isStaged: true));
            return;
        }

        _panel.SetAvailableUpdate(info, isStaged: false);
        _settingsWindow.SetUpdateStatus(info, L.F("update.bannerTitle", info.Version), busy: false, isStaged: false);
        await Dispatcher.InvokeAsync(() => _tray.SetAvailableUpdate(info, isStaged: false));

        if (_settings.AutoStageUpdates)
            await TryStageAvailableUpdateSilentlyAsync(info).ConfigureAwait(false);
    }

    private async Task RunStartupGithubSyncAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(4)).ConfigureAwait(false);

            if (_settings.AutoSyncCatalog)
            {
                var sync = await UpdateService.SyncAllCatalogsAsync().ConfigureAwait(false);
                await ApplyCatalogSyncEffectsAsync(sync).ConfigureAwait(false);
            }

            if (_settings.AutoCheckUpdates)
            {
                var info = await UpdateService.CheckForUpdateAsync().ConfigureAwait(false);
                if (info is not null)
                    await PresentAvailableUpdateAsync(info).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            Log.Error("App.StartupGithubSync", ex);
        }
    }

    private async Task CheckUpdatesManualAsync()
    {
        try
        {
            var sync = await UpdateService.SyncAllCatalogsAsync().ConfigureAwait(false);
            await ApplyCatalogSyncEffectsAsync(sync).ConfigureAwait(false);

            var check = await UpdateService.CheckForUpdateWithStatusAsync().ConfigureAwait(false);
            if (check.Info is not null)
            {
                await PresentAvailableUpdateAsync(check.Info).ConfigureAwait(false);
            }
            else if (check.NetworkFailed)
            {
                _settingsWindow.SetUpdateStatus(_latestAvailableUpdate, L.T("update.failed"));
            }
            else
            {
                _latestAvailableUpdate = null;
                _settingsWindow.SetUpdateStatus(null, L.T("update.upToDate"));
            }
        }
        catch (Exception ex)
        {
            Log.Error("App.CheckUpdatesManual", ex);
            _settingsWindow.SetUpdateStatus(null, L.T("update.failed"));
        }
    }

    private async Task InstallUpdateAsync(UpdateReleaseInfo info)
    {
        if (!await _updateOpGate.WaitAsync(0).ConfigureAwait(false))
            return;
        try
        {
            string? stagedExe = UpdateService.GetReadyStagedExeIfMatches(info);
            if (string.IsNullOrEmpty(stagedExe))
            {
                var progress = new Progress<int>(pct =>
                {
                    string txt = pct >= 100 ? L.T("update.verifying") : L.F("update.downloading", pct);
                    _panel.SetUpdateProgress(txt, busy: true);
                    _settingsWindow.SetUpdateStatus(info, txt, busy: true);
                });

                _panel.SetUpdateProgress(L.F("update.downloading", 0), busy: true);
                _settingsWindow.SetUpdateStatus(info, L.F("update.downloading", 0), busy: true);

                var (ok, downloadedPath, err) = await UpdateService.DownloadAndVerifyUpdateAsync(info, progress).ConfigureAwait(false);
                if (!ok || string.IsNullOrEmpty(downloadedPath))
                {
                    string failMsg = $"{L.T("update.failed")}: {err}";
                    _panel.SetUpdateProgress(L.T("update.failed"), busy: false);
                    _settingsWindow.SetUpdateStatus(info, failMsg, busy: false);
                    return;
                }
                stagedExe = downloadedPath;
            }

            _panel.SetUpdateProgress(L.T("update.restarting"), busy: true);
            _settingsWindow.SetUpdateStatus(info, L.T("update.restarting"), busy: true);

            if (UpdateService.LaunchSelfReplaceAndRestart(stagedExe))
            {
                UpdateService.ClearPendingUpdate(deleteStagedFile: false);
                await Dispatcher.InvokeAsync(Shutdown);
            }
            else
            {
                _panel.SetUpdateProgress(L.T("update.failed"), busy: false);
                _settingsWindow.SetUpdateStatus(info, L.T("update.failed"), busy: false);
            }
        }
        finally
        {
            _updateOpGate.Release();
        }
    }

    private void DeliverNotice(AppNotice notice)
    {
        if (_doNotDisturb && !notice.IsPreview) return;

        var fs = FullscreenDetector.GetState(_panel.WindowHandle, _widget.WindowHandle, targetMonitorHwnd: _widget.WindowHandle);
        var plan = FullscreenPolicy.ResolveNotice(fs, notice.Kind, _settings, _widget.CanShowWidgetNotice);

        if (plan.PlaySound && plan.Cue.HasValue)
            Sounds.Play(plan.Cue.Value);

        if (!plan.ShowVisual)
            return;

        if (plan.UseWidgetToast)
        {
            _widget.ShowToast(notice);
        }
        else if (plan.UseWindowsBalloon)
        {
            var icon = notice.Kind == NoticeKind.LowBattery
                ? System.Windows.Forms.ToolTipIcon.Warning
                : System.Windows.Forms.ToolTipIcon.Info;
            _tray.ShowBalloon(notice.Title, notice.Body, icon, silent: true);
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
        _deviceWatcher = new DeviceWatcher();
        _deviceWatcher.HidOrUsbChanged += arrived => { _ = arrived; _ = _readingService.OnDeviceArrivalAsync(isHidChange: true); };
        _deviceWatcher.DeviceTreeChanged += () => _ = _readingService.OnDeviceArrivalAsync(isHidChange: false);
    }

    private void StartWakePipeListener(string pipeName)
    {
        _pipeCts = new CancellationTokenSource();
        var ct = _pipeCts.Token;
        Task.Run(async () =>
        {
            int consecutiveErrors = 0;
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    using var server = new NamedPipeServerStream(pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                    consecutiveErrors = 0;
                    _ = Dispatcher.InvokeAsync(() =>
                    {
                        if (Dispatcher.HasShutdownStarted) return;
                        var fs = FullscreenDetector.GetState(_panel.WindowHandle, _widget.WindowHandle);
                        if (fs == FullscreenKind.Exclusive) return;
                        if (fs == FullscreenKind.Borderless)
                            _panel.ShowFlyout(activateWindow: false, peekNoActivate: true);
                        else
                            _panel.ShowFlyout();
                    });
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    consecutiveErrors++;
                    if (consecutiveErrors <= 3 || consecutiveErrors == 20)
                        Log.Error("SingleInstance.Pipe", ex);
                    if (consecutiveErrors >= 20)
                        break;
                    int backoffMs = Math.Min(30_000, 500 * (1 << Math.Min(consecutiveErrors - 1, 6)));
                    try { await Task.Delay(backoffMs, ct).ConfigureAwait(false); }
                    catch (OperationCanceledException) { break; }
                }
            }
        }, ct);
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (!_demoMode && e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.SessionLogon)
            _ = _readingService.RefreshFullAsync(force: true);
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (!_demoMode && e.Mode == PowerModes.Resume)
            _ = _readingService.RefreshFullAsync(force: true);
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General) return;
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
        try
        {
            _ = Dispatcher.BeginInvoke(() =>
            {
                if (Dispatcher.HasShutdownStarted || _exited) return;
                ThemeEngine.Apply(_settings);
                _tray.UpdateVisuals(_demoMode ? _demoDevices : _readingService.Current);
            });
        }
        catch { }
    }

    private void OnAppExit()
    {
        if (_exited) return;
        _exited = true;
        try { _settingsWindow?.FlushPendingSave(broadcast: false); } catch { }
        try { _onboardingWindow?.Close(); } catch { }
        try { _reportWindow?.Close(); } catch { }
        try { SystemEvents.SessionSwitch -= OnSessionSwitch; } catch { }
        try { SystemEvents.PowerModeChanged -= OnPowerModeChanged; } catch { }
        try { SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; } catch { }
        _btTimer.Stop();
        _usbTimer.Stop();
        try { _pipeCts?.Cancel(); } catch { }
        try { _pipeCts?.Dispose(); } catch { }
        try { _readingService?.Dispose(); } catch { }
        try { _hotkey?.Dispose(); } catch { }
        try { _deviceWatcher?.Dispose(); } catch { }
        try { _tray?.Dispose(); } catch { }
    }
}
