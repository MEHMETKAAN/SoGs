using System.Text.Json;
using System.Text.Json.Serialization;

namespace SoGs.Core;

public sealed record HistorySample(
    [property: JsonPropertyName("t")] DateTime TimestampUtc,
    [property: JsonPropertyName("p")] int Percent,
    [property: JsonPropertyName("c")] bool IsCharging,
    [property: JsonPropertyName("k")] ConnectionKind Connection);

public sealed class HistoryStore
{
    private const int MaxSamplesPerDevice = 320;
    private static readonly TimeSpan RetentionWindow = TimeSpan.FromHours(24);
    private static readonly TimeSpan MinDuplicateSpacing = TimeSpan.FromMinutes(5);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true,
    };

    private readonly object _sync = new();

    [JsonPropertyName("series")]
    public Dictionary<string, List<HistorySample>> Series { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public bool Record(string canonicalKey, BatteryReading reading)
    {
        if (reading.Kind != ReadingKind.Ok || !reading.Percent.HasValue) return false;

        lock (_sync)
        {
            if (!Series.TryGetValue(canonicalKey, out var list))
            {
                list = new List<HistorySample>();
                Series[canonicalKey] = list;
            }

            int pct = Math.Clamp(reading.Percent.Value, 0, 100);
            var ts = reading.ReadUtc;

            if (list.Count > 0)
            {
                var last = list[^1];
                if (ts < last.TimestampUtc)
                {
                    // Guard against backward OS clock steps (dual-boot / NTP) or ahead-of-clock BT timestamps:
                    // drop future-skewed samples instead of freezing history for up to 24 hours.
                    if ((last.TimestampUtc - ts) > TimeSpan.FromMinutes(2))
                        list.RemoveAll(s => s is null || s.TimestampUtc > ts);
                    else
                        return false;
                }

                if (list.Count > 0)
                {
                    last = list[^1];
                    bool sameState = last.Percent == pct
                                     && last.IsCharging == reading.IsCharging
                                     && last.Connection == reading.Connection;
                    if (sameState && (ts - last.TimestampUtc) < MinDuplicateSpacing)
                        return false;
                }
            }

            list.Add(new HistorySample(ts, pct, reading.IsCharging, reading.Connection));
            PruneList(list, ts);
            return true;
        }
    }

    public IReadOnlyList<HistorySample> GetLast24Hours(string canonicalKey, DateTime nowUtc)
    {
        lock (_sync)
        {
            if (!Series.TryGetValue(canonicalKey, out var list) || list.Count == 0)
                return Array.Empty<HistorySample>();

            var cutoff = nowUtc - RetentionWindow;
            return list.Where(s => s is not null && s.TimestampUtc >= cutoff && s.TimestampUtc <= nowUtc.AddMinutes(2))
                       .OrderBy(s => s.TimestampUtc)
                       .ToList();
        }
    }

    private static void PruneList(List<HistorySample> list, DateTime nowUtc)
    {
        var cutoff = nowUtc - RetentionWindow;
        list.RemoveAll(s => s is null || s.TimestampUtc < cutoff);
        if (list.Count > MaxSamplesPerDevice)
            list.RemoveRange(0, list.Count - MaxSamplesPerDevice);
    }

    public static HistoryStore Load(string? path = null)
    {
        string target = path ?? AppPaths.HistoryFile;
        try
        {
            if (File.Exists(target))
            {
                var loaded = JsonSerializer.Deserialize<HistoryStore>(AppPaths.ReadAllTextWithRetry(target), JsonOptions);
                if (loaded?.Series is not null)
                {
                    var clean = new Dictionary<string, List<HistorySample>>(StringComparer.OrdinalIgnoreCase);
                    foreach (var (k, list) in loaded.Series)
                    {
                        if (string.IsNullOrWhiteSpace(k) || list is null) continue;
                        var sanitized = list
                            .Where(s => s is not null)
                            .Select(s => s with { Percent = Math.Clamp(s.Percent, 0, 100) })
                            .ToList();
                        if (clean.TryGetValue(k, out var existing))
                            existing.AddRange(sanitized);
                        else
                            clean[k] = sanitized;
                    }
                    foreach (var list in clean.Values)
                        list.Sort((a, b) => a.TimestampUtc.CompareTo(b.TimestampUtc));
                    loaded.Series = clean;
                    return loaded;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("HistoryStore.Load", ex);
        }
        return new HistoryStore();
    }

    public void Save(string? path = null)
    {
        string target = path ?? AppPaths.HistoryFile;
        try
        {
            string json;
            lock (_sync)
            {
                foreach (var emptyKey in Series.Where(kv => kv.Value is null || kv.Value.Count == 0).Select(kv => kv.Key).ToList())
                    Series.Remove(emptyKey);
                json = JsonSerializer.Serialize(this, JsonOptions);
            }
            AppPaths.WriteAtomic(target, json);
        }
        catch (Exception ex)
        {
            Log.Error("HistoryStore.Save", ex);
        }
    }
}
