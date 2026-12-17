using System.Text.Json;
using System.Text.Json.Serialization;

namespace SoGs.Core;

public sealed record ThemeCatalogEntry(
    string Id,
    string Hex,
    string GlowHex,
    string DarkGlassHex,
    IReadOnlyDictionary<string, string> Names,
    IReadOnlyDictionary<string, string> Descriptions)
{
    public string NameKey => $"theme.{Id}.name";
    public string DescKey => $"theme.{Id}.desc";

    public string ResolveName(string? lang = null)
    {
        string code = lang ?? L.CurrentLanguage;
        if (Names.TryGetValue(code, out var val) && !string.IsNullOrWhiteSpace(val)) return val;
        if (Names.TryGetValue("en", out var en) && !string.IsNullOrWhiteSpace(en)) return en;
        if (Names.TryGetValue("tr", out var tr) && !string.IsNullOrWhiteSpace(tr)) return tr;
        return Id;
    }

    public string ResolveDescription(string? lang = null)
    {
        string code = lang ?? L.CurrentLanguage;
        if (Descriptions.TryGetValue(code, out var val) && !string.IsNullOrWhiteSpace(val)) return val;
        if (Descriptions.TryGetValue("en", out var en) && !string.IsNullOrWhiteSpace(en)) return en;
        if (Descriptions.TryGetValue("tr", out var tr) && !string.IsNullOrWhiteSpace(tr)) return tr;
        return string.Empty;
    }
}

public sealed class ThemeCatalogData
{
    public int SchemaVersion { get; init; } = 1;
    public int CatalogVersion { get; init; } = 1;
    public string UpdatedUtc { get; init; } = "";
    public IReadOnlyList<ThemeCatalogEntry> Themes { get; init; } = Array.Empty<ThemeCatalogEntry>();
    public IReadOnlyDictionary<string, ThemeCatalogEntry> ThemesById { get; init; } = new Dictionary<string, ThemeCatalogEntry>(StringComparer.OrdinalIgnoreCase);

    public bool HasTheme(string? id) => !string.IsNullOrWhiteSpace(id) && ThemesById.ContainsKey(id.Trim());
}

/// <summary>
/// Strictly validated data-driven theme catalog. Loads bundled embedded themes.json
/// and overlays a newer synced remote themes.json only when schema and #RRGGBB hex codes pass validation.
/// </summary>
public static class ThemeCatalog
{
    public const int SupportedSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly object SyncLock = new();
    private static ThemeCatalogData? _bundled;
    private static ThemeCatalogData? _current;

    public static ThemeCatalogData Bundled
    {
        get
        {
            lock (SyncLock)
            {
                return _bundled ??= LoadBundled();
            }
        }
    }

    public static ThemeCatalogData Current
    {
        get
        {
            lock (SyncLock)
            {
                return _current ??= LoadEffectiveLocked();
            }
        }
    }

    public static event Action<ThemeCatalogData>? Reloaded;

    public static bool ReloadFromDisk(string? cacheFilePath = null)
    {
        ThemeCatalogData updated;
        bool changed;
        lock (SyncLock)
        {
            var prev = _current;
            updated = LoadEffectiveLocked(cacheFilePath);
            _current = updated;
            changed = prev is null
                      || prev.CatalogVersion != updated.CatalogVersion
                      || prev.Themes.Count != updated.Themes.Count;
        }
        if (changed) Reloaded?.Invoke(updated);
        return changed;
    }

