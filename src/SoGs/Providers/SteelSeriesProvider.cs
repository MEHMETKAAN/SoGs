using SoGs.Core;
using SoGs.Interop;

namespace SoGs.Providers;

public sealed class SteelSeriesProvider : IStandaloneProvider
{
    public const ushort Vid = 0x1038;
    public const string VendorHex = "1038";
    public const string Nova3CanonicalKey = "steelseries:arctis-nova-3-wireless";
    public const string Aerox3CanonicalKey = "steelseries:aerox-3-wireless";

    private static readonly TimeSpan[] AskTimeouts =
    {
        TimeSpan.FromMilliseconds(250),
        TimeSpan.FromMilliseconds(300),
        TimeSpan.FromMilliseconds(350),
        TimeSpan.FromMilliseconds(450),
    };
    private static readonly int[] RetryDelaysMs = { 40, 80, 120 };
    private static readonly byte[] NovaStatusRequest = { 0x00, 0xB0 };
    private static readonly byte[] AeroxWiredRequest = { 0x00, 0x92 };
    private static readonly byte[] AeroxDongleRequest = { 0x00, 0xD2 };

    private sealed record DeviceSpec(
        string CanonicalKey,
        string DefaultName,
        ushort[] Pids,
        int InterfaceIndex,
        ushort UsagePage,
        byte[]? Request,
        DeviceKind Kind,
        ConnectionKind Connection,
        bool IsNova3WiredFallback = false);

    private static readonly DeviceSpec[] Specs =
    {
        new(Nova3CanonicalKey, "Arctis Nova 3 Wireless", new ushort[] { 0x2269, 0x226D }, 3, 0xFFC0, NovaStatusRequest, DeviceKind.Headset, ConnectionKind.Dongle),
        new(Nova3CanonicalKey, "Arctis Nova 3 Wireless", new ushort[] { 0x2267 },         0, 0xFFC0, NovaStatusRequest, DeviceKind.Headset, ConnectionKind.Wired, IsNova3WiredFallback: true),
        new(Aerox3CanonicalKey, "Aerox 3 Wireless",      new ushort[] { 0x183A, 0x187A }, 3, 0x0000, AeroxWiredRequest, DeviceKind.Mouse,   ConnectionKind.Wired),
        new(Aerox3CanonicalKey, "Aerox 3 Wireless",      new ushort[] { 0x1838, 0x1878 }, 3, 0x0000, AeroxDongleRequest, DeviceKind.Mouse,  ConnectionKind.Dongle),
    };

    private static readonly Dictionary<ushort, DeviceSpec> ByPid = Specs
        .SelectMany(s => s.Pids.Select(p => (Pid: p, Spec: s)))
        .ToDictionary(x => x.Pid, x => x.Spec);

    public string Name => "SteelSeries";

    public IEnumerable<DeviceReading> Discover(ProviderReadContext context) =>
        Discover(
            context.Collections,
            (c, req, timeout) => HidGate.Ask(c, req, timeout, r =>
            {
                var n = HidGate.Normalize(req, r);
                return n.Length >= 2 && (req.Length < 2 || n[0] == req[1]);
            }),
            context.NowUtc,
            context.IsHidden,
            retryPauseMs: RetryDelaysMs,
            allowActiveQuery: context.Settings.IsVendorAllowed(VendorHex));

    internal IEnumerable<DeviceReading> Discover(
        IReadOnlyList<HidCollection> collections,
        Func<HidCollection, byte[], byte[]?> asker,
        DateTime nowUtc,
        Func<string, bool>? isHidden = null,
        bool allowActiveQuery = true) =>
        Discover(collections, (c, req, _) => asker(c, req), nowUtc, isHidden, retryPauseMs: Array.Empty<int>(), allowActiveQuery: allowActiveQuery);

