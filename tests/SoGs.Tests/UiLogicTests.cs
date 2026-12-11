using System.Windows;
using System.Windows.Media;
using SoGs.Core;
using SoGs.Ui;

namespace SoGs.Tests;

public static class UiLogicTests
{
    [Fact]
    public static void ColorMath_HsvRgbHex_RoundTripsAccurately()
    {
        foreach (string hex in new[] { "#F5BE41", "#B366FF", "#38BDF8", "#34D399", "#FF0000", "#FFFFFF" })
        {
            Assert.True(ColorMath.TryParseHex(hex, out var rgb), $"Parse failed for {hex}");
            var (h, s, v) = ColorMath.RgbToHsv(rgb.R, rgb.G, rgb.B);
            var back = ColorMath.HsvToRgb(h, s, v);
            Assert.InRange(Math.Abs(rgb.R - back.R), 0, 2);
            Assert.InRange(Math.Abs(rgb.G - back.G), 0, 2);
            Assert.InRange(Math.Abs(rgb.B - back.B), 0, 2);
            Assert.Equal(hex, ColorMath.ToHex(rgb.R, rgb.G, rgb.B));
        }

        Assert.False(ColorMath.TryParseHex("#ZZZ", out _));
    }

    [Fact]
    public static void ThemeEngine_Presets_ContainAll8Themes_AndZeroJouleCopy()
    {
        Assert.Equal(8, ThemeEngine.Presets.Count);
        Assert.Equal("olympus", ThemeEngine.Presets[0].Id);
        Assert.Equal("#F5BE41", ThemeEngine.Presets[0].Hex);
        Assert.True(ThemeEngine.Presets.Any(p => p.Id == "amethyst" && p.Hex == "#B366FF"));

        foreach (var preset in ThemeEngine.Presets)
        {
            L.SetLanguage("tr");
            Assert.DoesNotContain("joule", L.T(preset.NameKey), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("joule", L.T(preset.DescKey), StringComparison.OrdinalIgnoreCase);
            L.SetLanguage("en");
            Assert.DoesNotContain("joule", L.T(preset.NameKey), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("joule", L.T(preset.DescKey), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public static void ThemeEngine_ResolveBatteryColor_RespectsSingleThemeVsDynamicGradient_AndCoarseLowAlert()
    {
        var now = DateTime.UtcNow;
        var s = new Settings { ThemeId = "olympus", ColorMode = "theme", LowBatteryThreshold = 20 };

        var high = new MergedDevice("a", "Nova 3", "Nova 3", "1038:2269", DeviceKind.Headset,
            BatteryReading.FromPercent(80, false, ConnectionKind.Dongle, now), true, false, false, null, now);
        var low = new MergedDevice("b", "DualSense", "DualSense", "054C:0CE6", DeviceKind.Controller,
            BatteryReading.FromPercent(18, false, ConnectionKind.Bluetooth, now), true, false, false, null, now);
        var xboxLow = new MergedDevice("c", "Xbox", "Xbox", "XINPUT:0", DeviceKind.Controller,
            BatteryReading.FromCoarse(CoarseLevel.Low, false, ConnectionKind.Dongle, now), true, false, false, null, now);

        var accent = ColorMath.FromHex("#F5BE41");
        Assert.Equal(accent, ThemeEngine.ResolveBatteryColor(high, s, accent, isDark: true));
        Assert.NotEqual(accent, ThemeEngine.ResolveBatteryColor(low, s, accent, isDark: true));
        Assert.Equal(ThemeEngine.ResolveBatteryColor(low, s, accent, isDark: true),
                     ThemeEngine.ResolveBatteryColor(xboxLow, s, accent, isDark: true));

        s.ColorMode = "dynamic";
        var dynHigh = ThemeEngine.ResolveBatteryColor(high, s, accent, isDark: true);
        Assert.True(dynHigh.G > dynHigh.R && dynHigh.G > dynHigh.B, "Dynamic high battery must be green.");
    }

    [Fact]
    public static void PlacementMath_DisconnectedMonitor_FallsBackToPrimaryAndClampsInsideWorkArea()
    {
        var monitors = new List<MonitorArea>
        {
            new(@"\\.\DISPLAY1", new Rect(0, 0, 1920, 1040), IsPrimary: true),
        };

        // Saved monitor \\.\DISPLAY2 was unplugged and offset was extreme -> must clamp inside primary work area.
        var pos = PlacementMath.PlaceEdgeWidget(monitors, @"\\.\DISPLAY2", "right", offset01: 1.5, width: 52, height: 180);
        Assert.True(pos.X >= 0 && pos.X + 52 <= 1920, $"X out of bounds: {pos.X}");
        Assert.True(pos.Y >= 0 && pos.Y + 180 <= 1040, $"Y out of bounds: {pos.Y}");

        var fly = PlacementMath.PlaceFlyout(new Rect(0, 0, 1920, 1040), width: 390, height: 460, margin: 12);
        Assert.Equal(1920 - 390 - 12, fly.X);
        Assert.Equal(1040 - 460 - 12, fly.Y);
    }

    [Fact]
    public static void TrayIconRenderer_SelectSummary_PrefersPercentOverCoarse_AndTriggersLowOnCoarseLow()
    {
        var now = DateTime.UtcNow;
        var s = new Settings { LowBatteryThreshold = 20 };

        var coarseLow = new MergedDevice("x", "Xbox", "Xbox", "XINPUT:0", DeviceKind.Controller,
            BatteryReading.FromCoarse(CoarseLevel.Low, false, ConnectionKind.Dongle, now), true, false, false, null, now);
        var pctHigh = new MergedDevice("n", "Nova 3", "Nova 3", "1038:2269", DeviceKind.Headset,
            BatteryReading.FromPercent(78, false, ConnectionKind.Dongle, now), true, false, false, null, now);

        var summary = TrayIconRenderer.SelectSummary(new[] { coarseLow, pctHigh }, s);
        Assert.True(summary.AnyLow, "Coarse Low must trigger low-battery tray alert.");
        Assert.Equal(78, summary.NumericPercent); // Prefers real percent over coarse for digits

        var onlyCoarse = TrayIconRenderer.SelectSummary(new[] { coarseLow }, s);
        Assert.True(onlyCoarse.AnyLow);
        Assert.Equal(18, onlyCoarse.NumericPercent); // Maps Coarse.Low only when no percent device exists
    }

    [Fact]
    public static void NotificationManager_TriggersLowWithHysteresis_CoarseLow_AndFullCharge()
    {
        var now = DateTime.UtcNow;
        var s = new Settings { LowBatteryThreshold = 20, NotifyPlace = "widget", NotifyFullCharge = true };
        var fired = new List<AppNotice>();
        var mgr = new NotificationManager(s, n => fired.Add(n));

        var pad25 = new MergedDevice("ds", "DualSense", "DualSense", "054C:0CE6", DeviceKind.Controller,
            BatteryReading.FromPercent(25, false, ConnectionKind.Bluetooth, now), true, false, false, null, now);
        mgr.Evaluate(new[] { pad25 }, isInitialSnapshot: true);
        Assert.Equal(0, fired.Count);

        // Drop below threshold -> fires once
        var pad18 = pad25 with { Reading = BatteryReading.FromPercent(18, false, ConnectionKind.Bluetooth, now) };
        mgr.Evaluate(new[] { pad18 }, isInitialSnapshot: false);
        Assert.Equal(1, fired.Count);
        Assert.Equal(NoticeKind.LowBattery, fired[0].Kind);

        // Still at 17% -> does NOT spam again
        var pad17 = pad25 with { Reading = BatteryReading.FromPercent(17, false, ConnectionKind.Bluetooth, now) };
        mgr.Evaluate(new[] { pad17 }, isInitialSnapshot: false);
        Assert.Equal(1, fired.Count);

        // Xbox coarse Low triggers low-battery alert even though Percent is null (Review Focus #5)
        var xboxLow = new MergedDevice("x", "Xbox", "Xbox", "XINPUT:0", DeviceKind.Controller,
            BatteryReading.FromCoarse(CoarseLevel.Low, false, ConnectionKind.Dongle, now), true, false, false, null, now);
        mgr.Evaluate(new[] { pad17, xboxLow }, isInitialSnapshot: false);
        Assert.True(fired.Any(f => f.Kind == NoticeKind.LowBattery && f.DeviceKey == "x"));

        // Reaches full charge (100%) -> fires FullCharge once
        var padFull = pad25 with { Reading = BatteryReading.FromPercent(100, true, ConnectionKind.Wired, now, isFull: true) };
        mgr.Evaluate(new[] { padFull }, isInitialSnapshot: false);
        Assert.True(fired.Any(f => f.Kind == NoticeKind.FullCharge && f.DeviceKey == "ds"));
    }

    [Fact]
    public static void NotificationManager_ConnectAtLowOrFull_DoesNotEmitDelayedConnectedAlertOnNextTick()
    {
        var now = DateTime.UtcNow;
        var s = new Settings { LowBatteryThreshold = 20, NotifyPlace = "widget", NotifyFullCharge = true };
        var fired = new List<AppNotice>();
        var mgr = new NotificationManager(s, n => fired.Add(n));

        mgr.Evaluate(Array.Empty<MergedDevice>(), isInitialSnapshot: true);

        // Device powers on already at 15% (low) -> fires LowBattery
        var lowPad = new MergedDevice("ds2", "DualSense", "DualSense", "054C:0CE6", DeviceKind.Controller,
            BatteryReading.FromPercent(15, false, ConnectionKind.Bluetooth, now), true, false, false, null, now);
        mgr.Evaluate(new[] { lowPad }, isInitialSnapshot: false);
        Assert.Equal(1, fired.Count);
        Assert.Equal(NoticeKind.LowBattery, fired[0].Kind);

        // Next 60s tick still at 15% -> MUST NOT emit a delayed bogus Connected alert!
        mgr.Evaluate(new[] { lowPad }, isInitialSnapshot: false);
        Assert.Equal(1, fired.Count);
    }

    [Fact]
    public static void ThemeEngine_ComputeGlassTintAlpha_ScalesSmoothlyWithAndWithoutBlur()
    {
        byte withBlur32 = ThemeEngine.ComputeGlassTintAlpha(32, blurActive: true, isDark: true);
        byte withBlur80 = ThemeEngine.ComputeGlassTintAlpha(80, blurActive: true, isDark: true);
        Assert.True(withBlur32 < 100, $"Expected 32% glass opacity with blur active to be < 100 alpha, got {withBlur32}");
        Assert.True(withBlur80 > withBlur32 + 80);

        byte noBlur20 = ThemeEngine.ComputeGlassTintAlpha(20, blurActive: false, isDark: true);
        byte noBlur95 = ThemeEngine.ComputeGlassTintAlpha(95, blurActive: false, isDark: true);
        Assert.InRange(noBlur20, 48, 55);
        Assert.InRange(noBlur95, 238, 246);
    }

    [Fact]
    public static void ThemeEngine_CustomColorAndPresets_KeepCustomHexSeparateAndGlassTintSmooth()
    {
        var s = new Settings { ThemeId = "custom", CustomHex = "#AA44EE" };
        var customCol = ThemeEngine.ResolveAccent(s, out _, out var customGlass);
        Assert.Equal(ColorMath.FromHex("#AA44EE"), customCol);
        Assert.True(customGlass.B > customGlass.G, "Purple custom color glass base should carry subtle purple tint.");

        // Switching to Olympus Gold preset uses Olympus Gold without mutating saved CustomHex.
        s.ThemeId = "olympus";
        var olympusCol = ThemeEngine.ResolveAccent(s, out _, out var olympusGlass);
        Assert.Equal(ColorMath.FromHex("#F5BE41"), olympusCol);
        Assert.Equal("#AA44EE", s.CustomHex);
        Assert.True(olympusGlass.R > olympusGlass.B, "Olympus Gold glass base must stay warm amber-tinted.");

        // Switching back to custom restores the saved custom color intact.
        s.ThemeId = "custom";
        Assert.Equal(ColorMath.FromHex("#AA44EE"), ThemeEngine.ResolveAccent(s, out _, out _));
    }

    [Fact]
    public static void SparklineControl_NearestPointAndTooltip_FormatTodayYesterdayAndCharging()
    {
        var pts = new[] { new Point(10, 40), new Point(50, 30), new Point(90, 20) };
        Assert.Equal(0, SparklineControl.FindNearestIndex(pts, 12));
        Assert.Equal(1, SparklineControl.FindNearestIndex(pts, 48));
        Assert.Equal(2, SparklineControl.FindNearestIndex(pts, 120));

        L.SetLanguage("tr");
        var refLocal = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Local);
        var todaySample = new HistorySample(new DateTime(2026, 12, 10, 11, 30, 0, DateTimeKind.Local).ToUniversalTime(), 75, false, ConnectionKind.Bluetooth);
        var yestSample = new HistorySample(new DateTime(2026, 12, 9, 22, 15, 0, DateTimeKind.Local).ToUniversalTime(), 40, true, ConnectionKind.Wired);

        Assert.Equal("11:30 · %75", SparklineControl.FormatSampleTooltip(todaySample, refLocal));
        Assert.Equal("Dün 22:15 · %40 ⚡", SparklineControl.FormatSampleTooltip(yestSample, refLocal));
    }

    [Fact]
    public static void TrayController_BuildTooltip_UsesCleanMultiLineFormatAndNeverExceeds127Chars()
    {
        L.SetLanguage("tr");
        var now = DateTime.UtcNow;
        var devices = new List<MergedDevice>
        {
            new("a", "DualSense (PS5)", "DualSense (PS5)", "054C:0CE6", DeviceKind.Controller,
                BatteryReading.FromPercent(75, false, ConnectionKind.Bluetooth, now), true, false, false, null, now),
            new("b", "Aerox 3 Wireless", "Aerox 3 Wireless", "1038:1838", DeviceKind.Mouse,
                BatteryReading.FromPercent(85, true, ConnectionKind.Wired, now), true, false, false, null, now),
            new("c", "Very Long Peripheral Name That Exceeds Normal Width", "Long", "1", DeviceKind.Headset,
                BatteryReading.FromPercent(60, false, ConnectionKind.Dongle, now), true, false, false, null, now),
            new("d", "Another Very Long Peripheral Device Name Here", "Long2", "2", DeviceKind.Headset,
                BatteryReading.FromPercent(50, false, ConnectionKind.Dongle, now), true, false, false, null, now),
        };

        string tip = TrayController.BuildTooltip(devices);
        Assert.True(tip.Length <= 127, $"Tooltip exceeded 127 chars: {tip.Length}");
        Assert.DoesNotContain("SoG's", tip);
        Assert.Contains("DualSense (PS5): %75", tip);
        Assert.Contains("\nAerox 3 Wireless: %85 ⚡", tip);
        Assert.Equal("SoG's", TrayController.BuildTooltip(Array.Empty<MergedDevice>()));
    }

    [Fact]
    public static void Logos_RecolorPixel_PreservesOlympusGoldAndOutline_AndTintsPurpleAndCyanThemes()
    {
        var gold = ColorMath.FromHex("#F5BE41");
        var purple = ColorMath.FromHex("#B366FF");
        var cyan = ColorMath.FromHex("#38BDF8");

        // Olympus Gold keeps pixels byte-for-byte identical.
        Assert.Equal((byte)255, Logos.RecolorPixel(255, 240, 185, 42, gold).A);
        Assert.Equal(((byte)255, (byte)240, (byte)185, (byte)42), Logos.RecolorPixel(255, 240, 185, 42, gold));

        // Pure black outline stays pure black across all themes.
        Assert.Equal(((byte)255, (byte)0, (byte)0, (byte)0), Logos.RecolorPixel(255, 0, 0, 0, purple));
        Assert.Equal(((byte)255, (byte)12, (byte)10, (byte)8), Logos.RecolorPixel(255, 12, 10, 8, cyan));

        // Yellow body recolors cleanly to purple (B > G) and cyan (B > R).
        var pPx = Logos.RecolorPixel(255, 235, 180, 35, purple);
        Assert.True(pPx.B > pPx.G && pPx.R > pPx.G, $"Expected purple body pixel, got RGB({pPx.R},{pPx.G},{pPx.B})");

        var cPx = Logos.RecolorPixel(255, 235, 180, 35, cyan);
        Assert.True(cPx.B > cPx.R && cPx.G > cPx.R, $"Expected cyan body pixel, got RGB({cPx.R},{cPx.G},{cPx.B})");
    }

    [Fact]
    public static void ThemeEngine_HandleColorAndBatteryBarGradient_WorkCleanly()
    {
        var s = new Settings { WidgetHandleColor = "ice", WidgetHandleCustomHex = "#E84A9F" };
        Assert.Equal(ColorMath.FromHex("#38BDF8"), ThemeEngine.ResolveHandleColor(s));
        s.WidgetHandleColor = "white";
        Assert.Equal(ColorMath.FromHex("#F4F4F7"), ThemeEngine.ResolveHandleColor(s));
        s.WidgetHandleColor = "gray";
        Assert.Equal(ColorMath.FromHex("#8E8E98"), ThemeEngine.ResolveHandleColor(s));
        s.WidgetHandleColor = "custom";
        Assert.Equal(ColorMath.FromHex("#E84A9F"), ThemeEngine.ResolveHandleColor(s));

        var red = Color.FromRgb(0xFF, 0x54, 0x66);
        var grad = ThemeEngine.CreateBatteryBarBrush(red);
        Assert.Equal(4, grad.GradientStops.Count);
        var leftTip = grad.GradientStops[0].Color;
        Assert.True(leftTip.R > 240 && leftTip.G > 220 && leftTip.B > 220, "Left edge of battery bar must start luminous white-tinted.");
        Assert.Equal(red, grad.GradientStops[2].Color);
    }

    [Fact]
    public static void PanelWindow_LowBatterySummary_FormatsActiveLowDevicesAndExcludesStaleOrPermission()
    {
        L.SetLanguage("tr");
        var now = DateTime.UtcNow;
        var s = new Settings { LowBatteryThreshold = 20 };

        var ok = new MergedDevice("a", "Nova 3", "Nova 3", "1038:2269", DeviceKind.Headset,
            BatteryReading.FromPercent(75, false, ConnectionKind.Dongle, now), true, false, false, null, now);
        var staleLow = new MergedDevice("b", "Old Mouse", "Old Mouse", "1038:1838", DeviceKind.Mouse,
            BatteryReading.FromPercent(10, false, ConnectionKind.Dongle, now), false, true, false, null, now);
        var perm = new MergedDevice("c", "Aerox 3", "Aerox 3", "1038:1838", DeviceKind.Mouse,
            BatteryReading.NeedsPermission(ConnectionKind.Dongle, now), true, false, false, null, now);

        Assert.Null(PanelWindow.BuildLowBatterySummaryText(new[] { ok, staleLow, perm }, s));

        var low = new MergedDevice("d", "DualSense (PS5)", "DualSense (PS5)", "054C:0CE6", DeviceKind.Controller,
            BatteryReading.FromPercent(15, false, ConnectionKind.Bluetooth, now), true, false, false, null, now);
        string? summary = PanelWindow.BuildLowBatterySummaryText(new[] { ok, low, staleLow }, s);
        Assert.NotNull(summary);
        Assert.Contains("DualSense (PS5)", summary!);
        Assert.Contains("%20", summary!);
    }

    [Fact]
    public static void NotificationManager_DisconnectAlert_LowToggle_AndSamplePreview_WorkCorrectly()
    {
        var now = DateTime.UtcNow;
        var s = new Settings { LowBatteryThreshold = 20, NotifyPlace = "widget", NotifyLowBattery = false, NotifyConnectDisconnect = true };
        var fired = new List<AppNotice>();
        var mgr = new NotificationManager(s, n => fired.Add(n));

        var pad = new MergedDevice("ds", "DualSense (PS5)", "DualSense (PS5)", "054C:0CE6", DeviceKind.Controller,
            BatteryReading.FromPercent(55, false, ConnectionKind.Bluetooth, now), true, false, false, null, now);
        mgr.Evaluate(new[] { pad }, isInitialSnapshot: true);
        Assert.Equal(0, fired.Count);

        // Low battery toggle is OFF -> dropping to 15% must NOT fire LowBattery.
        var padLow = pad with { Reading = BatteryReading.FromPercent(15, false, ConnectionKind.Bluetooth, now) };
        mgr.Evaluate(new[] { padLow }, isInitialSnapshot: false);
        Assert.Equal(0, fired.Count);

        // Device goes offline -> fires Disconnected once.
        var padOff = pad with { IsConnected = false, IsStaleCache = true };
        mgr.Evaluate(new[] { padOff }, isInitialSnapshot: false);
        Assert.Equal(1, fired.Count);
        Assert.Equal(NoticeKind.Disconnected, fired[0].Kind);

        // Live preview sample notice works even with empty device list.
        L.SetLanguage("tr");
        var sample = NotificationManager.BuildSampleNotice(Array.Empty<MergedDevice>());
        Assert.True(sample.IsPreview);
        Assert.Contains("Örnek:", sample.Title);
    }

    [Fact]
    public static void DeviceReportBuilder_SanitizesSensitiveData_AndExcludesPhonesAndSpeakers()
    {
        var now = DateTime.UtcNow;
        var hints = new List<ManualDeviceHint>
        {
            new($"Logitech Superlight S/N:AB12345678 {Environment.UserName}", "82"),
        };
        var hid = new List<SoGs.Interop.SniffedHidDevice>
        {
            new(0x046D, 0xC547, $"USB Receiver AA:BB:CC:DD:EE:FF {Environment.MachineName}", true,
                new[] { "UsagePage=0xFF00 Usage=0x0001 In=20 Out=20 Feat=0 MI_02" },
                new[] { "UP=0xFF00 U=0x0001 len=7: 10FF8100000000" }),
        };
        var bt = new List<SoGs.Interop.BluetoothBatteryDevice>
        {
            new("11223344", "Galaxy S24 FE", 80, now, true, false, DeviceKind.Unknown, "bt:phone"),
            new("22334455", "JBL Flip 6 Speaker", 90, now, true, false, DeviceKind.Unknown, "bt:speaker"),
            new("33445566", "Aerox 3 WL", 70, now, true, true, DeviceKind.Mouse, "bt:aerox"),
        };

        string report = DeviceReportBuilder.BuildSanitizedReport(
            hints,
            Array.Empty<MergedDevice>(),
            hid,
            new HashSet<string> { "046D:C547" },
            bt);

        Assert.Contains("[SELECTED] 046D:C547", report);
        Assert.Contains("SAMPLE: UP=0xFF00", report);
        Assert.Contains("Aerox 3 WL", report);
        Assert.DoesNotContain("Galaxy S24 FE", report);
        Assert.DoesNotContain("JBL Flip 6 Speaker", report);
        Assert.DoesNotContain("AA:BB:CC:DD:EE:FF", report);
        Assert.DoesNotContain("AB12345678", report);
        if (Environment.UserName.Length >= 3)
            Assert.DoesNotContain(Environment.UserName, report, StringComparison.OrdinalIgnoreCase);
        if (Environment.MachineName.Length >= 3)
            Assert.DoesNotContain(Environment.MachineName, report, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public static void OfflineDevices_NeverDisplayStalePercentageOrProgressBar_InPanelOrWidget()
    {
        L.SetLanguage("tr");
        var now = DateTime.UtcNow;

        var offline = new MergedDevice("ds", "DualSense (PS5)", "DualSense (PS5)", "054C:0CE6", DeviceKind.Controller,
            BatteryReading.FromPercent(55, false, ConnectionKind.Bluetooth, now.AddHours(-14)),
            IsConnected: false, IsStaleCache: true, IsPinned: false, CustomLowThreshold: null, LastSeenUtc: now.AddHours(-14));

        Assert.Null(PanelWindow.FormatReadoutSummary(offline));
        Assert.False(PanelWindow.ShouldShowBatteryBar(offline));
        Assert.Null(WidgetWindow.FormatDeviceLevel(offline));

        var live = offline with { IsConnected = true, IsStaleCache = false };
        Assert.Equal("%55", PanelWindow.FormatReadoutSummary(live));
        Assert.True(PanelWindow.ShouldShowBatteryBar(live));
        Assert.Equal("%55", WidgetWindow.FormatDeviceLevel(live));
    }
}
