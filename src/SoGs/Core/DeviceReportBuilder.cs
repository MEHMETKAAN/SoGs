using System.Text;
using System.Text.RegularExpressions;
using SoGs.Interop;

namespace SoGs.Core;

public sealed record ManualDeviceHint(string BrandModel, string? ReportedPercent);

public static partial class DeviceReportBuilder
{
    private static readonly string[] NonPeripheralBtKeywords =
    {
        "galaxy", "iphone", "pixel", "xiaomi", "redmi", "huawei", "oppo", "oneplus",
        "jbl", "bose", "sonos", "marshall", "speaker", "soundbar", "watch", "airpods",
    };

    private static readonly Regex TvWordRegex = new(@"\btv\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool IsPeripheralBluetoothName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        string lower = name.ToLowerInvariant();
        if (lower.Contains("gamebuds", StringComparison.Ordinal))
            return true;
        if (lower.Contains("buds", StringComparison.Ordinal))
            return false;
        if (TvWordRegex.IsMatch(lower))
            return false;
        foreach (string kw in NonPeripheralBtKeywords)
        {
            if (lower.Contains(kw, StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    public static string BuildSimilarIssuesUrl(string? deviceQuery)
    {
        if (string.IsNullOrWhiteSpace(deviceQuery)) return AppPaths.IssuesUrl;
        string encoded = Uri.EscapeDataString($"is:issue {deviceQuery.Trim()}");
        return $"{AppPaths.IssuesUrl}?q={encoded}";
    }

    public static string BuildGmailComposeUrl(string email, string subject, string body) =>
        $"https://mail.google.com/mail/?view=cm&fs=1&to={Uri.EscapeDataString(email)}&su={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(body)}";

    public static string BuildOutlookComposeUrl(string email, string subject, string body) =>
        $"https://outlook.live.com/mail/0/deeplink/compose?to={Uri.EscapeDataString(email)}&subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(body)}";

    public static string BuildMailtoUrl(string email, string subject, string body) =>
        $"mailto:{Uri.EscapeDataString(email)}?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(body)}";

    public static string BuildSanitizedReport(
        IReadOnlyList<ManualDeviceHint> manualHints,
        IReadOnlyList<MergedDevice> supportedDevices,
        IReadOnlyList<SniffedHidDevice> allHidDevices,
        ISet<string> selectedHardwareIds,
        IReadOnlyList<BluetoothBatteryDevice> btDevices)
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== SoG's Device Support Report (Sanitized & Offline) ===");
        sb.AppendLine($"SoG's Version: {AppPaths.AppVersion}");
        sb.AppendLine($"OS Version: {Environment.OSVersion.Version}");
        sb.AppendLine($"Generated (UTC): {DateTime.UtcNow:yyyy-MM-dd HH:mm}Z");
        sb.AppendLine("Privacy: Serial numbers, Bluetooth MACs, username, PC name, and non-peripheral BT devices stripped.");

        var cleanHints = manualHints
            .Where(h => !string.IsNullOrWhiteSpace(h.BrandModel))
            .ToList();

        if (cleanHints.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("[User-Reported Unlisted Devices]");
            foreach (var h in cleanHints)
            {
                string pctPart = string.IsNullOrWhiteSpace(h.ReportedPercent) ? "" : $" | Vendor App Battery={Sanitize(h.ReportedPercent)}%";
                sb.AppendLine($"- {Sanitize(h.BrandModel)}{pctPart}");
            }
        }

        sb.AppendLine();
        sb.AppendLine("[Currently Supported Devices]");
        var activeSupported = supportedDevices.Where(d => d.IsConnected && !d.IsStaleCache).ToList();
        if (activeSupported.Count == 0)
        {
            sb.AppendLine("- (none)");
        }
        else
        {
            foreach (var d in activeSupported)
            {
                string level = d.Reading.Percent.HasValue
                    ? $"{d.Reading.Percent.Value}%"
                    : d.Reading.Coarse.HasValue ? d.Reading.Coarse.Value.ToString() : d.Reading.Kind.ToString();
                sb.AppendLine($"- {d.HardwareId} | {Sanitize(d.DefaultName)} | {d.Reading.Connection} | {level}");
            }
        }

        sb.AppendLine();
        sb.AppendLine("[USB / HID Inventory & Passive Samples]");
        var hidList = allHidDevices
            .OrderByDescending(d => selectedHardwareIds.Contains(d.HardwareId))
            .ThenBy(d => d.Vid)
            .ThenBy(d => d.Pid)
            .ToList();

        if (hidList.Count == 0)
        {
            sb.AppendLine("- (none)");
        }
        else
        {
            foreach (var h in hidList)
            {
                string mark = selectedHardwareIds.Contains(h.HardwareId) ? "[SELECTED] " : "";
                string traffic = h.HasTraffic ? "traffic=yes" : "traffic=no";
                sb.AppendLine($"- {mark}{h.HardwareId} | {Sanitize(h.ProductName)} | {traffic}");
                foreach (var iface in h.InterfaceSummaries)
                    sb.AppendLine($"    {iface}");
                if (selectedHardwareIds.Contains(h.HardwareId) && h.SamplePacketsHex.Count > 0)
                {
                    foreach (var sample in h.SamplePacketsHex)
                        sb.AppendLine($"    SAMPLE: {sample}");
                }
            }
        }

        sb.AppendLine();
        sb.AppendLine("[Bluetooth Peripherals]");
        var filteredBt = btDevices.Where(b => IsPeripheralBluetoothName(b.Name)).ToList();
        if (filteredBt.Count == 0)
        {
            sb.AppendLine("- (none)");
        }
        else
        {
            foreach (var b in filteredBt.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                string proto = b.IsLowEnergy ? "BLE" : "Classic";
                string conn = b.IsConnected ? "Connected" : "Offline";
                sb.AppendLine($"- {Sanitize(b.Name)} | {proto} | {conn} | Battery={b.Percent}%");
            }
        }

        return sb.ToString().TrimEnd();
    }

    public static string SaveReportFile(string content)
    {
        AppPaths.EnsureDir(Path.Combine(AppPaths.ReportsDir, "x"));
        string fileName = $"sogs-device-report-{DateTime.Now:yyyyMMdd-HHmmss}.txt";
        string fullPath = Path.Combine(AppPaths.ReportsDir, fileName);
        AppPaths.WriteAtomic(fullPath, content);
        return fullPath;
    }

    internal static string Sanitize(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        string clean = Log.Sanitize(text.Trim());
        clean = RawMacRegex().Replace(clean, "<redacted>");
        clean = SerialLikeRegex().Replace(clean, "<redacted>");
        return clean;
    }

    [GeneratedRegex(@"\b[0-9a-fA-F]{12}\b|\b(?:[0-9a-fA-F]{2}[:-]){5}[0-9a-fA-F]{2}\b", RegexOptions.CultureInvariant)]
    private static partial Regex RawMacRegex();

    [GeneratedRegex(@"\b(?:S/N|SN|Serial)[:=#\s]*[A-Za-z0-9\-]{6,}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SerialLikeRegex();
}
