using System.Text.Json;
using System.Text.Json.Serialization;

namespace SoGs.Core;

public sealed class DeviceOverride
{
    [JsonPropertyName("customName")]
    public string? CustomName { get; set; }

    [JsonPropertyName("pinned")]
    public bool Pinned { get; set; }

    [JsonPropertyName("lowBatteryThreshold")]
    public int? LowBatteryThreshold { get; set; }
}

public sealed record HiddenDeviceEntry(
    [property: JsonPropertyName("canonicalKey")] string CanonicalKey,
    [property: JsonPropertyName("friendlyName")] string FriendlyName,
    [property: JsonPropertyName("kind")] DeviceKind Kind,
    [property: JsonPropertyName("hiddenUtc")] DateTime HiddenUtc);

public sealed class Settings
{
    public const string DefaultHex = "#F5BE41";
    public const int DefaultGlassOpacity = 62;

    private static readonly HashSet<string> ValidSurfaces = new(StringComparer.OrdinalIgnoreCase) { "glass", "system", "solid" };
    private static readonly HashSet<string> ValidLogos = new(StringComparer.OrdinalIgnoreCase) { "vector", "pixel", "minimal" };
    private static readonly HashSet<string> ValidBadgeStyles = new(StringComparer.OrdinalIgnoreCase) { "pill", "plain" };
    private static readonly HashSet<string> ValidColorModes = new(StringComparer.OrdinalIgnoreCase) { "theme", "dynamic" };
    private static readonly HashSet<string> ValidTrayModes = new(StringComparer.OrdinalIgnoreCase) { "logo", "pct", "ring" };
    private static readonly HashSet<string> ValidNotifyPlaces = new(StringComparer.OrdinalIgnoreCase) { "widget", "windows", "off" };
    private static readonly HashSet<string> ValidHandleColors = new(StringComparer.OrdinalIgnoreCase) { "theme", "ice", "white", "gray", "custom" };
    private static readonly HashSet<int> ValidUsbIntervals = new() { 0, 2, 5, 10 };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    [JsonPropertyName("themeId")]
    public string ThemeId { get; set; } = "olympus";

    [JsonPropertyName("customHex")]
    public string CustomHex { get; set; } = DefaultHex;

    [JsonPropertyName("surface")]
    public string Surface { get; set; } = "glass";

    [JsonPropertyName("glassBlur")]
    public bool GlassBlur { get; set; } = true;

    [JsonPropertyName("glassOpacity")]
    public int GlassOpacity { get; set; } = DefaultGlassOpacity;

    [JsonPropertyName("logo")]
    public string Logo { get; set; } = "vector";

    [JsonPropertyName("badgeStyle")]
    public string BadgeStyle { get; set; } = "pill";

    [JsonPropertyName("colorMode")]
    public string ColorMode { get; set; } = "theme";

    [JsonPropertyName("trayMode")]
    public string TrayMode { get; set; } = "logo";

    [JsonPropertyName("language")]
    public string Language { get; set; } = "auto";

    [JsonPropertyName("lowBatteryThreshold")]
    public int LowBatteryThreshold { get; set; } = 20;

    [JsonPropertyName("notifyPlace")]
    public string NotifyPlace { get; set; } = "widget";

    [JsonPropertyName("notifyLowBattery")]
    public bool NotifyLowBattery { get; set; } = true;

    [JsonPropertyName("notifyConnectDisconnect")]
    public bool NotifyConnectDisconnect { get; set; } = true;

    [JsonPropertyName("notifyFullCharge")]
    public bool NotifyFullCharge { get; set; } = true;

    [JsonPropertyName("notifySound")]
    public bool NotifySound { get; set; } = true;

    [JsonPropertyName("notifySoundVolume")]
    public int NotifySoundVolume { get; set; } = 70;

    [JsonPropertyName("widgetEnabled")]
    public bool WidgetEnabled { get; set; } = false;

    [JsonPropertyName("widgetSide")]
    public string WidgetSide { get; set; } = "right";

    [JsonPropertyName("widgetAutoHide")]
    public bool WidgetAutoHide { get; set; } = false;

    [JsonPropertyName("widgetHandleColor")]
    public string WidgetHandleColor { get; set; } = "theme";

    [JsonPropertyName("widgetHandleCustomHex")]
    public string WidgetHandleCustomHex { get; set; } = DefaultHex;

