using SoGs.Core;
using SoGs.Interop;
using static SoGs.Interop.HidNative;

namespace SoGs.Providers;

/// <summary>
/// Dynamic, zero-hardcoded-PID, strictly read-only USB-IF Standard HID Battery provider.
/// Automatically discovers any HID peripheral exposing standard Battery Strength (UsagePage 0x0006 / Usage 0x0020)
/// or Battery System RemainingCapacity (UsagePage 0x0085 / Usage 0x0066) via Windows hid.dll report descriptors.
/// Never writes output reports and skips system keyboard/mouse collections as well as dedicated-provider devices.
/// </summary>
public sealed class StandardHidBatteryProvider : IStandaloneProvider
{
    private const ushort GenericDeviceControlsPage = 0x0006;
    private const ushort BatteryStrengthUsage = 0x0020;

    private const ushort BatterySystemPage = 0x0085;
    private const ushort RemainingCapacityUsage = 0x0066;

    private static readonly (ushort Page, ushort Usage)[] StandardBatteryUsages =
    {
        (GenericDeviceControlsPage, BatteryStrengthUsage),
        (BatterySystemPage, RemainingCapacityUsage),
    };

    // Skip VID:PID pairs already handled with higher fidelity by dedicated providers.
    private static readonly HashSet<(ushort Vid, ushort Pid)> DedicatedPairs = new()
    {
        (SteelSeriesProvider.Vid, 0x2269),
        (SteelSeriesProvider.Vid, 0x226D),
        (SteelSeriesProvider.Vid, 0x2267),
        (SteelSeriesProvider.Vid, 0x1838),
        (SteelSeriesProvider.Vid, 0x1878),
        (SteelSeriesProvider.Vid, 0x183A),
        (SteelSeriesProvider.Vid, 0x187A),
        (DualSenseProvider.Vid, DualSenseProvider.Pid),
        (DualSenseProvider.Vid, DualSenseProvider.EdgePid),
    };

    public string Name => "StandardHidBattery";

    public IEnumerable<DeviceReading> Discover(ProviderReadContext context)
    {
        var results = new List<DeviceReading>();
        var seenInstances = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var instanceIndexByPair = new Dictionary<(ushort Vid, ushort Pid), int>();
        var catalog = DeviceCatalog.Current;

        foreach (var col in context.Collections)
        {
            if (col.Vid == 0 || col.Pid == 0) continue;
            if (DedicatedPairs.Contains((col.Vid, col.Pid)) || catalog.IsKnownUsbDevice(col.Vid, col.Pid)) continue;
            if (HidGate.IsSystemReserved(col.UsagePage, col.Usage)) continue;
            if (col.FeatureLen <= 0 && col.InputLen <= 0) continue;

            // Only probe collections likely to expose standard HID battery descriptors (skip pure vendor blobs & mouse/kbd).
            if (col.UsagePage >= 0xFF00) continue;

            // Skip BLE HOGP HID collections already covered by Windows DEVPKEY_Bluetooth_Battery to avoid #2 duplicates.
            bool isBleHid = col.Path.Contains("{00001812-", StringComparison.OrdinalIgnoreCase)
                            || col.Path.Contains("bthle", StringComparison.OrdinalIgnoreCase);
            if (isBleHid) continue;

            string instanceKey = HidInventory.ExtractDeviceGroupKey(col.Path);
            if (seenInstances.Contains(instanceKey)) continue;

            int? pct = HidOneShot.RunBounded(() => TryReadStandardBatteryPercent(col), timeoutMs: 450);
            // Ignore 0% from Standard HID probes: asleep wireless dongles commonly return zero-filled reports.
            if (!pct.HasValue || pct.Value == 0) continue;

            seenInstances.Add(instanceKey);
            int idx = instanceIndexByPair[(col.Vid, col.Pid)] = instanceIndexByPair.GetValueOrDefault((col.Vid, col.Pid)) + 1;
            string canonicalKey = idx == 1
                ? $"hidstd:{col.Vid:X4}:{col.Pid:X4}"
                : $"hidstd:{col.Vid:X4}:{col.Pid:X4}#{idx}";
            if (context.IsHidden(canonicalKey)) continue;

            string name = string.IsNullOrWhiteSpace(col.Product)
                ? $"HID Device ({col.HardwareId})"
                : col.Product.Trim();
            DeviceKind kind = BluetoothPnp.InferKind(name, cod: null);
            bool isBt = col.Path.Contains("bth", StringComparison.OrdinalIgnoreCase)
                        || col.Path.Contains("{00001124-", StringComparison.OrdinalIgnoreCase);
            ConnectionKind conn = isBt ? ConnectionKind.Bluetooth : ConnectionKind.Dongle;

            results.Add(new DeviceReading(
                RawKey: $"hidstd:{col.HardwareId}#{idx}",
                CanonicalKey: canonicalKey,
                DefaultName: name,
                HardwareId: col.HardwareId,
                ProviderName: Name,
                Kind: kind,
                Reading: BatteryReading.FromPercent(pct.Value, isCharging: false, conn, context.NowUtc),
                IsConnected: true,
                TransportPriority: isBt ? 12 : 18));
        }

        return results;
    }

