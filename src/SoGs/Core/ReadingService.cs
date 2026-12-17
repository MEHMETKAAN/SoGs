using SoGs.Interop;
using SoGs.Providers;

namespace SoGs.Core;

public interface IClock
{
    DateTime UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public static readonly SystemClock Instance = new();
    public DateTime UtcNow => DateTime.UtcNow;
}

public sealed class ReadingService : IDisposable
{
    public static readonly TimeSpan PanelAutoRefreshAge = TimeSpan.FromSeconds(20);
    public static readonly TimeSpan WidgetHoverRefreshAge = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan ArrivalDebounceDelay = TimeSpan.FromMilliseconds(650);
    public static readonly TimeSpan DeviceTreeDebounceDelay = TimeSpan.FromMilliseconds(1000);
    public static readonly TimeSpan ArrivalSettlingFollowUpDelay = TimeSpan.FromMilliseconds(2200);
    public static readonly TimeSpan MaskedMissConfirmDelay = TimeSpan.FromSeconds(3);

    private readonly ProviderRegistry _registry;
    private readonly Settings _settings;
    private readonly ReadingCache _cache;
    private readonly HistoryStore _history;
    private readonly IClock _clock;
    private readonly Func<List<HidCollection>> _scanHid;
    private readonly Func<List<OtherDeviceInfo>> _scanOtherBt;
    private readonly bool _persistFiles;
    private readonly bool _enableAutoFollowUp;
    private readonly TimeSpan _confirmMissDelay;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _stateLock = new();
    private readonly object _arrivalLock = new();

    private List<DeviceReading> _lastLive = new();
    private List<MergedDevice> _current = new();
    private List<OtherDeviceInfo> _otherDevices = new();
    private readonly Dictionary<string, int> _transientNoDataMisses = new(StringComparer.OrdinalIgnoreCase);
    private DateTime? _lastFullReadUtc;
    private DateTime? _lastEmptyBtScanUtc;
    private CancellationTokenSource? _arrivalCts;
    private CancellationTokenSource? _confirmMissCts;
    private bool _disposed;

    public ReadingService(
        ProviderRegistry registry,
        Settings settings,
        ReadingCache cache,
        HistoryStore history,
        IClock? clock = null,
        Func<List<HidCollection>>? scanHid = null,
        bool persistFiles = true,
        Func<List<OtherDeviceInfo>>? scanOtherBt = null,
        bool? enableAutoFollowUp = null,
        TimeSpan? confirmMissDelay = null)
    {
        _registry = registry;
        _settings = settings;
        _cache = cache;
        _history = history;
        _clock = clock ?? SystemClock.Instance;
        _scanHid = scanHid ?? HidInventory.Scan;
        _scanOtherBt = scanOtherBt ?? (persistFiles ? BluetoothPnp.CollectConnectedWithoutBattery : () => new List<OtherDeviceInfo>());
        _persistFiles = persistFiles;
        _enableAutoFollowUp = enableAutoFollowUp ?? persistFiles;
        _confirmMissDelay = confirmMissDelay ?? MaskedMissConfirmDelay;
    }

    public IReadOnlyList<MergedDevice> Current { get { lock (_stateLock) return _current; } }
    public IReadOnlyList<OtherDeviceInfo> OtherDevices { get { lock (_stateLock) return _otherDevices; } }
    public DateTime? LastReadUtc => _lastFullReadUtc;
    public HistoryStore History => _history;

    public event Action<IReadOnlyList<MergedDevice>>? Updated;

    private bool IsHiddenSafe(string key) { lock (_stateLock) return _settings.IsHidden(key); }

    public async Task RefreshFullAsync(bool force = false)
    {
        if (_disposed) return;
        IReadOnlyList<MergedDevice>? snapshot = null;
        bool maskedMiss = false;
        bool saveCache = false;
        bool saveHistory = false;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed) return;
            var now = _clock.UtcNow;
            if (!force && _lastFullReadUtc.HasValue && (now - _lastFullReadUtc.Value) < TimeSpan.FromSeconds(2))
                return;

            List<HidCollection> cols;
            try { cols = await Task.Run(_scanHid).ConfigureAwait(false); }
            catch (Exception ex) { Log.Error("ReadingService.ScanHid", ex); cols = new List<HidCollection>(); }

            var ctx = new ProviderReadContext
            {
                Collections = cols,
                Settings = _settings,
                NowUtc = now,
                IsHidden = IsHiddenSafe,
            };

            List<DeviceReading> live;
            try { live = await Task.Run(() => _registry.ReadAll(ctx)).ConfigureAwait(false); }
            catch (Exception ex) { Log.Error("ReadingService.ReadAll", ex); live = new List<DeviceReading>(); }