    internal IEnumerable<DeviceReading> Discover(
        IReadOnlyList<HidCollection> collections,
        Func<HidCollection, byte[], TimeSpan, byte[]?> asker,
        DateTime nowUtc,
        Func<string, bool>? isHidden = null,
        int[]? retryPauseMs = null,
        bool allowActiveQuery = true)
    {
        var results = new List<DeviceReading>();
        var grouped = collections
            .Where(c => c.Vid == Vid && ByPid.ContainsKey(c.Pid))
            .GroupBy(c => c.Pid);

        foreach (var group in grouped)
        {
            ushort pid = group.Key;
            var spec = ByPid[pid];
            if (isHidden is not null && isHidden(spec.CanonicalKey))
                continue;

            var cols = group.ToList();
            BatteryReading reading;
            if (!allowActiveQuery)
            {
                // Hold off active HID output queries until the user explicitly clicks "Allow" for this vendor.
                reading = BatteryReading.NeedsPermission(spec.Connection, nowUtc);
            }
            else
            {
                reading = ReadSpec(spec, cols, asker, nowUtc, retryPauseMs ?? Array.Empty<int>());
            }

            int priority = spec.Connection == ConnectionKind.Wired ? 30 : 20;

            results.Add(new DeviceReading(
                RawKey: $"steelseries:{pid:X4}",
                CanonicalKey: spec.CanonicalKey,
                DefaultName: spec.DefaultName,
                HardwareId: $"{Vid:X4}:{pid:X4}",
                ProviderName: Name,
                Kind: spec.Kind,
                Reading: reading,
                IsConnected: reading.Kind is ReadingKind.Ok or ReadingKind.WiredNoBattery or ReadingKind.NeedsPermission,
                TransportPriority: priority));
        }

        return results;
    }

    private static BatteryReading ReadSpec(
        DeviceSpec spec,
        List<HidCollection> cols,
        Func<HidCollection, byte[], TimeSpan, byte[]?> asker,
        DateTime nowUtc,
        int[] retryPauseMs)
    {
        string miToken = $"&mi_{spec.InterfaceIndex:D2}";
        var target = cols.FirstOrDefault(c =>
            HidGate.IsVendor(c)
            && spec.Request is not null
            && c.OutputLen >= spec.Request.Length
            && c.InputLen > 0
            && (spec.UsagePage == 0 || c.UsagePage == spec.UsagePage)
            && c.Path.Contains(miToken, StringComparison.OrdinalIgnoreCase));

        // PID 0x2267 (Arctis Nova 3 wired): never probe an unknown UsagePage; fall back cleanly to WiredNoBattery.
        if (target is null)
        {
            if (spec.IsNova3WiredFallback)
                return BatteryReading.WiredConnected(nowUtc, isCharging: true);
            return BatteryReading.NoData(spec.Connection, nowUtc);
        }

        // Retry up to 3 times ONLY on null timeout (e.g., colliding with SteelSeries GG RGB 0x61 traffic on MI_03).
        // If the dongle explicitly answers "off/disconnected", return immediately on attempt 1.
        byte[]? rawReply = null;
        for (int attempt = 0; attempt < AskTimeouts.Length; attempt++)
        {
            rawReply = asker(target, spec.Request!, AskTimeouts[attempt]);
            if (rawReply is not null && rawReply.Length >= 2) break;
            if (attempt < retryPauseMs.Length && retryPauseMs[attempt] > 0)
                Thread.Sleep(retryPauseMs[attempt]);
        }

        if (rawReply is null || rawReply.Length < 2)
        {
            if (spec.IsNova3WiredFallback)
                return BatteryReading.WiredConnected(nowUtc, isCharging: true);
            return BatteryReading.NoData(spec.Connection, nowUtc);
        }

        var normalized = HidGate.Normalize(spec.Request!, rawReply);
        BatteryReading? parsed = spec.CanonicalKey == Nova3CanonicalKey
            ? ParseNova3(normalized, spec.Connection, nowUtc)
            : ParseAerox(normalized, spec.Connection, nowUtc);

        if (parsed is not null) return parsed;
        return spec.IsNova3WiredFallback
            ? BatteryReading.WiredConnected(nowUtc, isCharging: true)
            : BatteryReading.Disconnected(spec.Connection, nowUtc);
    }

    internal static BatteryReading? ParseNova3(byte[] d, ConnectionKind conn, DateTime nowUtc)
    {
        if (d.Length < 5) return null;
        if (d[1] == 0x02) return null; // Headset off or out of range.
        int pct = d[3];
        if (pct < 0 || pct > 100) return null;
        bool charging = d[4] == 0x01;
        return BatteryReading.FromPercent(pct, charging, conn, nowUtc);
    }

    internal static BatteryReading? ParseAerox(byte[] d, ConnectionKind conn, DateTime nowUtc)
    {
        if (d.Length < 2) return null;
        int rawLevel = d[1] & 0x7F;
        // Aerox reports 1..21 in 5% steps: (level - 1) * 5 -> 0..100%.
        if (rawLevel < 1 || rawLevel > 21) return null;
        int pct = (rawLevel - 1) * 5;
        bool charging = (d[1] & 0x80) != 0;
        return BatteryReading.FromPercent(pct, charging, conn, nowUtc);
    }
}
