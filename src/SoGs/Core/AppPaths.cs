using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace SoGs.Core;

public static class AppPaths
{
    public static string AppVersion { get; } = ResolveAppVersion();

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

    private static string ResolveAppVersion()
    {
        try
        {
            var asm = typeof(AppPaths).Assembly;
            string? info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(info))
            {
                int plus = info.IndexOf('+');
                string clean = (plus >= 0 ? info[..plus] : info).Trim().TrimStart('v', 'V');
                if (!string.IsNullOrWhiteSpace(clean))
                    return clean;
            }
            var v = asm.GetName().Version;
            if (v is not null && v.Major >= 1)
                return $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
        }
        catch { }
        return "1.3.2";
    }

    private static string ResolveEdition()
    {
        var meta = typeof(AppPaths).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => string.Equals(a.Key, "SoGsEdition", StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(meta?.Value))
            return meta.Value;

        // Fallback detection works for BOTH unpacked and PublishSingleFile self-contained builds:
        // framework-dependent runs load coreclr from the shared "\dotnet\shared\" host directory,
        // whereas self-contained runs bundle/extract coreclr outside "\dotnet\shared\".
        try
        {
            string rtDir = RuntimeEnvironment.GetRuntimeDirectory() ?? "";
            if (!string.IsNullOrWhiteSpace(rtDir)
                && !rtDir.Contains(@"\dotnet\shared\", StringComparison.OrdinalIgnoreCase))
            {
                return "Portable";
            }
        }
        catch { }

        return File.Exists(Path.Combine(AppContext.BaseDirectory, "coreclr.dll")) ? "Portable" : "Lightweight";
    }

    public static string DataDir { get; } = ResolveDataDir();

    private static string ResolveDataDir()
    {
        string? localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localApp))
            localApp = Environment.GetEnvironmentVariable("LOCALAPPDATA");
        if (string.IsNullOrWhiteSpace(localApp))
            localApp = Path.GetTempPath();
        return Path.Combine(localApp, "SoGs");
    }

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

    private static readonly int[] RetryDelaysMs = { 25, 60, 120, 220, 350 };

    public static string ReadAllTextWithRetry(string path)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                return sr.ReadToEnd();
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < RetryDelaysMs.Length)
            {
                Thread.Sleep(RetryDelaysMs[attempt]);
            }
        }
    }

    public static void WriteAtomic(string path, string content)
    {
        EnsureDir(path);
        string tmp = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        bool moved = false;
        try
        {
            File.WriteAllText(tmp, content, new UTF8Encoding(false));
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    File.Move(tmp, path, overwrite: true);
                    moved = true;
                    return;
                }
                catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < RetryDelaysMs.Length)
                {
                    Thread.Sleep(RetryDelaysMs[attempt]);
                }
            }
        }
        finally
        {
            if (!moved)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }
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

    public static void Error(string context, Exception ex)
    {
        var sb = new StringBuilder();
        sb.Append($"ERROR [{context}] {ex.GetType().Name}: {ex.Message}");
        if (ex.InnerException is not null)
            sb.Append($" | Inner: {ex.InnerException.GetType().Name}: {ex.InnerException.Message}");
        string? trace = ex.StackTrace;
        if (!string.IsNullOrWhiteSpace(trace))
        {
            string[] lines = trace.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int take = Math.Min(3, lines.Length);
            sb.Append(" | Stack: ");
            for (int i = 0; i < take; i++)
            {
                if (i > 0) sb.Append(" <- ");
                sb.Append(lines[i].Trim());
            }
        }
        Write(sb.ToString());
    }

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
