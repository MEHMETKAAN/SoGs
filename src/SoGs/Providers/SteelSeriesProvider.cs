using SoGs.Core;
using SoGs.Interop;

namespace SoGs.Providers;

/// <summary>
/// Data-driven SteelSeries wireless peripheral provider (VID 0x1038).
/// Reads model definitions dynamically from DeviceCatalog (bundled + remotely synced devices.json),
/// covering Arctis wireless headsets and Aerox / Prime / Rival wireless mice.
/// </summary>
public sealed class SteelSeriesProvider : IStandaloneProvider
{
    public const ushort Vid = 0x1038;
    public const string VendorHex = "1038";
    public const string Nova3CanonicalKey = "steelseries:arctis-nova-3-wireless";
    public const string Aerox3CanonicalKey = "steelseries:aerox-3-wireless";
    public const string Aerox5CanonicalKey = "steelseries:aerox-5-wireless";

    private static readonly TimeSpan[] AskTimeouts =
    {
        TimeSpan.FromMilliseconds(250),
        TimeSpan.FromMilliseconds(300),
        TimeSpan.FromMilliseconds(350),
        TimeSpan.FromMilliseconds(450),
    };
    private static readonly int[] RetryDelaysMs = { 40, 80, 120 };

    private static readonly byte[] NovaStatusRequest = { 0x00, 0xB0 };
    private static readonly byte[] NovaProRequest = { 0x06, 0xB0 };
    private static readonly byte[] Arctis1Request = { 0x06, 0x12 };
    private static readonly byte[] Arctis7Request = { 0x06, 0x18 };
    private static readonly byte[] AeroxWiredRequest = { 0x00, 0x92 };
    private static readonly byte[] AeroxDongleRequest = { 0x00, 0xD2 };
    private static readonly byte[] RivalRequest = { 0x00, 0xAA, 0x01 };

    private static readonly HashSet<ushort> Nova7FourStepPids = new() { 0x2202, 0x2206, 0x220A, 0x223A, 0x227A, 0x22A4 };

    public string Name => "SteelSeries";

