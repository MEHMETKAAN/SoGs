using SoGs.Core;
using SoGs.Interop;

namespace SoGs.Providers;

public sealed class BluetoothProvider : IStandaloneProvider
{
    public string Name => "Bluetooth";

    public IEnumerable<DeviceReading> Discover(ProviderReadContext context) =>
        FromDevices(BluetoothPnp.Collect(), context.NowUtc, context.IsHidden);

    internal IEnumerable<DeviceReading> FromDevices(
        IReadOnlyList<BluetoothBatteryDevice> devices,
        DateTime nowUtc,
        Func<string, bool>? isHidden = null)
    {
        var list = new List<DeviceReading>();
        foreach (var d in devices)
        {
            string canonicalKey = MapCanonicalKey(d);
            if (isHidden is not null && isHidden(canonicalKey))
                continue;

            BatteryReading reading;
            if (d.IsConnected)
            {
                reading = BatteryReading.FromPercent(d.Percent, isCharging: false, ConnectionKind.Bluetooth, nowUtc);
            }
            else
            {
                // Preserve frozen Windows BT percent with its true Windows timestamp (or MinValue if unknown) so
                // offline devices never stamp nowUtc or override fresher USB/Dongle cache.
                reading = new BatteryReading(
                    ReadingKind.Disconnected,
                    d.Percent,
                    null,
                    false,
                    false,
                    ConnectionKind.Bluetooth,
                    d.UpdatedUtc ?? DateTime.MinValue);
            }

            string defaultName = canonicalKey == SteelSeriesProvider.Aerox3CanonicalKey
                ? "Aerox 3 Wireless"
                : d.Name;

            list.Add(new DeviceReading(
                RawKey: $"bt:{d.AddressHash}",
                CanonicalKey: canonicalKey,
                DefaultName: defaultName,
                HardwareId: $"BT:{d.AddressHash}",
                ProviderName: Name,
                Kind: d.Kind,
                Reading: reading,
                IsConnected: d.IsConnected,
                TransportPriority: 10));
        }

        return list;
    }

    internal static string MapCanonicalKey(BluetoothBatteryDevice d)
    {
        string lower = d.Name.ToLowerInvariant();
        if (lower.Contains("aerox 3"))
            return SteelSeriesProvider.Aerox3CanonicalKey;

        if ((lower.Contains("dualsense") || lower.Contains("wireless controller")) && !string.IsNullOrEmpty(d.RawAddress))
            return DualSenseProvider.BuildCanonicalKey(d.RawAddress);

        return $"bt:{d.AddressHash}";
    }
}
