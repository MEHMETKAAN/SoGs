using System.Text;
using SoGs.Core;
using SoGs.Ui;

namespace SoGs.Tests;

public static class V130Tests
{
    private static string TempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "SoGsV130_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public static void Localization_BundledCatalogLoads_AndRemoteCommunityLanguageValidatesCleanly()
    {
        Assert.True(L.Bundled.CatalogVersion >= 1);
        Assert.True(L.Bundled.HasLanguage("tr"));
        Assert.True(L.Bundled.HasLanguage("en"));

        // Valid remote locales.json adding German ("de") alongside tr & en
        string validRemote = """
        {
          "schemaVersion": 1,
          "catalogVersion": 99,
          "updatedUtc": "2026-12-14T12:00:00Z",
          "languages": [
            {
              "code": "tr",
              "nativeName": "Türkçe",
              "percentPrefix": true,
              "strings": {
                "app.name": "SoG's", "action.refresh": "Yenile", "k1": "1", "k2": "2", "k3": "3",
                "k4": "4", "k5": "5", "k6": "6", "k7": "7", "k8": "8"
              }
            },
            {
              "code": "en",
              "nativeName": "English",
              "percentPrefix": false,
              "strings": {
                "app.name": "SoG's", "action.refresh": "Refresh", "k1": "1", "k2": "2", "k3": "3",
                "k4": "4", "k5": "5", "k6": "6", "k7": "7", "k8": "8"
              }
            },
            {
              "code": "de",
              "nativeName": "Deutsch",
              "percentPrefix": false,
              "strings": {
                "app.name": "SoG's", "action.refresh": "Aktualisieren", "k1": "1", "k2": "2", "k3": "3",
                "k4": "4", "k5": "5", "k6": "6", "k7": "7", "k8": "8"
              }
            }
          ]
        }
        """;

        Assert.True(L.TryParseAndValidate(validRemote, out var parsed, out var err), $"Expected valid locales.json: {err}");
        Assert.NotNull(parsed);
        Assert.Equal(3, parsed!.Languages.Count);
        Assert.True(parsed.HasLanguage("de"));
        Assert.Equal("Aktualisieren", parsed.LanguagesByCode["de"].Strings["action.refresh"]);

        // Reject unsupported schemaVersion, missing 'en', or reserved 'auto' language code.
        Assert.False(L.TryParseAndValidate("""{"schemaVersion":99,"catalogVersion":1,"languages":[]}""", out _, out _));
        Assert.False(L.TryParseAndValidate("""{"schemaVersion":1,"catalogVersion":1,"languages":[{"code":"auto","nativeName":"Auto","strings":{"app.name":"SoG's","action.refresh":"R","a":"1","b":"2","c":"3","d":"4","e":"5","f":"6","g":"7","h":"8"}}]}""", out _, out _));
    }

    [Fact]
    public static void ThemeCatalog_BundledThemesLoad_AndValidatorRejectsBadHexOrReservedId()
    {
        Assert.Equal(8, ThemeCatalog.Bundled.Themes.Count);
        Assert.True(ThemeCatalog.Bundled.HasTheme("olympus"));
        Assert.Equal("Olimpos Altını", ThemeCatalog.Bundled.ThemesById["olympus"].ResolveName("tr"));
        Assert.Equal("Olympus Gold", ThemeCatalog.Bundled.ThemesById["olympus"].ResolveName("en"));

        string validExtra = """
        {
          "schemaVersion": 1,
          "catalogVersion": 2,
          "updatedUtc": "2026-12-14T12:00:00Z",
          "themes": [
            {
              "id": "nord",
              "hex": "#88C0D0",
              "glowHex": "#5E81AC",
              "darkGlassHex": "#0E131A",
              "names": { "tr": "Kuzey Buzulu", "en": "Nord Frost" },
              "descriptions": { "tr": "Sakin kuzey mavisi", "en": "Calm arctic frost" }
            }
          ]
        }
        """;
        Assert.True(ThemeCatalog.TryParseAndValidate(validExtra, out var parsed, out var err), $"Expected valid themes.json: {err}");
        Assert.NotNull(parsed);
        Assert.True(parsed!.HasTheme("nord"));
        Assert.Equal("Kuzey Buzulu", parsed.ThemesById["nord"].ResolveName("tr"));

        // Invalid hex or reserved IDs ("windows", "custom") must be rejected.
        string badHex = """{"schemaVersion":1,"catalogVersion":2,"themes":[{"id":"bad","hex":"#ZZZ","glowHex":"#112233","names":{"en":"Bad"}}]}""";
        string reserved = """{"schemaVersion":1,"catalogVersion":2,"themes":[{"id":"custom","hex":"#112233","glowHex":"#112233","names":{"en":"Custom"}}]}""";
        Assert.False(ThemeCatalog.TryParseAndValidate(badHex, out _, out _));
        Assert.False(ThemeCatalog.TryParseAndValidate(reserved, out _, out _));
    }

