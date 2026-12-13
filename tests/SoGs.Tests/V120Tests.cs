using System.Windows;
using SoGs.Core;
using SoGs.Interop;
using SoGs.Providers;
using SoGs.Ui;

namespace SoGs.Tests;

public static class V120Tests
{
    private static void EnsureWpfApp()
    {
        if (Application.Current is null)
        {
            var app = new SoGs.App();
            app.InitializeComponent();
        }
    }

    [Fact]
    public static void SettingsWindow_Constructor_NeverOverwritesLoadedOpacityOrThreshold()
    {
        EnsureWpfApp();
        var s = new Settings
        {
            GlassOpacity = 90,
            GlassBlur = false,
            LowBatteryThreshold = 15,
            AutoCheckUpdates = false,
            AutoSyncCatalog = false,
        };
        ThemeEngine.Apply(s);

        // Regression test: previously XAML InitializeComponent fired ValueChanged on OpacitySlider (32)
        // and LowThresholdSlider (20) before _loading was true, wiping user settings on every app startup.
        _ = new SettingsWindow(s);

        Assert.Equal(90, s.GlassOpacity);
        Assert.False(s.GlassBlur);
        Assert.Equal(15, s.LowBatteryThreshold);
        Assert.False(s.AutoCheckUpdates);
        Assert.False(s.AutoSyncCatalog);
    }

    [Fact]
    public static void DeviceCatalog_BundledIncludesAerox5AndLogitech_AndRejectsUnverifiedRemoteProtocols()
    {
        var bundled = DeviceCatalog.Bundled;
        Assert.True(bundled.CatalogVersion >= 1);
        Assert.True(bundled.SteelSeriesByPid.ContainsKey(0x1852), "Aerox 5 Wireless Dongle (1852) must be bundled.");
        Assert.True(bundled.SteelSeriesByPid.ContainsKey(0x1854), "Aerox 5 Wireless Wired (1854) must be bundled.");
        Assert.Equal(SteelSeriesProvider.Aerox5CanonicalKey, bundled.SteelSeriesByPid[0x1852].CanonicalKey);
        Assert.Equal(SteelSeriesProvider.Aerox5CanonicalKey, bundled.SteelSeriesByPid[0x1854].CanonicalKey);
        Assert.True(bundled.LogitechReceivers.ContainsKey(0xC548), "Logitech Bolt (C548) must be bundled.");
        Assert.True(bundled.LogitechReceivers.ContainsKey(0xC52B), "Logitech Unifying (C52B) must be bundled.");
        Assert.True(bundled.LogitechHeadsetsByPid.ContainsKey(0x0AB5), "Logitech G733 (0AB5) must be bundled.");

        var aerox5Alias = bundled.MatchBluetoothAlias("Aerox 5 WL");
        Assert.NotNull(aerox5Alias);
        Assert.Equal(SteelSeriesProvider.Aerox5CanonicalKey, aerox5Alias!.CanonicalKey);

        // Malicious or unverified remote protocol ID must be strictly rejected.
        string badProtocolJson = """
        {
          "schemaVersion": 1,
          "catalogVersion": 99,
          "steelseries": [
            { "canonicalKey": "ss:bad", "name": "Bad", "pids": ["9999"], "interfaceIndex": 3, "usagePage": "FFC0", "protocol": "arbitrary_cmd", "kind": "Mouse", "connection": "Dongle" }
          ]
        }
        """;
        Assert.False(DeviceCatalog.TryParseAndValidate(badProtocolJson, out _, out string? err));
        Assert.NotNull(err);
        Assert.Contains("protocol", err!, StringComparison.OrdinalIgnoreCase);

        // Unsupported schemaVersion must be rejected.
        string badSchema = """{ "schemaVersion": 99, "catalogVersion": 5, "steelseries": [] }""";
        Assert.False(DeviceCatalog.TryParseAndValidate(badSchema, out _, out _));
    }

