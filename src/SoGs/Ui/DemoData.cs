using SoGs.Core;
using SoGs.Providers;

namespace SoGs.Ui;

public static class DemoData
{
    public static (List<MergedDevice> Devices, HistoryStore History) Build(Settings settings)
    {
        var now = DateTime.UtcNow;
        var history = new HistoryStore();

        string dsKey = DualSenseProvider.BuildCanonicalKey("ac361b84490e");

        var dsSeries = new[] { 48, 44, 39, 34, 30, 26, 22, 18 };
        for (int i = 0; i < dsSeries.Length; i++)
            history.Record(dsKey, BatteryReading.FromPercent(dsSeries[i], false, ConnectionKind.Bluetooth, now.AddMinutes(-(dsSeries.Length - 1 - i) * 14)));

        var aeroxSeries = new[] { 62, 58, 55, 51, 48, 45, 42 };
        for (int i = 0; i < aeroxSeries.Length; i++)
            history.Record(SteelSeriesProvider.Aerox3CanonicalKey, BatteryReading.FromPercent(aeroxSeries[i], false, ConnectionKind.Bluetooth, now.AddMinutes(-(aeroxSeries.Length - 1 - i) * 18)));

        var novaSeries = new[] { 96, 93, 90, 87, 84, 81, 78 };
        for (int i = 0; i < novaSeries.Length; i++)
            history.Record(SteelSeriesProvider.Nova3CanonicalKey, BatteryReading.FromPercent(novaSeries[i], false, ConnectionKind.Dongle, now.AddMinutes(-(novaSeries.Length - 1 - i) * 16)));

        var live = new List<DeviceReading>
        {
            new("demo:ds", dsKey, "DualSense (PS5)", "054C:0CE6", "DualSense", DeviceKind.Controller,
                BatteryReading.FromPercent(18, false, ConnectionKind.Bluetooth, now), true, 15),
            new("demo:aerox", SteelSeriesProvider.Aerox3CanonicalKey, "Aerox 3 Wireless", "1038:183A", "Bluetooth", DeviceKind.Mouse,
                BatteryReading.FromPercent(42, false, ConnectionKind.Bluetooth, now), true, 10),
            new("demo:nova", SteelSeriesProvider.Nova3CanonicalKey, "Arctis Nova 3 Wireless", "1038:2269", "SteelSeries", DeviceKind.Headset,
                BatteryReading.FromPercent(78, false, ConnectionKind.Dongle, now), true, 20),
        };

        var merged = DeviceMerger.Merge(live, new Dictionary<string, CachedDevice>(), settings, now);
        return (merged, history);
    }
}
