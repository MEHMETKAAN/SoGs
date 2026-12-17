using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SoGs.Core;

public sealed record SteelSeriesCatalogEntry(
    string CanonicalKey,
    string Name,
    ushort[] Pids,
    int InterfaceIndex,
    ushort UsagePage,
    string Protocol,
    DeviceKind Kind,
    ConnectionKind Connection,
    bool WiredFallback);

public sealed record LogitechHeadsetCatalogEntry(
    ushort Pid,
    string Name,
    byte FeatureIndex,
    byte FnSw,
    ushort UsagePage,
    ushort Usage,
    string Curve);

public sealed record BluetoothAliasEntry(
    string Contains,
    string CanonicalKey,
    string DisplayName);

public sealed class DeviceCatalogData
{
    public int SchemaVersion { get; init; } = 1;
    public int CatalogVersion { get; init; } = 1;
    public string UpdatedUtc { get; init; } = "";
    public IReadOnlyList<SteelSeriesCatalogEntry> SteelSeries { get; init; } = Array.Empty<SteelSeriesCatalogEntry>();
    public IReadOnlyDictionary<ushort, SteelSeriesCatalogEntry> SteelSeriesByPid { get; init; } = new Dictionary<ushort, SteelSeriesCatalogEntry>();
    public IReadOnlyDictionary<ushort, string> LogitechReceivers { get; init; } = new Dictionary<ushort, string>();
    public IReadOnlyDictionary<ushort, LogitechHeadsetCatalogEntry> LogitechHeadsetsByPid { get; init; } = new Dictionary<ushort, LogitechHeadsetCatalogEntry>();
    public IReadOnlyList<BluetoothAliasEntry> BluetoothAliases { get; init; } = Array.Empty<BluetoothAliasEntry>();

    public BluetoothAliasEntry? MatchBluetoothAlias(string deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName)) return null;
        foreach (var alias in BluetoothAliases)
        {
            if (deviceName.Contains(alias.Contains, StringComparison.OrdinalIgnoreCase))
                return alias;
        }
        return null;
    }

    public bool IsKnownUsbDevice(ushort vid, ushort pid) => vid switch
    {
        0x1038 => SteelSeriesByPid.ContainsKey(pid),
        0x046D => LogitechReceivers.ContainsKey(pid) || LogitechHeadsetsByPid.ContainsKey(pid),
        0x054C => pid is 0x0CE6 or 0x0DF2,
        _ => false,
    };
}

/// <summary>
/// Strictly validated data-driven device catalog. Loads the bundled embedded devices.json
/// and overlays a newer synced remote devices.json only if its schema and protocol IDs pass validation.
/// </summary>
public static class DeviceCatalog
{
    public const int SupportedSchemaVersion = 1;

    private static readonly HashSet<string> AllowedSteelSeriesProtocols = new(StringComparer.OrdinalIgnoreCase)
    {
        "nova5", "nova7", "novapro", "gamebuds", "arctis7plus", "arctis1", "arctis7",
        "aerox_dongle", "aerox_wired", "rival",
    };

