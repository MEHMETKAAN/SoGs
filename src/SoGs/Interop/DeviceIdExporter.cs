using System.Text;
using System.Text.RegularExpressions;
using SoGs.Core;

namespace SoGs.Interop;

public static partial class DeviceIdExporter
{
    public static string CaptureAndFormat() => FormatReport(HidInventory.Scan(), BluetoothPnp.Collect());

    public static string FormatReport(IReadOnlyList<HidCollection> collections, IReadOnlyList<BluetoothBatteryDevice> btDevices)
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== SoG's Connected Hardware IDs (Offline) ===");

        sb.AppendLine();
        sb.AppendLine("[USB / HID]");
        var hidGroups = collections
            .Where(c => c.Vid != 0 && c.Pid != 0)
            .GroupBy(c => (c.Vid, c.Pid))
            .OrderBy(g => g.Key.Vid)
            .ThenBy(g => g.Key.Pid);

        bool anyHid = false;
        foreach (var grp in hidGroups)
        {
            anyHid = true;
            string product = grp.Select(c => c.Product).FirstOrDefault(p => !string.IsNullOrWhiteSpace(p)) ?? "(no product string)";
            product = SanitizeText(product);
            sb.AppendLine($"- {grp.Key.Vid:X4}:{grp.Key.Pid:X4} | {product}");

            foreach (var c in grp.OrderBy(c => c.UsagePage).ThenBy(c => c.Usage))
            {
                string mi = ExtractMi(c.Path);
                string miTag = string.IsNullOrEmpty(mi) ? "" : $" {mi}";
                sb.AppendLine($"    UsagePage=0x{c.UsagePage:X4} Usage=0x{c.Usage:X4} In={c.InputLen} Out={c.OutputLen} Feat={c.FeatureLen}{miTag}");
            }
        }
        if (!anyHid) sb.AppendLine("- (none)");

        sb.AppendLine();
        sb.AppendLine("[Bluetooth Battery Devices]");
        if (btDevices.Count == 0)
        {
            sb.AppendLine("- (none)");
        }
        else
        {
            foreach (var d in btDevices.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                string proto = d.IsLowEnergy ? "BLE" : "Classic";
                string conn = d.IsConnected ? "Connected" : "Offline";
                sb.AppendLine($"- {SanitizeText(d.Name)} | {proto} | {conn} | Battery={d.Percent}% | IdHash={d.AddressHash}");
            }
        }

        return sb.ToString().TrimEnd();
    }

    private static string ExtractMi(string path)
    {
        var m = MiRegex().Match(path);
        return m.Success ? m.Value.ToUpperInvariant() : "";
    }

    private static string SanitizeText(string text)
    {
        string clean = Log.Sanitize(text);
        clean = RawMacRegex().Replace(clean, "<mac>");
        return clean;
    }

    [GeneratedRegex(@"MI_[0-9A-F]{2}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MiRegex();

    [GeneratedRegex(@"\b[0-9a-fA-F]{12}\b|\b(?:[0-9a-fA-F]{2}[:-]){5}[0-9a-fA-F]{2}\b", RegexOptions.CultureInvariant)]
    private static partial Regex RawMacRegex();
}
