namespace SoGs.Core;

public static class DeviceMerger
{
    private static readonly TimeSpan CacheExpiry = TimeSpan.FromDays(7);

    public static List<MergedDevice> Merge(
        IReadOnlyList<DeviceReading> live,
        IReadOnlyDictionary<string, CachedDevice> cache,
        Settings settings,
        DateTime nowUtc)
    {
        var (visibleLive, hasConnectedBtXbox, hasActiveSonyPad) = FilterAndDeduplicateXInput(live, settings);
        var byKey = visibleLive.GroupBy(r => r.CanonicalKey, StringComparer.OrdinalIgnoreCase)
                               .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        var merged = new List<MergedDevice>();
        var handledKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (key, candidates) in byKey)
        {
            handledKeys.Add(key);
            cache.TryGetValue(key, out var cached);
            var item = MergeGroup(key, candidates, cached, settings, nowUtc);
            if (item is not null) merged.Add(item);
        }

        // Include non-hidden recently seen cached devices that are currently off/unplugged.
        foreach (var (key, cached) in cache)
        {
            if (handledKeys.Contains(key)) continue;
            if (settings.IsHidden(key)) continue;
            if (key.StartsWith("xinput:", StringComparison.OrdinalIgnoreCase) && (hasConnectedBtXbox || hasActiveSonyPad))
                continue;
            if ((nowUtc - cached.LastSeenUtc) > CacheExpiry) continue;

            var ov = settings.GetDeviceOverride(key);
            var staleReading = cached.Percent.HasValue
                ? BatteryReading.FromPercent(cached.Percent.Value, false, cached.Connection, cached.LastSeenUtc)
                : cached.Coarse.HasValue
                    ? BatteryReading.FromCoarse(cached.Coarse.Value, false, cached.Connection, cached.LastSeenUtc)
                    : BatteryReading.Disconnected(cached.Connection, cached.LastSeenUtc);

            merged.Add(new MergedDevice(
                CanonicalKey: key,
                DisplayName: ov?.CustomName ?? cached.DefaultName,
                DefaultName: cached.DefaultName,
                HardwareId: cached.HardwareId,
                Kind: cached.Kind,
                Reading: staleReading,
                IsConnected: false,
                IsStaleCache: true,
                IsPinned: ov?.Pinned ?? false,
                CustomLowThreshold: ov?.LowBatteryThreshold,
                LastSeenUtc: cached.LastSeenUtc));
        }

        DisambiguateDuplicateNames(merged, settings);

