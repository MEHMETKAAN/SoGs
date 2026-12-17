using System.Runtime.InteropServices;

namespace SoGs.Interop;

public enum XInputBatteryType : byte
{
    Disconnected = 0x00,
    Wired = 0x01,
    Alkaline = 0x02,
    Nimh = 0x03,
    Unknown = 0xFF,
}

public enum XInputBatteryLevel : byte
{
    Empty = 0x00,
    Low = 0x01,
    Medium = 0x02,
    Full = 0x03,
}

public sealed record XInputSlotBattery(int Slot, XInputBatteryType Type, XInputBatteryLevel Level);

internal static class XInputNative
{
    private const byte BATTERY_DEVTYPE_GAMEPAD = 0x00;
    private const uint ERROR_SUCCESS = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_GAMEPAD
    {
        public ushort wButtons;
        public byte bLeftTrigger;
        public byte bRightTrigger;
        public short sThumbLX, sThumbLY, sThumbRX, sThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_STATE
    {
        public uint dwPacketNumber;
        public XINPUT_GAMEPAD Gamepad;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_BATTERY_INFORMATION
    {
        public byte BatteryType;
        public byte BatteryLevel;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern uint XInputGetState(uint userIndex, out XINPUT_STATE state);

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetBatteryInformation")]
    private static extern uint XInputGetBatteryInformation(uint userIndex, byte devType, out XINPUT_BATTERY_INFORMATION info);

    public static List<XInputSlotBattery> ScanSlots()
    {
        var list = new List<XInputSlotBattery>();
        for (uint slot = 0; slot < 4; slot++)
        {
            try
            {
                // Verify the slot is actually connected via XInputGetState first so sleeping/ghost slots
                // never return phantom Empty (5%) battery levels and trigger bogus low-battery alerts.
                if (XInputGetState(slot, out _) != ERROR_SUCCESS)
                    continue;
                if (XInputGetBatteryInformation(slot, BATTERY_DEVTYPE_GAMEPAD, out var info) != ERROR_SUCCESS)
                    continue;
                var type = (XInputBatteryType)info.BatteryType;
                if (type == XInputBatteryType.Disconnected) continue;
                list.Add(new XInputSlotBattery((int)slot, type, (XInputBatteryLevel)info.BatteryLevel));
            }
            catch
            {
                break;
            }
        }
        return list;
    }
}
