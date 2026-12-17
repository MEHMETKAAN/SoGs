using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SoGs.Core;

public sealed record UpdateReleaseInfo(
    string Version,
    string TagName,
    string ReleasePageUrl,
    string AssetName,
    string AssetDownloadUrl,
    long AssetSizeBytes,
    string? ChecksumsUrl);

public sealed record CatalogSyncResult(
    bool DevicesChanged,
    bool LocalesChanged,
    bool ThemesChanged)
{
    public bool AnyChanged => DevicesChanged || LocalesChanged || ThemesChanged;
}

public sealed record PendingUpdateRecord(
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("stagedExePath")] string StagedExePath,
    [property: JsonPropertyName("sha256")] string Sha256,
    [property: JsonPropertyName("stagedUtc")] DateTime StagedUtc,
    [property: JsonPropertyName("edition")] string? Edition = null);

public sealed record UpdateCheckResult(UpdateReleaseInfo? Info, bool NetworkFailed);

/// <summary>
/// Zero-dependency GitHub Releases updater & silent catalog synchronizer (devices.json, locales.json, themes.json).
/// Connects strictly to MEHMETKAAN/SoGs on GitHub, verifies SHA-256 against SHA256SUMS before staging or installing,
/// and never runs if the user disables automatic checks in Settings.
/// </summary>
public static class UpdateService
{
    private static readonly HttpClient Http = CreateClient();
    private static readonly SemaphoreSlim CatalogSyncGate = new(1, 1);
    private static readonly SemaphoreSlim DownloadGate = new(1, 1);
    private static readonly TimeSpan ReadIdleTimeout = TimeSpan.FromSeconds(30);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(25),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"SoGs/{AppPaths.AppVersion}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    internal static bool IsAllowedHost(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (!string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase)) return false;
        string host = uri.Host.ToLowerInvariant();
        return host is "api.github.com"
            or "github.com"
            or "raw.githubusercontent.com"
            or "objects.githubusercontent.com"
            or "release-assets.githubusercontent.com"
            || host.EndsWith(".githubusercontent.com", StringComparison.Ordinal);
    }

    public static bool IsNewerVersion(string latestTagOrVersion, string currentVersion)
    {
        if (!TryParseSemVer(latestTagOrVersion, out var latest)) return false;
        if (!TryParseSemVer(currentVersion, out var current)) return false;
        return latest > current;
    }

    internal static bool TryParseSemVer(string? raw, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(raw)) return false;
        string s = raw.Trim();
        if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s[1..];
        int dash = s.IndexOf('-');
        if (dash >= 0) s = s[..dash];
        return Version.TryParse(s, out var parsed) && parsed is not null && (version = parsed) is not null;
    }

    internal static UpdateReleaseInfo? ParseLatestReleaseJson(string json, string currentVersion, string edition)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("draft", out var draft) && draft.GetBoolean()) return null;
            if (root.TryGetProperty("prerelease", out var pre) && pre.GetBoolean()) return null;

            string tag = root.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? "") : "";
            if (!IsNewerVersion(tag, currentVersion)) return null;

            string ver = tag.TrimStart('v', 'V');
            string htmlUrl = root.TryGetProperty("html_url", out var urlEl) ? (urlEl.GetString() ?? AppPaths.ReleasesUrl) : AppPaths.ReleasesUrl;

            string? assetName = null;
            string? assetUrl = null;
            long assetSize = 0;
            string? checksumsUrl = null;

            bool wantPortable = string.Equals(edition, "Portable", StringComparison.OrdinalIgnoreCase);

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                string? fallbackPortableExeName = null;
                string? fallbackPortableExeUrl = null;
                long fallbackPortableExeSize = 0;

                foreach (var a in assets.EnumerateArray())
                {
                    string name = a.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? "") : "";
                    string dl = a.TryGetProperty("browser_download_url", out var dEl) ? (dEl.GetString() ?? "") : "";
                    long size = a.TryGetProperty("size", out var sEl) && sEl.TryGetInt64(out var sz) ? sz : 0;
                    if (!IsAllowedHost(dl)) continue;

                    if (name.StartsWith("SHA256SUMS", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                    {
                        checksumsUrl = dl;
                        continue;
                    }

                    if (wantPortable)
                    {
                        if (name.Contains("Portable", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                        {
                            assetName = name;
                            assetUrl = dl;
                            assetSize = size;
                        }
                        else if (name.Contains("Portable", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        {
                            fallbackPortableExeName = name;
                            fallbackPortableExeUrl = dl;
                            fallbackPortableExeSize = size;
                        }
                    }
                    else
                    {
                        if (name.Contains("Lightweight", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        {
                            assetName = name;
                            assetUrl = dl;
                            assetSize = size;
                        }
                    }
                }

                if (assetUrl is null && wantPortable && fallbackPortableExeUrl is not null)
                {
                    assetName = fallbackPortableExeName;
                    assetUrl = fallbackPortableExeUrl;
                    assetSize = fallbackPortableExeSize;
                }
            }

            if (string.IsNullOrEmpty(assetName) || string.IsNullOrEmpty(assetUrl))
                return null;

            return new UpdateReleaseInfo(ver, tag, htmlUrl, assetName, assetUrl, assetSize, checksumsUrl);
        }
        catch (Exception ex)
        {
            Log.Error("UpdateService.ParseLatestReleaseJson", ex);
            return null;
        }
    }

    internal static string? ParseExpectedSha256(string checksumsText, string targetFileName)
    {
        if (string.IsNullOrWhiteSpace(checksumsText) || string.IsNullOrWhiteSpace(targetFileName))
            return null;

        foreach (string rawLine in checksumsText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim('\uFEFF', ' ', '\t');
            if (line.Length < 66) continue;
            string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            string hash = parts[0].Trim('\uFEFF', ' ', '\t');
            string file = parts[^1].Trim().TrimStart('*');
            if (hash.Length == 64 && hash.All(Uri.IsHexDigit)
                && string.Equals(file, targetFileName, StringComparison.OrdinalIgnoreCase))
            {
                return hash.ToUpperInvariant();
            }
        }
        return null;
    }

    public static async Task<UpdateReleaseInfo?> CheckForUpdateAsync(CancellationToken ct = default) =>
        (await CheckForUpdateWithStatusAsync(ct).ConfigureAwait(false)).Info;

    public static async Task<UpdateCheckResult> CheckForUpdateWithStatusAsync(CancellationToken ct = default)
    {
        try
        {
            if (!IsAllowedHost(AppPaths.LatestReleaseApiUrl))
                return new UpdateCheckResult(null, NetworkFailed: true);
            using var resp = await Http.GetAsync(AppPaths.LatestReleaseApiUrl, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                Log.Write($"Update check HTTP {(int)resp.StatusCode}.");
                return new UpdateCheckResult(null, NetworkFailed: true);
            }
            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return new UpdateCheckResult(ParseLatestReleaseJson(json, AppPaths.AppVersion, AppPaths.CurrentEdition), NetworkFailed: false);
        }
        catch (OperationCanceledException)
        {
            return new UpdateCheckResult(null, NetworkFailed: true);
        }
        catch (Exception ex)
        {
            Log.Error("UpdateService.CheckForUpdate", ex);
            return new UpdateCheckResult(null, NetworkFailed: true);
        }
    }

    /// <summary>
    /// Silently checks raw.githubusercontent.com/MEHMETKAAN/SoGs/main/devices.json and updates the local catalog
    /// if a strictly validated newer catalogVersion is available. Never prompts or interrupts the user.
    /// </summary>
    public static async Task<bool> SyncCatalogAsync(CancellationToken ct = default)
    {
        try
        {
            if (!IsAllowedHost(AppPaths.RemoteCatalogUrl)) return false;
            using var resp = await Http.GetAsync(AppPaths.RemoteCatalogUrl, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return false;
            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!DeviceCatalog.TryParseAndValidate(json, out var parsed, out var err) || parsed is null)
            {
                Log.Write($"Catalog sync rejected: {err}");
                return false;
            }
            if (parsed.CatalogVersion <= DeviceCatalog.Current.CatalogVersion)
                return false;

            AppPaths.WriteAtomic(AppPaths.CatalogCacheFile, json);
            bool changed = DeviceCatalog.ReloadFromDisk();
            Log.Write($"Catalog synced silently to v{parsed.CatalogVersion} ({parsed.SteelSeriesByPid.Count} SteelSeries PIDs).");
            return changed;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            Log.Error("UpdateService.SyncCatalog", ex);
            return false;
        }
    }

    public static async Task<bool> SyncLocalesAsync(CancellationToken ct = default)
    {
        try
        {
            if (!IsAllowedHost(AppPaths.RemoteLocalesUrl)) return false;
            using var resp = await Http.GetAsync(AppPaths.RemoteLocalesUrl, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return false;
            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!L.TryParseAndValidate(json, out var parsed, out var err) || parsed is null)
            {
                Log.Write($"Locales sync rejected: {err}");
                return false;
            }
            if (parsed.CatalogVersion <= L.CatalogVersion)
                return false;

            AppPaths.WriteAtomic(AppPaths.LocalesCacheFile, json);
            bool changed = L.ReloadFromDisk();
            Log.Write($"Locales synced silently to v{parsed.CatalogVersion} ({parsed.Languages.Count} languages).");
            return changed;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            Log.Error("UpdateService.SyncLocales", ex);
            return false;
        }
    }

    public static async Task<bool> SyncThemesAsync(CancellationToken ct = default)
    {
        try
        {
            if (!IsAllowedHost(AppPaths.RemoteThemesUrl)) return false;
            using var resp = await Http.GetAsync(AppPaths.RemoteThemesUrl, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return false;
            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!ThemeCatalog.TryParseAndValidate(json, out var parsed, out var err) || parsed is null)
            {
                Log.Write($"Themes sync rejected: {err}");
                return false;
            }
            if (parsed.CatalogVersion <= ThemeCatalog.Current.CatalogVersion)
                return false;

            AppPaths.WriteAtomic(AppPaths.ThemesCacheFile, json);
            bool changed = ThemeCatalog.ReloadFromDisk();
            Log.Write($"Themes synced silently to v{parsed.CatalogVersion} ({parsed.Themes.Count} themes).");
            return changed;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            Log.Error("UpdateService.SyncThemes", ex);
            return false;
        }
    }

    public static async Task<CatalogSyncResult> SyncAllCatalogsAsync(CancellationToken ct = default)
    {
        await CatalogSyncGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var devTask = SyncCatalogAsync(ct);
            var locTask = SyncLocalesAsync(ct);
            var thmTask = SyncThemesAsync(ct);
            await Task.WhenAll(devTask, locTask, thmTask).ConfigureAwait(false);
            return new CatalogSyncResult(devTask.Result, locTask.Result, thmTask.Result);
        }
        finally
        {
            CatalogSyncGate.Release();
        }
    }

    internal static string ComputeFileSha256(string filePath)
    {
        using var fs = File.OpenRead(filePath);
        return Convert.ToHexString(SHA256.HashData(fs));
    }

    internal static PendingUpdateRecord? ReadPendingUpdate(string? pendingFilePath = null)
    {
        string path = pendingFilePath ?? AppPaths.PendingUpdateFile;
        try
        {
            if (!File.Exists(path)) return null;
            var rec = JsonSerializer.Deserialize<PendingUpdateRecord>(AppPaths.ReadAllTextWithRetry(path));
            if (rec is null
                || string.IsNullOrWhiteSpace(rec.Version)
                || string.IsNullOrWhiteSpace(rec.StagedExePath)
                || string.IsNullOrWhiteSpace(rec.Sha256)
                || rec.Sha256.Length != 64
                || !rec.Sha256.All(Uri.IsHexDigit))
            {
                return null;
            }
            return rec;
        }
        catch (Exception ex)
        {
            Log.Error("UpdateService.ReadPending", ex);
            return null;
        }
    }

    internal static void WritePendingUpdate(PendingUpdateRecord record, string? pendingFilePath = null)
    {
        string path = pendingFilePath ?? AppPaths.PendingUpdateFile;
        string json = JsonSerializer.Serialize(record, new JsonSerializerOptions { WriteIndented = true });
        AppPaths.WriteAtomic(path, json);
    }

    public static void ClearPendingUpdate(string? pendingFilePath = null, bool deleteStagedFile = false)
    {
        string path = pendingFilePath ?? AppPaths.PendingUpdateFile;
        try
        {
            if (deleteStagedFile)
            {
                var rec = ReadPendingUpdate(path);
                if (rec is not null && IsInsideDirectory(rec.StagedExePath, Path.GetDirectoryName(path) ?? AppPaths.UpdatesDir))
                {
                    try { if (File.Exists(rec.StagedExePath)) File.Delete(rec.StagedExePath); } catch { }
                }
            }
            if (File.Exists(path)) File.Delete(path);
        }
        catch { }
    }

    private static bool IsInsideDirectory(string filePath, string dirPath)
    {
        try
        {
            string fullFile = Path.GetFullPath(filePath);
            string fullDir = Path.GetFullPath(dirPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                             + Path.DirectorySeparatorChar;
            return fullFile.StartsWith(fullDir, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static string? GetReadyStagedExeIfMatches(UpdateReleaseInfo info, string? pendingFilePath = null)
    {
        string path = pendingFilePath ?? AppPaths.PendingUpdateFile;
        var rec = ReadPendingUpdate(path);
        if (rec is null) return null;
        if (!string.Equals(rec.Version, info.Version, StringComparison.OrdinalIgnoreCase)) return null;
        if (!string.IsNullOrWhiteSpace(rec.Edition)
            && !string.Equals(rec.Edition, AppPaths.CurrentEdition, StringComparison.OrdinalIgnoreCase))
            return null;
        string expectedDir = Path.GetDirectoryName(path) ?? AppPaths.UpdatesDir;
        if (!IsInsideDirectory(rec.StagedExePath, expectedDir) || !File.Exists(rec.StagedExePath)) return null;
        try
        {
            string actual = ComputeFileSha256(rec.StagedExePath);
            if (!string.Equals(actual, rec.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                ClearPendingUpdate(path, deleteStagedFile: true);
                return null;
            }
            return rec.StagedExePath;
        }
        catch
        {
            return null;
        }
    }

    public static async Task<(bool Ok, string? StagedExePath, string? ErrorMessage)> StageUpdateForNextLaunchAsync(
        UpdateReleaseInfo info,
        CancellationToken ct = default)
    {
        string? existing = GetReadyStagedExeIfMatches(info);
        if (!string.IsNullOrEmpty(existing))
            return (true, existing, null);

        var (ok, stagedExe, err) = await DownloadAndVerifyUpdateAsync(info, progress: null, ct).ConfigureAwait(false);
        if (!ok || string.IsNullOrEmpty(stagedExe))
            return (false, null, err);

        try
        {
            string exeSha = ComputeFileSha256(stagedExe);
            WritePendingUpdate(new PendingUpdateRecord(info.Version, stagedExe, exeSha, DateTime.UtcNow, AppPaths.CurrentEdition));
            Log.Write($"Staged v{info.Version} ({AppPaths.CurrentEdition}) silently for next launch (SHA-256 verified).");
            return (true, stagedExe, null);
        }
        catch (Exception ex)
        {
            Log.Error("UpdateService.StageForNextLaunch", ex);
            return (false, null, ex.Message);
        }
    }

    /// <summary>
    /// Called at the very start of app launch before creating windows.
    /// If a previously staged update is newer, matches the running edition, and passes SHA-256 verification,
    /// clears the pending marker (to avoid any restart loop) and launches the self-replace helper immediately.
    /// </summary>
    public static bool TryApplyPendingUpdateOnStartup(
        string? pendingFilePath = null,
        string? currentVersion = null,
        Func<string, bool>? launcher = null,
        string? currentEdition = null)
    {
        string path = pendingFilePath ?? AppPaths.PendingUpdateFile;
        var rec = ReadPendingUpdate(path);
        if (rec is null)
        {
            // Clean up corrupt/unreadable marker if present.
            if (File.Exists(path)) ClearPendingUpdate(path, deleteStagedFile: false);
            return false;
        }

        string runningVer = currentVersion ?? AppPaths.AppVersion;
        if (!IsNewerVersion(rec.Version, runningVer))
        {
            ClearPendingUpdate(path, deleteStagedFile: true);
            return false;
        }

        string runningEd = currentEdition ?? AppPaths.CurrentEdition;
        if (!string.IsNullOrWhiteSpace(rec.Edition)
            && !string.Equals(rec.Edition, runningEd, StringComparison.OrdinalIgnoreCase))
        {
            Log.Write($"Skipping pending staged update for edition '{rec.Edition}' while running '{runningEd}'.");
            return false;
        }

        string expectedDir = Path.GetDirectoryName(path) ?? AppPaths.UpdatesDir;
        if (!IsInsideDirectory(rec.StagedExePath, expectedDir) || !File.Exists(rec.StagedExePath))
        {
            ClearPendingUpdate(path, deleteStagedFile: false);
            return false;
        }

        try
        {
            string actual = ComputeFileSha256(rec.StagedExePath);
            if (!string.Equals(actual, rec.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                Log.Write("Pending staged update failed SHA-256 check on startup; discarding.");
                ClearPendingUpdate(path, deleteStagedFile: true);
                return false;
            }
        }
        catch
        {
            ClearPendingUpdate(path, deleteStagedFile: false);
            return false;
        }

        // Remove marker before launching replacement script so a failed copy can never loop infinitely.
        ClearPendingUpdate(path, deleteStagedFile: false);
        Log.Write($"Applying staged update v{rec.Version} on startup.");
        return (launcher ?? LaunchSelfReplaceAndRestart)(rec.StagedExePath);
    }

    public static async Task<(bool Ok, string? StagedExePath, string? ErrorMessage)> DownloadAndVerifyUpdateAsync(
        UpdateReleaseInfo info,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        if (!IsAllowedHost(info.AssetDownloadUrl) || string.IsNullOrEmpty(info.ChecksumsUrl) || !IsAllowedHost(info.ChecksumsUrl))
            return (false, null, "Update missing verified GitHub SHA256SUMS.");

        await DownloadGate.WaitAsync(ct).ConfigureAwait(false);
        string? downloadPath = null;
        try
        {
            AppPaths.EnsureDir(Path.Combine(AppPaths.UpdatesDir, "x"));

            // 1. Download SHA256SUMS first (mandatory cryptographic verification).
            string sumsText = await Http.GetStringAsync(info.ChecksumsUrl, ct).ConfigureAwait(false);
            string? expectedHash = ParseExpectedSha256(sumsText, info.AssetName);
            if (string.IsNullOrEmpty(expectedHash))
                return (false, null, "SHA-256 entry not found for release asset.");

            // 2. Download asset with per-read idle timeout and unique filename to prevent collisions.
            downloadPath = Path.Combine(AppPaths.UpdatesDir, $"{info.AssetName}.{Guid.NewGuid().ToString("N")[..8]}.dl");
            using (var resp = await Http.GetAsync(info.AssetDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? info.AssetSizeBytes;
                await using var net = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var fs = File.Create(downloadPath);
                var buf = new byte[65536];
                long readTotal = 0;
                int lastPct = -1;
                while (true)
                {
                    using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    readCts.CancelAfter(ReadIdleTimeout);
                    int read = await net.ReadAsync(buf, readCts.Token).ConfigureAwait(false);
                    if (read <= 0) break;
                    await fs.WriteAsync(buf.AsMemory(0, read), ct).ConfigureAwait(false);
                    readTotal += read;
                    if (total > 0)
                    {
                        int pct = (int)Math.Clamp(readTotal * 100 / total, 0, 100);
                        if (pct != lastPct)
                        {
                            lastPct = pct;
                            progress?.Report(pct);
                        }
                    }
                }
            }

            // 3. Strictly verify SHA-256 before extracting or touching the running binary.
            string actualHash;
            await using (var verifyStream = File.OpenRead(downloadPath))
            {
                byte[] digest = await SHA256.HashDataAsync(verifyStream, ct).ConfigureAwait(false);
                actualHash = Convert.ToHexString(digest);
            }

            if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                return (false, null, "SHA-256 checksum mismatch! Download aborted.");
            }

            // 4. Stage final SoGs.exe (extract from zip if Portable.zip).
            string stagedExe = Path.Combine(AppPaths.UpdatesDir, $"SoGs-{info.Version}-{AppPaths.CurrentEdition}.exe");
            if (info.AssetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using var archive = ZipFile.OpenRead(downloadPath);
                var exeEntry = archive.Entries.FirstOrDefault(e => e.Name.Equals("SoGs.exe", StringComparison.OrdinalIgnoreCase));
                if (exeEntry is null)
                    return (false, null, "SoGs.exe not found inside downloaded zip.");
                exeEntry.ExtractToFile(stagedExe, overwrite: true);
            }
            else
            {
                File.Move(downloadPath, stagedExe, overwrite: true);
                downloadPath = null;
            }

            return (true, stagedExe, null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            Log.Write("UpdateService.DownloadAndVerify timed out waiting for network stream.");
            return (false, null, "Network read timed out.");
        }
        catch (Exception ex)
        {
            Log.Error("UpdateService.DownloadAndVerify", ex);
            return (false, null, ex.Message);
        }
        finally
        {
            if (!string.IsNullOrEmpty(downloadPath))
            {
                try { if (File.Exists(downloadPath)) File.Delete(downloadPath); } catch { }
            }
            DownloadGate.Release();
        }
    }

    internal static string BuildSelfReplaceScript(int pid, string stagedExePath, string targetExePath, string scriptPath, string logFilePath)
    {
        string safeStaged = stagedExePath.Replace("'", "''");
        string safeTarget = targetExePath.Replace("'", "''");
        string safeBackup = (targetExePath + ".bak").Replace("'", "''");
        string safeScript = scriptPath.Replace("'", "''");
        string safeLog = logFilePath.Replace("'", "''");

        return
            "$ErrorActionPreference = 'Stop'\r\n" +
            $"$pidToWait = {pid}\r\n" +
            $"$staged = '{safeStaged}'\r\n" +
            $"$target = '{safeTarget}'\r\n" +
            $"$backup = '{safeBackup}'\r\n" +
            $"$logFile = '{safeLog}'\r\n" +
            "for ($i = 0; $i -lt 60; $i++) {\r\n" +
            "  if (-not (Get-Process -Id $pidToWait -ErrorAction SilentlyContinue)) { break }\r\n" +
            "  Start-Sleep -Milliseconds 250\r\n" +
            "}\r\n" +
            "$swapped = $false\r\n" +
            "$lastErr = ''\r\n" +
            "for ($j = 0; $j -lt 30; $j++) {\r\n" +
            "  try {\r\n" +
            "    if (Test-Path -LiteralPath $backup) { Remove-Item -LiteralPath $backup -Force -ErrorAction SilentlyContinue }\r\n" +
            "    if (Test-Path -LiteralPath $target) { Move-Item -LiteralPath $target -Destination $backup -Force }\r\n" +
            "    try {\r\n" +
            "      Copy-Item -LiteralPath $staged -Destination $target -Force\r\n" +
            "      $swapped = $true\r\n" +
            "      Remove-Item -LiteralPath $backup -Force -ErrorAction SilentlyContinue\r\n" +
            "      Remove-Item -LiteralPath $staged -Force -ErrorAction SilentlyContinue\r\n" +
            "      break\r\n" +
            "    } catch {\r\n" +
            "      if (-not (Test-Path -LiteralPath $target) -and (Test-Path -LiteralPath $backup)) {\r\n" +
            "        Move-Item -LiteralPath $backup -Destination $target -Force -ErrorAction SilentlyContinue\r\n" +
            "      }\r\n" +
            "      throw\r\n" +
            "    }\r\n" +
            "  } catch {\r\n" +
            "    $lastErr = $_.Exception.Message\r\n" +
            "    Start-Sleep -Milliseconds 600\r\n" +
            "  }\r\n" +
            "}\r\n" +
            "if (-not $swapped) {\r\n" +
            "  try {\r\n" +
            "    $ts = (Get-Date).ToUniversalTime().ToString('yyyy-MM-dd HH:mm:ss')\r\n" +
            "    Add-Content -LiteralPath $logFile -Value \"[$ts] ERROR [UpdateService.ApplyScript] Swap failed after retries: $lastErr\" -Encoding UTF8 -ErrorAction SilentlyContinue\r\n" +
            "  } catch {}\r\n" +
            "}\r\n" +
            "if (Test-Path -LiteralPath $target) {\r\n" +
            "  try { Start-Process -FilePath $target -WorkingDirectory (Split-Path -Parent $target) } catch {}\r\n" +
            "}\r\n" +
            $"Remove-Item -LiteralPath '{safeScript}' -Force -ErrorAction SilentlyContinue\r\n";
    }

    public static bool LaunchSelfReplaceAndRestart(string stagedExePath)
    {
        try
        {
            string? currentExe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(currentExe) || !File.Exists(stagedExePath))
                return false;

            AppPaths.EnsureDir(Path.Combine(AppPaths.UpdatesDir, "x"));
            string scriptPath = Path.Combine(AppPaths.UpdatesDir, "apply-update.ps1");
            string script = BuildSelfReplaceScript(Environment.ProcessId, stagedExePath, currentExe, scriptPath, AppPaths.LogFile);

            // CRITICAL: Windows PowerShell 5.1 reads BOM-less .ps1 files using system ANSI (Windows-1254 on TR Windows),
            // which corrupts Turkish/non-ASCII usernames & paths (Ömer, Çağrı, Masaüstü, İndirilenler).
            // Always emit UTF-8 WITH BOM so PowerShell 5.1 decodes every Unicode path cleanly!
            File.WriteAllText(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            string psPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                @"WindowsPowerShell\v1.0\powershell.exe");
            if (!File.Exists(psPath))
                psPath = "powershell.exe";

            Process.Start(new ProcessStartInfo
            {
                FileName = psPath,
                Arguments = $"-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File \"{scriptPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("UpdateService.LaunchSelfReplace", ex);
            return false;
        }
    }
}
