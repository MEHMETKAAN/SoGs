using SoGs.Core;

namespace SoGs.Ui;

public enum NoticeKind
{
    LowBattery,
    FullCharge,
    Connected,
    Disconnected,
}

public sealed record AppNotice(
    NoticeKind Kind,
    string DeviceKey,
    string DeviceName,
    DeviceKind DeviceKind,
    string Title,
    string Body,
    int? Percent,
    bool IsPreview = false);

public sealed class NotificationManager
{
    private readonly Settings _settings;
    private readonly Action<AppNotice> _deliver;
    private readonly HashSet<string> _lowAlerted = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _fullAlerted = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Name, DeviceKind Kind, int? Percent)> _connectedMeta = new(StringComparer.OrdinalIgnoreCase);

    public NotificationManager(Settings settings, Action<AppNotice> deliver)
    {
        _settings = settings;
        _deliver = deliver;
    }

    public static AppNotice BuildSampleNotice(IReadOnlyList<MergedDevice> devices)
    {
        var sample = devices.FirstOrDefault(d => d.IsConnected && !d.IsStaleCache && d.Reading.HasLevel)
                     ?? devices.FirstOrDefault();

        string name = sample?.DisplayName ?? "Arctis Nova 3 Wireless";
        DeviceKind kind = sample?.Kind ?? DeviceKind.Headset;
        int pct = sample?.Reading.Percent ?? (sample?.Reading.HasLevel == true ? sample.Reading.DisplayFractionPercent() : 65);
        string key = sample?.CanonicalKey ?? "preview:sample";

        return new AppNotice(
            NoticeKind.Connected,
            key,
            name,
            kind,
            L.F("notify.sampleTitle", name),
            L.F("notify.sampleBody", L.FormatPercent(pct)),
            pct,
            IsPreview: true);
    }

    public void Evaluate(IReadOnlyList<MergedDevice> devices, bool isInitialSnapshot)
    {
        var currentlyConnected = new Dictionary<string, (string Name, DeviceKind Kind, int? Percent)>(StringComparer.OrdinalIgnoreCase);

        foreach (var d in devices)
        {
            if (_settings.IsHidden(d.CanonicalKey)) continue;
            if (!d.IsConnected || d.IsStaleCache || d.NeedsPermission) continue;

            currentlyConnected[d.CanonicalKey] = (d.DisplayName, d.Kind, d.Reading.Percent);
        }

        if (string.Equals(_settings.NotifyPlace, "off", StringComparison.OrdinalIgnoreCase))
        {
            // Keep connection tracking fresh even while notifications are muted so re-enabling doesn't spam stale connects.
            SyncConnectedMeta(currentlyConnected);
            return;
        }

        // Detect newly disconnected devices (present in previous tick, gone now, and not explicitly hidden).
        if (!isInitialSnapshot && _settings.NotifyConnectDisconnect)
        {
            foreach (var (key, prev) in _connectedMeta)
            {
                if (_settings.IsHidden(key)) continue;
                if (currentlyConnected.ContainsKey(key)) continue;

                _deliver(new AppNotice(
                    NoticeKind.Disconnected,
                    key,
                    prev.Name,
                    prev.Kind,
                    L.F("notify.disconnectedTitle", prev.Name),
                    L.T("notify.disconnectedBody"),
                    prev.Percent));
            }
        }

        foreach (var d in devices)
        {
            if (_settings.IsHidden(d.CanonicalKey)) continue;
            if (!d.IsConnected || d.IsStaleCache || d.NeedsPermission) continue;

            int threshold = d.EffectiveLowThreshold(_settings.LowBatteryThreshold);
            bool isLow = d.Reading.IsLow(threshold);

            // Reset low hysteresis once charged above threshold + 5% (or Coarse Medium/Full).
            if (_lowAlerted.Contains(d.CanonicalKey))
            {
                bool recovered = d.Reading.IsCharging
                                 || (d.Reading.Percent.HasValue && d.Reading.Percent.Value >= threshold + 5)
                                 || (d.Reading.Coarse is CoarseLevel.Medium or CoarseLevel.Full);
                if (recovered) _lowAlerted.Remove(d.CanonicalKey);
            }

            if (_fullAlerted.Contains(d.CanonicalKey) && !d.Reading.IsFull && (d.Reading.Percent ?? 0) < 95)
            {
                _fullAlerted.Remove(d.CanonicalKey);
            }

            if (isInitialSnapshot)
            {
                if (d.Reading.IsFull) _fullAlerted.Add(d.CanonicalKey);
                continue;
            }

            bool newlyConnected = !_connectedMeta.ContainsKey(d.CanonicalKey);

            // 1. Low battery alert (fires once per discharge cycle; works for both % and Xbox Coarse.Low/Empty).
            if (_settings.NotifyLowBattery && isLow && _lowAlerted.Add(d.CanonicalKey))
            {
                string levelText = d.Reading.Percent.HasValue
                    ? L.FormatPercent(d.Reading.Percent.Value)
                    : (d.Reading.Coarse.HasValue ? L.CoarseLabel(d.Reading.Coarse.Value) : "—");
                _deliver(new AppNotice(
                    NoticeKind.LowBattery,
                    d.CanonicalKey,
                    d.DisplayName,
                    d.Kind,
                    L.F("notify.lowTitle", d.DisplayName),
                    L.F("notify.lowBody", d.DisplayName, levelText),
                    d.Reading.Percent));
                continue;
            }

            // 2. Full charge alert (100% transition).
            if (_settings.NotifyFullCharge && d.Reading.IsFull && _fullAlerted.Add(d.CanonicalKey))
            {
                _deliver(new AppNotice(
                    NoticeKind.FullCharge,
                    d.CanonicalKey,
                    d.DisplayName,
                    d.Kind,
                    L.F("notify.fullTitle", d.DisplayName),
                    L.F("notify.fullBody", d.DisplayName),
                    100));
                continue;
            }

            // 3. Newly connected device notice.
            if (_settings.NotifyConnectDisconnect && newlyConnected && d.Reading.HasLevel)
            {
                string levelText = d.Reading.Percent.HasValue
                    ? L.FormatPercent(d.Reading.Percent.Value)
                    : (d.Reading.Coarse.HasValue ? L.CoarseLabel(d.Reading.Coarse.Value) : "");
                _deliver(new AppNotice(
                    NoticeKind.Connected,
                    d.CanonicalKey,
                    d.DisplayName,
                    d.Kind,
                    L.F("notify.connectedTitle", d.DisplayName),
                    L.F("notify.connectedBody", L.ConnectionLabel(d.Reading.Connection), levelText),
                    d.Reading.Percent));
            }
        }

        SyncConnectedMeta(currentlyConnected);
    }

    private void SyncConnectedMeta(Dictionary<string, (string Name, DeviceKind Kind, int? Percent)> current)
    {
        _connectedMeta.Clear();
        foreach (var kv in current)
            _connectedMeta[kv.Key] = kv.Value;
    }
}
