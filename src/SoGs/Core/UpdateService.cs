using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SoGs.Core;

public sealed record UpdateReleaseInfo(
    string Version,
    string TagName,
    string ReleasePageUrl,
    string AssetName,
    string AssetDownloadUrl,
    long AssetSizeBytes,
    string? ChecksumsUrl);

/// <summary>
/// Zero-dependency GitHub Releases updater & silent devices.json catalog synchronizer.
/// Connects strictly to MEHMETKAAN/SoGs on GitHub, verifies SHA-256 against SHA256SUMS before installing,
/// and never runs if the user disables automatic checks in Settings.
/// </summary>
public static class UpdateService
{
    private static readonly HttpClient Http = CreateClient();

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
            string line = rawLine.Trim();
            if (line.Length < 66) continue;
            string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            string hash = parts[0].Trim();
            string file = parts[^1].Trim().TrimStart('*');
            if (hash.Length == 64 && hash.All(Uri.IsHexDigit)
                && string.Equals(file, targetFileName, StringComparison.OrdinalIgnoreCase))
            {
                return hash.ToUpperInvariant();
            }
        }
        return null;
    }

    public static async Task<UpdateReleaseInfo?> CheckForUpdateAsync(CancellationToken ct = default)
    {
        try
        {
            if (!IsAllowedHost(AppPaths.LatestReleaseApiUrl)) return null;
            using var resp = await Http.GetAsync(AppPaths.LatestReleaseApiUrl, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return ParseLatestReleaseJson(json, AppPaths.AppVersion, AppPaths.CurrentEdition);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            Log.Error("UpdateService.CheckForUpdate", ex);
            return null;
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

    public static async Task<(bool Ok, string? StagedExePath, string? ErrorMessage)> DownloadAndVerifyUpdateAsync(
        UpdateReleaseInfo info,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        if (!IsAllowedHost(info.AssetDownloadUrl) || string.IsNullOrEmpty(info.ChecksumsUrl) || !IsAllowedHost(info.ChecksumsUrl))
            return (false, null, "Update missing verified GitHub SHA256SUMS.");

        try
        {
            AppPaths.EnsureDir(Path.Combine(AppPaths.UpdatesDir, "x"));

            // 1. Download SHA256SUMS first (mandatory cryptographic verification).
            string sumsText = await Http.GetStringAsync(info.ChecksumsUrl, ct).ConfigureAwait(false);
            string? expectedHash = ParseExpectedSha256(sumsText, info.AssetName);
            if (string.IsNullOrEmpty(expectedHash))
                return (false, null, "SHA-256 entry not found for release asset.");

            // 2. Download asset with streaming progress.
            string downloadPath = Path.Combine(AppPaths.UpdatesDir, info.AssetName);
            using (var resp = await Http.GetAsync(info.AssetDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? info.AssetSizeBytes;
                await using var net = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var fs = File.Create(downloadPath);
                var buf = new byte[65536];
                long readTotal = 0;
                int read;
                int lastPct = -1;
                while ((read = await net.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
                {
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
                try { File.Delete(downloadPath); } catch { }
                return (false, null, "SHA-256 checksum mismatch! Download aborted.");
            }

            // 4. Stage final SoGs.exe (extract from zip if Portable.zip).
            string stagedExe = Path.Combine(AppPaths.UpdatesDir, $"SoGs-{info.Version}.exe");
            if (downloadPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using var archive = ZipFile.OpenRead(downloadPath);
                var exeEntry = archive.Entries.FirstOrDefault(e => e.Name.Equals("SoGs.exe", StringComparison.OrdinalIgnoreCase));
                if (exeEntry is null)
                    return (false, null, "SoGs.exe not found inside downloaded zip.");
                exeEntry.ExtractToFile(stagedExe, overwrite: true);
                try { File.Delete(downloadPath); } catch { }
            }
            else
            {
                File.Move(downloadPath, stagedExe, overwrite: true);
            }

            return (true, stagedExe, null);
        }
        catch (Exception ex)
        {
            Log.Error("UpdateService.DownloadAndVerify", ex);
            return (false, null, ex.Message);
        }
    }

    public static bool LaunchSelfReplaceAndRestart(string stagedExePath)
    {
        try
        {
            string? currentExe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(currentExe) || !File.Exists(stagedExePath))
                return false;

            int pid = Environment.ProcessId;
            string scriptPath = Path.Combine(AppPaths.UpdatesDir, "apply-update.ps1");
            string safeStaged = stagedExePath.Replace("'", "''");
            string safeTarget = currentExe.Replace("'", "''");
            string safeScript = scriptPath.Replace("'", "''");

            string script =
                "$ErrorActionPreference = 'SilentlyContinue'\r\n" +
                $"$pidToWait = {pid}\r\n" +
                $"$staged = '{safeStaged}'\r\n" +
                $"$target = '{safeTarget}'\r\n" +
                "for ($i = 0; $i -lt 60; $i++) {\r\n" +
                "  if (-not (Get-Process -Id $pidToWait -ErrorAction SilentlyContinue)) { break }\r\n" +
                "  Start-Sleep -Milliseconds 250\r\n" +
                "}\r\n" +
                "for ($j = 0; $j -lt 10; $j++) {\r\n" +
                "  try {\r\n" +
                "    Copy-Item -LiteralPath $staged -Destination $target -Force -ErrorAction Stop\r\n" +
                "    Remove-Item -LiteralPath $staged -Force -ErrorAction SilentlyContinue\r\n" +
                "    Start-Process -FilePath $target\r\n" +
                "    break\r\n" +
                "  } catch {\r\n" +
                "    Start-Sleep -Milliseconds 400\r\n" +
                "  }\r\n" +
                "}\r\n" +
                $"Remove-Item -LiteralPath '{safeScript}' -Force -ErrorAction SilentlyContinue\r\n";

            File.WriteAllText(scriptPath, script, new UTF8Encoding(false));

            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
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