    [JsonPropertyName("widgetMonitor")]
    public string WidgetMonitor { get; set; } = "";

    [JsonPropertyName("widgetOffset")]
    public double WidgetOffset { get; set; } = 0.44;

    [JsonPropertyName("usbRefreshMinutes")]
    public int UsbRefreshMinutes { get; set; } = 5;

    [JsonPropertyName("dualSenseBtAutoWake")]
    public bool DualSenseBtAutoWake { get; set; } = true;

    [JsonPropertyName("panelHotkey")]
    public string PanelHotkey { get; set; } = HotkeySpec.DefaultHotkey;

    [JsonPropertyName("onboardingCompleted")]
    public bool OnboardingCompleted { get; set; } = false;

    [JsonPropertyName("autoCheckUpdates")]
    public bool AutoCheckUpdates { get; set; } = true;

    [JsonPropertyName("autoSyncCatalog")]
    public bool AutoSyncCatalog { get; set; } = true;

    [JsonPropertyName("autoStageUpdates")]
    public bool AutoStageUpdates { get; set; } = false;

    [JsonPropertyName("allowedHidVendors")]
    public HashSet<string> AllowedHidVendors { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonIgnore]
    internal readonly object SyncLock = new();

    [JsonPropertyName("devices")]
    public Dictionary<string, DeviceOverride> Devices { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonPropertyName("hiddenDevices")]
    public Dictionary<string, HiddenDeviceEntry> HiddenDevices { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public bool IsHidden(string canonicalKey)
    {
        lock (SyncLock)
            return HiddenDevices.ContainsKey(canonicalKey);
    }

    public bool IsVendorAllowed(string vendorHex)
    {
        if (string.IsNullOrWhiteSpace(vendorHex)) return false;
        lock (SyncLock)
            return AllowedHidVendors.Contains(vendorHex.Trim());
    }

    public void AllowVendor(string vendorHex)
    {
        if (string.IsNullOrWhiteSpace(vendorHex)) return;
        string clean = vendorHex.Trim().ToUpperInvariant();
        if (clean.Length == 4 && clean.All(Uri.IsHexDigit))
        {
            lock (SyncLock)
                AllowedHidVendors.Add(clean);
        }
    }

    public DeviceOverride? GetDeviceOverride(string canonicalKey)
    {
        lock (SyncLock)
            return Devices.TryGetValue(canonicalKey, out var ov) ? ov : null;
    }

    public void SetHidden(string canonicalKey, HiddenDeviceEntry entry)
    {
        lock (SyncLock)
            HiddenDevices[canonicalKey] = entry;
    }

    public bool RemoveHidden(string canonicalKey)
    {
        lock (SyncLock)
            return HiddenDevices.Remove(canonicalKey);
    }

    private static bool IsValidThemeId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        string norm = id.Trim().ToLowerInvariant();
        return norm is "windows" or "custom" || ThemeCatalog.Current.HasTheme(norm);
    }

