using SoGs.Core;

namespace SoGs.Ui;

public enum NoticeKind
{
    LowBattery,
    FullCharge,
    Connected,
}

public sealed record AppNotice(
    NoticeKind Kind,
    string DeviceKey,
    string DeviceName,
    DeviceKind DeviceKind,
    string Title,
    string Body,
    int? Percent);

public sealed class NotificationManager
{
    private readonly Settings _settings;
    private readonly Action<AppNotice> _deliver;
    private readonly HashSet<string> _lowAlerted = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _fullAlerted = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _connectedSeen = new(StringComparer.OrdinalIgnoreCase);

    public NotificationManager(Settings settings, Action<AppNotice> deliver)
    {
        _settings = settings;
        _deliver = deliver;
    }

    public void Evaluate(IReadOnlyList<MergedDevice> devices, bool isInitialSnapshot)
    {
        if (string.Equals(_settings.NotifyPlace, "off", StringComparison.OrdinalIgnoreCase))
            return;

        var currentlyConnected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var d in devices)
        {
            if (_settings.IsHidden(d.CanonicalKey)) continue;
            if (!d.IsConnected || d.IsStaleCache) continue;

            currentlyConnected.Add(d.CanonicalKey);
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
                _connectedSeen.Add(d.CanonicalKey);
                if (d.Reading.IsFull) _fullAlerted.Add(d.CanonicalKey);
                continue;
            }

            // Record arrival immediately so low/full alerts never cause a spurious delayed Connected notice on the next tick.
            bool newlyConnected = _connectedSeen.Add(d.CanonicalKey);

            // 1. Low battery alert (fires once per discharge cycle; works for both % and Xbox Coarse.Low/Empty).
            if (isLow && _lowAlerted.Add(d.CanonicalKey))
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
            if (newlyConnected && d.Reading.HasLevel)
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

        _connectedSeen.IntersectWith(currentlyConnected);
    }
}
