using SoGs.Core;
using SoGs.Interop;
using SoGs.Providers;

namespace SoGs.Tests;

public static class HidProviderTests
{
    [Fact]
    public static void HidGate_RejectsSystemKeyboardAndMouse_AllowsVendorCollection()
    {
        Assert.True(HidGate.IsSystemReserved(0x0001, 0x0002)); // Mouse
        Assert.True(HidGate.IsSystemReserved(0x0001, 0x0006)); // Keyboard
        Assert.True(HidGate.IsSystemReserved(0x0001, 0x0007)); // Keypad
        Assert.False(HidGate.IsSystemReserved(0xFFC0, 0x0001)); // Vendor Nova
        Assert.False(HidGate.IsSystemReserved(0x0001, 0x0005)); // Gamepad
        Assert.True(HidGate.IsVendor(new HidCollection("p", 0x1038, 0x2269, 0xFFC0, 0x0001, 64, 64, 0, "Nova")));
        Assert.False(HidGate.IsVendor(new HidCollection("p", 0x1038, 0x183A, 0x0001, 0x0002, 8, 0, 0, "Aerox")));
    }

    [Fact]
    public static void HidGate_Normalize_StripsLeadingZeroForUnnumberedRequest_KeepsNumbered()
    {
        var stripped = HidGate.Normalize(new byte[] { 0x00, 0xB0 }, new byte[] { 0x00, 0xB0, 0x01, 0x00, 78, 0x01 });
        Assert.Equal(5, stripped.Length);
        Assert.Equal((byte)0xB0, stripped[0]);
        Assert.Equal((byte)78, stripped[3]);

        var numbered = HidGate.Normalize(new byte[] { 0x06, 0x12 }, new byte[] { 0x06, 0x12, 0x00, 65 });
        Assert.Equal(4, numbered.Length);
        Assert.Equal((byte)0x06, numbered[0]);
    }

    [Fact]
    public static void SteelSeries_ParseNova3_ParsesPercentChargingAndOfflineFlag()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        var ok = SteelSeriesProvider.ParseNova3(new byte[] { 0xB0, 0x01, 0x00, 78, 0x01 }, ConnectionKind.Dongle, now);
        Assert.NotNull(ok);
        Assert.Equal(78, ok!.Percent);
        Assert.True(ok.IsCharging);

        var offline = SteelSeriesProvider.ParseNova3(new byte[] { 0xB0, 0x02, 0x00, 0, 0x00 }, ConnectionKind.Dongle, now);
        Assert.Null(offline);

