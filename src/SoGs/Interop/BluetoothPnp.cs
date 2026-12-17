using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using SoGs.Core;
using static SoGs.Interop.HidNative;

namespace SoGs.Interop;

internal sealed record RawBtNode(
    string Enumerator,
    string Address,
    string? Name,
    int? Percent,
    DateTime? UpdatedUtc,
    bool IsConnected,
    bool IsRoot,
    uint? ClassOfDevice = null);

public sealed record BluetoothBatteryDevice(
    string AddressHash,
    string Name,
    int Percent,
    DateTime? UpdatedUtc,
    bool IsConnected,
    bool IsLowEnergy,
    DeviceKind Kind,
    string RawAddress = "");

public static partial class BluetoothPnp
{
    [StructLayout(LayoutKind.Sequential)]
    private struct DEVPROPKEY
    {
        public Guid fmtid;
        public uint pid;
        public DEVPROPKEY(string guid, uint pid) { fmtid = new Guid(guid); this.pid = pid; }
    }

    private const uint DEVPROP_TYPE_BYTE = 0x00000003;
    private const uint DEVPROP_TYPE_UINT32 = 0x00000007;
    private const uint DEVPROP_TYPE_FILETIME = 0x00000010;
    private const uint DEVPROP_TYPE_BOOLEAN = 0x00000011;
    private const uint DEVPROP_TYPE_STRING = 0x00000012;

    private static readonly DEVPROPKEY KeyBattery = new("104ea319-6ee2-4701-bd47-8ddbf425bbe5", 2);
    private static readonly DEVPROPKEY KeyBatteryUpdated = new("104ea319-6ee2-4701-bd47-8ddbf425bbe5", 7);
    private static readonly DEVPROPKEY KeyAddress = new("2bd67d8b-8beb-48d5-87e0-6cda3428040a", 1);
    private static readonly DEVPROPKEY KeyClassOfDevice = new("2bd67d8b-8beb-48d5-87e0-6cda3428040a", 10);
    private static readonly DEVPROPKEY KeyIsConnected = new("83da6326-97a6-4088-9453-a1923f573b29", 15);
    private static readonly DEVPROPKEY KeyFriendlyName = new("a45c254e-df1c-4efd-8020-67d146a850e0", 14);
    private static readonly DEVPROPKEY KeyDeviceDesc = new("a45c254e-df1c-4efd-8020-67d146a850e0", 2);

    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool SetupDiGetDeviceInstanceIdW(
        IntPtr deviceInfoSet, ref SP_DEVINFO_DATA deviceInfoData,
        StringBuilder? buffer, uint bufferSize, out uint requiredSize);

    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool SetupDiGetDevicePropertyW(
        IntPtr deviceInfoSet, ref SP_DEVINFO_DATA deviceInfoData, ref DEVPROPKEY propertyKey,
        out uint propertyType, byte[]? propertyBuffer, uint propertyBufferSize, out uint requiredSize, uint flags);

    private static readonly object ScanCacheLock = new();
    private static List<RawBtNode>? _cachedRaw;
    private static long _cachedRawTick;

    public static List<BluetoothBatteryDevice> Collect() => MergeRawNodes(ScanRawCached());

    /// <summary>
    /// Returns currently connected Bluetooth devices that do NOT expose Windows' DEVPKEY_Bluetooth_Battery property,
    /// so they can be listed inside the collapsed "Other connected devices" drawer with a clear explanation.
    /// </summary>
    public static List<OtherDeviceInfo> CollectConnectedWithoutBattery() =>
        ExtractConnectedWithoutBattery(ScanRawCached());

    private static List<RawBtNode> ScanRawCached()
    {
        lock (ScanCacheLock)
        {
            long now = Environment.TickCount64;
            if (_cachedRaw is not null && (now - _cachedRawTick) < 1500)
                return _cachedRaw;
            _cachedRaw = ScanRaw();
            _cachedRawTick = now;
            return _cachedRaw;
        }
    }

