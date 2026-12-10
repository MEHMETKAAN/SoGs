using SoGs.Core;
using SoGs.Interop;
using SoGs.Providers;

namespace SoGs.Tests;

public static class BluetoothXInputExporterTests
{
    [Fact]
    public static void BluetoothPnp_ClassicBtChildBatteryAndRootConnected_MergesAsConnected()
    {
        var updated = new DateTime(2026, 12, 10, 11, 55, 0, DateTimeKind.Utc);
        var raw = new List<RawBtNode>
        {
            // Classic BT root has IsConnected = true and friendly name, but no battery property.
            new("BTHENUM", "aa11bb22cc33", "WH-1000XM5", null, null, IsConnected: true, IsRoot: true, ClassOfDevice: 0x240404),
            // Classic BT Hands-Free AG child has battery %, but Windows always reports IsConnected = false on child!
            new("BTHENUM", "aa11bb22cc33", "WH-1000XM5 Hands-Free AG", 85, updated, IsConnected: false, IsRoot: false, ClassOfDevice: null),
        };

        var merged = BluetoothPnp.MergeRawNodes(raw);
        Assert.Equal(1, merged.Count);
        Assert.Equal("WH-1000XM5", merged[0].Name);
        Assert.Equal(85, merged[0].Percent);
        Assert.True(merged[0].IsConnected, "Classic BT child battery must inherit root IsConnected=true.");
        Assert.Equal(DeviceKind.Headset, merged[0].Kind);
        Assert.DoesNotContain("aa11bb22cc33", merged[0].AddressHash, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public static void BluetoothPnp_DisconnectedNodeWithOldTimestamp_PreservesIsConnectedFalseAndUpdatedUtc()
    {
        var stale = new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc);
        var raw = new List<RawBtNode>
        {
            new("BTHLE", "4177b64b9a28", "Aerox 3 WL", 60, stale, IsConnected: false, IsRoot: true, ClassOfDevice: null),
        };

        var merged = BluetoothPnp.MergeRawNodes(raw);
        Assert.Equal(1, merged.Count);
        Assert.False(merged[0].IsConnected);
        Assert.Equal(stale, merged[0].UpdatedUtc);
        Assert.True(merged[0].IsLowEnergy);
    }

    [Fact]
    public static void BluetoothProvider_Aerox3WlBle_AssignsCanonicalAeroxKey()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        var btDevices = new List<BluetoothBatteryDevice>
        {
            new(BluetoothPnp.HashAddress("4177b64b9a28"), "Aerox 3 WL", 42, now.AddMinutes(-1), IsConnected: true, IsLowEnergy: true, DeviceKind.Mouse, "4177b64b9a28"),
            new(BluetoothPnp.HashAddress("ac361b84490e"), "DualSense Wireless Controller", 35, now.AddMinutes(-1), IsConnected: true, IsLowEnergy: false, DeviceKind.Controller, "ac361b84490e"),
        };

        var provider = new BluetoothProvider();
        var readings = provider.FromDevices(btDevices, now).ToList();
        Assert.Equal(2, readings.Count);
        Assert.Equal(SteelSeriesProvider.Aerox3CanonicalKey, readings[0].CanonicalKey);
        Assert.Equal(42, readings[0].Reading.Percent);
        Assert.Equal(DualSenseProvider.BuildCanonicalKey("ac361b84490e"), readings[1].CanonicalKey);
    }

    [Fact]
    public static void XInputProvider_MapsDiscreteBatteryLevels_AndWiredType()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        var slots = new List<XInputSlotBattery>
        {
            new(0, XInputBatteryType.Alkaline, XInputBatteryLevel.Low),
            new(1, XInputBatteryType.Wired, XInputBatteryLevel.Full),
        };

        var provider = new XInputProvider();
        var readings = provider.FromSlots(slots, now).ToList();
        Assert.Equal(2, readings.Count);
        Assert.Equal(CoarseLevel.Low, readings[0].Reading.Coarse);
        Assert.Null(readings[0].Reading.Percent);
        Assert.Equal(ReadingKind.WiredNoBattery, readings[1].Reading.Kind);
    }

    [Fact]
    public static void DeviceIdExporter_FormatsReadableVidPidSummary_AndContainsNoMachineOrUserOrRawMac()
    {
        var cols = new List<HidCollection>
        {
            new(@"\\?\hid#vid_1038&pid_2269&mi_03#8&abc", 0x1038, 0x2269, 0xFFC0, 0x0001, 64, 64, 0, "Arctis Nova 3 Wireless"),
            new(@"\\?\hid#vid_054c&pid_0ce6#8&0000_ac361b84490e", 0x054C, 0x0CE6, 0x0001, 0x0005, 78, 78, 64, "Wireless Controller"),
        };
        var bt = new List<BluetoothBatteryDevice>
        {
            new(BluetoothPnp.HashAddress("4177b64b9a28"), "Aerox 3 WL", 42, DateTime.UtcNow, true, true, DeviceKind.Mouse, "4177b64b9a28"),
        };

        string report = DeviceIdExporter.FormatReport(cols, bt);
        Assert.Contains("1038:2269", report);
        Assert.Contains("054C:0CE6", report);
        Assert.Contains("0xFFC0", report);
        Assert.Contains("Aerox 3 WL", report);
        Assert.DoesNotContain("ac361b84490e", report, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("4177b64b9a28", report, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Environment.UserName, report, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Environment.MachineName, report, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public static void BluetoothPnp_RejectsInvalidBatterySentinel255_AndMatchesAmpersandMacPath()
    {
        Assert.Null(BluetoothPnp.ParseBatteryByte(0xFF));
        Assert.Null(BluetoothPnp.ParseBatteryByte(101));
        Assert.Equal(100, BluetoothPnp.ParseBatteryByte(100));
        Assert.Equal("aa11bb22cc33", BluetoothPnp.ExtractAddressFromInstanceId(@"BTHENUM\{0000111e-0000-1000-8000-00805f9b34fb}_VID&0002054c\7&1a2b&0&aa11bb22cc33_C00000000"));
    }

    [Fact]
    public static void BluetoothProvider_DisconnectedWithNullTimestamp_DoesNotStampNowUtc()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        var btDevices = new List<BluetoothBatteryDevice>
        {
            new(BluetoothPnp.HashAddress("4177b64b9a28"), "Aerox 3 WL", 50, UpdatedUtc: null, IsConnected: false, IsLowEnergy: true, DeviceKind.Mouse, "4177b64b9a28"),
        };

        var readings = new BluetoothProvider().FromDevices(btDevices, now).ToList();
        Assert.Equal(1, readings.Count);
        Assert.False(readings[0].IsConnected);
        Assert.Equal(DateTime.MinValue, readings[0].Reading.ReadUtc);
    }
}
