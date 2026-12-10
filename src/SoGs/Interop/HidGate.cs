using System.Diagnostics;
using System.Runtime.InteropServices;
using SoGs.Core;
using static SoGs.Interop.HidNative;

namespace SoGs.Interop;

/// <summary>
/// Single safe HID request gate. Refuses system mouse/keyboard collections,
/// serializes queries one-at-a-time with a 1-second timeout and per-turn cap.
/// </summary>
public static class HidGate
{
    public const int MaxAsksPerTurn = 24;
    private static readonly object AskLock = new();
    private static int _asksThisTurn;

    public static void BeginReadingTurn() => Interlocked.Exchange(ref _asksThisTurn, 0);

    public static bool IsSystemReserved(ushort usagePage, ushort usage) =>
        usagePage == 0x0001 && (usage == 0x0002 || usage == 0x0006 || usage == 0x0007);

    public static bool IsVendor(HidCollection c) =>
        c.UsagePage >= 0xFF00 && !IsSystemReserved(c.UsagePage, c.Usage);

    public static byte[] Normalize(byte[] request, byte[] reply)
    {
        if (request.Length > 0 && request[0] == 0x00 && reply.Length > 0 && reply[0] == 0x00)
            return reply[1..];
        return reply;
    }

    public static byte[]? Ask(HidCollection col, byte[] request, TimeSpan timeout, Func<byte[], bool>? matcher = null)
    {
        if (col is null || request is null || request.Length == 0) return null;
        if (IsSystemReserved(col.UsagePage, col.Usage)) return null;
        if (!IsVendor(col)) return null;
        if (col.OutputLen < request.Length || col.InputLen <= 0) return null;

        if (Interlocked.Increment(ref _asksThisTurn) > MaxAsksPerTurn)
        {
            Log.Write($"HidGate: cap of {MaxAsksPerTurn} asks reached for this reading turn.");
            return null;
        }

        lock (AskLock)
        {
            return AskCore(col, request, timeout, matcher);
        }
    }

    private static byte[]? AskCore(HidCollection col, byte[] request, TimeSpan timeout, Func<byte[], bool>? matcher)
    {
        IntPtr handle = CreateFile(
            col.Path,
            GENERIC_READ | GENERIC_WRITE,
            FILE_SHARE_READ | FILE_SHARE_WRITE,
            IntPtr.Zero,
            OPEN_EXISTING,
            FILE_FLAG_OVERLAPPED,
            IntPtr.Zero);

        if (handle == InvalidHandle) return null;

        try
        {
            // Generous input ring buffer prevents concurrent vendor suites (e.g., RGB software) from overflowing replies.
            HidD_SetNumInputBuffers(handle, 64);
            HidD_FlushQueue(handle);

            var outBuf = new byte[col.OutputLen];
            Buffer.BlockCopy(request, 0, outBuf, 0, request.Length);

            if (!WriteOverlapped(handle, outBuf, TimeSpan.FromMilliseconds(Math.Min(1000, timeout.TotalMilliseconds))))
                return null;

            var sw = Stopwatch.StartNew();
            int skipped = 0;
            const int maxSkippedPackets = 32;
            while (sw.Elapsed < timeout)
            {
                var remaining = timeout - sw.Elapsed;
                if (remaining <= TimeSpan.Zero) break;
                var reply = ReadOverlapped(handle, col.InputLen, remaining);
                if (reply is null) return null;
                if (matcher is null || matcher(reply)) return reply;
                // If another suite (e.g., SteelSeries GG RGB) is flooding unrelated opcodes, bail early so caller can retry cleanly.
                if (++skipped >= maxSkippedPackets) return null;
            }
            return null;
        }
        catch (Exception ex)
        {
            Log.Error($"HidGate.Ask({col.HardwareId})", ex);
            return null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    internal static bool WriteOverlapped(IntPtr handle, byte[] buffer, TimeSpan timeout)
    {
        IntPtr evt = CreateEvent(IntPtr.Zero, manualReset: true, initialState: false, IntPtr.Zero);
        if (evt == IntPtr.Zero) return false;

        var bufPin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        IntPtr ovPtr = Marshal.AllocHGlobal(Marshal.SizeOf<OverlappedData>());
        try
        {
            Marshal.StructureToPtr(new OverlappedData { EventHandle = evt }, ovPtr, fDeleteOld: false);
            bool ok = WriteFile(handle, bufPin.AddrOfPinnedObject(), (uint)buffer.Length, IntPtr.Zero, ovPtr);
            if (!ok)
            {
                if (Marshal.GetLastWin32Error() != ERROR_IO_PENDING) return false;
                uint wait = WaitForSingleObject(evt, (uint)Math.Max(1, timeout.TotalMilliseconds));
                if (wait != WAIT_OBJECT_0)
                {
                    CancelIoEx(handle, ovPtr);
                    // Wait unconditionally for kernel IRP cancellation before releasing pinned buffer/OVERLAPPED.
                    GetOverlappedResult(handle, ovPtr, out _, wait: true);
                    return false;
                }
                return GetOverlappedResult(handle, ovPtr, out _, wait: true);
            }
            return GetOverlappedResult(handle, ovPtr, out _, wait: true);
        }
        finally
        {
            Marshal.FreeHGlobal(ovPtr);
            if (bufPin.IsAllocated) bufPin.Free();
            CloseHandle(evt);
        }
    }

    internal static byte[]? ReadOverlapped(IntPtr handle, int length, TimeSpan timeout)
    {
        IntPtr evt = CreateEvent(IntPtr.Zero, manualReset: true, initialState: false, IntPtr.Zero);
        if (evt == IntPtr.Zero) return null;

        var buf = new byte[length];
        var bufPin = GCHandle.Alloc(buf, GCHandleType.Pinned);
        IntPtr ovPtr = Marshal.AllocHGlobal(Marshal.SizeOf<OverlappedData>());
        try
        {
            Marshal.StructureToPtr(new OverlappedData { EventHandle = evt }, ovPtr, fDeleteOld: false);
            uint read;
            bool ok = ReadFile(handle, bufPin.AddrOfPinnedObject(), (uint)buf.Length, IntPtr.Zero, ovPtr);
            if (!ok)
            {
                if (Marshal.GetLastWin32Error() != ERROR_IO_PENDING) return null;
                uint wait = WaitForSingleObject(evt, (uint)Math.Max(1, timeout.TotalMilliseconds));
                if (wait != WAIT_OBJECT_0)
                {
                    CancelIoEx(handle, ovPtr);
                    // Wait unconditionally for kernel IRP cancellation before releasing pinned buffer/OVERLAPPED.
                    GetOverlappedResult(handle, ovPtr, out _, wait: true);
                    return null;
                }
                if (!GetOverlappedResult(handle, ovPtr, out read, wait: true)) return null;
            }
            else
            {
                if (!GetOverlappedResult(handle, ovPtr, out read, wait: true)) return null;
            }

            if (read == 0) return null;
            return read == buf.Length ? buf : buf[..(int)read];
        }
        finally
        {
            Marshal.FreeHGlobal(ovPtr);
            if (bufPin.IsAllocated) bufPin.Free();
            CloseHandle(evt);
        }
    }
}
