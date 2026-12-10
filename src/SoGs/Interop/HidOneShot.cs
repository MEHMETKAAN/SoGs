using System.Diagnostics;
using SoGs.Core;
using static SoGs.Interop.HidNative;

namespace SoGs.Interop;

/// <summary>
/// Read-only one-shot HID helpers (input report wait and HidD_GetFeature).
/// Never writes output/feature settings to any device.
/// </summary>
public static class HidOneShot
{
    public static byte[]? ReadFeature(HidCollection col, byte reportId)
    {
        if (HidGate.IsSystemReserved(col.UsagePage, col.Usage)) return null;
        if (col.FeatureLen <= 0) return null;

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
            // Some HID stacks allow GetFeature on metadata-only handle.
            handle = CreateFile(col.Path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (handle == InvalidHandle) return null;
        }

        try
        {
            var buf = new byte[col.FeatureLen];
            buf[0] = reportId;
            return HidD_GetFeature(handle, buf, (uint)buf.Length) ? buf : null;
        }
        catch (Exception ex)
        {
            Log.Error($"HidOneShot.ReadFeature({col.HardwareId}, 0x{reportId:X2})", ex);
            return null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    public static byte[]? WaitForReport(HidCollection col, Func<byte[], bool> predicate, TimeSpan timeout)
    {
        if (HidGate.IsSystemReserved(col.UsagePage, col.Usage)) return null;
        if (col.InputLen <= 0) return null;

        IntPtr handle = CreateFile(
            col.Path,
            GENERIC_READ,
            FILE_SHARE_READ | FILE_SHARE_WRITE,
            IntPtr.Zero,
            OPEN_EXISTING,
            FILE_FLAG_OVERLAPPED,
            IntPtr.Zero);

        if (handle == InvalidHandle) return null;

        try
        {
            HidD_FlushQueue(handle);
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed < timeout)
            {
                var remaining = timeout - sw.Elapsed;
                if (remaining <= TimeSpan.Zero) break;

                var report = HidGate.ReadOverlapped(handle, col.InputLen, remaining);
                if (report is null) break;
                if (predicate(report)) return report;
            }
            return null;
        }
        catch (Exception ex)
        {
            Log.Error($"HidOneShot.WaitForReport({col.HardwareId})", ex);
            return null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }
}