    internal static List<OtherDeviceInfo> ExtractConnectedWithoutBattery(IReadOnlyList<RawBtNode> rawNodes)
    {
        var results = new List<OtherDeviceInfo>();
        foreach (var group in rawNodes.GroupBy(n => NormalizeAddress(n.Address), StringComparer.OrdinalIgnoreCase))
        {
            string addr = group.Key;
            if (string.IsNullOrEmpty(addr)) continue;
            if (group.Any(n => n.Percent.HasValue)) continue;

            var root = group.FirstOrDefault(n => n.IsRoot) ?? group.First();
            if (!group.Any(n => n.IsConnected)) continue;

            string? name = CleanName(root.Name) ?? group.Select(n => CleanName(n.Name)).FirstOrDefault(n => n is not null);
            if (string.IsNullOrWhiteSpace(name)) continue;

            uint? cod = root.ClassOfDevice ?? group.Select(n => n.ClassOfDevice).FirstOrDefault(c => c.HasValue);
            DeviceKind kind = InferKind(name, cod);
            string hash = HashAddress(addr);
            results.Add(new OtherDeviceInfo(
                Key: $"bt:{hash}",
                DisplayName: name,
                HardwareId: $"BT:{hash}",
                Kind: kind,
                Connection: ConnectionKind.Bluetooth,
                ReasonKey: "other.btNoBattery"));
        }

        return results;
    }

