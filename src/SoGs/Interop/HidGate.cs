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
    public const int MaxAsksPerTurn = 96;
    private static readonly object AskLock = new();
    private static int _asksThisTurn;

    public static void BeginReadingTurn() => Interlocked.Exchange(ref _asksThisTurn, 0);

    public static bool IsSystemReserved(ushort usagePage, ushort usage) =>
        usagePage == 0x0001 && (usage == 0x0002 || usage == 0x0006 || usage == 0x0007);

    public static bool IsVendor(HidCollection c) =>
        c.UsagePage >= 0xFF00 && !IsSystemReserved(c.UsagePage, c.Usage);

    public static bool CanAsk(HidCollection c, bool allowConsumerControl = false) =>
        !IsSystemReserved(c.UsagePage, c.Usage)
        && (IsVendor(c) || (allowConsumerControl && c.UsagePage == 0x000C && c.Usage == 0x0001));

    public static byte[] Normalize(byte[] request, byte[] reply)
    {
        if (request.Length > 0 && request[0] == 0x00 && reply.Length > 0 && reply[0] == 0x00)
            return reply[1..];
        return reply;
    }

    public static byte[]? Ask(HidCollection col, byte[] request, TimeSpan timeout, Func<byte[], bool>? matcher = null, bool allowConsumerControl = false)
    {
        if (col is null || request is null || request.Length == 0) return null;
        if (!CanAsk(col, allowConsumerControl)) return null;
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

    /// <summary>
    /// Writes a request on <paramref name="sendCol"/> while listening across multiple sibling vendor collections
    /// (required for Logitech HID++ 2.0 where a short 0x10 request may receive a long 0x11 response on a sibling collection).
    /// </summary>
    public static byte[]? AskMulti(
        IReadOnlyList<HidCollection> listenCols,
        HidCollection sendCol,
        byte[] request,
        TimeSpan timeout,
        Func<byte[], bool> matcher)
    {
        if (sendCol is null || request is null || request.Length == 0) return null;
        if (!CanAsk(sendCol)) return null;
        if (sendCol.OutputLen < request.Length) return null;

        if (Interlocked.Increment(ref _asksThisTurn) > MaxAsksPerTurn)
        {
            Log.Write($"HidGate: cap of {MaxAsksPerTurn} asks reached during AskMulti({sendCol.HardwareId}).");
            return null;
        }

        var validListen = listenCols
            .Where(c => CanAsk(c) && c.InputLen > 0)
            .GroupBy(c => c.Path, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();
        if (validListen.Count == 0) return null;

        lock (AskLock)
        {
            return AskMultiCore(validListen, sendCol, request, timeout, matcher);
        }
    }

    private static byte[]? AskMultiCore(
        List<HidCollection> listenCols,
        HidCollection sendCol,
        byte[] request,
        TimeSpan timeout,
        Func<byte[], bool> matcher)
    {
        var handles = new List<(HidCollection Col, IntPtr Handle)>();
        IntPtr sendHandle = InvalidHandle;
        try
        {
            foreach (var c in listenCols)
            {
                bool isSender = string.Equals(c.Path, sendCol.Path, StringComparison.OrdinalIgnoreCase);
                IntPtr h = CreateFile(
                    c.Path,
                    isSender ? (GENERIC_READ | GENERIC_WRITE) : GENERIC_READ,
                    FILE_SHARE_READ | FILE_SHARE_WRITE,
                    IntPtr.Zero,
                    OPEN_EXISTING,
                    FILE_FLAG_OVERLAPPED,
                    IntPtr.Zero);
                if (h == InvalidHandle) continue;
                HidD_SetNumInputBuffers(h, 64);
                HidD_FlushQueue(h);
                handles.Add((c, h));
                if (isSender) sendHandle = h;
            }

            if (sendHandle == InvalidHandle)
            {
                sendHandle = CreateFile(
                    sendCol.Path,
                    GENERIC_READ | GENERIC_WRITE,
                    FILE_SHARE_READ | FILE_SHARE_WRITE,
                    IntPtr.Zero,
                    OPEN_EXISTING,
                    FILE_FLAG_OVERLAPPED,
                    IntPtr.Zero);
                if (sendHandle == InvalidHandle) return null;
                handles.Add((sendCol, sendHandle));
            }

            var outBuf = new byte[sendCol.OutputLen];
            Buffer.BlockCopy(request, 0, outBuf, 0, request.Length);
            if (!WriteOverlapped(sendHandle, outBuf, TimeSpan.FromMilliseconds(Math.Min(1000, timeout.TotalMilliseconds))))
                return null;

            IntPtr cancelEvt = CreateEvent(IntPtr.Zero, manualReset: true, initialState: false, IntPtr.Zero);
            if (cancelEvt == IntPtr.Zero) return null;

            byte[]? matched = null;
            using var signal = new ManualResetEventSlim(false);
            var taskMap = new List<(IntPtr Handle, Task Task)>(handles.Count);
            int cancelled = 0;

            try
            {
                foreach (var (col, h) in handles)
                {
                    if (col.InputLen <= 0) continue;
                    var colCopy = col;
                    var hCopy = h;
                    var t = Task.Run(() =>
                    {
                        var sw = Stopwatch.StartNew();
                        int skipped = 0;
                        while (Volatile.Read(ref cancelled) == 0 && sw.Elapsed < timeout && skipped < 32)
                        {
                            var remaining = timeout - sw.Elapsed;
                            if (remaining <= TimeSpan.Zero) break;
                            var reply = ReadOverlapped(hCopy, colCopy.InputLen, remaining, cancelEvt);
                            if (reply is null) break;
                            if (matcher(reply))
                            {
                                if (Interlocked.CompareExchange(ref matched, reply, null) is null)
                                {
                                    Interlocked.Exchange(ref cancelled, 1);
                                    SetEvent(cancelEvt);
                                    signal.Set();
                                }
                                return;
                            }
                            skipped++;
                        }
                    });
                    taskMap.Add((h, t));
                }

                signal.Wait(timeout);
                Interlocked.Exchange(ref cancelled, 1);
                SetEvent(cancelEvt);

                // Cancel pending I/O on sibling handles and wait before closing so no live task ever touches a reused OS handle.
                foreach (var (h, t) in taskMap)
                {
                    if (!t.IsCompleted)
                        CancelIoEx(h, IntPtr.Zero);
                }

                Task.WaitAll(taskMap.Select(x => x.Task).ToArray(), TimeSpan.FromMilliseconds(900));

                // Close only handles whose reader tasks have cleanly exited; never close a handle still referenced by a hung driver thread.
                var hungHandles = new HashSet<IntPtr>();
                foreach (var (h, t) in taskMap)
                {
                    if (!t.IsCompleted)
                    {
                        hungHandles.Add(h);
                        Log.Write($"HidGate.AskMulti({sendCol.HardwareId}): deferring CloseHandle for unresponsive HID driver task.");
                    }
                }
                if (hungHandles.Count > 0)
                    handles.RemoveAll(x => hungHandles.Contains(x.Handle));

                return matched;
            }
            finally
            {
                // Only close cancelEvt once all reader tasks have stopped referencing it.
                if (taskMap.All(x => x.Task.IsCompleted))
                    CloseHandle(cancelEvt);
            }
        }
        catch (Exception ex)
        {
            Log.Error($"HidGate.AskMulti({sendCol.HardwareId})", ex);
            return null;
        }
        finally
        {
            foreach (var (_, h) in handles)
                CloseHandle(h);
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
                    GetOverlappedResultEx(handle, ovPtr, out _, 300, alertable: false);
                    return false;
                }
                return GetOverlappedResultEx(handle, ovPtr, out _, 300, alertable: false);
            }
            return GetOverlappedResultEx(handle, ovPtr, out _, 300, alertable: false);
        }
        finally
        {
            Marshal.FreeHGlobal(ovPtr);
            if (bufPin.IsAllocated) bufPin.Free();
            CloseHandle(evt);
        }
    }

    internal static byte[]? ReadOverlapped(IntPtr handle, int length, TimeSpan timeout, IntPtr cancelEvent = default)
    {
        IntPtr evt = CreateEvent(IntPtr.Zero, manualReset: true, initialState: false, IntPtr.Zero);
        if (evt == IntPtr.Zero) return null;

        var buf = new byte[length];
        var bufPin = GCHandle.Alloc(buf, GCHandleType.Pinned);
        IntPtr ovPtr = Marshal.AllocHGlobal(Marshal.SizeOf<OverlappedData>());
        bool safeToFree = true;
        try
        {
            Marshal.StructureToPtr(new OverlappedData { EventHandle = evt }, ovPtr, fDeleteOld: false);
            uint read;
            bool ok = ReadFile(handle, bufPin.AddrOfPinnedObject(), (uint)buf.Length, IntPtr.Zero, ovPtr);
            if (!ok)
            {
                if (Marshal.GetLastWin32Error() != ERROR_IO_PENDING) return null;
                uint waitMs = (uint)Math.Max(1, timeout.TotalMilliseconds);
                uint wait = cancelEvent != IntPtr.Zero
                    ? WaitForMultipleObjects(2, new[] { evt, cancelEvent }, waitAll: false, waitMs)
                    : WaitForSingleObject(evt, waitMs);
                if (wait != WAIT_OBJECT_0)
                {
                    CancelIoEx(handle, ovPtr);
                    if (!GetOverlappedResultEx(handle, ovPtr, out _, 300, alertable: false)
                        && Marshal.GetLastWin32Error() == 258) // WAIT_TIMEOUT — kernel IRP still owns buffer/OVERLAPPED
                    {
                        safeToFree = false;
                    }
                    return null;
                }
                if (!GetOverlappedResultEx(handle, ovPtr, out read, 300, alertable: false)) return null;
            }
            else
            {
                if (!GetOverlappedResultEx(handle, ovPtr, out read, 300, alertable: false)) return null;
            }

            if (read == 0) return null;
            return read == buf.Length ? buf : buf[..(int)read];
        }
        finally
        {
            if (safeToFree)
            {
                Marshal.FreeHGlobal(ovPtr);
                if (bufPin.IsAllocated) bufPin.Free();
                CloseHandle(evt);
            }
        }
    }
}