        // Truncated or out-of-range bytes must return null cleanly without throwing (Review Focus #4).
        Assert.Null(SteelSeriesProvider.ParseNova3(new byte[] { 0xB0, 0x01 }, ConnectionKind.Dongle, now));
        Assert.Null(SteelSeriesProvider.ParseNova3(new byte[] { 0xB0, 0x01, 0x00, 200, 0x00 }, ConnectionKind.Dongle, now));
    }

    [Fact]
    public static void SteelSeries_ParseAerox_ParsesStep5AndCharging_RejectsUnderflowZeroByte()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

        var full = SteelSeriesProvider.ParseAerox(new byte[] { 0xD2, 0x15 }, ConnectionKind.Dongle, now); // (21 - 1) * 5 = 100
        Assert.NotNull(full);
        Assert.Equal(100, full!.Percent);
        Assert.False(full.IsCharging);

        var halfCharging = SteelSeriesProvider.ParseAerox(new byte[] { 0x92, 0x8B }, ConnectionKind.Wired, now); // (11 - 1) * 5 = 50, bit7=1
        Assert.NotNull(halfCharging);
        Assert.Equal(50, halfCharging!.Percent);
        Assert.True(halfCharging.IsCharging);

        // Raw byte 0x00 underflows ((0 - 1) * 5 = -5) and >21 overflows >100%: reject as null (Review Focus #4).
        Assert.Null(SteelSeriesProvider.ParseAerox(new byte[] { 0xD2, 0x00 }, ConnectionKind.Dongle, now));
        Assert.Null(SteelSeriesProvider.ParseAerox(new byte[] { 0xD2, 0x7F }, ConnectionKind.Dongle, now));
        Assert.Null(SteelSeriesProvider.ParseAerox(new byte[] { 0xD2 }, ConnectionKind.Dongle, now));
    }

    [Fact]
    public static void SteelSeries_Nova3Wired2267_FallsBackToWiredConnectedWhenNotNovaVendorCollection()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        var cols = new List<HidCollection>
        {
            new(@"\\?\hid#vid_1038&pid_2267&mi_00#1", 0x1038, 0x2267, 0xFF00, 0x0001, 64, 64, 0, "Arctis Nova 3"),
        };

        bool asked = false;
        var provider = new SteelSeriesProvider();
        var results = provider.Discover(cols, (_, _) => { asked = true; return null; }, now).ToList();

        Assert.False(asked, "Must NOT probe unknown UsagePage 0xFF00 on PID 0x2267.");
        Assert.Equal(1, results.Count);
        Assert.Equal("steelseries:arctis-nova-3-wireless", results[0].CanonicalKey);
        Assert.Equal(ReadingKind.WiredNoBattery, results[0].Reading.Kind);
        Assert.Equal(ConnectionKind.Wired, results[0].Reading.Connection);
    }

    [Fact]
    public static void DualSense_ParseReport_Usb64AndBt78_AndRejectsShortBt01AndErrorStates()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

        // USB 64-byte report 0x01, byte 53 = 0x14 (state=1 charging, level=4 -> 45%)
        var usb = new byte[64];
        usb[0] = 0x01;
        usb[53] = 0x14;
        var rUsb = DualSenseProvider.ParseReport(usb, now);
        Assert.NotNull(rUsb);
        Assert.Equal(45, rUsb!.Percent);
        Assert.True(rUsb.IsCharging);
        Assert.Equal(ConnectionKind.Wired, rUsb.Connection);

        // USB full charge (state=2, level=9 -> 100% full)
        usb[53] = 0x29;
        var rFull = DualSenseProvider.ParseReport(usb, now);
        Assert.NotNull(rFull);
        Assert.Equal(100, rFull!.Percent);
        Assert.True(rFull.IsFull);

        // Bluetooth 78-byte report 0x31, byte 54 = 0x08 (state=0 discharging, level=8 -> 85%)
        var bt = new byte[78];
        bt[0] = 0x31;
        bt[54] = 0x08;
        var rBt = DualSenseProvider.ParseReport(bt, now);
        Assert.NotNull(rBt);
        Assert.Equal(85, rBt!.Percent);
        Assert.False(rBt.IsCharging);
        Assert.Equal(ConnectionKind.Bluetooth, rBt.Connection);

        // Short BT 0x01 report (10 bytes or 78 bytes with id 0x01) MUST return null, never bogus 5% (Review Focus #4).
        var shortBt = new byte[10];
        shortBt[0] = 0x01;
        Assert.Null(DualSenseProvider.ParseReport(shortBt, now));

        var zeroedBt01 = new byte[78];
        zeroedBt01[0] = 0x01;
        Assert.Null(DualSenseProvider.ParseReport(zeroedBt01, now));

        // Firmware abnormal states (0xA, 0xB, 0xF) and invalid level (>10) rejected (Review Focus #4).
        usb[53] = 0xA5;
        Assert.Null(DualSenseProvider.ParseReport(usb, now));
        usb[53] = 0x0B;
        Assert.Null(DualSenseProvider.ParseReport(usb, now));
    }

    [Fact]
    public static void DualSense_Feature09AndBtPath_ProduceIdenticalCanonicalHashForSameController_DifferentForSecond()
    {
        // DualSense MAC AC:36:1B:84:49:0E -> Feature 0x09 stores bytes [1..6] in little-endian order: 0E 49 84 1B 36 AC
        var feature09 = new byte[20];
        feature09[0] = 0x09;
        feature09[1] = 0x0E;
        feature09[2] = 0x49;
        feature09[3] = 0x84;
        feature09[4] = 0x1B;
        feature09[5] = 0x36;
        feature09[6] = 0xAC;

        string? macUsb = DualSenseProvider.ExtractMacFromFeature09(feature09);
        string? macBt = DualSenseProvider.ExtractMacFromBtPath(@"\\?\hid#{00001124-0000-1000-8000-00805f9b34fb}_vid&0002054c_pid&0ce6#8&22a9b1&0&0000_ac361b84490e");
        string? macFriend = DualSenseProvider.ExtractMacFromBtPath(@"\\?\hid#{00001124-0000-1000-8000-00805f9b34fb}_vid&0002054c_pid&0ce6#8&11b2c3&0&0000_112233445566");

        Assert.Equal("ac361b84490e", macUsb);
        Assert.Equal("ac361b84490e", macBt);

        string keyUsb = DualSenseProvider.BuildCanonicalKey(macUsb!);
        string keyBt = DualSenseProvider.BuildCanonicalKey(macBt!);
        string keyFriend = DualSenseProvider.BuildCanonicalKey(macFriend!);

        Assert.Equal(keyUsb, keyBt);
        Assert.NotEqual(keyUsb, keyFriend);
        Assert.DoesNotContain("ac361b84490e", keyUsb, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public static void DualSense_BtPathWithAmpersandAndFallbackFeature09_MergesWithUsbKey()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        var feature09 = new byte[20];
        feature09[0] = 0x09;
        feature09[1] = 0x0E; feature09[2] = 0x49; feature09[3] = 0x84;
        feature09[4] = 0x1B; feature09[5] = 0x36; feature09[6] = 0xAC;

        // Real Windows Classic BT path with '&' prefix before 12-hex MAC
        string? ampMac = DualSenseProvider.ExtractMacFromBtPath(@"\\?\hid#{00001124-0000-1000-8000-00805f9b34fb}_vid&0002054c_pid&0ce6#8&ac361b84490e_c00000000");
        Assert.Equal("ac361b84490e", ampMac);

        // BT HID path containing NO MAC at all -> must fall back to Feature 0x09 and match USB canonical key!
        var btNoMacCol = new HidCollection(@"\\?\hid#{00001124-0000-1000-8000-00805f9b34fb}_vid&0002054c_pid&0ce6#8&22a9b1&0&0000", 0x054C, 0x0CE6, 0x0001, 0x0005, 78, 78, 64, "Wireless Controller");
        var btReport = new byte[78];
        btReport[0] = 0x31; btReport[54] = 0x07;

        var provider = new DualSenseProvider();
        var discovered = provider.Discover(
            new[] { btNoMacCol },
            allowBtWake: true,
            waitForReport: (_, _, _) => btReport,
            readFeature: (_, id) => id == 0x09 ? feature09 : null,
            nowUtc: now).ToList();

        Assert.Equal(1, discovered.Count);
        Assert.Equal(DualSenseProvider.BuildCanonicalKey("ac361b84490e"), discovered[0].CanonicalKey);
    }

    [Fact]
    public static void SteelSeries_DongleRetriesOnTransientNullCollision_AndStopsImmediatelyOnExplicitOffline()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        var cols = new List<HidCollection>
        {
            new(@"\\?\hid#vid_1038&pid_1838&mi_03#1", 0x1038, 0x1838, 0xFFC0, 0x0001, 65, 65, 513, "Aerox 3 Wireless"),
        };

        // Simulate SteelSeries GG 0x61 bus collision dropping attempts 1 & 2, succeeding on attempt 3.
        int calls = 0;
        var provider = new SteelSeriesProvider();
        var recovered = provider.Discover(cols, (_, _) =>
        {
            calls++;
            return calls < 3 ? null : new byte[] { 0x00, 0xD2, 0x15 };
        }, now).ToList();

        Assert.Equal(3, calls);
        Assert.Equal(1, recovered.Count);
        Assert.True(recovered[0].IsConnected);
        Assert.Equal(100, recovered[0].Reading.Percent);

        // Explicit offline byte (0x00) must NOT retry and must immediately report Disconnected.
        int offCalls = 0;
        var offline = provider.Discover(cols, (_, _) =>
        {
            offCalls++;
            return new byte[] { 0x00, 0xD2, 0x00 };
        }, now).ToList();

        Assert.Equal(1, offCalls);
        Assert.False(offline[0].IsConnected);
        Assert.Equal(ReadingKind.Disconnected, offline[0].Reading.Kind);
    }

    [Fact]
    public static void SteelSeries_WhenVendorNotAllowed_EmitsNeedsPermissionWithZeroQueries()
    {
        var now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
        var cols = new List<HidCollection>
        {
            new(@"\\?\hid#vid_1038&pid_1838&mi_03#1", 0x1038, 0x1838, 0xFFC0, 0x0001, 65, 65, 513, "Aerox 3 Wireless"),
        };

        int askCalls = 0;
        var provider = new SteelSeriesProvider();
        var pending = provider.Discover(cols, (_, _) => { askCalls++; return new byte[] { 0x00, 0xD2, 0x15 }; }, now, allowActiveQuery: false).ToList();

        Assert.Equal(0, askCalls);
        Assert.Equal(1, pending.Count);
        Assert.True(pending[0].IsConnected);
        Assert.Equal(ReadingKind.NeedsPermission, pending[0].Reading.Kind);

        var merged = DeviceMerger.Merge(pending, new Dictionary<string, CachedDevice>(), new Settings(), now);
        Assert.Equal(1, merged.Count);
        Assert.True(merged[0].NeedsPermission);
        Assert.Equal("1038", merged[0].VendorHex);

        // Once vendor 1038 is explicitly allowed, active query succeeds.
        var s = new Settings();
        Assert.False(s.IsVendorAllowed("1038"));
        s.AllowVendor("1038");
        Assert.True(s.IsVendorAllowed("1038"));

        var granted = provider.Discover(cols, (_, _) => { askCalls++; return new byte[] { 0x00, 0xD2, 0x15 }; }, now, allowActiveQuery: s.IsVendorAllowed("1038")).ToList();
        Assert.Equal(1, askCalls);
        Assert.Equal(100, granted[0].Reading.Percent);
    }

    [Fact]
    public static void DualSenseEdge_AndStandardHidBatteryNormalization_WorkCorrectly()
    {
        var now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
        var edgeCol = new HidCollection(@"\\?\hid#vid_054c&pid_0df2#1", 0x054C, 0x0DF2, 0x0001, 0x0005, 64, 64, 64, "DualSense Edge");
        var usbReport = new byte[64];
        usbReport[0] = 0x01;
        usbReport[53] = 0x06; // 65% discharging

        var ds = new DualSenseProvider();
        var res = ds.Discover(new[] { edgeCol }, true, (_, _, _) => usbReport, (_, _) => null, now).ToList();
        Assert.Equal(1, res.Count);
        Assert.Equal("DualSense Edge (PS5)", res[0].DefaultName);
        Assert.Equal("054C:0DF2", res[0].HardwareId);
        Assert.Equal(65, res[0].Reading.Percent);

        // Standard HID Battery descriptor logical range normalization
        Assert.Equal(100, StandardHidBatteryProvider.NormalizeLogicalValue(100, 0, 100));
        Assert.Equal(50, StandardHidBatteryProvider.NormalizeLogicalValue(5, 0, 10));
        Assert.Equal(50, StandardHidBatteryProvider.NormalizeLogicalValue(128, 0, 255));
        Assert.Null(StandardHidBatteryProvider.NormalizeLogicalValue(255, 0, 100));
    }
}