        return merged
            .OrderByDescending(d => d.IsPinned)
            .ThenBy(d => d.IsStaleCache ? 1 : 0)
            .ThenBy(d => SortPercent(d))
            .ThenBy(d => d.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static (List<DeviceReading> Filtered, bool HasConnectedBtXbox, bool HasActiveSonyPad)
        FilterAndDeduplicateXInput(IReadOnlyList<DeviceReading> live, Settings settings)
    {
        var nonHidden = live.Where(r => !settings.IsHidden(r.CanonicalKey)).ToList();

        int connectedBtXboxCount = nonHidden.Count(r =>
            r.IsConnected
            && r.ProviderName.Equals("Bluetooth", StringComparison.OrdinalIgnoreCase)
            && r.DefaultName.Contains("xbox", StringComparison.OrdinalIgnoreCase));
        bool hasConnectedBtXbox = connectedBtXboxCount > 0;

        bool hasActiveSonyPad = nonHidden.Any(r =>
            r.IsConnected
            && r.Reading.HasLevel
            && r.CanonicalKey.StartsWith("sony:dualsense:", StringComparison.OrdinalIgnoreCase));

        var filtered = new List<DeviceReading>(nonHidden.Count);
        int suppressedWirelessXInput = 0;
        foreach (var r in nonHidden)
        {
            if (r.CanonicalKey.StartsWith("xinput:", StringComparison.OrdinalIgnoreCase))
            {
                if (hasConnectedBtXbox && r.Reading.Kind != ReadingKind.WiredNoBattery
                    && suppressedWirelessXInput < connectedBtXboxCount)
                {
                    suppressedWirelessXInput++;
                    continue;
                }
                if (hasActiveSonyPad && r.Reading.Kind == ReadingKind.WiredNoBattery)
                    continue;
            }
            filtered.Add(r);
        }
        return (filtered, hasConnectedBtXbox, hasActiveSonyPad);
    }

    private static MergedDevice? MergeGroup(
        string key,
        List<DeviceReading> candidates,
        CachedDevice? cached,
        Settings settings,
        DateTime nowUtc)
    {
        var ov = settings.GetDeviceOverride(key);

        // 1. Prefer actively connected reading with a real battery level (highest transport priority, charging first).
        var liveLevel = candidates
            .Where(c => c.IsConnected && c.Reading.HasLevel)
            .OrderByDescending(c => c.TransportPriority)
            .ThenByDescending(c => c.Reading.IsCharging ? 1 : 0)
            .ThenByDescending(c => c.Reading.ReadUtc)
            .FirstOrDefault();

        if (liveLevel is not null)
        {
            return new MergedDevice(
                CanonicalKey: key,
                DisplayName: ov?.CustomName ?? liveLevel.DefaultName,
                DefaultName: liveLevel.DefaultName,
                HardwareId: liveLevel.HardwareId,
                Kind: liveLevel.Kind,
                Reading: liveLevel.Reading,
                IsConnected: true,
                IsStaleCache: false,
                IsPinned: ov?.Pinned ?? false,
                CustomLowThreshold: ov?.LowBatteryThreshold,
                LastSeenUtc: liveLevel.Reading.ReadUtc,
                IsLive: liveLevel.IsLive);
        }

        // 2. Actively connected wired device without numeric battery bytes (e.g., Nova 3 wired 2267 fallback).
        var liveWired = candidates
            .Where(c => c.IsConnected && c.Reading.Kind == ReadingKind.WiredNoBattery)
            .OrderByDescending(c => c.TransportPriority)
            .FirstOrDefault();

        if (liveWired is not null)
        {
            string? note = cached?.Percent is int lastPct ? L.FormatPercent(lastPct) : null;
            return new MergedDevice(
                CanonicalKey: key,
                DisplayName: ov?.CustomName ?? liveWired.DefaultName,
                DefaultName: liveWired.DefaultName,
                HardwareId: liveWired.HardwareId,
                Kind: liveWired.Kind,
                Reading: liveWired.Reading,
                IsConnected: true,
                IsStaleCache: false,
                IsPinned: ov?.Pinned ?? false,
                CustomLowThreshold: ov?.LowBatteryThreshold,
                LastSeenUtc: nowUtc,
                SecondaryNote: note);
        }

        // 2b. Connected USB HID device awaiting first-time user permission before active querying.
        var needsPerm = candidates
            .Where(c => c.Reading.Kind == ReadingKind.NeedsPermission)
            .OrderByDescending(c => c.TransportPriority)
            .FirstOrDefault();

        if (needsPerm is not null)
        {
            return new MergedDevice(
                CanonicalKey: key,
                DisplayName: ov?.CustomName ?? needsPerm.DefaultName,
                DefaultName: needsPerm.DefaultName,
                HardwareId: needsPerm.HardwareId,
                Kind: needsPerm.Kind,
                Reading: needsPerm.Reading,
                IsConnected: true,
                IsStaleCache: false,
                IsPinned: ov?.Pinned ?? false,
                CustomLowThreshold: ov?.LowBatteryThreshold,
                LastSeenUtc: nowUtc);
        }

        // 3. Disconnected Bluetooth node carrying Windows' last frozen percent, or local ReadingCache fallback.
        var offlineBtWithPct = candidates
            .Where(c => !c.IsConnected && c.Reading.Percent.HasValue)
            .OrderByDescending(c => c.Reading.ReadUtc)
            .FirstOrDefault();

        if (offlineBtWithPct is not null)
        {
            bool btHasTimestamp = offlineBtWithPct.Reading.ReadUtc > DateTime.MinValue;
            bool useCache = cached is not null
                            && cached.Percent.HasValue
                            && (!btHasTimestamp || cached.LastSeenUtc >= offlineBtWithPct.Reading.ReadUtc);
            int pct = useCache ? cached!.Percent!.Value : offlineBtWithPct.Reading.Percent!.Value;
            DateTime seen = useCache ? cached!.LastSeenUtc : offlineBtWithPct.Reading.ReadUtc;
            ConnectionKind conn = useCache ? cached!.Connection : offlineBtWithPct.Reading.Connection;

            return new MergedDevice(
                CanonicalKey: key,
                DisplayName: ov?.CustomName ?? offlineBtWithPct.DefaultName,
                DefaultName: offlineBtWithPct.DefaultName,
                HardwareId: offlineBtWithPct.HardwareId,
                Kind: offlineBtWithPct.Kind,
                Reading: BatteryReading.FromPercent(pct, false, conn, seen),
                IsConnected: false,
                IsStaleCache: true,
                IsPinned: ov?.Pinned ?? false,
                CustomLowThreshold: ov?.LowBatteryThreshold,
                LastSeenUtc: seen);
        }

        if (cached is not null && (nowUtc - cached.LastSeenUtc) <= CacheExpiry)
        {
            var first = candidates[0];
            var staleReading = cached.Percent.HasValue
                ? BatteryReading.FromPercent(cached.Percent.Value, false, cached.Connection, cached.LastSeenUtc)
                : cached.Coarse.HasValue
                    ? BatteryReading.FromCoarse(cached.Coarse.Value, false, cached.Connection, cached.LastSeenUtc)
                    : first.Reading;

            return new MergedDevice(
                CanonicalKey: key,
                DisplayName: ov?.CustomName ?? first.DefaultName,
                DefaultName: first.DefaultName,
                HardwareId: first.HardwareId,
                Kind: first.Kind,
                Reading: staleReading,
                IsConnected: false,
                IsStaleCache: true,
                IsPinned: ov?.Pinned ?? false,
                CustomLowThreshold: ov?.LowBatteryThreshold,
                LastSeenUtc: cached.LastSeenUtc);
        }

        // 4. Physically plugged-in supported USB/dongle receiver whose headset/mouse is currently off or asleep
        //    with no prior cache yet: show a dimmed standby card instead of vanishing into "No connected devices found".
        var standbyReceiver = candidates
            .Where(c => c.Reading.Connection is ConnectionKind.Dongle or ConnectionKind.Wired
                        && c.Reading.Kind is ReadingKind.Disconnected or ReadingKind.NoData)
            .OrderByDescending(c => c.TransportPriority)
            .FirstOrDefault();

        if (standbyReceiver is not null)
        {
            return new MergedDevice(
                CanonicalKey: key,
                DisplayName: ov?.CustomName ?? standbyReceiver.DefaultName,
                DefaultName: standbyReceiver.DefaultName,
                HardwareId: standbyReceiver.HardwareId,
                Kind: standbyReceiver.Kind,
                Reading: standbyReceiver.Reading,
                IsConnected: false,
                IsStaleCache: true,
                IsPinned: ov?.Pinned ?? false,
                CustomLowThreshold: ov?.LowBatteryThreshold,
                LastSeenUtc: DateTime.MinValue);
        }

        return null;
    }

    private static void DisambiguateDuplicateNames(List<MergedDevice> devices, Settings settings)
    {
        var groups = devices
            .Select((d, idx) => (Device: d, Index: idx))
            .Where(x => string.IsNullOrWhiteSpace(settings.Devices.GetValueOrDefault(x.Device.CanonicalKey)?.CustomName))
            .GroupBy(x => x.Device.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Where(g => g.Count() > 1);

        foreach (var group in groups)
        {
            int n = 1;
            foreach (var item in group.OrderBy(x => x.Device.CanonicalKey, StringComparer.Ordinal))
            {
                if (n > 1)
                    devices[item.Index] = item.Device with { DisplayName = $"{item.Device.DisplayName} #{n}" };
                n++;
            }
        }
    }

    private static int SortPercent(MergedDevice d)
    {
        if (d.Reading.Kind == ReadingKind.NeedsPermission) return -1;
        if (d.Reading.HasLevel) return d.Reading.DisplayFractionPercent();
        if (d.Reading.Kind == ReadingKind.WiredNoBattery) return 101;
        return 102;
    }
}