    [Fact]
    public static void SteelSeries_Aerox5DongleWiredAndBt_ParseAndMergeIntoSingleCard()
    {
        var now = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
        var cols = new List<HidCollection>
        {
            new(@"\\?\hid#vid_1038&pid_1852&mi_03#1", 0x1038, 0x1852, 0xFFC0, 0x0001, 65, 65, 0, "SteelSeries Aerox 5 Wireless"),
            new(@"\\?\hid#vid_1038&pid_1854&mi_03#1", 0x1038, 0x1854, 0xFFC0, 0x0001, 65, 65, 0, "SteelSeries Aerox 5 Wireless"),
        };

        var ss = new SteelSeriesProvider();
        var readings = ss.Discover(cols, (c, req) => c.Pid switch
        {
            0x1852 => new byte[] { 0x00, 0xD2, 0x10 }, // (16-1)*5 = 75% discharging
            0x1854 => new byte[] { 0x00, 0x92, 0x91 }, // bit7=charging, (17-1)*5 = 80% charging
            _ => null,
        }, now).ToList();

        Assert.Equal(2, readings.Count);
        Assert.True(readings.All(r => r.CanonicalKey == SteelSeriesProvider.Aerox5CanonicalKey));

        // Add Aerox 5 Bluetooth reading and verify all 3 transports collapse into ONE card with Wired winning!
        var bt = new BluetoothProvider().FromDevices(new[]
        {
            new BluetoothBatteryDevice(BluetoothPnp.HashAddress("aabbccddeeff"), "Aerox 5 WL", 70, now, true, true, DeviceKind.Mouse, "aabbccddeeff"),
        }, now).ToList();
        Assert.Equal(SteelSeriesProvider.Aerox5CanonicalKey, bt[0].CanonicalKey);
        Assert.True(bt[0].IsLive);

        var merged = DeviceMerger.Merge(readings.Concat(bt).ToList(), new Dictionary<string, CachedDevice>(), new Settings(), now);
        Assert.Equal(1, merged.Count);
        Assert.Equal("Aerox 5 Wireless", merged[0].DisplayName);
        Assert.Equal(80, merged[0].Reading.Percent);
        Assert.True(merged[0].Reading.IsCharging);
        Assert.Equal(ConnectionKind.Wired, merged[0].Reading.Connection);
        Assert.False(merged[0].IsLive, "Polled USB Wired reading must NOT show Bluetooth 'live' badge.");
    }

    [Fact]
    public static void SteelSeries_Nova7AndRivalAndGameBudsParsers_HandleStepsAndOfflineCleanly()
    {
        var now = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);

        // Nova 7 4-step PID (0x2202): level 3/4 = 75%, state 0x01 charging
        var n7 = SteelSeriesProvider.ParseNova7(new byte[] { 0xB0, 0x00, 3, 0x01 }, 0x2202, ConnectionKind.Dongle, now);
        Assert.NotNull(n7);
        Assert.Equal(75, n7!.Percent);
        Assert.True(n7.IsCharging);
        Assert.Null(SteelSeriesProvider.ParseNova7(new byte[] { 0xB0, 0x00, 3, 0x00 }, 0x2202, ConnectionKind.Dongle, now));

        // GameBuds: left 80%, right 65% -> reports minimum (65%)
        var buds = SteelSeriesProvider.ParseGameBuds(new byte[] { 0xB0, 0, 0, 0x03, 0x03, 80, 65 }, ConnectionKind.Dongle, now);
        Assert.NotNull(buds);
        Assert.Equal(65, buds!.Percent);

