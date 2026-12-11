using SoGs.Core;
using SoGs.Interop;
using SoGs.Providers;

namespace SoGs.Tests;

public static class MergerAndServiceTests
{
    private sealed class FakeClock : IClock
    {
        public DateTime UtcNow { get; set; }
        public FakeClock(DateTime start) => UtcNow = start;
    }

    private sealed class CountingProvider : IStandaloneProvider
    {
        public string Name => "Fake";
        public int CallCount { get; private set; }
        public List<string> QueriedKeys { get; } = new();
        private readonly Func<ProviderReadContext, IEnumerable<DeviceReading>> _impl;
        public CountingProvider(Func<ProviderReadContext, IEnumerable<DeviceReading>> impl) => _impl = impl;
        public IEnumerable<DeviceReading> Discover(ProviderReadContext ctx)
        {
            CallCount++;
            foreach (var r in _impl(ctx))
            {
                if (ctx.IsHidden(r.CanonicalKey)) continue;
                QueriedKeys.Add(r.CanonicalKey);
                yield return r;
            }
        }
    }

    [Fact]
    public static void DeviceMerger_Aerox3BluetoothAndCable_CollapsesToSingleCard_WiredWinsAndKeepsCustomName()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        var settings = new Settings();
        settings.Devices[SteelSeriesProvider.Aerox3CanonicalKey] = new DeviceOverride
        {
            CustomName = "Farem",
            Pinned = true,
            LowBatteryThreshold = 25,
        };

        var live = new List<DeviceReading>
        {
            new("bt:111", SteelSeriesProvider.Aerox3CanonicalKey, "Aerox 3 Wireless", "BT:111", "Bluetooth", DeviceKind.Mouse,
                BatteryReading.FromPercent(42, false, ConnectionKind.Bluetooth, now.AddMinutes(-3)), IsConnected: false, TransportPriority: 10),
            new("steelseries:183A", SteelSeriesProvider.Aerox3CanonicalKey, "Aerox 3 Wireless", "1038:183A", "SteelSeries", DeviceKind.Mouse,
                BatteryReading.FromPercent(65, true, ConnectionKind.Wired, now), IsConnected: true, TransportPriority: 30),
        };

