using System.Diagnostics;
using System.Runtime.InteropServices;
using SoGs.Core;
using static SoGs.Interop.HidNative;

namespace SoGs.Interop;

/// <summary>
/// Read-only one-shot HID helpers (input report wait and bounded HidD_GetFeature).
/// Never writes output/feature settings to any device.
/// </summary>
public static class HidOneShot
{
    public static byte[]? ReadFeature(HidCollection col, byte reportId, int timeoutMs = 550)
    {
        if (HidGate.IsSystemReserved(col.UsagePage, col.Usage)) return null;
        if (col.FeatureLen <= 0) return null;

        return RunBounded(() =>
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
        }, timeoutMs);
    }

    internal static T? RunBounded<T>(Func<T?> work, int timeoutMs)
    {
        try
        {
            var task = Task.Run(work);
            return task.Wait(timeoutMs) ? task.Result : default;
        }
        catch
        {
            return default;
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

        IntPtr evt = CreateEvent(IntPtr.Zero, manualReset: false, initialState: false, IntPtr.Zero);
        if (evt == IntPtr.Zero)
        {
            CloseHandle(handle);
            return null;
        }

        // Reuse ONE pinned buffer, OVERLAPPED struct, and kernel Event across discarded reports
        // (avoids 30-100x per-poll Win32 handle/heap churn on 250Hz DualSense Bluetooth streams).
        var buf = new byte[col.InputLen];
        var bufPin = GCHandle.Alloc(buf, GCHandleType.Pinned);
        IntPtr ovPtr = Marshal.AllocHGlobal(Marshal.SizeOf<OverlappedData>());
        bool safeToFree = true;

        try
        {
            HidD_FlushQueue(handle);
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed < timeout)
            {
                var remaining = timeout - sw.Elapsed;
                if (remaining <= TimeSpan.Zero) break;

                Marshal.StructureToPtr(new OverlappedData { EventHandle = evt }, ovPtr, fDeleteOld: false);
                uint read;
                bool ok = ReadFile(handle, bufPin.AddrOfPinnedObject(), (uint)buf.Length, IntPtr.Zero, ovPtr);
                if (!ok)
                {
                    if (Marshal.GetLastWin32Error() != ERROR_IO_PENDING) break;
                    uint wait = WaitForSingleObject(evt, (uint)Math.Max(1, remaining.TotalMilliseconds));
                    if (wait != WAIT_OBJECT_0)
                    {
                        CancelIoEx(handle, ovPtr);
                        if (!GetOverlappedResultEx(handle, ovPtr, out _, 300, alertable: false)
                            && Marshal.GetLastWin32Error() == 258)
                        {
                            safeToFree = false;
                        }
                        break;
                    }
                    if (!GetOverlappedResultEx(handle, ovPtr, out read, 300, alertable: false)) break;
                }
                else
                {
                    if (!GetOverlappedResultEx(handle, ovPtr, out read, 300, alertable: false)) break;
                }

                if (read == 0) break;
                var copy = new byte[read];
                Buffer.BlockCopy(buf, 0, copy, 0, (int)read);
                if (predicate(copy)) return copy;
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
            if (safeToFree)
            {
                Marshal.FreeHGlobal(ovPtr);
                if (bufPin.IsAllocated) bufPin.Free();
                CloseHandle(evt);
                CloseHandle(handle);
            }
        }
    }
}