        // Rival 3 / 650: direct percent + charging flag
        var rival = SteelSeriesProvider.ParseRival(new byte[] { 48, 0x00, 0x01 }, ConnectionKind.Dongle, now);
        Assert.NotNull(rival);
        Assert.Equal(48, rival!.Percent);
        Assert.True(rival.IsCharging);
    }

    [Fact]
    public static void Logitech_Hidpp20ParsersAndSlotDiscovery_ReadDeviceNameAndBatteryDynamically()
    {
        var now = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);

        // 1. Unit parser tests
        var ub = LogitechProvider.ParseUnifiedBattery(new byte[] { 84, 0x08, 0x01 }, now);
        Assert.Equal(84, ub.Percent);
        Assert.True(ub.IsCharging);

        var ubFull = LogitechProvider.ParseUnifiedBattery(new byte[] { 100, 0x08, 0x03 }, now);
        Assert.Equal(100, ubFull.Percent);
        Assert.True(ubFull.IsFull);
        Assert.False(ubFull.IsCharging);

        var bs = LogitechProvider.ParseBatteryStatus(new byte[] { 62, 50, 0x00 }, now);
        Assert.Equal(62, bs.Percent);
        Assert.False(bs.IsCharging);

        var bv = LogitechProvider.ParseBatteryVoltage(new byte[] { 0x0F, 0x82, 0x80 }, now); // 3970 mV charging -> 80%
        Assert.Equal(80, bv.Percent);
        Assert.True(bv.IsCharging);

        // 2. MatchReply normal + HID++ 1.0 error (0x8F) + HID++ 2.0 error (0xFF)
        var req = LogitechProvider.BuildShortRequest(1, 0x00, 0, 0x10, 0x04);
        var okMatch = LogitechProvider.MatchReply(req, new byte[] { 0x11, 0x01, 0x00, req[3], 0x07, 0x00, 0x00 });
        Assert.NotNull(okMatch);
        Assert.Equal((byte)0x07, okMatch!.Value.Data![0]);

        var errMatch = LogitechProvider.MatchReply(req, new byte[] { 0x10, 0x01, 0x8F, 0x00, req[3], 0x08, 0x00 });
        Assert.NotNull(errMatch);
        Assert.Equal((byte)0x08, errMatch!.Value.Error10);

        // 3. End-to-end receiver slot discovery (zero mouse PID hardcoding!)
        var boltCols = new List<HidCollection>
        {
            new(@"\\?\hid#vid_046d&pid_c548&mi_02#1", 0x046D, 0xC548, 0xFF00, 0x0001, 7, 7, 0, "USB Receiver"),
            new(@"\\?\hid#vid_046d&pid_c548&mi_02#2", 0x046D, 0xC548, 0xFF00, 0x0002, 20, 20, 0, "USB Receiver"),
        };

        var logi = new LogitechProvider();
        var discovered = logi.Discover(
            boltCols,
            multiAsker: (_, _, r, _) =>
            {
                byte slot = r[1], feat = r[2], fnSw = r[3];
                if (slot != 1)
                    return new byte[] { 0x10, slot, 0x8F, feat, fnSw, 0x08, 0x00 }; // ErrUnknownDevice

                // Root feature lookup (0x00)
                if (feat == 0x00 && r[4] == 0x10 && r[5] == 0x04) // FeatureUnifiedBattery -> index 0x07
                    return new byte[] { 0x11, 1, 0x00, fnSw, 0x07, 0x00, 0x00 };
                if (feat == 0x00 && r[4] == 0x00 && r[5] == 0x05) // FeatureName -> index 0x05
                    return new byte[] { 0x11, 1, 0x00, fnSw, 0x05, 0x00, 0x00 };
                // Name length (fn 0) & chunk (fn 1) -> "MX Master 3S"
                if (feat == 0x05 && (fnSw >> 4) == 0)
                    return new byte[] { 0x11, 1, 0x05, fnSw, 12, 0x00, 0x00 };
                if (feat == 0x05 && (fnSw >> 4) == 1)
                {
                    var nameBytes = System.Text.Encoding.UTF8.GetBytes("MX Master 3S");
                    var resp = new byte[20];
                    resp[0] = 0x11; resp[1] = 1; resp[2] = 0x05; resp[3] = fnSw;
                    Array.Copy(nameBytes, 0, resp, 4, nameBytes.Length);
                    return resp;
                }
                // UnifiedBattery get_status (feat 0x07, fn 1) -> 77% discharging
                if (feat == 0x07 && (fnSw >> 4) == 1)
                    return new byte[] { 0x11, 1, 0x07, fnSw, 77, 0x08, 0x00 };
                return null;
            },
            singleAsker: (_, _, _, _) => null,
            nowUtc: now,
            allowActiveQuery: true).ToList();

        Assert.Equal(1, discovered.Count);
        Assert.Equal("Logitech MX Master 3S", discovered[0].DefaultName);
        Assert.Equal(DeviceKind.Mouse, discovered[0].Kind);
        Assert.Equal(77, discovered[0].Reading.Percent);
        Assert.True(discovered[0].IsConnected);

        // Vendor permission gate: when 046D not yet approved, emits NeedsPermission with 0 queries.
        int queries = 0;
        var pending = logi.Discover(
            boltCols,
            multiAsker: (_, _, _, _) => { queries++; return null; },
            singleAsker: (_, _, _, _) => { queries++; return null; },
            nowUtc: now,
            allowActiveQuery: false).ToList();
        Assert.Equal(0, queries);
        Assert.Equal(1, pending.Count);
        Assert.Equal(ReadingKind.NeedsPermission, pending[0].Reading.Kind);
    }

    [Fact]
    public static void Logitech_HeadsetVoltageReplyAndCurve_ComputesAccuratePercent()
    {
        var now = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
        var curve = new[] { (4150, 100), (3830, 50), (3320, 0) };
        // 3990 mV is midpoint between 3830 (50%) and 4150 (100%) -> 75%
        Assert.Equal(75, LogitechProvider.InterpolateVoltage(3990, curve));

        // HID++ long reply: [11 FF 08 0A 0F 96 03] (0x0F96 = 3990 mV, 0x03 = charging)
        var parsed = LogitechProvider.ParseHeadsetReply(new byte[] { 0x11, 0xFF, 0x08, 0x0A, 0x0F, 0x96, 0x03 }, curve, now);
        Assert.NotNull(parsed);
        Assert.Equal(75, parsed!.Percent);
        Assert.True(parsed.IsCharging);
    }

    [Fact]
    public static void BluetoothPnp_PhoneDetection_LiveBadgeRule_AndOtherDevicesDrawer()
    {
        var now = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);

        // Phone detection via ClassOfDevice major=0x02 AND name heuristic (while keeping Galaxy Buds as Headset!)
        Assert.Equal(DeviceKind.Phone, BluetoothPnp.InferKind("Galaxy S24 FE", null));
        Assert.Equal(DeviceKind.Phone, BluetoothPnp.InferKind("Custom Device", 0x5A020C)); // major = 0x02
        Assert.Equal(DeviceKind.Headset, BluetoothPnp.InferKind("Galaxy Buds2 Pro", null));

        // Connected BT device without battery goes to ExtractConnectedWithoutBattery; disconnected or battery-reporting excluded.
        var rawBt = new List<RawBtNode>
        {
            new("BTHENUM", "112233445566", "JBL Flip 6", null, null, IsConnected: true, IsRoot: true, ClassOfDevice: 0x240414),
            new("BTHENUM", "aabbccddeeff", "Galaxy S24 FE", 60, now, IsConnected: true, IsRoot: true, ClassOfDevice: 0x5A020C),
            new("BTHENUM", "998877665544", "Old Speaker", null, null, IsConnected: false, IsRoot: true, ClassOfDevice: 0x240414),
        };
        var btNoBat = BluetoothPnp.ExtractConnectedWithoutBattery(rawBt);
        Assert.Equal(1, btNoBat.Count);
        Assert.Equal("JBL Flip 6", btNoBat[0].DisplayName);
        Assert.Equal("other.btNoBattery", btNoBat[0].ReasonKey);

        // ShouldShowLiveBadge: true ONLY for connected non-stale Bluetooth OS-pushed devices (IsLive == true).
        var livePhone = new MergedDevice("bt:1", "Galaxy S24 FE", "Galaxy S24 FE", "BT:1", DeviceKind.Phone,
            BatteryReading.FromPercent(60, false, ConnectionKind.Bluetooth, now), true, false, false, null, now, IsLive: true);
        var polledMouse = new MergedDevice("ss:1", "Aerox 5", "Aerox 5", "1038:1852", DeviceKind.Mouse,
            BatteryReading.FromPercent(80, false, ConnectionKind.Dongle, now), true, false, false, null, now, IsLive: false);
        var offlinePhone = livePhone with { IsConnected = false, IsStaleCache = true };

        Assert.True(PanelWindow.ShouldShowLiveBadge(livePhone));
        Assert.False(PanelWindow.ShouldShowLiveBadge(polledMouse));
        Assert.False(PanelWindow.ShouldShowLiveBadge(offlinePhone));

        // BuildOtherDevicesLocked includes connected BT without battery + unrecognized wireless USB dongle,
        // while excluding already-known USB devices and hidden devices.
        var svc = new ReadingService(
            new ProviderRegistry(Array.Empty<IStandaloneProvider>()),
            new Settings(),
            new ReadingCache(),
            new HistoryStore(),
            scanHid: () => new List<HidCollection>(),
            persistFiles: false);

        var cols = new List<HidCollection>
        {
            new(@"\\?\hid#vid_1532&pid_00b9#1", 0x1532, 0x00B9, 0xFF00, 0x0001, 64, 64, 0, "Razer HyperSpeed Wireless Dongle"),
            new(@"\\?\hid#vid_1038&pid_1852#1", 0x1038, 0x1852, 0xFFC0, 0x0001, 64, 64, 0, "SteelSeries Aerox 5 Wireless"),
            new(@"\\?\hid#vid_0b05&pid_1c8a#1", 0x0B05, 0x1C8A, 0xFF00, 0x0001, 64, 64, 0, "ROG Gaming Display Aura Device"),
        };

        var others = svc.BuildOtherDevicesLocked(cols, btNoBat, new[] { livePhone });
        Assert.Equal(2, others.Count);
        Assert.True(others.Any(o => o.DisplayName == "JBL Flip 6"));
        Assert.True(others.Any(o => o.HardwareId == "1532:00B9" && o.ReasonKey == "other.usbUnsupported"));
        Assert.False(others.Any(o => o.HardwareId == "1038:1852"), "Known catalog device must not appear in Other devices.");
        Assert.False(others.Any(o => o.HardwareId == "0B05:1C8A"), "Wired non-wireless Aura display must not appear in Other devices.");
    }

    [Fact]
    public static void UpdateService_SemVerHostAllowlistReleaseJsonAndSha256_EnforceStrictSecurity()
    {
        // SemVer comparisons
        Assert.True(UpdateService.IsNewerVersion("v1.2.1", "1.2.0"));
        Assert.True(UpdateService.IsNewerVersion("2.0.0", "1.9.9"));
        Assert.False(UpdateService.IsNewerVersion("v1.2.0", "1.2.0"));
        Assert.False(UpdateService.IsNewerVersion("v1.1.0", "1.2.0"));

        // Host allowlist strictly permits only HTTPS GitHub hosts
        Assert.True(UpdateService.IsAllowedHost("https://api.github.com/repos/MEHMETKAAN/SoGs/releases/latest"));
        Assert.True(UpdateService.IsAllowedHost("https://raw.githubusercontent.com/MEHMETKAAN/SoGs/main/devices.json"));
        Assert.True(UpdateService.IsAllowedHost("https://github.com/MEHMETKAAN/SoGs/releases/download/v1.3.0/SoGs-v1.3.0-Portable.zip"));
        Assert.False(UpdateService.IsAllowedHost("http://github.com/MEHMETKAAN/SoGs"));
        Assert.False(UpdateService.IsAllowedHost("https://evil.example.com/SoGs.exe"));
        Assert.False(UpdateService.IsAllowedHost("https://github.com.evil.com/SoGs.exe"));

        // Release JSON parsing matches Portable.zip for Portable edition & Lightweight.exe for Lightweight edition
        string releaseJson = """
        {
          "tag_name": "v1.3.0",
          "draft": false,
          "prerelease": false,
          "html_url": "https://github.com/MEHMETKAAN/SoGs/releases/tag/v1.3.0",
          "assets": [
            { "name": "SoGs-v1.3.0-Portable.zip", "size": 70000000, "browser_download_url": "https://github.com/MEHMETKAAN/SoGs/releases/download/v1.3.0/SoGs-v1.3.0-Portable.zip" },
            { "name": "SoGs-v1.3.0-Lightweight.exe", "size": 26000000, "browser_download_url": "https://github.com/MEHMETKAAN/SoGs/releases/download/v1.3.0/SoGs-v1.3.0-Lightweight.exe" },
            { "name": "SHA256SUMS-v1.3.0.txt", "size": 220, "browser_download_url": "https://github.com/MEHMETKAAN/SoGs/releases/download/v1.3.0/SHA256SUMS-v1.3.0.txt" }
          ]
        }
        """;

        var portable = UpdateService.ParseLatestReleaseJson(releaseJson, "1.2.0", "Portable");
        Assert.NotNull(portable);
        Assert.Equal("1.3.0", portable!.Version);
        Assert.Equal("SoGs-v1.3.0-Portable.zip", portable.AssetName);
        Assert.NotNull(portable.ChecksumsUrl);

        var lightweight = UpdateService.ParseLatestReleaseJson(releaseJson, "1.2.0", "Lightweight");
        Assert.NotNull(lightweight);
        Assert.Equal("SoGs-v1.3.0-Lightweight.exe", lightweight!.AssetName);

        // Already up to date -> null
        Assert.Null(UpdateService.ParseLatestReleaseJson(releaseJson, "1.3.0", "Portable"));

        // SHA256SUMS parsing
        string sums =
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA  SoGs-v1.3.0-Portable.zip\n" +
            "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb *SoGs-v1.3.0-Lightweight.exe\n";
        Assert.Equal(
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
            UpdateService.ParseExpectedSha256(sums, "SoGs-v1.3.0-Portable.zip"));
        Assert.Equal(
            "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB",
            UpdateService.ParseExpectedSha256(sums, "SoGs-v1.3.0-Lightweight.exe"));
        Assert.Null(UpdateService.ParseExpectedSha256(sums, "Missing.exe"));
    }

    [Fact]
    public static void DeviceReportBuilder_BuildsSimilarIssuesAndEmailUrls()
    {
        Assert.Equal("sogs.app@gmail.com", AppPaths.ContactEmail);
        string similar = DeviceReportBuilder.BuildSimilarIssuesUrl("1038:1852");
        Assert.Contains("github.com/MEHMETKAAN/SoGs/issues", similar);
        Assert.Contains("1038%3A1852", similar);
        Assert.Equal(AppPaths.IssuesUrl, DeviceReportBuilder.BuildSimilarIssuesUrl(" "));

        string gmail = DeviceReportBuilder.BuildGmailComposeUrl("sogs.app@example.com", "Test Title", "Test Body");
        Assert.Contains("mail.google.com/mail/", gmail);
        Assert.Contains("sogs.app%40example.com", gmail);

        string outlook = DeviceReportBuilder.BuildOutlookComposeUrl("sogs.app@example.com", "Test Title", "Test Body");
        Assert.Contains("outlook.live.com", outlook);

        string mailto = DeviceReportBuilder.BuildMailtoUrl("sogs.app@example.com", "Test Title", "Test Body");
        Assert.Contains("mailto:", mailto);
    }

    [Fact]
    public static void ChargingStatus_ShowsChargingBelow100_AndFullAt100()
    {
        var now = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
        var charging80 = BatteryReading.FromPercent(80, isCharging: true, ConnectionKind.Wired, now);
        Assert.True(charging80.IsCharging);
        Assert.False(charging80.IsFull);

        var charging100 = BatteryReading.FromPercent(100, isCharging: true, ConnectionKind.Wired, now);
        Assert.False(charging100.IsCharging);
        Assert.True(charging100.IsFull);
    }
}
