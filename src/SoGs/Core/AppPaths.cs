using System.Reflection;
using System.Text;

namespace SoGs.Core;

public static class AppPaths
{
    public const string AppVersion = "1.3.0";
    public const string RepoUrl = "https://github.com/MEHMETKAAN/SoGs";
    public const string ReleasesUrl = "https://github.com/MEHMETKAAN/SoGs/releases";
    public const string IssuesUrl = "https://github.com/MEHMETKAAN/SoGs/issues";
    public const string NewDeviceIssueUrl = "https://github.com/MEHMETKAAN/SoGs/issues/new?template=new-device.yml";
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/MEHMETKAAN/SoGs/releases/latest";
    public const string RemoteCatalogUrl = "https://raw.githubusercontent.com/MEHMETKAAN/SoGs/main/devices.json";
    public const string RemoteLocalesUrl = "https://raw.githubusercontent.com/MEHMETKAAN/SoGs/main/locales.json";
    public const string RemoteThemesUrl = "https://raw.githubusercontent.com/MEHMETKAAN/SoGs/main/themes.json";

    // Optional secondary contact email for users without a GitHub account (empty hides direct email links cleanly).
    public const string ContactEmail = "sogs.app@gmail.com";

    public static string CurrentEdition { get; } = ResolveEdition();

    private static string ResolveEdition()
    {
        var meta = typeof(AppPaths).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => string.Equals(a.Key, "SoGsEdition", StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(meta?.Value))
            return meta.Value;
        // Fallback detection: self-contained single-file apps bundle coreclr/wpfgfx next to extract dir.
        return File.Exists(Path.Combine(AppContext.BaseDirectory, "coreclr.dll")) ? "Portable" : "Lightweight";
    }

    public static string DataDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SoGs");

    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string CacheFile => Path.Combine(DataDir, "cache.json");
    public static string HistoryFile => Path.Combine(DataDir, "history.json");
    public static string CatalogCacheFile => Path.Combine(DataDir, "devices.json");
    public static string LocalesCacheFile => Path.Combine(DataDir, "locales.json");
    public static string ThemesCacheFile => Path.Combine(DataDir, "themes.json");
    public static string LogFile => Path.Combine(DataDir, "sogs.log");
    public static string ReportsDir => Path.Combine(DataDir, "reports");
    public static string UpdatesDir => Path.Combine(DataDir, "updates");
    public static string PendingUpdateFile => Path.Combine(UpdatesDir, "pending-update.json");

    public static void EnsureDir(string? path = null)
    {
        string dir = string.IsNullOrEmpty(path) ? DataDir : (Path.GetDirectoryName(path) ?? DataDir);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
    }

    public static void WriteAtomic(string path, string content)
    {
        EnsureDir(path);
        string tmp = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        File.WriteAllText(tmp, content, new UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
    }
}

public static class Log
{
    private const long MaxLogBytes = 256 * 1024;
    private static readonly object Sync = new();

    public static void Write(string message)
    {
        lock (Sync)
        {
            try
            {
                AppPaths.EnsureDir();
                RotateIfNeeded();
                string line = $"[{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}] {Sanitize(message)}{Environment.NewLine}";
                File.AppendAllText(AppPaths.LogFile, line, new UTF8Encoding(false));
            }
            catch
            {
                // Logging must never crash the application.
            }
        }
    }

    public static void Error(string context, Exception ex) =>
        Write($"ERROR [{context}] {ex.GetType().Name}: {ex.Message}");

    internal static string Sanitize(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        string clean = text;
        string user = Environment.UserName;
        string machine = Environment.MachineName;
        if (!string.IsNullOrWhiteSpace(user) && user.Length >= 3)
            clean = clean.Replace(user, "<user>", StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(machine) && machine.Length >= 3)
            clean = clean.Replace(machine, "<pc>", StringComparison.OrdinalIgnoreCase);
        return clean;
    }

    private static void RotateIfNeeded()
    {
        if (!File.Exists(AppPaths.LogFile)) return;
        var fi = new FileInfo(AppPaths.LogFile);
        if (fi.Length < MaxLogBytes) return;
        string backup = AppPaths.LogFile + ".old";
        File.Move(AppPaths.LogFile, backup, overwrite: true);
    }
}
