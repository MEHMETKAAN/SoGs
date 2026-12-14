using SoGs.Core;

namespace SoGs.Tests;

public static class CoreTests
{
    private static string TempFile(string name)
    {
        string dir = Path.Combine(Path.GetTempPath(), "SoGsTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, name);
    }

    [Fact]
    public static void Settings_Defaults_MatchApprovedSpec()
    {
        var s = new Settings();
        Assert.Equal("olympus", s.ThemeId);
        Assert.Equal("#F5BE41", s.CustomHex);
        Assert.Equal("glass", s.Surface);
        Assert.True(s.GlassBlur);
        Assert.Equal(Settings.DefaultGlassOpacity, s.GlassOpacity);
        Assert.Equal("vector", s.Logo);
        Assert.Equal("pill", s.BadgeStyle);
        Assert.Equal("theme", s.ColorMode);
        Assert.Equal("logo", s.TrayMode);
        Assert.Equal("auto", s.Language);
        Assert.Equal(20, s.LowBatteryThreshold);
        Assert.Equal("widget", s.NotifyPlace);
        Assert.True(s.NotifyFullCharge);
        Assert.True(s.NotifySound);
        Assert.Equal(70, s.NotifySoundVolume);
        Assert.False(s.WidgetEnabled);
        Assert.Equal("right", s.WidgetSide);
        Assert.False(s.WidgetAutoHide);
        Assert.Equal(5, s.UsbRefreshMinutes);
        Assert.True(s.DualSenseBtAutoWake);
        Assert.Equal("Ctrl+Alt+B", s.PanelHotkey);
        Assert.True(s.AutoCheckUpdates);
        Assert.True(s.AutoSyncCatalog);
        Assert.False(s.AutoStageUpdates);
    }

    [Fact]
    public static void Settings_CorruptJson_FallsBackToDefaultsWithoutThrowing()
    {
        string path = TempFile("settings.json");
        File.WriteAllText(path, "{ broken json ::: !!!");
        var s = Settings.Load(path);
        Assert.Equal("olympus", s.ThemeId);
        Assert.Equal("#F5BE41", s.CustomHex);
        Assert.Equal(20, s.LowBatteryThreshold);
    }

    [Fact]
    public static void Settings_OutOfRangeValuesAndBadHex_AreClampedAndSanitized()
    {
        string path = TempFile("settings.json");
        File.WriteAllText(path, """
        {
          "themeId": "invalid-theme",
          "customHex": "#ZZZ",
          "surface": "marble",
          "glassOpacity": 5,
          "logo": "bad",
          "badgeStyle": "bad",
          "colorMode": "bad",
          "trayMode": "bad",
          "lowBatteryThreshold": 0,
          "usbRefreshMinutes": 7,
          "widgetOffset": 9.5,
          "devices": {
            "steelseries:aerox-3-wireless": { "customName": "  Benim Fare  ", "pinned": true, "lowBatteryThreshold": 999 }
          }
        }
        """);

        var s = Settings.Load(path);
        Assert.Equal("olympus", s.ThemeId);
        Assert.Equal("#F5BE41", s.CustomHex);
        Assert.Equal("glass", s.Surface);
        Assert.Equal(20, s.GlassOpacity);
        Assert.Equal("vector", s.Logo);
        Assert.Equal("pill", s.BadgeStyle);
        Assert.Equal("theme", s.ColorMode);
        Assert.Equal("logo", s.TrayMode);
        Assert.Equal(5, s.LowBatteryThreshold);
        Assert.Equal(5, s.UsbRefreshMinutes);
        Assert.Equal(1.0, s.WidgetOffset);
        Assert.Equal("Benim Fare", s.Devices["steelseries:aerox-3-wireless"].CustomName);
        Assert.Equal(50, s.Devices["steelseries:aerox-3-wireless"].LowBatteryThreshold);
    }

    [Fact]
    public static void Settings_SaveAndReload_PreservesHiddenDevicesWithFriendlyNames()
    {
        string path = TempFile("settings.json");
        var s = new Settings { ThemeId = "amethyst", CustomHex = "#B366FF", LowBatteryThreshold = 15 };
        s.HiddenDevices["bt:abcd1234"] = new HiddenDeviceEntry("bt:abcd1234", "iPhone 15 Pro", DeviceKind.Unknown, new DateTime(2026, 12, 10, 3, 0, 0, DateTimeKind.Utc));
        s.Save(path);

        var loaded = Settings.Load(path);
        Assert.Equal("amethyst", loaded.ThemeId);
        Assert.Equal("#B366FF", loaded.CustomHex);
        Assert.Equal(15, loaded.LowBatteryThreshold);
        Assert.True(loaded.HiddenDevices.ContainsKey("bt:abcd1234"));
        Assert.Equal("iPhone 15 Pro", loaded.HiddenDevices["bt:abcd1234"].FriendlyName);
    }

    [Fact]
    public static void ReadingCache_CorruptJson_ReturnsEmptyWithoutThrowing()
    {
        string path = TempFile("cache.json");
        File.WriteAllText(path, "[[not valid");
        var cache = ReadingCache.Load(path);
        Assert.Equal(0, cache.Entries.Count);
    }

    [Fact]
    public static void HistoryStore_PrunesOlderThan24h_IgnoresCoarseOnly_DeduplicatesWithin5MinUnlessChanged()
    {
        var store = new HistoryStore();
        var t0 = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

        store.Record("dev1", BatteryReading.FromPercent(90, false, ConnectionKind.Dongle, t0.AddHours(-25)));
        store.Record("dev1", BatteryReading.FromPercent(80, false, ConnectionKind.Dongle, t0.AddMinutes(-20)));
        store.Record("dev1", BatteryReading.FromPercent(80, false, ConnectionKind.Dongle, t0.AddMinutes(-18))); // within 5m, same pct -> skip
        store.Record("dev1", BatteryReading.FromPercent(79, false, ConnectionKind.Dongle, t0.AddMinutes(-17))); // within 5m, changed -> keep
        store.Record("dev1", BatteryReading.FromPercent(79, false, ConnectionKind.Dongle, t0.AddMinutes(-10))); // >= 5m -> keep
        store.Record("xbox1", BatteryReading.FromCoarse(CoarseLevel.Medium, false, ConnectionKind.Dongle, t0)); // coarse-only -> ignore

        var samples = store.GetLast24Hours("dev1", t0);
        Assert.Equal(3, samples.Count);
        Assert.Equal(80, samples[0].Percent);
        Assert.Equal(79, samples[1].Percent);
        Assert.Equal(79, samples[2].Percent);
        Assert.Equal(0, store.GetLast24Hours("xbox1", t0).Count);
    }

    [Fact]
    public static void HistoryStore_CorruptJson_FallsBackCleanly()
    {
        string path = TempFile("history.json");
        File.WriteAllText(path, "{bad");
        var store = HistoryStore.Load(path);
        Assert.Equal(0, store.GetLast24Hours("any", DateTime.UtcNow).Count);
    }

    [Fact]
    public static void EtaCalculator_DischargingTrend_ComputesRemainingTime()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        var samples = new List<HistorySample>
        {
            new(now.AddMinutes(-60), 80, false, ConnectionKind.Dongle),
            new(now.AddMinutes(-40), 77, false, ConnectionKind.Dongle),
            new(now.AddMinutes(-20), 73, false, ConnectionKind.Dongle),
            new(now,                 70, false, ConnectionKind.Dongle),
        };
        var eta = EtaCalculator.Estimate(samples, now);
        Assert.NotNull(eta);
        Assert.False(eta!.IsCharging);
        Assert.InRange(eta.Remaining.TotalHours, 6.5, 7.5);
    }