        var merged = DeviceMerger.Merge(live, new Dictionary<string, CachedDevice>(), settings, now);
        Assert.Equal(1, merged.Count);
        Assert.Equal("Farem", merged[0].DisplayName);
        Assert.True(merged[0].IsPinned);
        Assert.Equal(25, merged[0].CustomLowThreshold);
        Assert.Equal(65, merged[0].Reading.Percent);
        Assert.True(merged[0].Reading.IsCharging);
        Assert.Equal(ConnectionKind.Wired, merged[0].Reading.Connection);
        Assert.False(merged[0].IsStaleCache);
    }

    [Fact]
    public static void DeviceMerger_Nova3DongleAndWired2267_CollapsesToSingleCard()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        var live = new List<DeviceReading>
        {
            new("steelseries:2269", SteelSeriesProvider.Nova3CanonicalKey, "Arctis Nova 3 Wireless", "1038:2269", "SteelSeries", DeviceKind.Headset,
                BatteryReading.Disconnected(ConnectionKind.Dongle, now), IsConnected: false, TransportPriority: 20),
            new("steelseries:2267", SteelSeriesProvider.Nova3CanonicalKey, "Arctis Nova 3 Wireless", "1038:2267", "SteelSeries", DeviceKind.Headset,
                BatteryReading.WiredConnected(now, isCharging: true), IsConnected: true, TransportPriority: 30),
        };
        var cache = new Dictionary<string, CachedDevice>
        {
            [SteelSeriesProvider.Nova3CanonicalKey] = new(SteelSeriesProvider.Nova3CanonicalKey, "Arctis Nova 3 Wireless", "1038:2269", DeviceKind.Headset, 35, null, ConnectionKind.Dongle, now.AddMinutes(-10)),
        };

        var merged = DeviceMerger.Merge(live, cache, new Settings(), now);
        Assert.Equal(1, merged.Count);
        Assert.True(merged[0].IsConnected);
        Assert.Equal(ConnectionKind.Wired, merged[0].Reading.Connection);
        Assert.True(merged[0].Reading.IsCharging);
    }

    [Fact]
    public static void DeviceMerger_TwoDualSenseControllers_StayTwoDistinctCards_WhileSameUnitUsbAndBtMerge()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        string myKey = DualSenseProvider.BuildCanonicalKey("ac361b84490e");
        string friendKey = DualSenseProvider.BuildCanonicalKey("112233445566");

        var live = new List<DeviceReading>
        {
            new("dualsense:usb:" + myKey, myKey, "DualSense (PS5)", "054C:0CE6", "DualSense", DeviceKind.Controller,
                BatteryReading.FromPercent(80, true, ConnectionKind.Wired, now), IsConnected: true, TransportPriority: 30),
            new("bt:my", myKey, "DualSense Wireless Controller", "BT:my", "Bluetooth", DeviceKind.Controller,
                BatteryReading.FromPercent(75, false, ConnectionKind.Bluetooth, now.AddMinutes(-2)), IsConnected: true, TransportPriority: 10),
            new("dualsense:bt:" + friendKey, friendKey, "DualSense (PS5)", "054C:0CE6", "DualSense", DeviceKind.Controller,
                BatteryReading.FromPercent(55, false, ConnectionKind.Bluetooth, now), IsConnected: true, TransportPriority: 15),
        };

        var merged = DeviceMerger.Merge(live, new Dictionary<string, CachedDevice>(), new Settings(), now);
        Assert.Equal(2, merged.Count);
        Assert.Equal(55, merged[0].Reading.Percent); // lower % sorted first
        Assert.Equal(80, merged[1].Reading.Percent);
        Assert.Equal(ConnectionKind.Wired, merged[1].Reading.Connection);
    }

    [Fact]
    public static void DeviceMerger_XInputSuppressed_WhenBtXboxConnected_OrSonyDualSenseActiveWithVirtualWired()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        string dsKey = DualSenseProvider.BuildCanonicalKey("ac361b84490e");

        var live = new List<DeviceReading>
        {
            new("bt:xbox", "bt:xbox1", "Xbox Wireless Controller", "BT:xbox1", "Bluetooth", DeviceKind.Controller,
                BatteryReading.FromPercent(70, false, ConnectionKind.Bluetooth, now), IsConnected: true, TransportPriority: 10),
            new("xinput:slot0", "xinput:slot0", "Xbox Controller", "XINPUT:0", "XInput", DeviceKind.Controller,
                BatteryReading.FromCoarse(CoarseLevel.Medium, false, ConnectionKind.Dongle, now), IsConnected: true, TransportPriority: 5),
            new("dualsense:bt:" + dsKey, dsKey, "DualSense (PS5)", "054C:0CE6", "DualSense", DeviceKind.Controller,
                BatteryReading.FromPercent(60, false, ConnectionKind.Bluetooth, now), IsConnected: true, TransportPriority: 15),
            new("xinput:slot1", "xinput:slot1", "Xbox Controller #2", "XINPUT:1", "XInput", DeviceKind.Controller,
                BatteryReading.WiredConnected(now, isCharging: false), IsConnected: true, TransportPriority: 5),
        };

        var merged = DeviceMerger.Merge(live, new Dictionary<string, CachedDevice>(), new Settings(), now);
        Assert.Equal(2, merged.Count);
        Assert.True(merged.All(m => !m.CanonicalKey.StartsWith("xinput:")));
    }

    [Fact]
    public static void DeviceMerger_SortingOrder_PinnedFirst_ThenLowestPercent_ThenStaleCacheLast()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        var settings = new Settings();
        settings.Devices["dev:high-pinned"] = new DeviceOverride { Pinned = true };

        var live = new List<DeviceReading>
        {
            new("a", "dev:high-pinned", "Pinned Headset", "1", "P", DeviceKind.Headset, BatteryReading.FromPercent(95, false, ConnectionKind.Dongle, now), true),
            new("b", "dev:mid", "Mid Mouse", "2", "P", DeviceKind.Mouse, BatteryReading.FromPercent(50, false, ConnectionKind.Bluetooth, now), true),
            new("c", "dev:low", "Low Pad", "3", "P", DeviceKind.Controller, BatteryReading.FromPercent(15, false, ConnectionKind.Bluetooth, now), true),
        };
        var cache = new Dictionary<string, CachedDevice>
        {
            ["dev:stale"] = new("dev:stale", "Offline Mouse", "4", DeviceKind.Mouse, 10, null, ConnectionKind.Dongle, now.AddHours(-2)),
        };

        var merged = DeviceMerger.Merge(live, cache, settings, now);
        Assert.Equal(4, merged.Count);
        Assert.Equal("dev:high-pinned", merged[0].CanonicalKey);
        Assert.Equal("dev:low", merged[1].CanonicalKey);
        Assert.Equal("dev:mid", merged[2].CanonicalKey);
        Assert.Equal("dev:stale", merged[3].CanonicalKey);
        Assert.True(merged[3].IsStaleCache);
    }

    [Fact]
    public static async Task ReadingService_HiddenDevice_IsCompletelyFrozenDuringRefresh_AndResumesOnUnhide()
    {
        var clock = new FakeClock(new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc));
        var settings = new Settings();
        var cache = new ReadingCache();
        var history = new HistoryStore();
        int phonePct = 20;

        var provider = new CountingProvider(_ => new[]
        {
            new DeviceReading("bt:phone", "bt:phone1", "Galaxy S24 FE", "BT:phone1", "Bluetooth", DeviceKind.Unknown,
                BatteryReading.FromPercent(phonePct, false, ConnectionKind.Bluetooth, clock.UtcNow), true, 10),
            new DeviceReading("ss:nova", SteelSeriesProvider.Nova3CanonicalKey, "Arctis Nova 3 Wireless", "1038:2269", "SteelSeries", DeviceKind.Headset,
                BatteryReading.FromPercent(78, false, ConnectionKind.Dongle, clock.UtcNow), true, 20),
        });

        var svc = new ReadingService(
            new ProviderRegistry(new[] { provider }),
            settings,
            cache,
            history,
            clock,
            scanHid: () => new List<HidCollection>(),
            persistFiles: false);

        await svc.RefreshFullAsync(force: true);
        Assert.Equal(2, svc.Current.Count);
        Assert.Equal(1, history.GetLast24Hours("bt:phone1", clock.UtcNow).Count);

        // Hide phone: must save friendly name ("Galaxy S24 FE"), remove from Current, and FREEZE across future refreshes!
        svc.HideDevice("bt:phone1");
        Assert.Equal(1, svc.Current.Count);
        Assert.Equal("Galaxy S24 FE", settings.HiddenDevices["bt:phone1"].FriendlyName);

        provider.QueriedKeys.Clear();
        clock.UtcNow = clock.UtcNow.AddMinutes(10);
        phonePct = 55;
        await svc.RefreshFullAsync(force: true);

        Assert.Equal(1, svc.Current.Count);
        Assert.False(provider.QueriedKeys.Contains("bt:phone1"), "Hidden device must be skipped/frozen during refresh.");
        Assert.Equal(1, history.GetLast24Hours("bt:phone1", clock.UtcNow).Count); // NO new sample recorded while hidden!

        // Unhide phone: must immediately resume refreshing and pick up 55%.
        await svc.UnhideDeviceAsync("bt:phone1");
        Assert.Equal(2, svc.Current.Count);
        var restored = svc.Current.First(d => d.CanonicalKey == "bt:phone1");
        Assert.Equal(55, restored.Reading.Percent);
        Assert.Equal(2, history.GetLast24Hours("bt:phone1", clock.UtcNow).Count);
    }

    [Fact]
    public static async Task ReadingService_OnPanelOpened_AutoRefreshesOnlyAfter20Seconds()
    {
        var clock = new FakeClock(new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc));
        var provider = new CountingProvider(_ => Array.Empty<DeviceReading>());
        var svc = new ReadingService(
            new ProviderRegistry(new[] { provider }),
            new Settings(),
            new ReadingCache(),
            new HistoryStore(),
            clock,
            scanHid: () => new List<HidCollection>(),
            persistFiles: false);

        await svc.RefreshFullAsync(force: true);
        Assert.Equal(1, provider.CallCount);

        clock.UtcNow = clock.UtcNow.AddSeconds(10);
        await svc.OnPanelOpenedAsync();
        Assert.Equal(1, provider.CallCount); // within 20s -> skip

        clock.UtcNow = clock.UtcNow.AddSeconds(11); // total 21s
        await svc.OnPanelOpenedAsync();
        Assert.Equal(2, provider.CallCount); // > 20s -> auto-refresh!
    }

    [Fact]
    public static async Task ReadingService_XboxBtAndXInput_DoesNotCreateDuplicateCachedXInputGhost()
    {
        var clock = new FakeClock(new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc));
        var cache = new ReadingCache();
        var provider = new CountingProvider(_ => new[]
        {
            new DeviceReading("bt:xbox", "bt:xbox1", "Xbox Wireless Controller", "BT:xbox1", "Bluetooth", DeviceKind.Controller,
                BatteryReading.FromPercent(72, false, ConnectionKind.Bluetooth, clock.UtcNow), true, 10),
            new DeviceReading("xinput:slot0", "xinput:slot0", "Xbox Controller", "XINPUT:0", "XInput", DeviceKind.Controller,
                BatteryReading.FromCoarse(CoarseLevel.Medium, false, ConnectionKind.Dongle, clock.UtcNow), true, 5),
        });

        var svc = new ReadingService(
            new ProviderRegistry(new[] { provider }),
            new Settings(),
            cache,
            new HistoryStore(),
            clock,
            scanHid: () => new List<HidCollection>(),
            persistFiles: false);

        await svc.RefreshFullAsync(force: true);
        Assert.Equal(1, svc.Current.Count);
        Assert.Equal("bt:xbox1", svc.Current[0].CanonicalKey);
        Assert.False(cache.Entries.ContainsKey("xinput:slot0"), "Suppressed XInput slot must NOT pollute cache.");
    }

    [Fact]
    public static async Task ReadingService_Aerox3WiredAndBt_CacheKeepsHigherPriorityWiredReading()
    {
        var clock = new FakeClock(new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc));
        var cache = new ReadingCache();
        var provider = new CountingProvider(_ => new[]
        {
            new DeviceReading("steelseries:183A", SteelSeriesProvider.Aerox3CanonicalKey, "Aerox 3 Wireless", "1038:183A", "SteelSeries", DeviceKind.Mouse,
                BatteryReading.FromPercent(90, true, ConnectionKind.Wired, clock.UtcNow), true, 30),
            new DeviceReading("bt:aerox", SteelSeriesProvider.Aerox3CanonicalKey, "Aerox 3 Wireless", "BT:aerox", "Bluetooth", DeviceKind.Mouse,
                BatteryReading.FromPercent(40, false, ConnectionKind.Bluetooth, clock.UtcNow), true, 10),
        });

        var svc = new ReadingService(
            new ProviderRegistry(new[] { provider }),
            new Settings(),
            cache,
            new HistoryStore(),
            clock,
            scanHid: () => new List<HidCollection>(),
            persistFiles: false);

        await svc.RefreshFullAsync(force: true);
        Assert.Equal(90, cache.Entries[SteelSeriesProvider.Aerox3CanonicalKey].Percent);
        Assert.Equal(ConnectionKind.Wired, cache.Entries[SteelSeriesProvider.Aerox3CanonicalKey].Connection);
    }

    [Fact]
    public static void DeviceMerger_OfflineBtWithNullTimestamp_DoesNotOverrideFresherUsbCache()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        var live = new List<DeviceReading>
        {
            new("bt:aerox", SteelSeriesProvider.Aerox3CanonicalKey, "Aerox 3 Wireless", "BT:aerox", "Bluetooth", DeviceKind.Mouse,
                new BatteryReading(ReadingKind.Disconnected, 50, null, false, false, ConnectionKind.Bluetooth, DateTime.MinValue),
                IsConnected: false, TransportPriority: 10),
        };
        var cache = new Dictionary<string, CachedDevice>
        {
            [SteelSeriesProvider.Aerox3CanonicalKey] = new(SteelSeriesProvider.Aerox3CanonicalKey, "Aerox 3 Wireless", "1038:183A", DeviceKind.Mouse, 95, null, ConnectionKind.Wired, now.AddMinutes(-15)),
        };

        var merged = DeviceMerger.Merge(live, cache, new Settings(), now);
        Assert.Equal(1, merged.Count);
        Assert.Equal(95, merged[0].Reading.Percent);
        Assert.Equal(ConnectionKind.Wired, merged[0].Reading.Connection);
        Assert.Equal(now.AddMinutes(-15), merged[0].LastSeenUtc);
    }

    [Fact]
    public static async Task ReadingService_SingleTransientNoData_KeepsDeviceLive_WhileTwoMissesOrExplicitDisconnectDropOffline()
    {
        var clock = new FakeClock(new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc));
        BatteryReading nextReading = BatteryReading.FromPercent(95, false, ConnectionKind.Dongle, clock.UtcNow);
        bool connectedFlag = true;

        var provider = new CountingProvider(_ => new[]
        {
            new DeviceReading("steelseries:1838", SteelSeriesProvider.Aerox3CanonicalKey, "Aerox 3 Wireless", "1038:1838", "SteelSeries", DeviceKind.Mouse,
                nextReading, IsConnected: connectedFlag, TransportPriority: 20),
        });

        var svc = new ReadingService(
            new ProviderRegistry(new[] { provider }),
            new Settings(),
            new ReadingCache(),
            new HistoryStore(),
            clock,
            scanHid: () => new List<HidCollection>(),
            persistFiles: false);

        // 1. Live reading
        await svc.RefreshFullAsync(force: true);
        Assert.True(svc.Current[0].IsConnected);
        Assert.False(svc.Current[0].IsStaleCache);

        // 2. One transient NoData (dongle still plugged in, e.g. GG RGB collision) -> stays live without gray flicker
        clock.UtcNow = clock.UtcNow.AddSeconds(30);
        nextReading = BatteryReading.NoData(ConnectionKind.Dongle, clock.UtcNow);
        connectedFlag = false;
        await svc.RefreshFullAsync(force: true);
        Assert.True(svc.Current[0].IsConnected, "Single transient NoData must not flicker card gray.");
        Assert.False(svc.Current[0].IsStaleCache);
        Assert.Equal(95, svc.Current[0].Reading.Percent);

        // 3. Second consecutive NoData -> genuinely unresponsive -> drops cleanly to stale cache
        clock.UtcNow = clock.UtcNow.AddSeconds(30);
        nextReading = BatteryReading.NoData(ConnectionKind.Dongle, clock.UtcNow);
        await svc.RefreshFullAsync(force: true);
        Assert.False(svc.Current[0].IsConnected);
        Assert.True(svc.Current[0].IsStaleCache);

        // 4. Reconnect, then explicit Disconnected reply -> drops offline IMMEDIATELY (zero grace)
        clock.UtcNow = clock.UtcNow.AddSeconds(30);
        nextReading = BatteryReading.FromPercent(90, false, ConnectionKind.Dongle, clock.UtcNow);
        connectedFlag = true;
        await svc.RefreshFullAsync(force: true);
        Assert.True(svc.Current[0].IsConnected);

        clock.UtcNow = clock.UtcNow.AddSeconds(30);
        nextReading = BatteryReading.Disconnected(ConnectionKind.Dongle, clock.UtcNow);
        connectedFlag = false;
        await svc.RefreshFullAsync(force: true);
        Assert.False(svc.Current[0].IsConnected);
        Assert.True(svc.Current[0].IsStaleCache);
    }

    [Fact]
    public static void DeviceMerger_PluggedInDongleWithHeadsetOffAndEmptyCache_ShowsStandbyCardInsteadOfEmptyList()
    {
        var now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
        var live = new List<DeviceReading>
        {
            new("steelseries:2269", SteelSeriesProvider.Nova3CanonicalKey, "Arctis Nova 3 Wireless", "1038:2269", "SteelSeries", DeviceKind.Headset,
                BatteryReading.Disconnected(ConnectionKind.Dongle, now), IsConnected: false, TransportPriority: 20),
        };

        var merged = DeviceMerger.Merge(live, new Dictionary<string, CachedDevice>(), new Settings(), now);
        Assert.Equal(1, merged.Count);
        Assert.Equal("Arctis Nova 3 Wireless", merged[0].DisplayName);
        Assert.False(merged[0].IsConnected);
        Assert.True(merged[0].IsStaleCache);
        Assert.False(merged[0].Reading.HasLevel);
    }
}