    public static bool TryParseAndValidate(string json, out ThemeCatalogData? data, out string? error)
    {
        data = null;
        error = null;
        if (string.IsNullOrWhiteSpace(json))
        {
            error = "Empty themes catalog JSON.";
            return false;
        }

        RawThemeCatalog? raw;
        try
        {
            raw = JsonSerializer.Deserialize<RawThemeCatalog>(json, JsonOptions);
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

        if (raw.Themes is null || raw.Themes.Count == 0)
        {
            error = "Theme catalog contains zero themes.";
            return false;
        }

        var list = new List<ThemeCatalogEntry>();
        var byId = new Dictionary<string, ThemeCatalogEntry>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in raw.Themes)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Id)) continue;
            string id = item.Id.Trim().ToLowerInvariant();
            if (id is "windows" or "custom" || id.Length > 32 || !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            {
                error = $"Invalid theme id '{item.Id}'.";
                return false;
            }
            if (!IsValidHex(item.Hex) || !IsValidHex(item.GlowHex))
            {
                error = $"Invalid hex color for theme '{id}'.";
                return false;
            }

            string darkGlass = IsValidHex(item.DarkGlassHex) ? item.DarkGlassHex!.Trim().ToUpperInvariant() : "#141216";

            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (item.Names is not null)
            {
                foreach (var (lang, text) in item.Names)
                {
                    if (!string.IsNullOrWhiteSpace(lang) && !string.IsNullOrWhiteSpace(text))
                        names[lang.Trim().ToLowerInvariant()] = text.Trim();
                }
            }
            if (names.Count == 0)
            {
                error = $"Theme '{id}' has no localized names.";
                return false;
            }

            var descs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (item.Descriptions is not null)
            {
                foreach (var (lang, text) in item.Descriptions)
                {
                    if (!string.IsNullOrWhiteSpace(lang) && !string.IsNullOrWhiteSpace(text))
                        descs[lang.Trim().ToLowerInvariant()] = text.Trim();
                }
            }

            var entry = new ThemeCatalogEntry(
                id,
                item.Hex!.Trim().ToUpperInvariant(),
                item.GlowHex!.Trim().ToUpperInvariant(),
                darkGlass,
                names,
                descs);

            if (!byId.ContainsKey(id))
                list.Add(entry);
            byId[id] = entry;
        }

        if (list.Count == 0)
        {
            error = "No valid themes parsed.";
            return false;
        }

        data = new ThemeCatalogData
        {
            SchemaVersion = raw.SchemaVersion,
            CatalogVersion = raw.CatalogVersion,
            UpdatedUtc = raw.UpdatedUtc ?? "",
            Themes = list,
            ThemesById = byId,
        };
        return true;
    }

    private static bool IsValidHex(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return false;
        string s = hex.Trim();
        return s.Length == 7 && s[0] == '#' && s[1..].All(Uri.IsHexDigit);
    }

    private static ThemeCatalogData LoadEffectiveLocked(string? cacheFilePath = null)
    {
        var bundled = _bundled ??= LoadBundled();
        string path = cacheFilePath ?? AppPaths.ThemesCacheFile;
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
            Log.Error("ThemeCatalog.LoadCache", ex);
        }
        return bundled;
    }

    private static ThemeCatalogData LoadBundled()
    {
        try
        {
            var asm = typeof(ThemeCatalog).Assembly;
            using var stream = asm.GetManifestResourceStream("SoGs.themes.json");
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
            Log.Error("ThemeCatalog.LoadBundled", ex);
        }

        return new ThemeCatalogData();
    }

    private sealed class RawThemeCatalog
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; }
        [JsonPropertyName("catalogVersion")] public int CatalogVersion { get; set; }
        [JsonPropertyName("updatedUtc")] public string? UpdatedUtc { get; set; }
        [JsonPropertyName("themes")] public List<RawThemeItem>? Themes { get; set; }
    }

    private sealed class RawThemeItem
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("hex")] public string? Hex { get; set; }
        [JsonPropertyName("glowHex")] public string? GlowHex { get; set; }
        [JsonPropertyName("darkGlassHex")] public string? DarkGlassHex { get; set; }
        [JsonPropertyName("names")] public Dictionary<string, string>? Names { get; set; }
        [JsonPropertyName("descriptions")] public Dictionary<string, string>? Descriptions { get; set; }
    }
}
