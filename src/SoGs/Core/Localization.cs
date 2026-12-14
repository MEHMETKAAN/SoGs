using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SoGs.Core;

public sealed record LocaleEntry(
    string Code,
    string NativeName,
    bool PercentPrefix,
    IReadOnlyDictionary<string, string> Strings);

public sealed class LocaleCatalogData
{
    public int SchemaVersion { get; init; } = 1;
    public int CatalogVersion { get; init; } = 1;
    public string UpdatedUtc { get; init; } = "";
    public IReadOnlyList<LocaleEntry> Languages { get; init; } = Array.Empty<LocaleEntry>();
    public IReadOnlyDictionary<string, LocaleEntry> LanguagesByCode { get; init; } =
        new Dictionary<string, LocaleEntry>(StringComparer.OrdinalIgnoreCase);

    public bool HasLanguage(string? code) =>
        !string.IsNullOrWhiteSpace(code) && LanguagesByCode.ContainsKey(code.Trim());
}

/// <summary>
/// Strictly validated data-driven localization catalog.
/// Loads embedded locales.json (TR + EN) and overlays a newer synced locales.json from %LOCALAPPDATA%\SoGs\locales.json
/// so new translations or community languages arrive silently without shipping a new executable.
/// </summary>
public static class L
{
    public const int SupportedSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly object SyncLock = new();
    private static LocaleCatalogData? _bundled;
    private static LocaleCatalogData? _current;
    private static string _requestedSetting = "auto";
    private static string _active = Resolve("auto");

    public static LocaleCatalogData Bundled
    {
        get
        {
            lock (SyncLock)
            {
                return _bundled ??= LoadBundled();
            }
        }
    }

    public static LocaleCatalogData Current
    {
        get
        {
            lock (SyncLock)
            {
                return _current ??= LoadEffectiveLocked();
            }
        }
    }

    public static int CatalogVersion => Current.CatalogVersion;
    public static IReadOnlyList<LocaleEntry> AvailableLanguages => Current.Languages;
    public static string CurrentLanguage => _active;

    public static event Action<LocaleCatalogData>? Reloaded;

    public static bool HasLanguage(string? code) => Current.HasLanguage(code);

    public static void SetLanguage(string? code)
    {
        _requestedSetting = string.IsNullOrWhiteSpace(code) ? "auto" : code.Trim().ToLowerInvariant();
        _active = Resolve(_requestedSetting);
    }

    public static string Resolve(string? code)
    {
        var catalog = Current;
        if (!string.IsNullOrWhiteSpace(code) && !string.Equals(code, "auto", StringComparison.OrdinalIgnoreCase))
        {
            string norm = code.Trim().ToLowerInvariant();
            if (catalog.LanguagesByCode.TryGetValue(norm, out var explicitEntry))
                return explicitEntry.Code;
        }

        string osCode = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
        if (catalog.LanguagesByCode.TryGetValue(osCode, out var osEntry))
            return osEntry.Code;

        if (catalog.LanguagesByCode.ContainsKey("en")) return "en";
        if (catalog.LanguagesByCode.ContainsKey("tr")) return "tr";
        return catalog.Languages.Count > 0 ? catalog.Languages[0].Code : "en";
    }

    public static bool ReloadFromDisk(string? cacheFilePath = null)
    {
        LocaleCatalogData updated;
        bool changed;
        lock (SyncLock)
        {
            var prev = _current;
            updated = LoadEffectiveLocked(cacheFilePath);
            _current = updated;
            _active = ResolveLocked(updated, _requestedSetting);
            changed = prev is null
                      || prev.CatalogVersion != updated.CatalogVersion
                      || prev.Languages.Count != updated.Languages.Count;
        }
        if (changed) Reloaded?.Invoke(updated);
        return changed;
    }

    private static string ResolveLocked(LocaleCatalogData catalog, string? code)
    {
        if (!string.IsNullOrWhiteSpace(code) && !string.Equals(code, "auto", StringComparison.OrdinalIgnoreCase))
        {
            string norm = code.Trim().ToLowerInvariant();
            if (catalog.LanguagesByCode.TryGetValue(norm, out var explicitEntry))
                return explicitEntry.Code;
        }
        string osCode = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
        if (catalog.LanguagesByCode.TryGetValue(osCode, out var osEntry))
            return osEntry.Code;
        if (catalog.LanguagesByCode.ContainsKey("en")) return "en";
        if (catalog.LanguagesByCode.ContainsKey("tr")) return "tr";
        return catalog.Languages.Count > 0 ? catalog.Languages[0].Code : "en";
    }

