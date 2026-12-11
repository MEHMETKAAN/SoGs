using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using SoGs.Core;
using static SoGs.Interop.HidNative;

namespace SoGs.Interop;

public sealed record SniffedHidDevice(
    ushort Vid,
    ushort Pid,
    string ProductName,
    bool HasTraffic,
    IReadOnlyList<string> InterfaceSummaries,
    IReadOnlyList<string> SamplePacketsHex)
{
    public string HardwareId => $"{Vid:X4}:{Pid:X4}";
}

/// <summary>
/// Strictly read-only passive HID listener for the guided "Report a device" wizard.
/// Never writes output/feature reports and always skips system keyboard/mouse collections for safety.
/// </summary>
public static partial class HidPassiveSniffer
{
    private const int MaxSamplesPerDevice = 6;
    private const int MaxBytesPerSample = 24;

    public static async Task<List<SniffedHidDevice>> ListenAsync(
        TimeSpan duration,
        Action<int>? onActiveDeviceCountChanged,
        CancellationToken ct)
    {
        var collections = await Task.Run(HidInventory.Scan, ct).ConfigureAwait(false);
        var groups = collections
            .Where(c => c.Vid != 0 && c.Pid != 0)
            .GroupBy(c => (c.Vid, c.Pid))
            .OrderBy(g => g.Key.Vid)
            .ThenBy(g => g.Key.Pid)
            .ToList();

        var packetMap = new ConcurrentDictionary<(ushort Vid, ushort Pid), ConcurrentDictionary<string, byte>>();
        var activeDevices = new ConcurrentDictionary<(ushort Vid, ushort Pid), byte>();

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linkedCts.CancelAfter(duration);
        var token = linkedCts.Token;

        var tasks = new List<Task>();
        foreach (var grp in groups)
        {
            var readable = grp
                .Where(c => !HidGate.IsSystemReserved(c.UsagePage, c.Usage) && c.InputLen > 0)
                .Take(4)
                .ToList();

            foreach (var col in readable)
            {
                var captured = col;
                tasks.Add(Task.Run(() => ListenCollection(captured, packetMap, activeDevices, onActiveDeviceCountChanged, token), CancellationToken.None));
            }
        }

        try
        {
            await Task.Delay(duration, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Normal early stop ("Finish listening") or duration elapsed.
        }

        linkedCts.Cancel();
        try
        {
            await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromMilliseconds(900)).ConfigureAwait(false);
        }
        catch
        {
            // Bounded drain timeout keeps wizard responsive even if a driver is slow to cancel IRP.
        }

        var results = new List<SniffedHidDevice>(groups.Count);
        foreach (var grp in groups)
        {
            string product = grp.Select(c => c.Product).FirstOrDefault(p => !string.IsNullOrWhiteSpace(p)) ?? $"{grp.Key.Vid:X4}:{grp.Key.Pid:X4}";
            var ifaces = grp
                .OrderBy(c => c.UsagePage)
                .ThenBy(c => c.Usage)
                .Select(c =>
                {
                    string mi = ExtractMi(c.Path);
                    string miTag = string.IsNullOrEmpty(mi) ? "" : $" {mi}";
                    return $"UsagePage=0x{c.UsagePage:X4} Usage=0x{c.Usage:X4} In={c.InputLen} Out={c.OutputLen} Feat={c.FeatureLen}{miTag}";
                })
                .Distinct()
                .ToList();

            var samples = packetMap.TryGetValue(grp.Key, out var bag)
                ? bag.Keys.OrderBy(s => s, StringComparer.Ordinal).Take(MaxSamplesPerDevice).ToList()
                : new List<string>();

            results.Add(new SniffedHidDevice(
                grp.Key.Vid,
                grp.Key.Pid,
                product,
                activeDevices.ContainsKey(grp.Key),
                ifaces,
                samples));
        }

        return results;
    }

    private static void ListenCollection(
        HidCollection col,
        ConcurrentDictionary<(ushort Vid, ushort Pid), ConcurrentDictionary<string, byte>> packetMap,
        ConcurrentDictionary<(ushort Vid, ushort Pid), byte> activeDevices,
        Action<int>? onActiveCount,
        CancellationToken ct)
    {
        IntPtr handle = CreateFile(
            col.Path,
            GENERIC_READ,
            FILE_SHARE_READ | FILE_SHARE_WRITE,
            IntPtr.Zero,
            OPEN_EXISTING,
            FILE_FLAG_OVERLAPPED,
            IntPtr.Zero);

        if (handle == InvalidHandle) return;

        try
        {
            HidD_FlushQueue(handle);
            var key = (col.Vid, col.Pid);
            var samples = packetMap.GetOrAdd(key, _ => new ConcurrentDictionary<string, byte>(StringComparer.Ordinal));

            while (!ct.IsCancellationRequested)
            {
                var report = HidGate.ReadOverlapped(handle, col.InputLen, TimeSpan.FromMilliseconds(250));
                if (report is null || report.Length == 0) continue;

                if (activeDevices.TryAdd(key, 1))
                    onActiveCount?.Invoke(activeDevices.Count);

                if (samples.Count < MaxSamplesPerDevice)
                {
                    int len = Math.Min(report.Length, MaxBytesPerSample);
                    string hex = $"UP=0x{col.UsagePage:X4} U=0x{col.Usage:X4} len={report.Length}: {Convert.ToHexString(report, 0, len)}";
                    samples.TryAdd(hex, 1);
                }
            }
        }
        catch
        {
            // Ignore unreadable vendor handles cleanly.
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private static string ExtractMi(string path)
    {
        var m = MiRegex().Match(path);
        return m.Success ? m.Value.ToUpperInvariant() : "";
    }

    [GeneratedRegex(@"MI_[0-9A-F]{2}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MiRegex();
}