    [Fact]
    public static void EtaCalculator_ChargingTrend_ComputesTimeToFull()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        var samples = new List<HistorySample>
        {
            new(now.AddMinutes(-30), 40, true, ConnectionKind.Wired),
            new(now.AddMinutes(-20), 47, true, ConnectionKind.Wired),
            new(now.AddMinutes(-10), 53, true, ConnectionKind.Wired),
            new(now,                 60, true, ConnectionKind.Wired),
        };
        var eta = EtaCalculator.Estimate(samples, now);
        Assert.NotNull(eta);
        Assert.True(eta!.IsCharging);
        Assert.InRange(eta.Remaining.TotalMinutes, 55, 65);
    }

    [Fact]
    public static void EtaCalculator_InsufficientSamplesOrFlatLine_ReturnsNull()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        Assert.Null(EtaCalculator.Estimate(new List<HistorySample>
        {
            new(now.AddMinutes(-20), 80, false, ConnectionKind.Dongle),
            new(now,                 75, false, ConnectionKind.Dongle),
        }, now));

        Assert.Null(EtaCalculator.Estimate(new List<HistorySample>
        {
            new(now.AddMinutes(-40), 80, false, ConnectionKind.Dongle),
            new(now.AddMinutes(-20), 80, false, ConnectionKind.Dongle),
            new(now,                 79, false, ConnectionKind.Dongle), // < 5% delta & < 3 distinct levels
        }, now));
    }

    [Fact]
    public static void EtaCalculator_SingleStepFrom100AndConnectionSwitch_DoNotProduceInflatedEta()
    {
        var now = new DateTime(2026, 12, 10, 12, 40, 0, DateTimeKind.Utc);

        // Single 5% quantized step (100 -> 95 after 90 min flat at 100%) must NOT produce an inflated ~36h guess.
        var singleStep = new List<HistorySample>
        {
            new(now.AddMinutes(-90), 100, false, ConnectionKind.Dongle),
            new(now.AddMinutes(-60), 100, false, ConnectionKind.Dongle),
            new(now.AddMinutes(-30), 100, false, ConnectionKind.Dongle),
            new(now,                  95, false, ConnectionKind.Dongle),
        };
        Assert.Null(EtaCalculator.Estimate(singleStep, now));

        // Switching from Bluetooth to Dongle must break the segment so old BT samples don't distort Dongle ETA.
        var switched = new List<HistorySample>
        {
            new(now.AddMinutes(-90), 100, false, ConnectionKind.Bluetooth),
            new(now.AddMinutes(-60),  95, false, ConnectionKind.Bluetooth),
            new(now.AddMinutes(-10),  95, false, ConnectionKind.Dongle),
            new(now,                  90, false, ConnectionKind.Dongle),
        };
        Assert.Null(EtaCalculator.Estimate(switched, now));

        // Leading flat 100% plateau (90 min) before real 100 -> 95 -> 90 drop over 30 min must trim plateau (~4.5h, NOT ~18h).
        var trimmedPlateau = new List<HistorySample>
        {
            new(now.AddMinutes(-110), 100, false, ConnectionKind.Dongle),
            new(now.AddMinutes(-70),  100, false, ConnectionKind.Dongle),
            new(now.AddMinutes(-30),  100, false, ConnectionKind.Dongle),
            new(now.AddMinutes(-15),   95, false, ConnectionKind.Dongle),
            new(now,                   90, false, ConnectionKind.Dongle),
        };
        var eta = EtaCalculator.Estimate(trimmedPlateau, now);
        Assert.NotNull(eta);
        Assert.InRange(eta!.Remaining.TotalHours, 4.0, 5.0);

        // Long ETAs (>= 6h) must format as whole hours without false minute precision.
        L.SetLanguage("tr");
        Assert.Equal("~14 sa kaldı", L.FormatEta(new EtaResult(TimeSpan.FromHours(14) + TimeSpan.FromMinutes(18), false)));
        Assert.Equal("~2 sa 30 dk kaldı", L.FormatEta(new EtaResult(TimeSpan.FromHours(2) + TimeSpan.FromMinutes(29), false)));

        // Slow-draining 5%-step mouse (~30h battery life: 100 -> 95 -> 90 across 3h) must still estimate cleanly inside 6h window.
        var slowMouse = new List<HistorySample>
        {
            new(now.AddMinutes(-180), 100, false, ConnectionKind.Dongle),
            new(now.AddMinutes(-90),   95, false, ConnectionKind.Dongle),
            new(now,                   90, false, ConnectionKind.Dongle),
        };
        var slowEta = EtaCalculator.Estimate(slowMouse, now);
        Assert.NotNull(slowEta);
        Assert.InRange(slowEta!.Remaining.TotalHours, 25.0, 29.0);
    }

    [Fact]
    public static void Localization_TrAndEnHaveIdenticalKeys_AndContainZeroJouleMentions()
    {
        var tr = L.AllKeys("tr");
        var en = L.AllKeys("en");
        Assert.True(tr.Count > 40, "Expected rich localization table.");
        Assert.Equal(tr.Count, en.Count);

        foreach (var kv in tr)
        {
            Assert.True(en.ContainsKey(kv.Key), $"Missing EN key: {kv.Key}");
            Assert.DoesNotContain("joule", kv.Value, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("joule", en[kv.Key], StringComparison.OrdinalIgnoreCase);
        }

        L.SetLanguage("tr");
        Assert.Equal("Pil Geçmişi (Son 24 saat)", L.T("history.title"));
        Assert.Equal("Yenile", L.T("action.refresh"));
        Assert.Equal("Varsayılan (%20)", L.F("panel.useGlobal", 20));
        Assert.Equal("%96", L.FormatPercent(96));
        L.SetLanguage("en");
        Assert.Equal("Battery History (Last 24h)", L.T("history.title"));
        Assert.Equal("Default (20%)", L.F("panel.useGlobal", 20));
        Assert.Equal("96%", L.FormatPercent(96));
    }

    [Fact]
    public static void Settings_NullDeviceOverrideAndCaseCollidingKeys_DoNotCrashOrWipe()
    {
        string path = TempFile("settings.json");
        File.WriteAllText(path, """
        {
          "themeId": "amethyst",
          "devices": {
            "Dev:A": null,
            "dev:a": { "customName": "Mouse A", "pinned": true }
          },
          "hiddenDevices": {
            "bt:1": { "canonicalKey": null, "friendlyName": null },
            "BT:1": { "canonicalKey": "bt:1", "friendlyName": "Phone" }
          }
        }
        """);

        var s = Settings.Load(path);
        Assert.Equal("amethyst", s.ThemeId);
        Assert.True(s.Devices.ContainsKey("dev:a"));
        Assert.NotNull(s.Devices["dev:a"]);
        Assert.Equal("Mouse A", s.Devices["dev:a"].CustomName);
        Assert.True(s.HiddenDevices.ContainsKey("bt:1"));
        Assert.False(string.IsNullOrWhiteSpace(s.HiddenDevices["bt:1"].FriendlyName));
    }

    [Fact]
    public static void HistoryStore_NullSamplesAndOutOfRangePercent_SanitizedOnLoad()
    {
        string path = TempFile("history.json");
        var now = DateTime.UtcNow;
        File.WriteAllText(path, $$"""
        {
          "series": {
            "dev1": [
              null,
              { "t": "{{now.AddMinutes(-10):O}}", "p": -50, "c": false, "k": 1 },
              { "t": "{{now.AddMinutes(-5):O}}", "p": 999, "c": false, "k": 1 }
            ],
            "DEV1": [
              { "t": "{{now.AddMinutes(-2):O}}", "p": 80, "c": false, "k": 1 }
            ]
          }
        }
        """);

        var store = HistoryStore.Load(path);
        var samples = store.GetLast24Hours("dev1", now);
        Assert.True(samples.Count >= 1);
        Assert.True(samples.All(s => s is not null && s.Percent >= 0 && s.Percent <= 100));
    }

    [Fact]
    public static void ReadingCache_CaseCollidingKeysAndInvalidPercent_SanitizedOnLoad()
    {
        string path = TempFile("cache.json");
        var now = DateTime.UtcNow;
        File.WriteAllText(path, $$"""
        {
          "entries": {
            "Dev:1": { "canonicalKey": "Dev:1", "defaultName": null, "hardwareId": null, "kind": 1, "percent": 250, "connection": 1, "lastSeenUtc": "{{now:O}}" },
            "dev:1": { "canonicalKey": "dev:1", "defaultName": "Nova 3", "hardwareId": "1038:2269", "kind": 1, "percent": 75, "connection": 1, "lastSeenUtc": "{{now:O}}" }
          }
        }
        """);

        var cache = ReadingCache.Load(path);
        Assert.Equal(1, cache.Entries.Count);
        var entry = cache.Entries["dev:1"];
        Assert.NotNull(entry.DefaultName);
        Assert.InRange(entry.Percent ?? -1, 0, 100);
    }

    [Fact]
    public static void HotkeySpec_ParsesNormalizesRejectsPlainKeysAndDangerousSystemCombos()
    {
        Assert.True(HotkeySpec.TryParse("alt+ctrl+b", out var spec));
        Assert.Equal("Ctrl+Alt+B", spec.CanonicalText);
        Assert.Equal("Ctrl + Alt + B", spec.DisplayText);
        Assert.Equal(HotkeyModifiers.Control | HotkeyModifiers.Alt, spec.Modifiers);
        Assert.Equal((uint)'B', spec.VirtualKey);

        Assert.True(HotkeySpec.TryParse("Win+Shift+F9", out var f9));
        Assert.Equal("Win+Shift+F9", f9.CanonicalText);
        Assert.Equal(0x78u, f9.VirtualKey);

        // Plain unmodified keys must be rejected so normal typing is never hijacked.
        Assert.False(HotkeySpec.TryParse("B", out _));
        Assert.False(HotkeySpec.TryParse("F5", out _));

        // Dangerous Windows combos must be blocked.
        Assert.False(HotkeySpec.TryParse("Win+Ctrl+Shift+B", out _)); // GPU driver reset!
        Assert.False(HotkeySpec.TryParse("Alt+F4", out _));
        Assert.False(HotkeySpec.TryParse("Ctrl+Alt+Delete", out _));

        // Empty string stays empty (hotkey disabled); invalid garbage falls back to safe default.
        Assert.Equal("", HotkeySpec.Sanitize(""));
        Assert.Equal("Ctrl+Alt+B", HotkeySpec.Sanitize("garbage"));
        Assert.Equal("Ctrl+Alt+B", HotkeySpec.Sanitize(null));
    }
}