    public static string T(string key)
    {
        var catalog = Current;
        if (catalog.LanguagesByCode.TryGetValue(_active, out var entry)
            && entry.Strings.TryGetValue(key, out var val))
            return val;

        if (catalog.LanguagesByCode.TryGetValue("en", out var en)
            && en.Strings.TryGetValue(key, out var enVal))
            return enVal;

        if (catalog.LanguagesByCode.TryGetValue("tr", out var tr)
            && tr.Strings.TryGetValue(key, out var trVal))
            return trVal;

        return key;
    }

    public static string F(string key, params object[] args)
    {
        string template = T(key);
        try
        {
            return string.Format(CultureInfo.CurrentCulture, template, args);
        }
        catch (FormatException)
        {
            // Defensive guard: a malformed format specifier in a community translation must never crash the app.
            if (Current.LanguagesByCode.TryGetValue("en", out var en)
                && en.Strings.TryGetValue(key, out var fallback))
            {
                try { return string.Format(CultureInfo.CurrentCulture, fallback, args); }
                catch (FormatException) { }
            }
            return template;
        }
    }

    public static IReadOnlyDictionary<string, string> AllKeys(string lang)
    {
        var catalog = Current;
        if (catalog.LanguagesByCode.TryGetValue(lang ?? "", out var entry))
            return entry.Strings;
        if (catalog.LanguagesByCode.TryGetValue("en", out var en))
            return en.Strings;
        return new Dictionary<string, string>(StringComparer.Ordinal);
    }

    public static string FormatPercent(int pct)
    {
        bool prefix = Current.LanguagesByCode.TryGetValue(_active, out var entry)
            ? entry.PercentPrefix
            : string.Equals(_active, "tr", StringComparison.OrdinalIgnoreCase);
        return prefix ? $"%{pct}" : $"{pct}%";
    }

    public static string FormatEta(EtaResult eta)
    {
        int totalMins = Math.Max(1, (int)Math.Round(eta.Remaining.TotalMinutes));
        string dur;
        if (totalMins >= 360)
        {
            // 6+ hours: show clean whole hours (avoid false minute-level precision like "~36 sa 18 dk").
            dur = F("eta.h", (int)Math.Round(totalMins / 60.0));
        }
        else if (totalMins >= 60)
        {
            // 1..5 hours: round to clean 5-minute steps, omit minutes if near whole hour.
            int rounded = (int)(Math.Round(totalMins / 5.0) * 5);
            int h = rounded / 60;
            int m = rounded % 60;
            dur = m >= 10 ? F("eta.hm", h, m) : F("eta.h", (int)Math.Round(rounded / 60.0));
        }
        else
        {
            dur = F("eta.m", totalMins);
        }
        return eta.IsCharging ? F("eta.toFull", dur) : F("eta.left", dur);
    }

    public static string FormatAge(TimeSpan age)
    {
        if (age.TotalMinutes < 1) return T("age.justNow");
        if (age.TotalMinutes < 60) return F("age.minsAgo", (int)age.TotalMinutes);
        if (age.TotalHours < 24) return F("age.hoursAgo", (int)age.TotalHours);
        return F("age.daysAgo", (int)age.TotalDays);
    }

    public static string ConnectionLabel(ConnectionKind c) => c switch
    {
        ConnectionKind.Dongle => T("conn.dongle"),
        ConnectionKind.Bluetooth => T("conn.bluetooth"),
        ConnectionKind.Wired => T("conn.wired"),
        _ => T("conn.unknown"),
    };

    public static string CoarseLabel(CoarseLevel level) => level switch
    {
        CoarseLevel.Empty => T("coarse.empty"),
        CoarseLevel.Low => T("coarse.low"),
        CoarseLevel.Medium => T("coarse.medium"),
        CoarseLevel.Full => T("coarse.full"),
        _ => "—",
    };