    [Fact]
    public static void UpdateService_HostAllowlist_CoversLocalesAndThemesUrls()
    {
        Assert.True(UpdateService.IsAllowedHost(AppPaths.RemoteCatalogUrl));
        Assert.True(UpdateService.IsAllowedHost(AppPaths.RemoteLocalesUrl));
        Assert.True(UpdateService.IsAllowedHost(AppPaths.RemoteThemesUrl));
        Assert.False(UpdateService.IsAllowedHost("http://raw.githubusercontent.com/MEHMETKAAN/SoGs/main/locales.json"));
        Assert.False(UpdateService.IsAllowedHost("https://evil.example.com/themes.json"));
    }

    [Fact]
    public static void UpdateService_PendingUpdateStaging_VerifiesSha256_AppliesOnce_AndRejectsTamperedOrStale()
    {
        string dir = TempDir();
        string pendingFile = Path.Combine(dir, "pending-update.json");
        string stagedExe = Path.Combine(dir, "SoGs-1.4.0.exe");
        File.WriteAllBytes(stagedExe, Encoding.UTF8.GetBytes("FAKE-VERIFIED-SOGS-1.4.0-BINARY"));
        string sha = UpdateService.ComputeFileSha256(stagedExe);

        var rec = new PendingUpdateRecord("1.4.0", stagedExe, sha, DateTime.UtcNow);
        UpdateService.WritePendingUpdate(rec, pendingFile);

        var releaseInfo = new UpdateReleaseInfo("1.4.0", "v1.4.0", AppPaths.ReleasesUrl, "SoGs-v1.4.0-Lightweight.exe",
            "https://github.com/MEHMETKAAN/SoGs/releases/download/v1.4.0/SoGs-v1.4.0-Lightweight.exe", 1024, null);
        Assert.Equal(stagedExe, UpdateService.GetReadyStagedExeIfMatches(releaseInfo, pendingFile));

        // 1. Valid newer staged update applies cleanly AND removes pending marker so it never loops.
        string? launchedPath = null;
        bool applied = UpdateService.TryApplyPendingUpdateOnStartup(pendingFile, currentVersion: "1.3.0", launcher: p =>
        {
            launchedPath = p;
            return true;
        });
        Assert.True(applied);
        Assert.Equal(stagedExe, launchedPath);
        Assert.False(File.Exists(pendingFile), "Pending update marker must be deleted before restart to prevent loops.");

        // 2. Tampered binary on disk must be rejected and discarded.
        UpdateService.WritePendingUpdate(rec, pendingFile);
        File.WriteAllBytes(stagedExe, Encoding.UTF8.GetBytes("TAMPERED-BYTES"));
        bool tamperedApplied = UpdateService.TryApplyPendingUpdateOnStartup(pendingFile, currentVersion: "1.3.0", launcher: _ => true);
        Assert.False(tamperedApplied);
        Assert.False(File.Exists(pendingFile));
        Assert.False(File.Exists(stagedExe));

        // 3. Stale pending version (<= running version) must be cleaned without launching.
        File.WriteAllBytes(stagedExe, Encoding.UTF8.GetBytes("OLD-BINARY"));
        string oldSha = UpdateService.ComputeFileSha256(stagedExe);
        UpdateService.WritePendingUpdate(new PendingUpdateRecord("1.3.0", stagedExe, oldSha, DateTime.UtcNow), pendingFile);
        bool staleApplied = UpdateService.TryApplyPendingUpdateOnStartup(pendingFile, currentVersion: "1.3.0", launcher: _ => true);
        Assert.False(staleApplied);
        Assert.False(File.Exists(pendingFile));
        Assert.False(File.Exists(stagedExe));

        // 4. Path traversal outside updates dir must be blocked.
        string outsideFile = Path.Combine(Path.GetTempPath(), "sogs_outside_" + Guid.NewGuid().ToString("N") + ".exe");
        File.WriteAllBytes(outsideFile, Encoding.UTF8.GetBytes("OUTSIDE"));
        try
        {
            string outSha = UpdateService.ComputeFileSha256(outsideFile);
            UpdateService.WritePendingUpdate(new PendingUpdateRecord("1.5.0", outsideFile, outSha, DateTime.UtcNow), pendingFile);
            Assert.False(UpdateService.TryApplyPendingUpdateOnStartup(pendingFile, currentVersion: "1.3.0", launcher: _ => true));
        }
        finally
        {
            try { File.Delete(outsideFile); } catch { }
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public static void Sounds_BuildCueWav_ProducesValidNonSilentPcmForAllCues_AndDoublePulseLowBattery()
    {
        foreach (SoundCue cue in Enum.GetValues<SoundCue>())
        {
            byte[] wav = Sounds.BuildCueWav(cue);
            Assert.True(wav.Length > 4400, $"WAV unexpectedly tiny for {cue}: {wav.Length}");
            Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
            Assert.Equal("WAVE", Encoding.ASCII.GetString(wav, 8, 4));

            short maxPeak = 0;
            for (int i = 44; i + 1 < wav.Length; i += 2)
            {
                short sample = BitConverter.ToInt16(wav, i);
                short abs = sample == short.MinValue ? short.MaxValue : Math.Abs(sample);
                if (abs > maxPeak) maxPeak = abs;
            }
            Assert.True(maxPeak > 1200, $"Expected audible PCM waveform for {cue}, peak was {maxPeak}");
        }

        // LowBattery double-pulse chime must span > 650 ms (2 descending note pairs + pause).
        byte[] lowWav = Sounds.BuildCueWav(SoundCue.LowBattery);
        int pcmSamples = (lowWav.Length - 44) / 2;
        double durationMs = pcmSamples * 1000.0 / 44100.0;
        Assert.True(durationMs >= 650.0, $"Expected double-pulse LowBattery chime >= 650ms, got {durationMs:F1}ms");
    }

    [Fact]
    public static void FullscreenPolicy_EnforcesZeroAltTab_AllowsLowBatteryAudioInGames_AndNoActivatePeek()
    {
        // Hotkey policy
        Assert.Equal(HotkeyAction.Ignore, FullscreenPolicy.ResolveHotkey(FullscreenKind.Exclusive));
        Assert.Equal(HotkeyAction.PeekNoActivate, FullscreenPolicy.ResolveHotkey(FullscreenKind.Borderless));
        Assert.Equal(HotkeyAction.ToggleInteractive, FullscreenPolicy.ResolveHotkey(FullscreenKind.None));

        var s = new Settings { NotifyPlace = "widget", NotifySound = true };

        // Exclusive fullscreen game: LowBattery plays audio ONLY (zero visual popup / zero Alt+Tab!)
        var exLow = FullscreenPolicy.ResolveNotice(FullscreenKind.Exclusive, NoticeKind.LowBattery, s, canShowWidgetNotice: false);
        Assert.True(exLow.PlaySound);
        Assert.Equal(SoundCue.LowBattery, exLow.Cue);
        Assert.False(exLow.ShowVisual);
        Assert.False(exLow.UseWidgetToast);
        Assert.False(exLow.UseWindowsBalloon);

        // Borderless fullscreen game: LowBattery ALSO plays audio ONLY without intrusive popups.
        var blLow = FullscreenPolicy.ResolveNotice(FullscreenKind.Borderless, NoticeKind.LowBattery, s, canShowWidgetNotice: false);
        Assert.True(blLow.PlaySound);
        Assert.Equal(SoundCue.LowBattery, blLow.Cue);
        Assert.False(blLow.ShowVisual);

        // Non-urgent notices (Connected/Disconnected/FullCharge) stay completely quiet during fullscreen games.
        var exConn = FullscreenPolicy.ResolveNotice(FullscreenKind.Exclusive, NoticeKind.Connected, s, canShowWidgetNotice: false);
        Assert.False(exConn.PlaySound);
        Assert.False(exConn.ShowVisual);

        // Respect NotifySound = false even for LowBattery in fullscreen.
        s.NotifySound = false;
        var exLowMuted = FullscreenPolicy.ResolveNotice(FullscreenKind.Exclusive, NoticeKind.LowBattery, s, canShowWidgetNotice: false);
        Assert.False(exLowMuted.PlaySound);
        Assert.False(exLowMuted.ShowVisual);

        // Desktop: sleek edge widget toast works without falling back to noisy Windows balloon.
        s.NotifySound = true;
        var desktopToast = FullscreenPolicy.ResolveNotice(FullscreenKind.None, NoticeKind.LowBattery, s, canShowWidgetNotice: true);
        Assert.True(desktopToast.PlaySound);
        Assert.True(desktopToast.ShowVisual);
        Assert.True(desktopToast.UseWidgetToast);
        Assert.False(desktopToast.UseWindowsBalloon);
    }

    private sealed class ToggleFakeProvider : IStandaloneProvider
    {
        public string Name => "Fake";
        public bool IsOnline { get; set; } = true;
        public IEnumerable<DeviceReading> Discover(ProviderReadContext ctx)
        {
            var reading = IsOnline
                ? BatteryReading.FromPercent(80, false, ConnectionKind.Dongle, ctx.NowUtc)
                : BatteryReading.NoData(ConnectionKind.Dongle, ctx.NowUtc);
            yield return new DeviceReading("ss:1838", SoGs.Providers.SteelSeriesProvider.Aerox3CanonicalKey,
                "Aerox 3 Wireless", "1038:1838", Name, DeviceKind.Mouse, reading, IsOnline, 20);
        }
    }

    [Fact]
    public static async Task ReadingService_MaskedNoDataMiss_TriggersFastAutoConfirmInsteadOfWaiting5Minutes()
    {
        var provider = new ToggleFakeProvider();
        var tcsOffline = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var svc = new ReadingService(
            new ProviderRegistry(new[] { provider }),
            new Settings(),
            new ReadingCache(),
            new HistoryStore(),
            scanHid: () => new List<SoGs.Interop.HidCollection>(),
            persistFiles: false,
            enableAutoFollowUp: true,
            confirmMissDelay: TimeSpan.FromMilliseconds(40));

        svc.Updated += devices =>
        {
            if (devices.Count == 1 && !devices[0].IsConnected)
                tcsOffline.TrySetResult(true);
        };

        await svc.RefreshFullAsync(force: true);
        Assert.True(svc.Current[0].IsConnected);

        // First NoData miss is masked to avoid single-poll RGB flicker, then fast auto-confirm drops it offline automatically.
        provider.IsOnline = false;
        await svc.RefreshFullAsync(force: true);
        Assert.True(svc.Current[0].IsConnected);

        var completed = await Task.WhenAny(tcsOffline.Task, Task.Delay(2000));
        Assert.Equal(tcsOffline.Task, completed, "Expected fast masked-miss confirmation to drop device offline automatically.");
        Assert.False(svc.Current[0].IsConnected);
    }

    [Fact]
    public static void NotificationManager_NotifyPlaceOff_MutesConnectDisconnect_StillAllowsLowBatterySoundTrigger()
    {
        var now = DateTime.UtcNow;
        var s = new Settings { NotifyPlace = "off", NotifyLowBattery = true, NotifySound = true, LowBatteryThreshold = 20 };
        var fired = new List<AppNotice>();
        var mgr = new NotificationManager(s, n => fired.Add(n));

        var ok = new MergedDevice("ds", "DualSense (PS5)", "DualSense (PS5)", "054C:0CE6", DeviceKind.Controller,
            BatteryReading.FromPercent(60, false, ConnectionKind.Bluetooth, now), true, false, false, null, now);
        mgr.Evaluate(new[] { ok }, isInitialSnapshot: true);
        Assert.Equal(0, fired.Count);

        // Dropping below threshold still emits LowBattery notice so audio chime plays even while visual connect/disconnect is off.
        var low = ok with { Reading = BatteryReading.FromPercent(15, false, ConnectionKind.Bluetooth, now) };
        mgr.Evaluate(new[] { low }, isInitialSnapshot: false);
        Assert.Equal(1, fired.Count);
        Assert.Equal(NoticeKind.LowBattery, fired[0].Kind);

        // Disconnecting does NOT fire a Disconnected notice while NotifyPlace is "off".
        var off = low with { IsConnected = false, IsStaleCache = true };
        mgr.Evaluate(new[] { off }, isInitialSnapshot: false);
        Assert.Equal(1, fired.Count);
    }

    [Fact]
    public static void PlacementMath_SelectWorkAreaForPoint_PicksSecondaryMonitorUnderCursorAndFallsBackToPrimary()
    {
        var primary = new MonitorArea(@"\\.\DISPLAY1", new System.Windows.Rect(0, 0, 1920, 1040), IsPrimary: true);
        var secondary = new MonitorArea(@"\\.\DISPLAY2", new System.Windows.Rect(1920, 0, 2560, 1400), IsPrimary: false);
        var monitors = new[] { primary, secondary };

        var onSecond = PlacementMath.SelectWorkAreaForPoint(monitors, new System.Windows.Point(2400, 600));
        Assert.Equal(secondary.WorkAreaDips, onSecond);

        var outside = PlacementMath.SelectWorkAreaForPoint(monitors, new System.Windows.Point(-500, -500));
        Assert.Equal(primary.WorkAreaDips, outside);
    }

    [Fact]
    public static void Sounds_VolumeScaling_IncreasesAmplitudeAndSettingsClampsRange()
    {
        static short Peak(byte[] wav)
        {
            short max = 0;
            for (int i = 44; i + 1 < wav.Length; i += 2)
            {
                short s = BitConverter.ToInt16(wav, i);
                short abs = s == short.MinValue ? short.MaxValue : Math.Abs(s);
                if (abs > max) max = abs;
            }
            return max;
        }

        short whisperPeak = Peak(Sounds.BuildCueWav(SoundCue.LowBattery, volumePercent: 10));
        short midPeak = Peak(Sounds.BuildCueWav(SoundCue.LowBattery, volumePercent: 70));
        short loudPeak = Peak(Sounds.BuildCueWav(SoundCue.LowBattery, volumePercent: 100));
        Assert.True(whisperPeak > 20 && whisperPeak < 500, $"Expected volume=10% to be genuinely quiet, got peak {whisperPeak}.");
        Assert.True(midPeak > whisperPeak * 20, $"Expected volume=70% ({midPeak}) to be vastly louder than 10% ({whisperPeak}).");
        Assert.True(loudPeak > midPeak * 1.8, $"Expected volume=100% ({loudPeak}) to noticeably exceed 70% ({midPeak}).");

        var settings = new Settings { NotifySoundVolume = 250 };
        settings.ValidateAndClamp();
        Assert.Equal(100, settings.NotifySoundVolume);

        settings.NotifySoundVolume = 1;
        settings.ValidateAndClamp();
        Assert.Equal(10, settings.NotifySoundVolume);
    }

    [Fact]
    public static void Catalogs_AllSevenCommunityLanguagesAndLocalizedThemes_PassStrictParityChecks()
    {
        string[] expectedLangs = { "tr", "en", "de", "es", "fr", "pt", "ru" };
        Assert.True(L.Bundled.CatalogVersion >= 2, $"Expected locales.json catalogVersion >= 2, got {L.Bundled.CatalogVersion}.");
        Assert.Equal(expectedLangs.Length, L.Bundled.Languages.Count);

        var enStrings = L.Bundled.LanguagesByCode["en"].Strings;
        Assert.True(enStrings.Count >= 300, $"Expected >= 300 locale keys, got {enStrings.Count}.");

        foreach (string code in expectedLangs)
        {
            Assert.True(L.Bundled.HasLanguage(code), $"Missing bundled language '{code}'.");
            var strings = L.Bundled.LanguagesByCode[code].Strings;
            Assert.Equal(enStrings.Count, strings.Count);

            foreach (var (key, enVal) in enStrings)
            {
                Assert.True(strings.TryGetValue(key, out string? val) && !string.IsNullOrWhiteSpace(val),
                    $"Language '{code}' missing or empty value for key '{key}'.");
                Assert.False(val!.Contains("joule", StringComparison.OrdinalIgnoreCase),
                    $"Forbidden reference found in '{code}.{key}'.");

                for (int p = 0; p < 4; p++)
                {
                    string token = "{" + p + "}";
                    Assert.Equal(enVal.Contains(token, StringComparison.Ordinal), val.Contains(token, StringComparison.Ordinal));
                }
            }
        }

        Assert.True(ThemeCatalog.Bundled.CatalogVersion >= 2, $"Expected themes.json catalogVersion >= 2, got {ThemeCatalog.Bundled.CatalogVersion}.");
        foreach (var theme in ThemeCatalog.Bundled.Themes)
        {
            foreach (string code in expectedLangs)
            {
                Assert.True(theme.Names.TryGetValue(code, out var name) && !string.IsNullOrWhiteSpace(name),
                    $"Theme '{theme.Id}' missing localized name for '{code}'.");
                Assert.True(theme.Descriptions.TryGetValue(code, out var desc) && !string.IsNullOrWhiteSpace(desc),
                    $"Theme '{theme.Id}' missing localized description for '{code}'.");
            }
        }
    }

    [Fact]
    public static void Autostart_ExtractExecutablePath_AndStartupApprovedBytes_ParseAllFormats()
    {
        Assert.Equal(@"C:\Users\Ali\Desktop\SoG's\SoGs.exe",
            Autostart.ExtractExecutablePath("\"C:\\Users\\Ali\\Desktop\\SoG's\\SoGs.exe\""));
        Assert.Equal(@"C:\Program Files\SoGs\SoGs.exe",
            Autostart.ExtractExecutablePath("\"C:\\Program Files\\SoGs\\SoGs.exe\" --minimized"));
        Assert.Equal(@"C:\Apps\SoGs.exe",
            Autostart.ExtractExecutablePath(@"C:\Apps\SoGs.exe /silent"));
        Assert.Equal(null, Autostart.ExtractExecutablePath("   "));

        Assert.True(Autostart.IsStartupApprovedBytes(null));
        Assert.True(Autostart.IsStartupApprovedBytes(Array.Empty<byte>()));
        Assert.True(Autostart.IsStartupApprovedBytes(new byte[] { 0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.True(Autostart.IsStartupApprovedBytes(new byte[] { 0x06, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.False(Autostart.IsStartupApprovedBytes(new byte[] { 0x03, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.False(Autostart.IsStartupApprovedBytes(new byte[] { 0x07, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }));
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
    public static void Autostart_RegistryLifecycle_DetectsDisabledApproval_RepairsStalePath_AndGuardsTempPath()
    {
        var store = new FakeAutostartStore();
        var existingFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string oldExe = Path.GetFullPath(@"C:\Users\TestUser\Downloads\SoGs-v1.1.0-Lightweight.exe");
        string newExe = Path.GetFullPath(@"C:\Users\TestUser\Desktop\SoGs-v1.3.0-Lightweight.exe");
        string fakeTempExe = Path.Combine(Path.GetTempPath(), "SoGsZipPreview_" + Guid.NewGuid().ToString("N") + ".exe");
        existingFiles.Add(oldExe);
        existingFiles.Add(newExe);

        // 1. Enable autostart pointing to oldExe.
        Autostart.SetEnabledCore(true, oldExe, store);
        Assert.Equal(AutostartStatus.Enabled, Autostart.GetStatusCore(store, fileExists: existingFiles.Contains));
        Assert.Equal(oldExe, Autostart.GetRegisteredExePathCore(store));

        // 2. Simulate Windows Task Manager disabling SoG's in StartupApproved\Run (0x03).
        store.ApprovedValues[Autostart.DefaultValueName] = new byte[] { 0x03, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        Assert.Equal(AutostartStatus.DisabledByWindows, Autostart.GetStatusCore(store, fileExists: existingFiles.Contains));
        Assert.False(Autostart.SyncOnStartupCore(newExe, store, fileExists: existingFiles.Contains),
            "SyncOnStartup must respect an explicit Task Manager disable.");

        // 3. Re-enabling inside SoG's clears the Task Manager disabled flag immediately.
        Autostart.SetEnabledCore(true, oldExe, store);
        Assert.Equal(AutostartStatus.Enabled, Autostart.GetStatusCore(store, fileExists: existingFiles.Contains));

        // 4. Simulate user moving/upgrading to newExe and deleting oldExe -> StalePath -> SyncOnStartup repairs it!
        existingFiles.Remove(oldExe);
        Assert.Equal(AutostartStatus.StalePath, Autostart.GetStatusCore(store, fileExists: existingFiles.Contains));
        Assert.True(Autostart.SyncOnStartupCore(newExe, store, fileExists: existingFiles.Contains));
        Assert.Equal(AutostartStatus.Enabled, Autostart.GetStatusCore(store, fileExists: existingFiles.Contains));
        Assert.Equal(newExe, Autostart.GetRegisteredExePathCore(store));

        // 5. Opening an ephemeral %TEMP% copy must NOT clobber a valid permanent autostart path.
        Assert.False(Autostart.SyncOnStartupCore(fakeTempExe, store, fileExists: existingFiles.Contains));
        Assert.Equal(newExe, Autostart.GetRegisteredExePathCore(store));

        // 6. Disabling removes Run & StartupApproved entries cleanly.
        Autostart.SetEnabledCore(false, null, store);
        Assert.Equal(AutostartStatus.Disabled, Autostart.GetStatusCore(store, fileExists: existingFiles.Contains));
    }
}
