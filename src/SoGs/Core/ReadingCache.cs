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

    [JsonPropertyName("entries")]
    public Dictionary<string, CachedDevice> Entries { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public void Update(MergedDevice device)
    {
        if (!device.IsConnected || device.IsStaleCache || !device.Reading.HasLevel) return;
        Entries[device.CanonicalKey] = new CachedDevice(
            device.CanonicalKey,
            device.DefaultName,
            device.HardwareId,
            device.Kind,
            device.Reading.Percent,
            device.Reading.Coarse,
            device.Reading.Connection,
            device.Reading.ReadUtc);
    }

    public static ReadingCache Load(string? path = null)
    {
        string target = path ?? AppPaths.CacheFile;
        try
        {
            if (File.Exists(target))
            {
                var loaded = JsonSerializer.Deserialize<ReadingCache>(File.ReadAllText(target), JsonOptions);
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
            AppPaths.WriteAtomic(target, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception ex)
        {
            Log.Error("ReadingCache.Save", ex);
        }
    }
}