    public static bool TryParseAndValidate(string json, out LocaleCatalogData? data, out string? error)
    {
        data = null;
        error = null;
        if (string.IsNullOrWhiteSpace(json))
        {
            error = "Empty locales catalog JSON.";
            return false;
        }

        RawLocaleCatalog? raw;
        try
        {
            raw = JsonSerializer.Deserialize<RawLocaleCatalog>(json, JsonOptions);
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

        if (raw.Languages is null || raw.Languages.Count == 0)
        {
            error = "Locales catalog contains zero languages.";
            return false;
        }

        var list = new List<LocaleEntry>();
        var byCode = new Dictionary<string, LocaleEntry>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in raw.Languages)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Code) || string.IsNullOrWhiteSpace(item.NativeName))
            {
                error = "Language entry missing code or nativeName.";
                return false;
            }

            string code = item.Code.Trim().ToLowerInvariant();
            if (code == "auto" || code.Length < 2 || code.Length > 10 || !code.All(c => char.IsAsciiLetter(c) || c == '-'))
            {
                error = $"Invalid language code '{item.Code}'.";
                return false;
            }

            if (item.Strings is null || item.Strings.Count < 10)
            {
                error = $"Language '{code}' has too few strings.";
                return false;
            }

            var strings = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (k, v) in item.Strings)
            {
                if (!string.IsNullOrWhiteSpace(k) && v is not null)
                    strings[k.Trim()] = v;
            }

            if (!strings.ContainsKey("app.name") || !strings.ContainsKey("action.refresh"))
            {
                error = $"Language '{code}' is missing required core keys.";
                return false;
            }

            var entry = new LocaleEntry(code, item.NativeName.Trim(), item.PercentPrefix, strings);
            if (!byCode.ContainsKey(code))
                list.Add(entry);
            byCode[code] = entry;
        }

        if (!byCode.ContainsKey("tr") || !byCode.ContainsKey("en"))
        {
            error = "Locales catalog must include at least 'tr' and 'en'.";
            return false;
        }

        data = new LocaleCatalogData
        {
            SchemaVersion = raw.SchemaVersion,
            CatalogVersion = raw.CatalogVersion,
            UpdatedUtc = raw.UpdatedUtc ?? "",
            Languages = list,
            LanguagesByCode = byCode,
        };
        return true;
    }

    private static LocaleCatalogData LoadEffectiveLocked(string? cacheFilePath = null)
    {
        var bundled = _bundled ??= LoadBundled();
        string path = cacheFilePath ?? AppPaths.LocalesCacheFile;
        try
        {
            if (File.Exists(path))
            {
                string json = File.ReadAllText(path);
                if (TryParseAndValidate(json, out var cached, out _)
                    && cached is not null
                    && cached.CatalogVersion >= bundled.CatalogVersion)
                {
                    return MergeOverBundled(bundled, cached);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("Localization.LoadCache", ex);
        }
        return bundled;
    }

    private static LocaleCatalogData MergeOverBundled(LocaleCatalogData bundled, LocaleCatalogData remote)
    {
        // Keep bundled keys as safety net so an older/partial remote language can never lose new bundled keys.
        var mergedList = new List<LocaleEntry>();
        var mergedByCode = new Dictionary<string, LocaleEntry>(StringComparer.OrdinalIgnoreCase);

        foreach (var remLang in remote.Languages)
        {
            var dict = new Dictionary<string, string>(StringComparer.Ordinal);
            if (bundled.LanguagesByCode.TryGetValue(remLang.Code, out var baseLang))
            {
                foreach (var (k, v) in baseLang.Strings) dict[k] = v;
            }
            foreach (var (k, v) in remLang.Strings) dict[k] = v;

            var merged = remLang with { Strings = dict };
            mergedList.Add(merged);
            mergedByCode[merged.Code] = merged;
        }

        foreach (var baseLang in bundled.Languages)
        {
            if (!mergedByCode.ContainsKey(baseLang.Code))
            {
                mergedList.Add(baseLang);
                mergedByCode[baseLang.Code] = baseLang;
            }
        }

        return new LocaleCatalogData
        {
            SchemaVersion = remote.SchemaVersion,
            CatalogVersion = remote.CatalogVersion,
            UpdatedUtc = remote.UpdatedUtc,
            Languages = mergedList,
            LanguagesByCode = mergedByCode,
        };
    }

    private static LocaleCatalogData LoadBundled()
    {
        try
        {
            var asm = typeof(L).Assembly;
            using var stream = asm.GetManifestResourceStream("SoGs.locales.json");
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
            Log.Error("Localization.LoadBundled", ex);
        }

        return new LocaleCatalogData();
    }

    private sealed class RawLocaleCatalog
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; }
        [JsonPropertyName("catalogVersion")] public int CatalogVersion { get; set; }
        [JsonPropertyName("updatedUtc")] public string? UpdatedUtc { get; set; }
        [JsonPropertyName("languages")] public List<RawLocaleItem>? Languages { get; set; }
    }

    private sealed class RawLocaleItem
    {
        [JsonPropertyName("code")] public string? Code { get; set; }
        [JsonPropertyName("nativeName")] public string? NativeName { get; set; }
        [JsonPropertyName("percentPrefix")] public bool PercentPrefix { get; set; }
        [JsonPropertyName("strings")] public Dictionary<string, string>? Strings { get; set; }
    }
}