    public static string HashAddress(string normalizedMac)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes("sogs:bt:" + normalizedMac.Trim().ToLowerInvariant()));
        return Convert.ToHexString(hash[..5]).ToLowerInvariant();
    }

    internal static List<BluetoothBatteryDevice> MergeRawNodes(IReadOnlyList<RawBtNode> rawNodes)
    {
        var results = new List<BluetoothBatteryDevice>();
        foreach (var group in rawNodes.GroupBy(n => NormalizeAddress(n.Address), StringComparer.OrdinalIgnoreCase))
        {
            string addr = group.Key;
            if (string.IsNullOrEmpty(addr)) continue;

            var withBattery = group
                .Where(n => n.Percent.HasValue)
                .OrderByDescending(n => n.IsConnected ? 1 : 0)
                .ThenByDescending(n => n.UpdatedUtc ?? DateTime.MinValue)
                .FirstOrDefault();
            if (withBattery is null) continue;

            var root = group.Where(n => n.IsRoot)
                            .OrderByDescending(n => n.IsConnected ? 1 : 0)
                            .FirstOrDefault();
            // Dual-mode Classic+BLE devices have two root nodes (BTHENUM + BTHLE); if EITHER root or battery child is connected, the device is connected!
            bool isConnected = group.Any(n => n.IsConnected);
            bool isBle = group.Any(n => n.Enumerator.StartsWith("BTHLE", StringComparison.OrdinalIgnoreCase));

            string name = CleanName(root?.Name) ?? CleanName(withBattery.Name) ?? "Bluetooth Device";
            uint? cod = root?.ClassOfDevice ?? group.Select(n => n.ClassOfDevice).FirstOrDefault(c => c.HasValue);
            DeviceKind kind = InferKind(name, cod);

            results.Add(new BluetoothBatteryDevice(
                AddressHash: HashAddress(addr),
                Name: name,
                Percent: Math.Clamp(withBattery.Percent!.Value, 0, 100),
                UpdatedUtc: withBattery.UpdatedUtc,
                IsConnected: isConnected,
                IsLowEnergy: isBle,
                Kind: kind,
                RawAddress: addr));
        }

        return results;
    }

    private static List<RawBtNode> ScanRaw()
    {
        var list = new List<RawBtNode>();
        IntPtr set = SetupDiGetClassDevsAll(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_ALLCLASSES);
        if (set == InvalidHandle) return list;

        try
        {
            for (uint i = 0; ; i++)
            {
                var info = new SP_DEVINFO_DATA { cbSize = Marshal.SizeOf<SP_DEVINFO_DATA>() };
                if (!SetupDiEnumDeviceInfo(set, i, ref info)) break;

                try
                {
                    var node = ReadNode(set, ref info);
                    if (node is not null) list.Add(node);
                }
                catch (Exception ex)
                {
                    Log.Error($"BluetoothPnp.Node#{i}", ex);
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }

        return list;
    }

    private static RawBtNode? ReadNode(IntPtr set, ref SP_DEVINFO_DATA info)
    {
        string instanceId = GetInstanceId(set, ref info);
        if (string.IsNullOrEmpty(instanceId)) return null;

        int slash = instanceId.IndexOf('\\');
        string enumerator = slash > 0 ? instanceId[..slash] : "";
        if (!enumerator.StartsWith("BTH", StringComparison.OrdinalIgnoreCase))
            return null;

        string? addr = NormalizeAddress(ReadStringProp(set, ref info, KeyAddress));
        if (string.IsNullOrEmpty(addr))
            addr = ExtractAddressFromInstanceId(instanceId);
        if (string.IsNullOrEmpty(addr)) return null;

        int? pct = ReadByteProp(set, ref info, KeyBattery);
        DateTime? updatedUtc = ReadFileTimeProp(set, ref info, KeyBatteryUpdated);
        bool isConnected = ReadBoolProp(set, ref info, KeyIsConnected) ?? false;
        uint? cod = ReadUInt32Prop(set, ref info, KeyClassOfDevice);
        string? name = ReadStringProp(set, ref info, KeyFriendlyName) ?? ReadStringProp(set, ref info, KeyDeviceDesc);

        bool isRoot = instanceId.Contains(@"\DEV_", StringComparison.OrdinalIgnoreCase)
                      && !instanceId.Contains("_C0000", StringComparison.OrdinalIgnoreCase);

        if (!pct.HasValue && !isRoot) return null;

        return new RawBtNode(enumerator, addr, name, pct, updatedUtc, isConnected, isRoot, cod);
    }

    private static string GetInstanceId(IntPtr set, ref SP_DEVINFO_DATA info)
    {
        SetupDiGetDeviceInstanceIdW(set, ref info, null, 0, out uint req);
        if (req == 0) return string.Empty;
        var sb = new StringBuilder((int)req);
        return SetupDiGetDeviceInstanceIdW(set, ref info, sb, req, out _) ? sb.ToString() : string.Empty;
    }

    private static byte[]? ReadRawProp(IntPtr set, ref SP_DEVINFO_DATA info, DEVPROPKEY key, out uint propType)
    {
        var k = key;
        SetupDiGetDevicePropertyW(set, ref info, ref k, out propType, null, 0, out uint req, 0);
        if (req == 0) return null;
        var buf = new byte[req];
        return SetupDiGetDevicePropertyW(set, ref info, ref k, out propType, buf, req, out _, 0) ? buf : null;
    }

    internal static int? ParseBatteryByte(int raw) => raw is >= 0 and <= 100 ? raw : null;

    private static int? ReadByteProp(IntPtr set, ref SP_DEVINFO_DATA info, DEVPROPKEY key)
    {
        var buf = ReadRawProp(set, ref info, key, out uint t);
        if (buf is null || buf.Length < 1) return null;
        if (t == DEVPROP_TYPE_BYTE) return ParseBatteryByte(buf[0]);
        if (t == DEVPROP_TYPE_UINT32 && buf.Length >= 4)
        {
            uint v = BitConverter.ToUInt32(buf, 0);
            return v <= 100 ? (int)v : null;
        }
        return null;
    }

    private static uint? ReadUInt32Prop(IntPtr set, ref SP_DEVINFO_DATA info, DEVPROPKEY key)
    {
        var buf = ReadRawProp(set, ref info, key, out uint t);
        return (buf is not null && t == DEVPROP_TYPE_UINT32 && buf.Length >= 4) ? BitConverter.ToUInt32(buf, 0) : null;
    }

    private static bool? ReadBoolProp(IntPtr set, ref SP_DEVINFO_DATA info, DEVPROPKEY key)
    {
        var buf = ReadRawProp(set, ref info, key, out uint t);
        return (buf is not null && t == DEVPROP_TYPE_BOOLEAN && buf.Length >= 1) ? buf[0] != 0 : null;
    }

    private static DateTime? ReadFileTimeProp(IntPtr set, ref SP_DEVINFO_DATA info, DEVPROPKEY key)
    {
        var buf = ReadRawProp(set, ref info, key, out uint t);
        if (buf is null || t != DEVPROP_TYPE_FILETIME || buf.Length < 8) return null;
        long ft = BitConverter.ToInt64(buf, 0);
        if (ft <= 0) return null;
        try { return DateTime.FromFileTimeUtc(ft); }
        catch { return null; }
    }

    private static string? ReadStringProp(IntPtr set, ref SP_DEVINFO_DATA info, DEVPROPKEY key)
    {
        var buf = ReadRawProp(set, ref info, key, out uint t);
        if (buf is null || t != DEVPROP_TYPE_STRING) return null;
        string s = Encoding.Unicode.GetString(buf).TrimEnd('\0').Trim();
        return s.Length > 0 ? s : null;
    }

    private static string NormalizeAddress(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var sb = new StringBuilder(12);
        foreach (char c in raw)
        {
            if (Uri.IsHexDigit(c)) sb.Append(char.ToLowerInvariant(c));
        }
        return sb.Length == 12 ? sb.ToString() : string.Empty;
    }

    internal static string ExtractAddressFromInstanceId(string instanceId)
    {
        var m = InstanceMacRegex().Match(instanceId);
        return m.Success ? m.Groups[1].Value.ToLowerInvariant() : string.Empty;
    }

    private static string? CleanName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        string s = name.Trim();
        foreach (string suffix in new[]
        {
            " Hands-Free AG Audio", " Hands-Free AG", " Hands-Free",
            " Eller Serbest AG Ses", " Eller Serbest AG", " Eller Serbest",
            " Freisprech-AG-Audio", " Freisprech",
            " Stereo",
        })
        {
            if (s.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                s = s[..^suffix.Length].Trim();
        }
        return s.Length > 0 ? s : null;
    }

    internal static DeviceKind InferKind(string name, uint? cod)
    {
        if (cod.HasValue)
        {
            uint major = (cod.Value >> 8) & 0x1F;
            uint minor = (cod.Value >> 2) & 0x3F;
            if (major == 0x02) return DeviceKind.Phone; // Phone
            if (major == 0x04) return DeviceKind.Headset; // Audio/Video
            if (major == 0x05) // Peripheral
            {
                if ((minor & 0x20) != 0) return DeviceKind.Mouse;
                if ((minor & 0x10) != 0) return DeviceKind.Keyboard;
                if ((minor & 0x0F) is 1 or 2) return DeviceKind.Controller;
            }
        }

        string lower = name.ToLowerInvariant();
        if (lower.Contains("arctis") || lower.Contains("nova") || lower.Contains("buds") || lower.Contains("airpods") || lower.Contains("headset") || lower.Contains("wh-") || lower.Contains("wf-"))
            return DeviceKind.Headset;
        if (lower.Contains("aerox") || lower.Contains("mouse") || lower.Contains("mx master") || lower.Contains("viper") || lower.Contains("superlight") || lower.Contains("rival") || lower.Contains("prime wireless"))
            return DeviceKind.Mouse;
        if (lower.Contains("dualsense") || lower.Contains("dualshock") || lower.Contains("xbox") || lower.Contains("controller") || lower.Contains("gamepad"))
            return DeviceKind.Controller;
        if (lower.Contains("keyboard") || lower.Contains("keychron") || lower.Contains("aula") || lower.Contains("mx keys"))
            return DeviceKind.Keyboard;
        if ((lower.Contains("galaxy") && !lower.Contains("watch") && !lower.Contains("tab") && !lower.Contains("book"))
            || lower.Contains("iphone") || lower.Contains("pixel")
            || lower.Contains("xiaomi") || lower.Contains("redmi") || lower.Contains("poco")
            || lower.Contains("oneplus") || lower.Contains("oppo") || lower.Contains("vivo")
            || lower.Contains("huawei") || lower.Contains("honor") || lower.Contains("phone"))
            return DeviceKind.Phone;
        return DeviceKind.Unknown;
    }

    [GeneratedRegex(@"(?:DEV_|_|&)([0-9a-fA-F]{12})(?:[_\\&#]|$)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex InstanceMacRegex();
}
