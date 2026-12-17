using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using SoGs.Core;
using SoGs.Interop;

namespace SoGs.Providers;

public sealed partial class DualSenseProvider : IStandaloneProvider
{
    public const ushort Vid = 0x054C;
    public const ushort Pid = 0x0CE6;
    public const ushort EdgePid = 0x0DF2;
    private const ushort GamepadUsagePage = 0x0001;
    private const ushort GamepadUsage = 0x0005;
    private const int UsbReportLen = 64;
    private const int BtReportLen = 78;
    private const byte BtWakeFeatureReportId = 0x05;
    private const byte PairingMacFeatureReportId = 0x09;

    private static readonly TimeSpan PassiveWait = TimeSpan.FromMilliseconds(450);
    private static readonly TimeSpan PostWakeWait = TimeSpan.FromMilliseconds(1600);
    private static readonly TimeSpan UsbWait = TimeSpan.FromMilliseconds(1500);

    public string Name => "DualSense";

    public IEnumerable<DeviceReading> Discover(ProviderReadContext context) =>
        Discover(
            context.Collections,
            context.Settings.DualSenseBtAutoWake,
            (c, pred, timeout) => HidOneShot.WaitForReport(c, pred, timeout),
            (c, reportId) => HidOneShot.ReadFeature(c, reportId),
            context.NowUtc,
            context.IsHidden);

    internal IEnumerable<DeviceReading> Discover(
        IReadOnlyList<HidCollection> collections,
        bool allowBtWake,
        Func<HidCollection, Func<byte[], bool>, TimeSpan, byte[]?> waitForReport,
        Func<HidCollection, byte, byte[]?> readFeature,
        DateTime nowUtc,
        Func<string, bool>? isHidden = null)
    {
        var pads = collections
            .Where(c => c.Vid == Vid && (c.Pid == Pid || c.Pid == EdgePid)
                        && c.UsagePage == GamepadUsagePage
                        && c.Usage == GamepadUsage
                        && !HidGate.IsSystemReserved(c.UsagePage, c.Usage))
            .ToList();

        var results = new List<DeviceReading>();
        foreach (var pad in pads)
        {
            bool isUsb = pad.InputLen == UsbReportLen;
            string? mac = isUsb
                ? ExtractMacFromFeature09(readFeature(pad, PairingMacFeatureReportId))
                : (ExtractMacFromBtPath(pad.Path) ?? (allowBtWake ? ExtractMacFromFeature09(readFeature(pad, PairingMacFeatureReportId)) : null));

            string canonicalKey = BuildCanonicalKey(mac ?? pad.Path);
            if (isHidden is not null && isHidden(canonicalKey))
                continue;

            BatteryReading reading;
            if (isUsb)
            {
                var report = waitForReport(pad, r => ParseReport(r, nowUtc) is not null, UsbWait);
                reading = report is not null
                    ? ParseReport(report, nowUtc)!
                    : BatteryReading.NoData(ConnectionKind.Wired, nowUtc);
            }
            else
            {
                // First listen passively for 0x31 (already active if Steam/game is open).
                var report = waitForReport(pad, r => ParseReport(r, nowUtc) is not null, PassiveWait);
                if (report is null && allowBtWake)
                {
                    // Read-only Feature Report 0x05 (calibration) switches DualSense BT into full 0x31 reporting.
                    _ = readFeature(pad, BtWakeFeatureReportId);
                    report = waitForReport(pad, r => ParseReport(r, nowUtc) is not null, PostWakeWait);
                }
                reading = report is not null
                    ? ParseReport(report, nowUtc)!
                    : BatteryReading.NoData(ConnectionKind.Bluetooth, nowUtc);
            }

            string defaultName = pad.Pid == EdgePid ? "DualSense Edge (PS5)" : "DualSense (PS5)";
            results.Add(new DeviceReading(
                RawKey: $"dualsense:{(isUsb ? "usb" : "bt")}:{canonicalKey}",
                CanonicalKey: canonicalKey,
                DefaultName: defaultName,
                HardwareId: $"{Vid:X4}:{pad.Pid:X4}",
                ProviderName: Name,
                Kind: DeviceKind.Controller,
                Reading: reading,
                IsConnected: reading.Kind != ReadingKind.NoData,
                TransportPriority: isUsb ? 30 : 15));
        }

        return results;
    }

    internal static BatteryReading? ParseReport(byte[]? r, DateTime nowUtc)
    {
        if (r is null) return null;

        int statusOffset;
        ConnectionKind conn;
        if (r.Length == UsbReportLen && r[0] == 0x01)
        {
            statusOffset = 53;
            conn = ConnectionKind.Wired;
        }
        else if (r.Length >= BtReportLen && r[0] == 0x31)
        {
            statusOffset = 54;
            conn = ConnectionKind.Bluetooth;
        }
        else
        {
            return null;
        }

        if (r.Length <= statusOffset) return null;
        byte status = r[statusOffset];
        int level = status & 0x0F;
        int state = (status & 0xF0) >> 4;

        // Valid states: 0=discharging, 1=charging, 2=full. Reject abnormal firmware codes (0xA/0xB/0xF) and level > 10.
        if (level > 10 || state > 2) return null;

        bool isFull = state == 2;
        bool isCharging = state == 1;
        int percent = isFull ? 100 : Math.Min(level * 10 + 5, 100);
        return BatteryReading.FromPercent(percent, isCharging, conn, nowUtc, isFull: isFull);
    }

    internal static string? ExtractMacFromFeature09(byte[]? feature09)
    {
        if (feature09 is null || feature09.Length < 7 || feature09[0] != PairingMacFeatureReportId)
            return null;

        // Bytes 1..6 store controller BT MAC in little-endian order.
        bool allZero = true;
        var sb = new StringBuilder(12);
        for (int i = 6; i >= 1; i--)
        {
            if (feature09[i] != 0) allZero = false;
            sb.Append(feature09[i].ToString("x2"));
        }
        return allZero ? null : sb.ToString();
    }

    internal static string? ExtractMacFromBtPath(string? hidPath)
    {
        if (string.IsNullOrWhiteSpace(hidPath)) return null;
        var m = BtMacRegex().Match(hidPath);
        return m.Success ? m.Groups[1].Value.ToLowerInvariant() : null;
    }

    internal static string BuildCanonicalKey(string normalizedMacOrFallback)
    {
        string normalized = normalizedMacOrFallback.Trim().ToLowerInvariant();
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes("sogs:ds:" + normalized));
        return $"sony:dualsense:{Convert.ToHexString(hash[..4]).ToLowerInvariant()}";
    }

    [GeneratedRegex(@"(?:DEV_|_|&)([0-9a-fA-F]{12})(?:[_#&\\]|$)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex BtMacRegex();
}
