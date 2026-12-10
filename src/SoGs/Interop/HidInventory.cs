using System.Runtime.InteropServices;
using System.Text;
using SoGs.Core;
using static SoGs.Interop.HidNative;

namespace SoGs.Interop;

public sealed record HidCollection(
    string Path,
    ushort Vid,
    ushort Pid,
    ushort UsagePage,
    ushort Usage,
    int InputLen,
    int OutputLen,
    int FeatureLen,
    string Product)
{
    public string HardwareId => $"{Vid:X4}:{Pid:X4}";
}

public static class HidInventory
{
    private const int HIDP_STATUS_SUCCESS = 0x00110000;

    public static List<HidCollection> Scan()
    {
        var list = new List<HidCollection>();
        HidD_GetHidGuid(out Guid hidGuid);

        IntPtr set = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (set == InvalidHandle)
        {
            Log.Write($"HidInventory: SetupDiGetClassDevs failed (err {Marshal.GetLastWin32Error()}).");
            return list;
        }

        try
        {
            for (uint index = 0; ; index++)
            {
                var iface = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
                if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hidGuid, index, ref iface))
                    break;

                string? path = GetInterfacePath(set, ref iface);
                if (string.IsNullOrEmpty(path)) continue;

                var col = InspectPath(path);
                if (col is not null) list.Add(col);
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }

        return list;
    }

    private static string? GetInterfacePath(IntPtr set, ref SP_DEVICE_INTERFACE_DATA iface)
    {
        SetupDiGetDeviceInterfaceDetail(set, ref iface, IntPtr.Zero, 0, out uint required, IntPtr.Zero);
        if (required <= 4) return null;

        IntPtr buf = Marshal.AllocHGlobal((int)required);
        try
        {
            Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
            if (!SetupDiGetDeviceInterfaceDetail(set, ref iface, buf, required, out _, IntPtr.Zero))
                return null;
            return Marshal.PtrToStringUni(IntPtr.Add(buf, 4));
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
    }

    private static HidCollection? InspectPath(string path)
    {
        // Zero desired access opens metadata only without triggering OS mouse/keyboard exclusive lock.
        IntPtr handle = CreateFile(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        if (handle == InvalidHandle) return null;

        try
        {
            var attrs = new HIDD_ATTRIBUTES { Size = Marshal.SizeOf<HIDD_ATTRIBUTES>() };
            if (!HidD_GetAttributes(handle, ref attrs)) return null;

            if (!HidD_GetPreparsedData(handle, out IntPtr preparsed)) return null;
            HIDP_CAPS caps;
            try
            {
                if (HidP_GetCaps(preparsed, out caps) != HIDP_STATUS_SUCCESS) return null;
            }
            finally
            {
                HidD_FreePreparsedData(preparsed);
            }

            string product = ReadProductString(handle);
            return new HidCollection(
                path,
                attrs.VendorID,
                attrs.ProductID,
                caps.UsagePage,
                caps.Usage,
                caps.InputReportByteLength,
                caps.OutputReportByteLength,
                caps.FeatureReportByteLength,
                product);
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private static string ReadProductString(IntPtr handle)
    {
        var buf = new byte[256];
        if (!HidD_GetProductString(handle, buf, (uint)buf.Length)) return string.Empty;
        string raw = Encoding.Unicode.GetString(buf);
        int nul = raw.IndexOf('\0');
        return (nul >= 0 ? raw[..nul] : raw).Trim();
    }
}
