using System.Text.Json;
using System.Text.Json.Serialization;

namespace SoGs.Core;

public sealed record CachedDevice(
    [property: JsonPropertyName("canonicalKey")] string CanonicalKey,
    [property: JsonPropertyName("defaultName")] string DefaultName,
    [property: JsonPropertyName("hardwareId")] string HardwareId,
    [property: JsonPropertyName("kind")] DeviceKind Kind,
    [property: JsonPropertyName("percent")] int? Percent,
    [property: JsonPropertyName("coarse")] CoarseLevel? Coarse,
    [property: JsonPropertyName("connection")] ConnectionKind Connection,
    [property: JsonPropertyName("lastSeenUtc")] DateTime LastSeenUtc);

public sealed class ReadingCache
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly object _sync = new();

    [JsonPropertyName("entries")]
    public Dictionary<string, CachedDevice> Entries { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Updates cached device snapshot and returns true only when persistent state meaningfully changed
    /// (preventing unnecessary disk rewrites every 15s when values are unchanged).
    /// </summary>
    public bool Update(MergedDevice device)
    {
        if (!device.IsConnected || device.IsStaleCache || !device.Reading.HasLevel) return false;
        var next = new CachedDevice(
            device.CanonicalKey,
            device.DefaultName,
            device.HardwareId,
            device.Kind,
            device.Reading.Percent,
            device.Reading.Coarse,
            device.Reading.Connection,
            device.Reading.ReadUtc);

        lock (_sync)
        {
            if (Entries.TryGetValue(device.CanonicalKey, out var prev)
                && string.Equals(prev.DefaultName, next.DefaultName, StringComparison.Ordinal)
                && string.Equals(prev.HardwareId, next.HardwareId, StringComparison.OrdinalIgnoreCase)
                && prev.Kind == next.Kind
                && prev.Percent == next.Percent
                && prev.Coarse == next.Coarse
                && prev.Connection == next.Connection
                && (next.LastSeenUtc - prev.LastSeenUtc) < TimeSpan.FromMinutes(5))
            {
                return false;
            }
            Entries[device.CanonicalKey] = next;
            return true;
        }
    }

    public static ReadingCache Load(string? path = null)
    {
        string target = path ?? AppPaths.CacheFile;
        try
        {
            if (File.Exists(target))
            {
                var loaded = JsonSerializer.Deserialize<ReadingCache>(AppPaths.ReadAllTextWithRetry(target), JsonOptions);
                if (loaded?.Entries is not null)
                {
                    var clean = new Dictionary<string, CachedDevice>(StringComparer.OrdinalIgnoreCase);
                    foreach (var (k, v) in loaded.Entries)
                    {
                        if (string.IsNullOrWhiteSpace(k) || v is null) continue;
                        string key = string.IsNullOrWhiteSpace(v.CanonicalKey) ? k : v.CanonicalKey;
                        string name = string.IsNullOrWhiteSpace(v.DefaultName) ? key : v.DefaultName.Trim();
                        string hw = v.HardwareId ?? "";
                        int? pct = v.Percent.HasValue ? Math.Clamp(v.Percent.Value, 0, 100) : null;
                        clean[k] = v with { CanonicalKey = key, DefaultName = name, HardwareId = hw, Percent = pct };
                    }
                    loaded.Entries = clean;
                    return loaded;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("ReadingCache.Load", ex);
        }
        return new ReadingCache();
    }

    public void Save(string? path = null)
    {
        string target = path ?? AppPaths.CacheFile;
        try
        {
            string json;
            lock (_sync)
                json = JsonSerializer.Serialize(this, JsonOptions);
            AppPaths.WriteAtomic(target, json);
        }
        catch (Exception ex)
        {
            Log.Error("ReadingCache.Save", ex);
        }
    }
}