    public IEnumerable<DeviceReading> Discover(ProviderReadContext context) =>
        Discover(
            context.Collections,
            (c, req, timeout) => HidGate.Ask(c, req, timeout, r =>
            {
                var n = HidGate.Normalize(req, r);
                return n.Length >= 2 && (req.Length < 2 || n[0] == req[1] || req[0] != 0x00);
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
        var byPid = DeviceCatalog.Current.SteelSeriesByPid;
        var grouped = collections
            .Where(c => c.Vid == Vid && byPid.ContainsKey(c.Pid))
            .GroupBy(c => c.Pid);

        foreach (var group in grouped)
        {
            ushort pid = group.Key;
            var spec = byPid[pid];
            if (isHidden is not null && isHidden(spec.CanonicalKey))
                continue;

            var cols = group.ToList();
            BatteryReading reading;
            if (!allowActiveQuery)
            {
                reading = BatteryReading.NeedsPermission(spec.Connection, nowUtc);
            }
            else
            {
                reading = ReadSpec(spec, pid, cols, asker, nowUtc, retryPauseMs ?? Array.Empty<int>());
            }

            int priority = spec.Connection == ConnectionKind.Wired ? 30 : 20;

            results.Add(new DeviceReading(
                RawKey: $"steelseries:{pid:X4}",
                CanonicalKey: spec.CanonicalKey,
                DefaultName: spec.Name,
                HardwareId: $"{Vid:X4}:{pid:X4}",
                ProviderName: Name,
                Kind: spec.Kind,
                Reading: reading,
                IsConnected: reading.Kind is ReadingKind.Ok or ReadingKind.WiredNoBattery or ReadingKind.NeedsPermission,
                TransportPriority: priority));
        }

        return results;
    }

    internal static byte[] ResolveRequest(string protocol) => protocol.ToLowerInvariant() switch
    {
        "nova5" or "nova7" or "arctis7plus" or "gamebuds" => NovaStatusRequest,
        "novapro" => NovaProRequest,
        "arctis1" => Arctis1Request,
        "arctis7" => Arctis7Request,
        "aerox_wired" => AeroxWiredRequest,
        "aerox_dongle" => AeroxDongleRequest,
        "rival" => RivalRequest,
        _ => AeroxDongleRequest,
    };

    private static BatteryReading ReadSpec(
        SteelSeriesCatalogEntry spec,
        ushort pid,
        List<HidCollection> cols,
        Func<HidCollection, byte[], TimeSpan, byte[]?> asker,
        DateTime nowUtc,
        int[] retryPauseMs)
    {
        byte[] request = ResolveRequest(spec.Protocol);
        string miToken = $"&mi_{spec.InterfaceIndex:D2}";
        var target = cols.FirstOrDefault(c =>
            HidGate.IsVendor(c)
            && c.OutputLen >= request.Length
            && c.InputLen > 0
            && (spec.UsagePage == 0 || c.UsagePage == spec.UsagePage)
            && c.Path.Contains(miToken, StringComparison.OrdinalIgnoreCase));

        // Some single-interface receivers (InterfaceIndex == 0) omit &mi_00 in their HID device path.
        if (target is null && spec.InterfaceIndex == 0)
        {
            target = cols.FirstOrDefault(c =>
                HidGate.IsVendor(c)
                && c.OutputLen >= request.Length
                && c.InputLen > 0
                && (spec.UsagePage == 0 || c.UsagePage == spec.UsagePage));
        }

        if (target is null)
        {
            if (spec.WiredFallback)
                return BatteryReading.WiredConnected(nowUtc, isCharging: true);
            return BatteryReading.NoData(spec.Connection, nowUtc);
        }

        byte[]? rawReply = null;
        for (int attempt = 0; attempt < AskTimeouts.Length; attempt++)
        {
            rawReply = asker(target, request, AskTimeouts[attempt]);
            if (rawReply is not null && rawReply.Length >= 2) break;
            if (attempt < retryPauseMs.Length && retryPauseMs[attempt] > 0)
                Thread.Sleep(retryPauseMs[attempt]);
        }

        if (rawReply is null || rawReply.Length < 2)
        {
            if (spec.WiredFallback)
                return BatteryReading.WiredConnected(nowUtc, isCharging: true);
            return BatteryReading.NoData(spec.Connection, nowUtc);
        }

        var normalized = HidGate.Normalize(request, rawReply);
        BatteryReading? parsed = ParseByProtocol(spec.Protocol, normalized, pid, spec.Connection, nowUtc);

        if (parsed is not null) return parsed;
        return spec.WiredFallback
            ? BatteryReading.WiredConnected(nowUtc, isCharging: true)
            : BatteryReading.Disconnected(spec.Connection, nowUtc);
    }

    internal static BatteryReading? ParseByProtocol(string protocol, byte[] d, ushort pid, ConnectionKind conn, DateTime nowUtc) =>
        protocol.ToLowerInvariant() switch
        {
            "nova5" => ParseNova3(d, conn, nowUtc),
            "nova7" => ParseNova7(d, pid, conn, nowUtc),
            "novapro" => ParseNovaPro(d, conn, nowUtc),
            "gamebuds" => ParseGameBuds(d, conn, nowUtc),
            "arctis7plus" => ParseArctis7Plus(d, conn, nowUtc),
            "arctis1" => ParseArctis1(d, conn, nowUtc),
            "arctis7" => ParseArctis7(d, conn, nowUtc),
            "rival" => ParseRival(d, conn, nowUtc),
            _ => ParseAerox(d, conn, nowUtc),
        };

    private static int ScaleSteps(int level, int max) => level < 0 || level > max ? -1 : level * 100 / max;

    internal static BatteryReading? ParseNova3(byte[] d, ConnectionKind conn, DateTime nowUtc)
    {
        if (d.Length < 5) return null;
        if (d[1] == 0x02) return null; // Headset off or out of range.
        int pct = d[3];
        if (pct < 0 || pct > 100) return null;
        bool charging = d[4] == 0x01;
        return BatteryReading.FromPercent(pct, charging, conn, nowUtc);
    }

    internal static BatteryReading? ParseNova7(byte[] d, ushort pid, ConnectionKind conn, DateTime nowUtc)
    {
        if (d.Length < 4 || d[3] == 0x00) return null;
        int pct = Nova7FourStepPids.Contains(pid) ? ScaleSteps(d[2], 4) : d[2];
        if (pct < 0 || pct > 100) return null;
        bool charging = d[3] is 0x01 or 0x02;
        return BatteryReading.FromPercent(pct, charging, conn, nowUtc);
    }

    internal static BatteryReading? ParseNovaPro(byte[] d, ConnectionKind conn, DateTime nowUtc)
    {
        if (d.Length < 16 || d[15] == 0x01) return null;
        int pct = ScaleSteps(d[6], 8);
        if (pct < 0 || pct > 100) return null;
        return BatteryReading.FromPercent(pct, d[15] == 0x02, conn, nowUtc);
    }

    internal static BatteryReading? ParseGameBuds(byte[] d, ConnectionKind conn, DateTime nowUtc)
    {
        if (d.Length < 7) return null;
        var active = new List<int>(2);
        if (d[3] == 0x03 && d[5] <= 100) active.Add(d[5]);
        if (d[4] == 0x03 && d[6] <= 100) active.Add(d[6]);
        return active.Count == 0 ? null : BatteryReading.FromPercent(active.Min(), false, conn, nowUtc);
    }

    internal static BatteryReading? ParseArctis7Plus(byte[] d, ConnectionKind conn, DateTime nowUtc)
    {
        if (d.Length < 4 || d[1] == 0x01) return null;
        int pct = ScaleSteps(d[2], 4);
        if (pct < 0 || pct > 100) return null;
        return BatteryReading.FromPercent(pct, d[3] == 0x01, conn, nowUtc);
    }

    internal static BatteryReading? ParseArctis1(byte[] d, ConnectionKind conn, DateTime nowUtc)
    {
        if (d.Length < 4 || d[2] == 0x01 || d[3] > 100) return null;
        return BatteryReading.FromPercent(d[3], false, conn, nowUtc);
    }

    internal static BatteryReading? ParseArctis7(byte[] d, ConnectionKind conn, DateTime nowUtc)
    {
        if (d.Length < 3 || d[2] > 100) return null;
        return BatteryReading.FromPercent(d[2], false, conn, nowUtc);
    }

    internal static BatteryReading? ParseAerox(byte[] d, ConnectionKind conn, DateTime nowUtc)
    {
        if (d.Length < 2) return null;
        int rawLevel = d[1] & 0x7F;
        // Aerox / Prime reports 1..21 in 5% steps: (level - 1) * 5 -> 0..100%.
        if (rawLevel < 1 || rawLevel > 21) return null;
        int pct = (rawLevel - 1) * 5;
        bool charging = (d[1] & 0x80) != 0;
        return BatteryReading.FromPercent(pct, charging, conn, nowUtc);
    }

    internal static BatteryReading? ParseRival(byte[] d, ConnectionKind conn, DateTime nowUtc)
    {
        if (d.Length < 3 || d[0] > 100) return null;
        return BatteryReading.FromPercent(d[0], d[2] != 0, conn, nowUtc);
    }
}