    private static bool IsValidLanguageCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;
        string norm = code.Trim().ToLowerInvariant();
        return norm == "auto" || L.HasLanguage(norm);
    }

    public void ValidateAndClamp()
    {
        lock (SyncLock)
        {
            ThemeId = IsValidThemeId(ThemeId) ? ThemeId!.Trim().ToLowerInvariant() : "olympus";
            CustomHex = SanitizeHex(CustomHex);
            Surface = ValidSurfaces.Contains(Surface ?? "") ? Surface!.ToLowerInvariant() : "glass";
            GlassOpacity = Math.Clamp(GlassOpacity, 20, 95);
            Logo = ValidLogos.Contains(Logo ?? "") ? Logo!.ToLowerInvariant() : "vector";
            BadgeStyle = ValidBadgeStyles.Contains(BadgeStyle ?? "") ? BadgeStyle!.ToLowerInvariant() : "pill";
            ColorMode = ValidColorModes.Contains(ColorMode ?? "") ? ColorMode!.ToLowerInvariant() : "theme";
            TrayMode = ValidTrayModes.Contains(TrayMode ?? "") ? TrayMode!.ToLowerInvariant() : "logo";
            Language = IsValidLanguageCode(Language) ? Language!.Trim().ToLowerInvariant() : "auto";
            LowBatteryThreshold = Math.Clamp(LowBatteryThreshold, 5, 50);
            NotifySoundVolume = Math.Clamp(NotifySoundVolume, 10, 100);
            NotifyPlace = ValidNotifyPlaces.Contains(NotifyPlace ?? "") ? NotifyPlace!.ToLowerInvariant() : "widget";
            WidgetSide = string.Equals(WidgetSide, "left", StringComparison.OrdinalIgnoreCase) ? "left" : "right";
            WidgetHandleColor = ValidHandleColors.Contains(WidgetHandleColor ?? "") ? WidgetHandleColor!.ToLowerInvariant() : "theme";
            WidgetHandleCustomHex = SanitizeHex(WidgetHandleCustomHex);
            WidgetMonitor ??= "";
            WidgetOffset = double.IsFinite(WidgetOffset) ? Math.Clamp(WidgetOffset, 0.0, 1.0) : 0.44;
            UsbRefreshMinutes = ValidUsbIntervals.Contains(UsbRefreshMinutes) ? UsbRefreshMinutes : 5;
            PanelHotkey = HotkeySpec.Sanitize(PanelHotkey);

            var cleanVendors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (AllowedHidVendors is not null)
            {
                foreach (var v in AllowedHidVendors)
                {
                    if (string.IsNullOrWhiteSpace(v)) continue;
                    string trim = v.Trim().ToUpperInvariant();
                    if (trim.Length == 4 && trim.All(Uri.IsHexDigit))
                        cleanVendors.Add(trim);
                }
            }
            AllowedHidVendors = cleanVendors;

            var cleanDevices = new Dictionary<string, DeviceOverride>(StringComparer.OrdinalIgnoreCase);
            if (Devices is not null)
            {
                foreach (var (k, ov) in Devices)
                {
                    if (string.IsNullOrWhiteSpace(k) || ov is null) continue;
                    if (ov.CustomName is not null)
                    {
                        string trimmed = ov.CustomName.Trim();
                        ov.CustomName = trimmed.Length == 0 ? null : (trimmed.Length > 48 ? trimmed[..48] : trimmed);
                    }
                    if (ov.LowBatteryThreshold.HasValue)
                        ov.LowBatteryThreshold = Math.Clamp(ov.LowBatteryThreshold.Value, 5, 50);
                    cleanDevices[k] = ov;
                }
            }
            Devices = cleanDevices;

            var cleanHidden = new Dictionary<string, HiddenDeviceEntry>(StringComparer.OrdinalIgnoreCase);
            if (HiddenDevices is not null)
            {
                foreach (var (k, entry) in HiddenDevices)
                {
                    if (string.IsNullOrWhiteSpace(k) || entry is null) continue;
                    string safeKey = string.IsNullOrWhiteSpace(entry.CanonicalKey) ? k : entry.CanonicalKey;
                    string safeName = string.IsNullOrWhiteSpace(entry.FriendlyName) ? safeKey : entry.FriendlyName.Trim();
                    cleanHidden[k] = entry with { CanonicalKey = safeKey, FriendlyName = safeName };
                }
            }
            HiddenDevices = cleanHidden;
        }
    }

    public static string SanitizeHex(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return DefaultHex;
        string s = hex.Trim();
        if (s.Length == 7 && s[0] == '#' && s[1..].All(Uri.IsHexDigit))
            return s.ToUpperInvariant();
        return DefaultHex;
    }

    public static Settings Load(string? path = null)
    {
        string target = path ?? AppPaths.SettingsFile;
        try
        {
            if (File.Exists(target))
            {
                string raw = AppPaths.ReadAllTextWithRetry(target);
                var parsed = JsonSerializer.Deserialize<Settings>(raw, JsonOptions);
                if (parsed is not null)
                {
                    parsed.ValidateAndClamp();
                    return parsed;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("Settings.Load", ex);
        }

        var defaults = new Settings();
        defaults.ValidateAndClamp();
        return defaults;
    }

    public void Save(string? path = null)
    {
        string target = path ?? AppPaths.SettingsFile;
        try
        {
            string json;
            lock (SyncLock)
            {
                ValidateAndClamp();
                json = JsonSerializer.Serialize(this, JsonOptions);
            }
            AppPaths.WriteAtomic(target, json);
        }
        catch (Exception ex)
        {
            Log.Error("Settings.Save", ex);
        }
    }
}
