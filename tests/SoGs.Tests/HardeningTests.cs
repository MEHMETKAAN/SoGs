using System.Text;
using System.Windows;
using SoGs.Core;
using SoGs.Interop;
using SoGs.Providers;
using SoGs.Ui;

namespace SoGs.Tests;

public static class HardeningTests
{
    private static string TempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "SoGsHardening_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private sealed class FakeAutostartStore : IAutostartStore
    {
        public Dictionary<string, string> RunValues { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, byte[]> ApprovedValues { get; } = new(StringComparer.OrdinalIgnoreCase);

        public string? ReadRunValue(string valueName) => RunValues.TryGetValue(valueName, out var v) ? v : null;
        public void WriteRunValue(string valueName, string value) => RunValues[valueName] = value;
        public void DeleteRunValue(string valueName) => RunValues.Remove(valueName);
        public byte[]? ReadApprovedBytes(string valueName) => ApprovedValues.TryGetValue(valueName, out var v) ? v : null;
        public void WriteApprovedBytes(string valueName, byte[] value) => ApprovedValues[valueName] = value;
        public void DeleteApprovedValue(string valueName) => ApprovedValues.Remove(valueName);
    }

    [Fact]
    public static void UpdateService_SelfReplaceScript_HandlesTurkishPathsBackupSwapAndBomSha256()
    {
        string target = @"C:\Users\Ömer Çağrı\Masaüstü\SoG's\SoGs.exe";
        string staged = @"C:\Users\Ömer Çağrı\AppData\Local\SoGs\updates\SoGs-1.3.2-Lightweight.exe";
        string scriptPath = @"C:\Users\Ömer Çağrı\AppData\Local\SoGs\updates\apply-update.ps1";
        string logPath = @"C:\Users\Ömer Çağrı\AppData\Local\SoGs\sogs.log";

        string script = UpdateService.BuildSelfReplaceScript(12345, staged, target, scriptPath, logPath);
        // Single quotes inside paths (SoG's) must be PowerShell-escaped ('')
        Assert.Contains("SoG''s", script);
        Assert.Contains("Ömer Çağrı", script);
        Assert.Contains("Masaüstü", script);
        // Atomic .bak swap + 30 retries + error logging + unconditional fallback relaunch
        Assert.Contains(".bak", script);
        Assert.Contains("for ($j = 0; $j -lt 30; $j++)", script);
        Assert.Contains("Start-Sleep -Milliseconds 600", script);
        Assert.Contains("Start-Process -FilePath $target", script);

        // UTF-8 BOM encoding check for PowerShell 5.1 Turkish ANSI safety
        byte[] bomBytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetPreamble();
        Assert.Equal(3, bomBytes.Length);
        Assert.Equal((byte)0xEF, bomBytes[0]);
        Assert.Equal((byte)0xBB, bomBytes[1]);
        Assert.Equal((byte)0xBF, bomBytes[2]);

        // BOM-prefixed SHA256SUMS line must still match cleanly
        string bomSums = "\uFEFFaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa  SoGs-v1.3.2-Lightweight.exe\r\n";
        Assert.Equal(
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
            UpdateService.ParseExpectedSha256(bomSums, "SoGs-v1.3.2-Lightweight.exe"));

        // Edition mismatch in pending-update.json must be rejected cleanly
        string dir = TempDir();
        try
        {
            string pendingFile = Path.Combine(dir, "pending-update.json");
            string stagedFile = Path.Combine(dir, "SoGs-1.9.0.exe");
            File.WriteAllBytes(stagedFile, Encoding.UTF8.GetBytes("EDITION-TEST"));
            string sha = UpdateService.ComputeFileSha256(stagedFile);
            string wrongEdition = AppPaths.CurrentEdition.Equals("Portable", StringComparison.OrdinalIgnoreCase)
                ? "Lightweight"
                : "Portable";

            UpdateService.WritePendingUpdate(
                new PendingUpdateRecord("1.9.0", stagedFile, sha, DateTime.UtcNow, wrongEdition),
                pendingFile);

            bool applied = UpdateService.TryApplyPendingUpdateOnStartup(pendingFile, "1.3.1", _ => true);
            Assert.False(applied, "Pending update for a different edition must NOT overwrite current binary.");
            Assert.True(File.Exists(pendingFile), "Other edition's pending marker should stay untouched.");
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public static void AppPaths_VersionIsDynamic_AndWriteAtomicLeavesZeroTempFiles()
    {
        Assert.True(UpdateService.TryParseSemVer(AppPaths.AppVersion, out var v));
        Assert.True(v >= new Version(1, 3, 1), $"Expected dynamic AppVersion >= 1.3.1, got {AppPaths.AppVersion}");

        string dir = TempDir();
        try
        {
            string file = Path.Combine(dir, "settings.json");
            AppPaths.WriteAtomic(file, "{\"ok\":true}");
            Assert.Equal("{\"ok\":true}", AppPaths.ReadAllTextWithRetry(file));
            Assert.Equal(0, Directory.GetFiles(dir, "*.tmp").Length);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public static void SteelSeries_RivalMatcherAndNumberedReportFiltering_AreExact()
    {
        var now = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
        var rivalReq = SteelSeriesProvider.ResolveRequest("rival");

        // Rival 3 / Rival 650 both reply forms must match AND parse cleanly (previously mathematically impossible!)
        Assert.True(SteelSeriesProvider.MatchesRequestReply(rivalReq, new byte[] { 0x00, 64, 0x00, 0x01 }));
        Assert.True(SteelSeriesProvider.MatchesRequestReply(rivalReq, new byte[] { 0x00, 0xAA, 64, 0x00, 0x01 }));
        Assert.False(SteelSeriesProvider.MatchesRequestReply(rivalReq, new byte[] { 0x00, 0xFE, 0xFF, 0x00 }));

        var rivalPlain = SteelSeriesProvider.ParseRival(new byte[] { 64, 0x00, 0x01 }, ConnectionKind.Dongle, now);
        Assert.NotNull(rivalPlain);
        Assert.Equal(64, rivalPlain!.Percent);
        Assert.True(rivalPlain.IsCharging);

        var rivalEcho = SteelSeriesProvider.ParseRival(new byte[] { 0xAA, 52, 0x00, 0x00 }, ConnectionKind.Dongle, now);
        Assert.NotNull(rivalEcho);
        Assert.Equal(52, rivalEcho!.Percent);
        Assert.False(rivalEcho.IsCharging);

        // Numbered reports (NovaPro 0x06 0xB0, Arctis1 0x06 0x12, Arctis7 0x06 0x18) must reject unrelated audio/RGB opcodes
        var novaProReq = SteelSeriesProvider.ResolveRequest("novapro");
        Assert.True(SteelSeriesProvider.MatchesRequestReply(novaProReq, new byte[] { 0x06, 0xB0, 0x02, 0x05 }));
        Assert.False(SteelSeriesProvider.MatchesRequestReply(novaProReq, new byte[] { 0x06, 0x99, 0x02, 0x05 }));
        Assert.False(SteelSeriesProvider.MatchesRequestReply(novaProReq, new byte[] { 0x05, 0xB0, 0x02, 0x05 }));

        // Arctis 7 must reject 0% (off headset) rather than reporting fake 0% live battery
        Assert.Null(SteelSeriesProvider.ParseArctis7(new byte[] { 0x06, 0x18, 0 }, ConnectionKind.Dongle, now));
        var a7 = SteelSeriesProvider.ParseArctis7(new byte[] { 0x06, 0x18, 78 }, ConnectionKind.Dongle, now);
        Assert.NotNull(a7);
        Assert.Equal(78, a7!.Percent);
    }

    [Fact]
    public static void Logitech_Slot1TimeoutContinuesToSlot2_SiblingCollectionsMerge_AndTwoReceiversStayDistinct()
    {
        var now = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);

        // Real Windows HID sibling collections on ONE Bolt receiver share parent instance prefix (differ only in &0000 vs &0001)
        var r1Short = new HidCollection(@"\\?\hid#vid_046d&pid_c548&mi_02&col01#7&11111111&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}", 0x046D, 0xC548, 0xFF00, 0x0001, 7, 7, 0, "USB Receiver");
        var r1Long = new HidCollection(@"\\?\hid#vid_046d&pid_c548&mi_02&col02#7&11111111&0&0001#{4d1e55b2-f16f-11cf-88cb-001111000030}", 0x046D, 0xC548, 0xFF00, 0x0002, 20, 20, 0, "USB Receiver");
        // Second physical Bolt receiver on a different USB port
        var r2Short = new HidCollection(@"\\?\hid#vid_046d&pid_c548&mi_02&col01#7&22222222&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}", 0x046D, 0xC548, 0xFF00, 0x0001, 7, 7, 0, "USB Receiver");

        Assert.Equal(LogitechProvider.ExtractReceiverInstanceKey(r1Short), LogitechProvider.ExtractReceiverInstanceKey(r1Long));
        Assert.NotEqual(LogitechProvider.ExtractReceiverInstanceKey(r1Short), LogitechProvider.ExtractReceiverInstanceKey(r2Short));

        // Slot 1 times out (sleeping mouse), Slot 2 responds (active keyboard) -> Slot 2 MUST still be discovered!
        var logi = new LogitechProvider();
        var discovered = logi.Discover(
            new[] { r1Short, r1Long },
            multiAsker: (_, _, r, _) =>
            {
                byte slot = r[1], feat = r[2], fnSw = r[3];
                if (slot == 1) return null; // Sleeping mouse timeout!
                if (slot != 2) return new byte[] { 0x10, slot, 0x8F, feat, fnSw, 0x08, 0x00 };

                if (feat == 0x00 && r[4] == 0x10 && r[5] == 0x04)
                    return new byte[] { 0x11, 2, 0x00, fnSw, 0x07, 0x00, 0x00 };
                if (feat == 0x00 && r[4] == 0x00 && r[5] == 0x05)
                    return new byte[] { 0x11, 2, 0x00, fnSw, 0x05, 0x00, 0x00 };
                if (feat == 0x05 && (fnSw >> 4) == 0)
                    return new byte[] { 0x11, 2, 0x05, fnSw, 9, 0x00, 0x00 };
                if (feat == 0x05 && (fnSw >> 4) == 1)
                {
                    var resp = new byte[20];
                    resp[0] = 0x11; resp[1] = 2; resp[2] = 0x05; resp[3] = fnSw;
                    Array.Copy(Encoding.UTF8.GetBytes("MX Keys S"), 0, resp, 4, 9);
                    return resp;
                }
                if (feat == 0x07 && (fnSw >> 4) == 1)
                    return new byte[] { 0x11, 2, 0x07, fnSw, 65, 0x08, 0x00 };
                return null;
            },
            singleAsker: (_, _, _, _) => null,
            nowUtc: now,
            allowActiveQuery: true).ToList();

        Assert.Equal(1, discovered.Count);
        Assert.Equal("Logitech MX Keys S", discovered[0].DefaultName);
        Assert.Equal(DeviceKind.Keyboard, discovered[0].Kind);
        Assert.Equal(65, discovered[0].Reading.Percent);

        // BatteryVoltage 3-bit substatus: 0x81 = full -> must clamp to 100% + IsFull; 0x82 = not charging -> IsCharging=false
        var fullVolt = LogitechProvider.ParseBatteryVoltage(new byte[] { 0x0F, 0xD2, 0x81 }, now); // 4050 mV, full flag
        Assert.Equal(100, fullVolt.Percent);
        Assert.True(fullVolt.IsFull);
        Assert.False(fullVolt.IsCharging);

        var notChgVolt = LogitechProvider.ParseBatteryVoltage(new byte[] { 0x0F, 0x82, 0x82 }, now); // 3970 mV, external power not charging
        Assert.Equal(80, notChgVolt.Percent);
        Assert.False(notChgVolt.IsCharging);
        Assert.False(notChgVolt.IsFull);

        // Headset critically drained voltage (2900 mV) clamps to 0% instead of returning null/disconnected
        var curve = new[] { (4150, 100), (3830, 50), (3320, 0) };
        var lowHeadset = LogitechProvider.ParseHeadsetReply(new byte[] { 0x11, 0xFF, 0x08, 0x0A, 0x0B, 0x54, 0x01 }, curve, now); // 0x0B54 = 2900 mV
        Assert.NotNull(lowHeadset);
        Assert.Equal(0, lowHeadset!.Percent);
    }

    [Fact]
    public static void BluetoothPnp_DualModeConnected_XboxNotHijackedByDualSense_AndNova3AliasMerges()
    {
        var now = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);

        // Dual-mode BT device (e.g. AirPods / Sony / MX Master): Classic root disconnected, BLE root connected -> MUST be connected!
        var rawDual = new List<RawBtNode>
        {
            new("BTHENUM", "112233445566", "WH-1000XM5 Eller Serbest AG Audio", null, null, IsConnected: false, IsRoot: true, ClassOfDevice: 0x240404),
            new("BTHLE", "112233445566", "WH-1000XM5 Freisprech-AG-Audio", 82, now, IsConnected: true, IsRoot: true, ClassOfDevice: null),
        };
        var mergedDual = BluetoothPnp.MergeRawNodes(rawDual);
        Assert.Equal(1, mergedDual.Count);
        Assert.True(mergedDual[0].IsConnected);
        Assert.Equal(82, mergedDual[0].Percent);
        Assert.Equal("WH-1000XM5", mergedDual[0].Name);

        // "Xbox Wireless Controller" must NOT be hijacked into DualSense canonical key!
        var btProv = new BluetoothProvider();
        var reads = btProv.FromDevices(new[]
        {
            new BluetoothBatteryDevice(BluetoothPnp.HashAddress("aabbccddeeff"), "Xbox Wireless Controller", 75, now, true, true, DeviceKind.Controller, "aabbccddeeff"),
            new BluetoothBatteryDevice(BluetoothPnp.HashAddress("112233445577"), "Wireless Controller", 88, now, true, true, DeviceKind.Controller, "112233445577"),
            new BluetoothBatteryDevice(BluetoothPnp.HashAddress("223344556688"), "Arctis Nova 3 Wireless", 60, now, true, true, DeviceKind.Headset, "223344556688"),
        }, now).ToList();

        var xbox = reads.Single(r => r.DefaultName == "Xbox Wireless Controller");
        Assert.True(xbox.CanonicalKey.StartsWith("bt:", StringComparison.Ordinal));

        var ds = reads.Single(r => r.DefaultName == "Wireless Controller");
        Assert.True(ds.CanonicalKey.StartsWith("sony:dualsense:", StringComparison.Ordinal));

        var nova3 = reads.Single(r => r.DefaultName == "Arctis Nova 3 Wireless");
        Assert.Equal(SteelSeriesProvider.Nova3CanonicalKey, nova3.CanonicalKey);
    }

    [Fact]
    public static void XInput_UnknownBatteryLevel_ReturnsNoDataAndDisconnected()
    {
        var now = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
        var prov = new XInputProvider();
        var reads = prov.FromSlots(
            new[] { new XInputSlotBattery(0, XInputBatteryType.Alkaline, (XInputBatteryLevel)0xFF) },
            now).ToList();

        Assert.Equal(1, reads.Count);
        Assert.Equal(ReadingKind.NoData, reads[0].Reading.Kind);
        Assert.False(reads[0].IsConnected);
    }

    [Fact]
    public static void Autostart_RefusesEphemeralTempPath_InSetEnabled()
    {
        var store = new FakeAutostartStore();
        string tempExe = Path.Combine(Path.GetTempPath(), "ZipPreview_" + Guid.NewGuid().ToString("N"), "SoGs.exe");

        Autostart.SetEnabledCore(true, tempExe, store);
        Assert.Equal(AutostartStatus.Disabled, Autostart.GetStatusCore(store));
        Assert.Equal(0, store.RunValues.Count);
    }

    [Fact]
    public static void CoreHardening_ClockSkew_SleepGapEta_CacheDirty_GameBudsFilter_AndNumPadHotkey()
    {
        var now = new DateTime(2026, 12, 17, 15, 0, 0, DateTimeKind.Utc);

        // 1. HistoryStore recovers cleanly from backward clock skew (future sample > 2m ahead gets pruned)
        var history = new HistoryStore();
        history.Record("dev1", BatteryReading.FromPercent(90, false, ConnectionKind.Dongle, now.AddHours(2)));
        history.Record("dev1", BatteryReading.FromPercent(85, false, ConnectionKind.Dongle, now));
        var samples = history.GetLast24Hours("dev1", now);
        Assert.Equal(1, samples.Count);
        Assert.Equal(85, samples[0].Percent);

        // 2. EtaCalculator breaks across long PC sleep gap (>120 min) instead of producing bogus huge ETA
        var sleepGapSamples = new List<HistorySample>
        {
            new(now.AddHours(-5), 80, false, ConnectionKind.Dongle),
            new(now.AddHours(-4), 75, false, ConnectionKind.Dongle),
            // 3.5-hour sleep gap here! Only 1 sample after wake -> insufficient continuous segment -> null ETA
            new(now.AddMinutes(-5), 74, false, ConnectionKind.Dongle),
        };
        Assert.Null(EtaCalculator.Estimate(sleepGapSamples, now));

        // 3. ReadingCache.Update returns false on identical readings (stops 5,760x/day disk writes)
        var cache = new ReadingCache();
        var d1 = new MergedDevice("dev1", "Aerox 3", "Aerox 3", "1038:1838", DeviceKind.Mouse,
            BatteryReading.FromPercent(75, false, ConnectionKind.Dongle, now), true, false, false, null, now);
        var d1Same = d1 with { Reading = BatteryReading.FromPercent(75, false, ConnectionKind.Dongle, now.AddSeconds(15)), LastSeenUtc = now.AddSeconds(15) };
        var d1Drop = d1 with { Reading = BatteryReading.FromPercent(74, false, ConnectionKind.Dongle, now.AddSeconds(30)), LastSeenUtc = now.AddSeconds(30) };
        Assert.True(cache.Update(d1));
        Assert.False(cache.Update(d1Same));
        Assert.True(cache.Update(d1Drop));

        // 4. DeviceReportBuilder allows Arctis GameBuds & "Active" while filtering Galaxy Buds & Smart TV
        Assert.True(DeviceReportBuilder.IsPeripheralBluetoothName("SteelSeries Arctis GameBuds"));
        Assert.False(DeviceReportBuilder.IsPeripheralBluetoothName("Galaxy Buds2 Pro"));
        Assert.False(DeviceReportBuilder.IsPeripheralBluetoothName("Samsung Smart TV"));
        Assert.True(DeviceReportBuilder.IsPeripheralBluetoothName("Active Wireless Mouse"));

        // 5. HotkeySpec maps NumPad5 to true VK_NUMPAD5 (0x65), distinct from top-row '5' (0x35)
        Assert.True(HotkeySpec.TryParse("Ctrl+Alt+NumPad5", out var np5));
        Assert.Equal(0x65u, np5.VirtualKey);
        Assert.Equal("Ctrl+Alt+NumPad5", np5.CanonicalText);
    }

    [Fact]
    public static void UiHardening_Win10SurfaceFallback_MixedDpiPlacement_AndSurrogateSafeTruncate()
    {
        // 1. ThemeEngine surface & blur resolution across Win11, Win10, Transparency OFF, High Contrast
        var win11 = ThemeEngine.ResolveEffectiveSurface("glass", glassBlurEnabled: true, transparencyEnabled: true, hostBackdropSupported: true, highContrast: false);
        Assert.Equal(SurfaceMode.Glass, win11.Surface);
        Assert.True(win11.BlurActive);

        var win10 = ThemeEngine.ResolveEffectiveSurface("glass", glassBlurEnabled: true, transparencyEnabled: true, hostBackdropSupported: false, highContrast: false);
        Assert.Equal(SurfaceMode.Glass, win10.Surface);
        Assert.False(win10.BlurActive);

        var noTrans = ThemeEngine.ResolveEffectiveSurface("glass", glassBlurEnabled: true, transparencyEnabled: false, hostBackdropSupported: true, highContrast: false);
        Assert.Equal(SurfaceMode.Solid, noTrans.Surface);
        Assert.False(noTrans.BlurActive);

        var highContrast = ThemeEngine.ResolveEffectiveSurface("system", glassBlurEnabled: true, transparencyEnabled: true, hostBackdropSupported: true, highContrast: true);
        Assert.Equal(SurfaceMode.Solid, highContrast.Surface);
        Assert.False(highContrast.BlurActive);

        // 2. Mixed-DPI dual monitor physical placement + taskbar drop hit-testing
        var mon1 = new MonitorArea(
            @"\\.\DISPLAY1",
            WorkAreaDips: new Rect(0, 0, 1280, 693),
            IsPrimary: true,
            BoundsDips: new Rect(0, 0, 1280, 720),
            DpiScaleX: 1.5,
            DpiScaleY: 1.5,
            WorkAreaPx: new Rect(0, 0, 1920, 1040),
            BoundsPx: new Rect(0, 0, 1920, 1080));
        var mon2 = new MonitorArea(
            @"\\.\DISPLAY2",
            WorkAreaDips: new Rect(1920, 0, 1920, 1040),
            IsPrimary: false,
            BoundsDips: new Rect(1920, 0, 1920, 1080),
            DpiScaleX: 1.0,
            DpiScaleY: 1.0,
            WorkAreaPx: new Rect(1920, 0, 1920, 1040),
            BoundsPx: new Rect(1920, 0, 1920, 1080));

        // Cursor released over Monitor 2's taskbar (Y = 1060, outside WorkAreaPx 0..1040, inside BoundsPx 0..1080) -> MUST pick mon2!
        var hit = PlacementMath.SelectMonitorForPointPx(new[] { mon1, mon2 }, physX: 2500, physY: 1060);
        Assert.Equal(@"\\.\DISPLAY2", hit.DeviceName);

        // Flyout placed on Monitor 2 (1.0x DPI) must land inside Monitor 2's physical WorkAreaPx (never multiplied by Monitor 1's 1.5x!)
        var (fx, fy) = PlacementMath.PlaceFlyoutPx(mon2.WorkAreaPx!.Value, dipWidth: 368, dipHeight: 420, targetDpiX: 1.0, targetDpiY: 1.0, dipMargin: 12);
        Assert.Equal(1920 + 1920 - 368 - 12, fx);
        Assert.Equal(1040 - 420 - 12, fy);

        // 3. Surrogate-safe truncation must never split a UTF-16 emoji surrogate pair
        string emojiName = "ABC🎮"; // Length 5 (A, B, C, highSurrogate, lowSurrogate)
        string trunc = NativeWindow.TruncateSurrogateSafe(emojiName, 4);
        Assert.Equal("ABC", trunc);
    }
}