            List<OtherDeviceInfo> btOthers;
            try { btOthers = await Task.Run(_scanOtherBt).ConfigureAwait(false); }
            catch (Exception ex) { Log.Error("ReadingService.ScanOtherBt", ex); btOthers = new List<OtherDeviceInfo>(); }

            lock (_stateLock)
            {
                var stabilized = StabilizeTransientNoDataLocked(live, out maskedMiss);
                _lastLive = stabilized;
                _lastFullReadUtc = now;
                snapshot = ApplyLocked(stabilized, now, out saveCache, out saveHistory);
                _otherDevices = BuildOtherDevicesLocked(cols, btOthers, snapshot);
            }
        }
        finally
        {
            _gate.Release();
        }

        PersistIfNeeded(saveCache, saveHistory);
        if (snapshot is not null) Updated?.Invoke(snapshot);
        if (maskedMiss && _enableAutoFollowUp) ScheduleMaskedMissConfirm();
    }

    public async Task RefreshBluetoothOnlyAsync()
    {
        if (_disposed) return;
        IReadOnlyList<MergedDevice>? snapshot = null;
        bool saveCache = false;
        bool saveHistory = false;
        bool stateChanged = false;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed) return;
            var btProvider = _registry.Providers.OfType<BluetoothProvider>().FirstOrDefault();
            if (btProvider is null) return;

            var now = _clock.UtcNow;
            // On desktops with zero Bluetooth devices detected, throttle idle PnP scans to 60s instead of 15s.
            if (_lastEmptyBtScanUtc.HasValue && (now - _lastEmptyBtScanUtc.Value) < TimeSpan.FromSeconds(60))
                return;

            var ctx = new ProviderReadContext
            {
                Collections = Array.Empty<HidCollection>(),
                Settings = _settings,
                NowUtc = now,
                IsHidden = IsHiddenSafe,
            };

            List<DeviceReading> btReadings;
            try { btReadings = await Task.Run(() => btProvider.Discover(ctx).ToList()).ConfigureAwait(false); }
            catch (Exception ex) { Log.Error("ReadingService.RefreshBt", ex); return; }

            _lastEmptyBtScanUtc = btReadings.Count == 0 ? now : null;

            lock (_stateLock)
            {
                var prevSnapshot = _current;
                var mergedLive = _lastLive
                    .Where(r => !r.ProviderName.Equals(btProvider.Name, StringComparison.OrdinalIgnoreCase))
                    .Concat(btReadings)
                    .ToList();

                _lastLive = mergedLive;
                snapshot = ApplyLocked(mergedLive, now, out saveCache, out saveHistory);
                stateChanged = !SnapshotsEquivalent(prevSnapshot, snapshot);
            }
        }
        finally
        {
            _gate.Release();
        }

        PersistIfNeeded(saveCache, saveHistory);
        if (snapshot is not null && stateChanged) Updated?.Invoke(snapshot);
    }

    private void PersistIfNeeded(bool saveCache, bool saveHistory)
    {
        if (!_persistFiles) return;
        if (saveCache) _cache.Save();
        if (saveHistory) _history.Save();
    }

    private static bool SnapshotsEquivalent(IReadOnlyList<MergedDevice> a, IReadOnlyList<MergedDevice> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            var x = a[i];
            var y = b[i];
            if (!string.Equals(x.CanonicalKey, y.CanonicalKey, StringComparison.OrdinalIgnoreCase)
                || x.IsConnected != y.IsConnected
                || x.IsStaleCache != y.IsStaleCache
                || x.NeedsPermission != y.NeedsPermission
                || x.Reading.Percent != y.Reading.Percent
                || x.Reading.Coarse != y.Reading.Coarse
                || x.Reading.IsCharging != y.Reading.IsCharging
                || x.Reading.IsFull != y.Reading.IsFull
                || x.Reading.Connection != y.Reading.Connection
                || !string.Equals(x.DisplayName, y.DisplayName, StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    public Task OnPanelOpenedAsync()
    {
        var now = _clock.UtcNow;
        if (!_lastFullReadUtc.HasValue || (now - _lastFullReadUtc.Value) > PanelAutoRefreshAge)
            return RefreshFullAsync(force: true);
        return Task.CompletedTask;
    }

    public Task OnWidgetExpandedAsync()
    {
        var now = _clock.UtcNow;
        if (!_lastFullReadUtc.HasValue || (now - _lastFullReadUtc.Value) > WidgetHoverRefreshAge)
            return RefreshFullAsync(force: true);
        return Task.CompletedTask;
    }

    public async Task OnDeviceArrivalAsync(bool isHidChange = true)
    {
        // Two-stage trailing debounce:
        // 1) Fast pass (~0.65s HID / ~1.0s PnP) delivers near-instant plug/unplug notifications.
        // 2) Single settling follow-up (+2.2s) catches slower Bluetooth HID / DualSense 0x31 / BT PnP handoffs
        //    so notifications never sit delayed waiting for the 5-minute USB timer or manual panel click!
        CancellationToken token;
        lock (_arrivalLock)
        {
            try { _arrivalCts?.Cancel(); } catch { }
            try { _arrivalCts?.Dispose(); } catch { }
            _arrivalCts = new CancellationTokenSource();
            token = _arrivalCts.Token;
        }

        try
        {
            await Task.Delay(isHidChange ? ArrivalDebounceDelay : DeviceTreeDebounceDelay, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await RefreshFullAsync(force: true).ConfigureAwait(false);

        if (!_enableAutoFollowUp) return;

        try
        {
            await Task.Delay(ArrivalSettlingFollowUpDelay, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await RefreshFullAsync(force: true).ConfigureAwait(false);
    }

    private void ScheduleMaskedMissConfirm()
    {
        CancellationToken token;
        lock (_arrivalLock)
        {
            try { _confirmMissCts?.Cancel(); } catch { }
            try { _confirmMissCts?.Dispose(); } catch { }
            _confirmMissCts = new CancellationTokenSource();
            token = _confirmMissCts.Token;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(_confirmMissDelay, token).ConfigureAwait(false);
                if (!token.IsCancellationRequested)
                    await RefreshFullAsync(force: true).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Log.Error("ReadingService.ConfirmMiss", ex); }
        }, token);
    }

    public void ReprojectFromSettings()
    {
        IReadOnlyList<MergedDevice> snapshot;
        lock (_stateLock)
        {
            var now = _clock.UtcNow;
            _current = DeviceMerger.Merge(_lastLive, _cache.Entries, _settings, now);
            snapshot = _current;
        }
        Updated?.Invoke(snapshot);
    }

    public void HideDevice(string canonicalKey)
    {
        IReadOnlyList<MergedDevice> snapshot;
        lock (_stateLock)
        {
            var existing = _current.FirstOrDefault(d => d.CanonicalKey.Equals(canonicalKey, StringComparison.OrdinalIgnoreCase));
            string friendly = existing?.DisplayName
                              ?? _settings.Devices.GetValueOrDefault(canonicalKey)?.CustomName
                              ?? _cache.Entries.GetValueOrDefault(canonicalKey)?.DefaultName
                              ?? canonicalKey;
            DeviceKind kind = existing?.Kind ?? _cache.Entries.GetValueOrDefault(canonicalKey)?.Kind ?? DeviceKind.Unknown;

            _settings.SetHidden(canonicalKey, new HiddenDeviceEntry(canonicalKey, friendly, kind, _clock.UtcNow));
            if (_persistFiles) _settings.Save();

            _lastLive = _lastLive.Where(r => !r.CanonicalKey.Equals(canonicalKey, StringComparison.OrdinalIgnoreCase)).ToList();
            _current = DeviceMerger.Merge(_lastLive, _cache.Entries, _settings, _clock.UtcNow);
            snapshot = _current;
        }
        Updated?.Invoke(snapshot);
    }

    public async Task UnhideDeviceAsync(string canonicalKey)
    {
        bool removed;
        lock (_stateLock)
        {
            removed = _settings.RemoveHidden(canonicalKey);
            if (removed && _persistFiles) _settings.Save();
        }
        if (!removed) return;
        await RefreshFullAsync(force: true).ConfigureAwait(false);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        lock (_arrivalLock)
        {
            try { _arrivalCts?.Cancel(); } catch { }
            try { _arrivalCts?.Dispose(); } catch { }
            _arrivalCts = null;
            try { _confirmMissCts?.Cancel(); } catch { }
            try { _confirmMissCts?.Dispose(); } catch { }
            _confirmMissCts = null;
        }
    }

    /// <summary>
    /// Prevents a single transient HID NoData timeout (e.g., vendor RGB suite bus collision on a still-plugged dongle)
    /// from immediately flashing a live device gray or triggering a bogus reconnect alert on the next poll.
    /// Explicit Disconnected replies and physically unplugged devices still drop offline immediately.
    /// </summary>
    private List<DeviceReading> StabilizeTransientNoDataLocked(List<DeviceReading> live, out bool maskedAnyMiss)
    {
        maskedAnyMiss = false;
        var liveKeys = new HashSet<string>(live.Select(r => r.RawKey), StringComparer.OrdinalIgnoreCase);
        foreach (var staleKey in _transientNoDataMisses.Keys.Where(k => !liveKeys.Contains(k)).ToList())
            _transientNoDataMisses.Remove(staleKey);

        var liveConnectedCanonicals = new HashSet<string>(
            live.Where(r => r.IsConnected).Select(r => r.CanonicalKey),
            StringComparer.OrdinalIgnoreCase);

        var prevByRaw = _lastLive
            .Where(r => r.IsConnected && r.Reading.HasLevel)
            .GroupBy(r => r.RawKey, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var result = new List<DeviceReading>(live.Count);
        foreach (var r in live)
        {
            if (r.IsConnected)
            {
                _transientNoDataMisses.Remove(r.RawKey);
                result.Add(r);
                continue;
            }

            if (r.Reading.Kind == ReadingKind.NoData
                && !liveConnectedCanonicals.Contains(r.CanonicalKey)
                && prevByRaw.TryGetValue(r.RawKey, out var prev))
            {
                int misses = _transientNoDataMisses.GetValueOrDefault(r.RawKey) + 1;
                _transientNoDataMisses[r.RawKey] = misses;
                if (misses == 1)
                {
                    maskedAnyMiss = true;
                    result.Add(prev);
                    continue;
                }
            }
            else
            {
                _transientNoDataMisses.Remove(r.RawKey);
            }

            result.Add(r);
        }
        return result;
    }

    private List<MergedDevice> ApplyLocked(List<DeviceReading> live, DateTime now, out bool cacheDirty, out bool historyDirty)
    {
        // Merge FIRST so suppressed XInput slots never pollute cache and winning transport priority wins.
        var merged = DeviceMerger.Merge(live, _cache.Entries, _settings, now);

        cacheDirty = false;
        historyDirty = false;

        foreach (var m in merged)
        {
            if (_settings.IsHidden(m.CanonicalKey)) continue;
            if (m.IsConnected && !m.IsStaleCache && m.Reading.HasLevel)
            {
                if (_cache.Update(m))
                    cacheDirty = true;
            }
            if (m.IsConnected && !m.IsStaleCache && m.Reading.Percent.HasValue)
            {
                if (_history.Record(m.CanonicalKey, m.Reading))
                    historyDirty = true;
            }
        }

        _current = merged;
        return merged;
    }

    /// <summary>
    /// Collects connected wireless devices that currently report no battery telemetry:
    /// (a) connected Bluetooth devices without DEVPKEY_Bluetooth_Battery, and
    /// (b) unrecognized wireless-looking USB HID receivers not handled by any provider.
    /// Excludes hidden devices and devices already represented in the main battery list.
    /// </summary>
    internal List<OtherDeviceInfo> BuildOtherDevicesLocked(
        IReadOnlyList<HidCollection> cols,
        IReadOnlyList<OtherDeviceInfo> btNoBattery,
        IReadOnlyList<MergedDevice> merged)
    {
        var activeHw = new HashSet<string>(merged.Select(m => m.HardwareId), StringComparer.OrdinalIgnoreCase);
        var activeNames = new HashSet<string>(merged.Select(m => m.DefaultName), StringComparer.OrdinalIgnoreCase);
        var list = new List<OtherDeviceInfo>();
        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var bt in btNoBattery)
        {
            if (_settings.IsHidden(bt.Key)) continue;
            if (activeHw.Contains(bt.HardwareId)) continue;
            if (bt.DisplayName.Contains("dualsense", StringComparison.OrdinalIgnoreCase)
                && merged.Any(m => m.IsConnected && m.CanonicalKey.StartsWith("sony:dualsense:", StringComparison.OrdinalIgnoreCase)))
                continue;
            if (seenKeys.Add(bt.Key))
                list.Add(bt);
        }

        // Plugged-in unrecognized USB HID receivers that advertise a wireless/dongle product name
        foreach (var group in cols
                     .Where(c => c.Vid != 0 && c.Pid != 0 && HidGate.IsVendor(c))
                     .GroupBy(c => c.HardwareId, StringComparer.OrdinalIgnoreCase))
        {
            var first = group.First();
            if (activeHw.Contains(first.HardwareId)) continue;
            if (DeviceCatalog.Current.IsKnownUsbDevice(first.Vid, first.Pid)) continue;
            string name = first.Product?.Trim() ?? "";
            if (name.Length == 0 || activeNames.Contains(name)) continue;

            string lower = name.ToLowerInvariant();
            bool looksWireless = lower.Contains("wireless") || lower.Contains("receiver")
                                 || lower.Contains("dongle") || lower.Contains("lightspeed")
                                 || lower.Contains("hyperspeed") || lower.Contains("slipstream")
                                 || lower.Contains("2.4g") || lower.Contains("2.4 g")
                                 || lower.Contains("bt ") || lower.Contains("air ");
            if (!looksWireless) continue;

            string key = $"usb-other:{first.HardwareId.ToLowerInvariant()}";
            if (_settings.IsHidden(key) || !seenKeys.Add(key)) continue;

            list.Add(new OtherDeviceInfo(
                Key: key,
                DisplayName: name,
                HardwareId: first.HardwareId,
                Kind: BluetoothPnp.InferKind(name, null),
                Connection: ConnectionKind.Dongle,
                ReasonKey: "other.usbUnsupported"));
        }

        return list.OrderBy(o => o.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}