    internal static int? NormalizeLogicalValue(uint rawValue, int logicalMin, int logicalMax)
    {
        if (logicalMax <= logicalMin)
            return rawValue <= 100 ? (int)rawValue : null;

        long min = logicalMin;
        long max = logicalMax;
        long val = rawValue;
        if (val < min || val > max) return null;

        double pct = (val - min) * 100.0 / (max - min);
        return Math.Clamp((int)Math.Round(pct), 0, 100);
    }

    private static int? TryReadStandardBatteryPercent(HidCollection col)
    {
        IntPtr handle = CreateFile(
            col.Path,
            GENERIC_READ,
            FILE_SHARE_READ | FILE_SHARE_WRITE,
            IntPtr.Zero,
            OPEN_EXISTING,
            0,
            IntPtr.Zero);

        if (handle == InvalidHandle)
        {
            handle = CreateFile(col.Path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (handle == InvalidHandle) return null;
        }

        try
        {
            if (!HidD_GetPreparsedData(handle, out IntPtr preparsed))
                return null;

            try
            {
                foreach (var (page, usage) in StandardBatteryUsages)
                {
                    if (col.FeatureLen > 0)
                    {
                        int? feat = TryQueryDescriptorUsage(handle, preparsed, HidP_Feature, col.FeatureLen, page, usage);
                        if (feat.HasValue) return feat;
                    }
                    if (col.InputLen > 0)
                    {
                        int? inp = TryQueryDescriptorUsage(handle, preparsed, HidP_Input, col.InputLen, page, usage);
                        if (inp.HasValue) return inp;
                    }
                }
                return null;
            }
            finally
            {
                HidD_FreePreparsedData(preparsed);
            }
        }
        catch (Exception ex)
        {
            Log.Error($"StandardHidBattery({col.HardwareId})", ex);
            return null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private static int? TryQueryDescriptorUsage(
        IntPtr handle,
        IntPtr preparsed,
        int reportType,
        int reportLen,
        ushort page,
        ushort usage)
    {
        ushort count = 4;
        var caps = new HIDP_VALUE_CAPS[count];
        int status = HidP_GetSpecificValueCaps(reportType, page, 0, usage, caps, ref count, preparsed);
        if (status != HIDP_STATUS_SUCCESS || count == 0)
            return null;

        var cap = caps[0];
        var buf = new byte[reportLen];
        buf[0] = cap.ReportID;

        bool ok = reportType == HidP_Feature
            ? HidD_GetFeature(handle, buf, (uint)buf.Length)
            : HidD_GetInputReport(handle, buf, (uint)buf.Length);

        if (!ok) return null;

        if (HidP_GetUsageValue(reportType, page, cap.LinkCollection, usage, out uint rawVal, preparsed, buf, (uint)buf.Length) != HIDP_STATUS_SUCCESS)
            return null;

        return NormalizeLogicalValue(rawVal, cap.LogicalMin, cap.LogicalMax);
    }
}
