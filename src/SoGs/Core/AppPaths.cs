using System.Text;

namespace SoGs.Core;

public static class AppPaths
{
    public const string AppVersion = "1.1.0";
    public const string RepoUrl = "https://github.com/MEHMETKAAN/SoGs";
    public const string ReleasesUrl = "https://github.com/MEHMETKAAN/SoGs/releases";
    public const string NewDeviceIssueUrl = "https://github.com/MEHMETKAAN/SoGs/issues/new?template=new-device.yml";

    public static string DataDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SoGs");

    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string CacheFile => Path.Combine(DataDir, "cache.json");
    public static string HistoryFile => Path.Combine(DataDir, "history.json");
    public static string LogFile => Path.Combine(DataDir, "sogs.log");
    public static string ReportsDir => Path.Combine(DataDir, "reports");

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