    private static readonly HashSet<string> AllowedLogitechCurves = new(StringComparer.OrdinalIgnoreCase)
    {
        "g533", "g535", "g633", "gpro",
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly object SyncLock = new();
    private static DeviceCatalogData? _bundled;
    private static DeviceCatalogData? _current;

    public static DeviceCatalogData Bundled
    {
        get
        {
            lock (SyncLock)
            {
                return _bundled ??= LoadBundled();
            }
        }
    }

    public static DeviceCatalogData Current
    {
        get
        {
            lock (SyncLock)
            {
                if (_current is null)
                    _current = LoadEffectiveLocked();
                return _current;
            }
        }
    }

    public static event Action<DeviceCatalogData>? Reloaded;

    public static bool ReloadFromDisk(string? cacheFilePath = null)
    {
        DeviceCatalogData updated;
        bool changed;
        lock (SyncLock)
        {
            var prev = _current;
            updated = LoadEffectiveLocked(cacheFilePath);
            _current = updated;
            changed = prev is null
                      || prev.CatalogVersion != updated.CatalogVersion
                      || prev.SteelSeriesByPid.Count != updated.SteelSeriesByPid.Count
                      || prev.LogitechReceivers.Count != updated.LogitechReceivers.Count;
        }
        if (changed) Reloaded?.Invoke(updated);
        return changed;
    }

    public static bool TryParseAndValidate(string json, out DeviceCatalogData? data, out string? error)
    {
        data = null;
        error = null;
        if (string.IsNullOrWhiteSpace(json))
        {
            error = "Empty catalog JSON.";
            return false;
        }

        RawCatalog? raw;
        try
        {
            raw = JsonSerializer.Deserialize<RawCatalog>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            error = $"Invalid JSON: {ex.Message}";
            return false;
        }

        if (raw is null || raw.SchemaVersion != SupportedSchemaVersion || raw.CatalogVersion < 1)
        {
            error = "Unsupported schemaVersion or invalid catalogVersion.";
            return false;
        }

        var ssList = new List<SteelSeriesCatalogEntry>();
        var ssByPid = new Dictionary<ushort, SteelSeriesCatalogEntry>();
        if (raw.SteelSeries is not null)
        {
            foreach (var item in raw.SteelSeries)
            {
                if (item is null || string.IsNullOrWhiteSpace(item.CanonicalKey) || string.IsNullOrWhiteSpace(item.Name))
                    continue;
                if (string.IsNullOrWhiteSpace(item.Protocol) || !AllowedSteelSeriesProtocols.Contains(item.Protocol))
                {
                    error = $"Rejected unverified SteelSeries protocol '{item.Protocol}'.";
                    return false;
                }
                if (item.Pids is null || item.Pids.Count == 0) continue;

                var pids = new List<ushort>(item.Pids.Count);
                foreach (var pHex in item.Pids)
                {
                    if (!TryParseHex16(pHex, out ushort pid) || pid == 0)
                    {
                        error = $"Invalid SteelSeries PID '{pHex}'.";
                        return false;
                    }
                    pids.Add(pid);
                }

                ushort usagePage = 0;
                if (!string.IsNullOrWhiteSpace(item.UsagePage) && !TryParseHex16(item.UsagePage, out usagePage))
                {
                    error = $"Invalid usagePage '{item.UsagePage}'.";
                    return false;
                }

                if (!Enum.TryParse<DeviceKind>(item.Kind, true, out var kind)) kind = DeviceKind.Unknown;
                if (!Enum.TryParse<ConnectionKind>(item.Connection, true, out var conn)) conn = ConnectionKind.Dongle;

                var entry = new SteelSeriesCatalogEntry(
                    item.CanonicalKey.Trim(),
                    item.Name.Trim(),
                    pids.ToArray(),
                    Math.Clamp(item.InterfaceIndex, 0, 15),
                    usagePage,
                    item.Protocol.Trim().ToLowerInvariant(),
                    kind,
                    conn,
                    item.WiredFallback);

                ssList.Add(entry);
                foreach (ushort pid in pids)
                    ssByPid[pid] = entry;
            }
        }

        var logiRec = new Dictionary<ushort, string>();
        if (raw.LogitechReceivers is not null)
        {
            foreach (var (pidHex, kindName) in raw.LogitechReceivers)
            {
                if (!TryParseHex16(pidHex, out ushort pid) || pid == 0)
                {
                    error = $"Invalid Logitech receiver PID '{pidHex}'.";
                    return false;
                }
                logiRec[pid] = string.IsNullOrWhiteSpace(kindName) ? "Receiver" : kindName.Trim();
            }
        }

        var logiHeadsets = new Dictionary<ushort, LogitechHeadsetCatalogEntry>();
        if (raw.LogitechHeadsets is not null)
        {
            foreach (var h in raw.LogitechHeadsets)
            {
                if (h is null || string.IsNullOrWhiteSpace(h.Name)) continue;
                if (!TryParseHex16(h.Pid, out ushort pid) || pid == 0)
                {
                    error = $"Invalid Logitech headset PID '{h.Pid}'.";
                    return false;
                }
                if (!TryParseHex16(h.UsagePage, out ushort page) || !TryParseHex16(h.Usage, out ushort usage))
                {
                    error = $"Invalid Logitech headset usage page/usage for '{h.Pid}'.";
                    return false;
                }
                string curve = (h.Curve ?? "gpro").Trim().ToLowerInvariant();
                if (!AllowedLogitechCurves.Contains(curve))
                {
                    error = $"Unsupported Logitech voltage curve '{h.Curve}'.";
                    return false;
                }
                logiHeadsets[pid] = new LogitechHeadsetCatalogEntry(
                    pid,
                    h.Name.Trim(),
                    (byte)Math.Clamp(h.FeatureIndex, 0, 255),
                    (byte)Math.Clamp(h.FnSw, 0, 255),
                    page,
                    usage,
                    curve);
            }
        }

        var btAliases = new List<BluetoothAliasEntry>();
        if (raw.BluetoothAliases is not null)
        {
            foreach (var a in raw.BluetoothAliases)
            {
                if (a is null || string.IsNullOrWhiteSpace(a.Contains)
                    || string.IsNullOrWhiteSpace(a.CanonicalKey) || string.IsNullOrWhiteSpace(a.DisplayName))
                    continue;
                btAliases.Add(new BluetoothAliasEntry(a.Contains.Trim(), a.CanonicalKey.Trim(), a.DisplayName.Trim()));
            }
        }

        if (ssByPid.Count == 0)
        {
            error = "Catalog has zero SteelSeries entries.";
            return false;
        }

        data = new DeviceCatalogData
        {
            SchemaVersion = raw.SchemaVersion,
            CatalogVersion = raw.CatalogVersion,
            UpdatedUtc = raw.UpdatedUtc ?? "",
            SteelSeries = ssList,
            SteelSeriesByPid = ssByPid,
            LogitechReceivers = logiRec,
            LogitechHeadsetsByPid = logiHeadsets,
            BluetoothAliases = btAliases,
        };
        return true;
    }

    private static DeviceCatalogData LoadEffectiveLocked(string? cacheFilePath = null)
    {
        var bundled = _bundled ??= LoadBundled();
        string path = cacheFilePath ?? AppPaths.CatalogCacheFile;
        try
        {
            if (File.Exists(path))
            {
                string json = AppPaths.ReadAllTextWithRetry(path);
                if (TryParseAndValidate(json, out var cached, out _)
                    && cached is not null
                    && cached.CatalogVersion > bundled.CatalogVersion)
                {
                    return cached;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("DeviceCatalog.LoadCache", ex);
        }
        return bundled;
    }

    private static DeviceCatalogData LoadBundled()
    {
        try
        {
            var asm = typeof(DeviceCatalog).Assembly;
            using var stream = asm.GetManifestResourceStream("SoGs.devices.json");
            if (stream is not null)
            {
                using var reader = new StreamReader(stream);
                string json = reader.ReadToEnd();
                if (TryParseAndValidate(json, out var parsed, out _) && parsed is not null)
                    return parsed;
            }
        }
        catch (Exception ex)
        {
            Log.Error("DeviceCatalog.LoadBundled", ex);
        }

        return new DeviceCatalogData();
    }

    internal static bool TryParseHex16(string? text, out ushort value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string s = text.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        return s.Length is >= 1 and <= 4 && ushort.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
    }

    private sealed class RawCatalog
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; }
        [JsonPropertyName("catalogVersion")] public int CatalogVersion { get; set; }
        [JsonPropertyName("updatedUtc")] public string? UpdatedUtc { get; set; }
        [JsonPropertyName("steelseries")] public List<RawSteelSeries>? SteelSeries { get; set; }
        [JsonPropertyName("logitechReceivers")] public Dictionary<string, string>? LogitechReceivers { get; set; }
        [JsonPropertyName("logitechHeadsets")] public List<RawLogitechHeadset>? LogitechHeadsets { get; set; }
        [JsonPropertyName("bluetoothAliases")] public List<RawBtAlias>? BluetoothAliases { get; set; }
    }

    private sealed class RawSteelSeries
    {
        [JsonPropertyName("canonicalKey")] public string? CanonicalKey { get; set; }
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("pids")] public List<string>? Pids { get; set; }
        [JsonPropertyName("interfaceIndex")] public int InterfaceIndex { get; set; }
        [JsonPropertyName("usagePage")] public string? UsagePage { get; set; }
        [JsonPropertyName("protocol")] public string? Protocol { get; set; }
        [JsonPropertyName("kind")] public string? Kind { get; set; }
        [JsonPropertyName("connection")] public string? Connection { get; set; }
        [JsonPropertyName("wiredFallback")] public bool WiredFallback { get; set; }
    }

    private sealed class RawLogitechHeadset
    {
        [JsonPropertyName("pid")] public string? Pid { get; set; }
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("featureIndex")] public int FeatureIndex { get; set; }
        [JsonPropertyName("fnSw")] public int FnSw { get; set; }
        [JsonPropertyName("usagePage")] public string? UsagePage { get; set; }
        [JsonPropertyName("usage")] public string? Usage { get; set; }
        [JsonPropertyName("curve")] public string? Curve { get; set; }
    }

    private sealed class RawBtAlias
    {
        [JsonPropertyName("contains")] public string? Contains { get; set; }
        [JsonPropertyName("canonicalKey")] public string? CanonicalKey { get; set; }
        [JsonPropertyName("displayName")] public string? DisplayName { get; set; }
    }
}
