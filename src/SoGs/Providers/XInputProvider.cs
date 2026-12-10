using SoGs.Core;
using SoGs.Interop;

namespace SoGs.Providers;

public sealed class XInputProvider : IStandaloneProvider
{
    public string Name => "XInput";

    public IEnumerable<DeviceReading> Discover(ProviderReadContext context) =>
        FromSlots(XInputNative.ScanSlots(), context.NowUtc, context.IsHidden);

    internal IEnumerable<DeviceReading> FromSlots(
        IReadOnlyList<XInputSlotBattery> slots,
        DateTime nowUtc,
        Func<string, bool>? isHidden = null)
    {
        var list = new List<DeviceReading>();
        foreach (var slot in slots)
        {
            string key = $"xinput:slot{slot.Slot}";
            if (isHidden is not null && isHidden(key))
                continue;

            string display = slots.Count > 1 ? $"Xbox Controller #{slot.Slot + 1}" : "Xbox Controller";
            BatteryReading reading;

            if (slot.Type == XInputBatteryType.Wired)
            {
                reading = BatteryReading.WiredConnected(nowUtc, isCharging: false);
            }
            else if (slot.Type is XInputBatteryType.Alkaline or XInputBatteryType.Nimh)
            {
                var coarse = slot.Level switch
                {
                    XInputBatteryLevel.Empty => CoarseLevel.Empty,
                    XInputBatteryLevel.Low => CoarseLevel.Low,
                    XInputBatteryLevel.Medium => CoarseLevel.Medium,
                    _ => CoarseLevel.Full,
                };
                reading = BatteryReading.FromCoarse(coarse, isCharging: false, ConnectionKind.Dongle, nowUtc);
            }
            else
            {
                reading = BatteryReading.NoData(ConnectionKind.Unknown, nowUtc);
            }

            list.Add(new DeviceReading(
                RawKey: key,
                CanonicalKey: key,
                DefaultName: display,
                HardwareId: $"XINPUT:{slot.Slot}",
                ProviderName: Name,
                Kind: DeviceKind.Controller,
                Reading: reading,
                IsConnected: true,
                TransportPriority: 5));
        }

        return list;
    }
}
