using System.Text;
using SoGs.Core;
using SoGs.Interop;

namespace SoGs.Providers;

/// <summary>
/// Dynamic Logitech HID++ 2.0 wireless provider (VID 0x046D) supporting Bolt, Unifying, Lightspeed,
/// and Nano receivers (zero per-mouse/keyboard PID hardcoding) plus Logitech G wireless headsets.
/// Requires one-time user vendor permission ("046D") before sending active HID queries.
/// </summary>
public sealed class LogitechProvider : IStandaloneProvider
{
    public const ushort Vid = 0x046D;
    public const string VendorHex = "046D";

    private const byte SoftwareId = 0x0D;
    private const int MaxSlots = 6;

    private const ushort FeatureName = 0x0005;
    private const ushort FeatureUnifiedBattery = 0x1004;
    private const ushort FeatureBatteryStatus = 0x1000;
    private const ushort FeatureBatteryVoltage = 0x1001;

    private const byte ErrInvalidSubId = 0x01;
    private const byte ErrConnectFailed = 0x04;
    private const byte ErrUnknownDevice = 0x08;
    private const byte ErrResourceError = 0x09;

    private static readonly TimeSpan AskTimeout = TimeSpan.FromMilliseconds(950);

    private static readonly (int Mv, int Pct)[] CurveGeneric =
    {
        (4150, 100), (4050, 90), (3970, 80), (3900, 70), (3840, 60), (3800, 50),
        (3770, 40), (3740, 30), (3710, 20), (3670, 10), (3620, 5), (3500, 0),
    };
    private static readonly (int Mv, int Pct)[] CurveG533 = { (4200, 100), (3850, 50), (3790, 30), (3750, 20), (3680, 5), (3330, 0) };
    private static readonly (int Mv, int Pct)[] CurveG535 = { (4175, 100), (3817, 50), (3766, 30), (3730, 20), (3664, 5), (3310, 0) };
    private static readonly (int Mv, int Pct)[] CurveG633 = { (4100, 100), (3950, 80), (3850, 60), (3750, 40), (3650, 20), (3500, 10), (3300, 5), (3150, 0) };
    private static readonly (int Mv, int Pct)[] CurveGPro = { (4150, 100), (3830, 50), (3780, 30), (3740, 20), (3670, 5), (3320, 0) };

    private sealed record CachedSlotInfo(byte BatteryIndex, ushort BatteryFeature, string Name);
    private readonly object _cacheLock = new();
    private readonly Dictionary<string, CachedSlotInfo> _slotCache = new(StringComparer.OrdinalIgnoreCase);

    public string Name => "Logitech";

    public IEnumerable<DeviceReading> Discover(ProviderReadContext context) =>
        Discover(
            context.Collections,
            (listenCols, sendCol, req, matcher) => HidGate.AskMulti(listenCols, sendCol, req, AskTimeout, matcher),
            (col, req, matcher, allowConsumer) => HidGate.Ask(col, req, AskTimeout, matcher, allowConsumer),
            context.NowUtc,
            context.IsHidden,
            allowActiveQuery: context.Settings.IsVendorAllowed(VendorHex));

    internal IEnumerable<DeviceReading> Discover(
        IReadOnlyList<HidCollection> collections,
        Func<IReadOnlyList<HidCollection>, HidCollection, byte[], Func<byte[], bool>, byte[]?> multiAsker,
        Func<HidCollection, byte[], Func<byte[], bool>, bool, byte[]?> singleAsker,
        DateTime nowUtc,
        Func<string, bool>? isHidden = null,
        bool allowActiveQuery = true)
    {
        var results = new List<DeviceReading>();
        var catalog = DeviceCatalog.Current;

        // 1. Logitech G wireless headsets (direct HID++ battery voltage query)
        foreach (var group in collections
                     .Where(c => c.Vid == Vid && catalog.LogitechHeadsetsByPid.ContainsKey(c.Pid))
                     .GroupBy(c => c.Pid))
        {
            var spec = catalog.LogitechHeadsetsByPid[group.Key];
            string canonical = $"logitech:headset:{spec.Pid:X4}";
            if (isHidden is not null && isHidden(canonical)) continue;

            BatteryReading reading;
            if (!allowActiveQuery)
            {
                reading = BatteryReading.NeedsPermission(ConnectionKind.Dongle, nowUtc);
            }
            else
            {
                bool allowConsumer = spec.UsagePage == 0x000C;
                var target = group.FirstOrDefault(c =>
                    HidGate.CanAsk(c, allowConsumer)
                    && c.UsagePage == spec.UsagePage
                    && c.Usage == spec.Usage
                    && c.OutputLen >= 20
                    && c.InputLen > 0);

                if (target is null)
                {
                    reading = BatteryReading.NoData(ConnectionKind.Dongle, nowUtc);
                }
                else
                {
                    var req = new byte[] { 0x11, 0xFF, spec.FeatureIndex, spec.FnSw };
                    var reply = singleAsker(
                        target,
                        req,
                        r => r.Length >= 7 && r[0] is 0x10 or 0x11 && r[1] == 0xFF
                             && ((r[2] == spec.FeatureIndex && r[3] == spec.FnSw)
                                 || (r[2] is 0xFF or 0x8F && r[3] == spec.FeatureIndex && r[4] == spec.FnSw)),
                        allowConsumer);

                    reading = reply is null
                        ? BatteryReading.NoData(ConnectionKind.Dongle, nowUtc)
                        : ParseHeadsetReply(reply, ResolveCurve(spec.Curve), nowUtc)
                          ?? BatteryReading.Disconnected(ConnectionKind.Dongle, nowUtc);
                }
            }

            results.Add(new DeviceReading(
                RawKey: canonical,
                CanonicalKey: canonical,
                DefaultName: spec.Name,
                HardwareId: $"{Vid:X4}:{spec.Pid:X4}",
                ProviderName: Name,
                Kind: DeviceKind.Headset,
                Reading: reading,
                IsConnected: reading.Kind is ReadingKind.Ok or ReadingKind.NeedsPermission,
                TransportPriority: 20));
        }

        // 2. Logitech Bolt / Unifying / Lightspeed / Nano receivers (dynamic HID++ 2.0 across slots 1..6)
        var receiverCols = collections
            .Where(c => c.Vid == Vid && catalog.LogitechReceivers.ContainsKey(c.Pid) && HidGate.IsVendor(c))
            .ToList();
        if (receiverCols.Count == 0) return results;

        // Group collections by physical USB receiver instance so identical-PID receivers (e.g. two Bolt C548 dongles)
        // never cross-listen on each other, and support both short (Usage 0x0001) and long-only (Usage 0x0002) receivers.
        var receiverGroups = receiverCols
            .GroupBy(c => ExtractReceiverInstanceKey(c), StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.First().Pid)
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var ordinalByPid = new Dictionary<ushort, int>();
        foreach (var group in receiverGroups)
        {
            var siblingCols = group.ToList();
            var sender = siblingCols.FirstOrDefault(c => c.UsagePage == 0xFF00 && c.Usage == 0x0001 && c.OutputLen >= 7)
                         ?? siblingCols.FirstOrDefault(c => c.UsagePage == 0xFF00 && c.Usage == 0x0002 && c.OutputLen >= 20);
            if (sender is null) continue;

            int ord = ordinalByPid[sender.Pid] = ordinalByPid.GetValueOrDefault(sender.Pid) + 1;
            string receiverKey = $"logitech:{sender.Pid:X4}" + (ord > 1 ? $"#{ord}" : "");
            string receiverLabel = $"Logitech {catalog.LogitechReceivers[sender.Pid]}";

            if (!allowActiveQuery)
            {
                if (isHidden is null || !isHidden(receiverKey))
                {
                    results.Add(new DeviceReading(
                        RawKey: receiverKey,
                        CanonicalKey: receiverKey,
                        DefaultName: receiverLabel,
                        HardwareId: sender.HardwareId,
                        ProviderName: Name,
                        Kind: DeviceKind.Mouse,
                        Reading: BatteryReading.NeedsPermission(ConnectionKind.Dongle, nowUtc),
                        IsConnected: true,
                        TransportPriority: 20));
                }
                continue;
            }

            int beforeCount = results.Count;
            int consecutiveTimeouts = 0;

            for (byte slot = 1; slot <= MaxSlots; slot++)
            {
                string slotKey = $"{receiverKey}:slot{slot}";
                string cacheKey = $"{group.Key}:slot{slot}";
                if (isHidden is not null && isHidden(slotKey)) continue;

                var (entry, timedOut, stopReceiver) = QuerySlot(siblingCols, sender, slot, slotKey, cacheKey, multiAsker, nowUtc);
                if (stopReceiver) break;
                if (timedOut)
                {
                    // A single sleeping/Bluetooth-switched device on Slot 1 must NOT hide an active device on Slot 2..6!
                    // Only bail early if 2 consecutive slots time out with zero active devices found yet.
                    if (++consecutiveTimeouts >= 2 && results.Count == beforeCount) break;
                    continue;
                }
                consecutiveTimeouts = 0;
                if (entry is not null) results.Add(entry);
            }

            // If receiver is plugged in but no paired device woke up, show a standby card rather than empty state.
            if (results.Count == beforeCount && (isHidden is null || !isHidden(receiverKey)))
            {
                results.Add(new DeviceReading(
                    RawKey: receiverKey,
                    CanonicalKey: receiverKey,
                    DefaultName: receiverLabel,
                    HardwareId: sender.HardwareId,
                    ProviderName: Name,
                    Kind: DeviceKind.Mouse,
                    Reading: BatteryReading.Disconnected(ConnectionKind.Dongle, nowUtc),
                    IsConnected: false,
                    TransportPriority: 20));
            }
        }

        return results;
    }

    internal static string ExtractReceiverInstanceKey(HidCollection col)
    {
        string baseKey = HidInventory.ExtractDeviceGroupKey(col.Path);
        int hashIdx = baseKey.IndexOf('#');
        if (hashIdx > 0)
        {
            string hw = baseKey[..hashIdx];
            string inst = baseKey[(hashIdx + 1)..];
            // Only keep the instance segment when it is a real PnP bus instance (contains '&', e.g. "7&12345678&0").
            // Synthetic test paths like "...#1" / "...#2" without '&' collapse to the receiver hardware key.
            return inst.Contains('&') ? $"{col.Pid:X4}:{hw}#{inst}" : $"{col.Pid:X4}:{hw}";
        }
        return $"{col.Pid:X4}:{baseKey}";
    }

    private (DeviceReading? Entry, bool TimedOut, bool StopReceiver) QuerySlot(
        List<HidCollection> listenCols,
        HidCollection sender,
        byte slot,
        string slotKey,
        string cacheKey,
        Func<IReadOnlyList<HidCollection>, HidCollection, byte[], Func<byte[], bool>, byte[]?> multiAsker,
        DateTime nowUtc)
    {
        CachedSlotInfo? cached;
        lock (_cacheLock) _slotCache.TryGetValue(cacheKey, out cached);

        if (cached is null)
        {
            var first = Call(listenCols, sender, slot, 0x00, 0, FeatureBytes(FeatureUnifiedBattery), multiAsker);
            if (first.Timeout) return (null, true, false);
            if (first.Error10 == ErrInvalidSubId) return (null, false, true);
            if (first.Error10 is ErrUnknownDevice or ErrResourceError or ErrConnectFailed)
                return (null, false, false);
            if (first.Data is null) return (null, false, false);

            byte batIdx = first.Data[0];
            ushort batFeature = FeatureUnifiedBattery;

            foreach (ushort fallbackFeature in new[] { FeatureBatteryStatus, FeatureBatteryVoltage })
            {
                if (batIdx != 0) break;
                var r = Call(listenCols, sender, slot, 0x00, 0, FeatureBytes(fallbackFeature), multiAsker);
                if (r.Timeout) return (null, true, false);
                if (r.Data is null || r.Data.Length == 0) continue;
                batIdx = r.Data[0];
                batFeature = fallbackFeature;
            }

            if (batIdx == 0) return (null, false, false);

            string name = QueryDeviceName(listenCols, sender, slot, multiAsker) ?? $"Logitech ({sender.Pid:X4})";
            cached = new CachedSlotInfo(batIdx, batFeature, name);
            lock (_cacheLock) _slotCache[cacheKey] = cached;
        }

        int fn = cached.BatteryFeature == FeatureUnifiedBattery ? 1 : 0;
        var reply = Call(listenCols, sender, slot, cached.BatteryIndex, fn, Array.Empty<byte>(), multiAsker);
        if (reply.Timeout) return (null, true, false);
        if (reply.Error10 is not null || reply.Data is null)
        {
            lock (_cacheLock) _slotCache.Remove(cacheKey);
            return (null, false, false);
        }

        BatteryReading reading = cached.BatteryFeature switch
        {
            FeatureUnifiedBattery => ParseUnifiedBattery(reply.Data, nowUtc),
            FeatureBatteryStatus => ParseBatteryStatus(reply.Data, nowUtc),
            _ => ParseBatteryVoltage(reply.Data, nowUtc),
        };

        var entry = new DeviceReading(
            RawKey: slotKey,
            CanonicalKey: slotKey,
            DefaultName: cached.Name,
            HardwareId: sender.HardwareId,
            ProviderName: Name,
            Kind: InferLogitechKind(cached.Name),
            Reading: reading,
            IsConnected: reading.Kind == ReadingKind.Ok,
            TransportPriority: 20);

        return (entry, false, false);
    }

    private static string? QueryDeviceName(
        List<HidCollection> listenCols,
        HidCollection sender,
        byte slot,
        Func<IReadOnlyList<HidCollection>, HidCollection, byte[], Func<byte[], bool>, byte[]?> multiAsker)
    {
        var idx = Call(listenCols, sender, slot, 0x00, 0, FeatureBytes(FeatureName), multiAsker);
        if (idx.Data is null || idx.Data[0] == 0) return null;
        byte nameIdx = idx.Data[0];

        var lenResp = Call(listenCols, sender, slot, nameIdx, 0, Array.Empty<byte>(), multiAsker);
        if (lenResp.Data is null) return null;
        int totalLen = Math.Min((int)lenResp.Data[0], 64);

        var bytes = new List<byte>(totalLen);
        while (bytes.Count < totalLen)
        {
            var chunk = Call(listenCols, sender, slot, nameIdx, 1, new[] { (byte)bytes.Count }, multiAsker);
            if (chunk.Data is null) break;
            var piece = chunk.Data.TakeWhile(b => b != 0).Take(totalLen - bytes.Count).ToList();
            if (piece.Count == 0) break;
            bytes.AddRange(piece);
        }

        string raw = Encoding.UTF8.GetString(bytes.ToArray()).Trim();
        if (raw.Length == 0) return null;
        return raw.StartsWith("Logitech", StringComparison.OrdinalIgnoreCase) ? raw : $"Logitech {raw}";
    }

    internal readonly record struct HidppResult(byte[]? Data, byte? Error10, byte? Error20, bool Timeout);

    private static HidppResult Call(
        List<HidCollection> listenCols,
        HidCollection sender,
        byte slot,
        byte featureIndex,
        int function,
        byte[] args,
        Func<IReadOnlyList<HidCollection>, HidCollection, byte[], Func<byte[], bool>, byte[]?> multiAsker)
    {
        var req = BuildShortRequest(slot, featureIndex, function, args);
        var reply = multiAsker(listenCols, sender, req, r => MatchReply(req, r) is not null);
        return reply is null ? new HidppResult(null, null, null, Timeout: true) : MatchReply(req, reply)!.Value;
    }

    internal static byte[] BuildShortRequest(byte slot, byte featureIndex, int function, params byte[] args)
    {
        var req = new byte[7];
        req[0] = 0x10;
        req[1] = slot;
        req[2] = featureIndex;
        req[3] = (byte)((function << 4) | SoftwareId);
        if (args.Length > 0)
            Array.Copy(args, 0, req, 4, Math.Min(args.Length, 3));
        return req;
    }

    internal static HidppResult? MatchReply(byte[] req, byte[] r)
    {
        if (r.Length < 7 || (r[0] != 0x10 && r[0] != 0x11) || r[1] != req[1]) return null;
        if (r[2] == req[2] && r[3] == req[3])
            return new HidppResult(r[4..], null, null, false);
        if ((r[2] == 0x8F || r[2] == 0xFF) && r[3] == req[2] && r[4] == req[3])
            return r[2] == 0x8F
                ? new HidppResult(null, r[5], null, false)
                : new HidppResult(null, null, r[5], false);
        return null;
    }

    internal static BatteryReading ParseUnifiedBattery(byte[] d, DateTime nowUtc)
    {
        if (d.Length < 3) return BatteryReading.NoData(ConnectionKind.Dongle, nowUtc);
        bool isCharging = d[2] is 1 or 2;
        bool isFull = d[2] == 3;
        if (d[0] is > 0 and <= 100)
            return BatteryReading.FromPercent(d[0], isCharging || isFull, ConnectionKind.Dongle, nowUtc, isFull: isFull);

        CoarseLevel? coarse = (d[1] & 0x0F) switch
        {
            >= 8 => CoarseLevel.Full,
            >= 4 => CoarseLevel.Medium,
            >= 2 => CoarseLevel.Low,
            1 => CoarseLevel.Empty,
            _ => null,
        };
        return coarse.HasValue
            ? BatteryReading.FromCoarse(coarse.Value, isCharging || isFull, ConnectionKind.Dongle, nowUtc)
            : BatteryReading.NoData(ConnectionKind.Dongle, nowUtc);
    }

    internal static BatteryReading ParseBatteryStatus(byte[] d, DateTime nowUtc)
    {
        if (d.Length < 3 || d[0] is 0 or > 100)
            return BatteryReading.NoData(ConnectionKind.Dongle, nowUtc);
        bool isCharging = d[2] is 1 or 2 or 4;
        bool isFull = d[2] == 3;
        return BatteryReading.FromPercent(d[0], isCharging || isFull, ConnectionKind.Dongle, nowUtc, isFull: isFull);
    }

    internal static BatteryReading ParseBatteryVoltage(byte[] d, DateTime nowUtc)
    {
        if (d.Length < 3) return BatteryReading.NoData(ConnectionKind.Dongle, nowUtc);
        int mv = (d[0] << 8) | d[1];
        if (mv is < 2800 or > 4500) return BatteryReading.NoData(ConnectionKind.Dongle, nowUtc);
        bool externalPower = (d[2] & 0x80) != 0;
        int subStatus = d[2] & 0x07; // 0=charging, 1=full, 2=not charging
        bool isFull = externalPower && subStatus == 1;
        bool isCharging = externalPower && subStatus is 0 or 1;
        int pct = isFull ? 100 : InterpolateVoltage(mv, CurveGeneric);
        return BatteryReading.FromPercent(pct, isCharging, ConnectionKind.Dongle, nowUtc, isFull: isFull);
    }

    internal static BatteryReading? ParseHeadsetReply(byte[] r, (int Mv, int Pct)[] curve, DateTime nowUtc)
    {
        if (r.Length < 7 || r[2] is 0xFF or 0x8F) return null;
        int mv = (r[4] << 8) | r[5];
        if (mv is < 2800 or > 4500) return null;
        return BatteryReading.FromPercent(InterpolateVoltage(mv, curve), r[6] == 0x03, ConnectionKind.Dongle, nowUtc);
    }

    internal static int InterpolateVoltage(int mv, (int Mv, int Pct)[] curve)
    {
        if (mv >= curve[0].Mv) return curve[0].Pct;
        for (int i = 1; i < curve.Length; i++)
        {
            var (hiMv, hiPct) = curve[i - 1];
            var (loMv, loPct) = curve[i];
            if (mv >= loMv)
                return (int)Math.Round(loPct + (double)(mv - loMv) * (hiPct - loPct) / (hiMv - loMv));
        }
        return curve[^1].Pct;
    }

    private static (int Mv, int Pct)[] ResolveCurve(string name) => name.ToLowerInvariant() switch
    {
        "g533" => CurveG533,
        "g535" => CurveG535,
        "g633" => CurveG633,
        _ => CurveGPro,
    };

    private static DeviceKind InferLogitechKind(string name)
    {
        string lower = name.ToLowerInvariant();
        if (lower.Contains("keyboard") || lower.Contains("mx keys") || lower.Contains("g915") || lower.Contains("g715") || lower.Contains("k380") || lower.Contains("k780") || lower.Contains("pro x tkl"))
            return DeviceKind.Keyboard;
        if (lower.Contains("headset") || lower.Contains("g733") || lower.Contains("g535") || lower.Contains("g533") || lower.Contains("zone"))
            return DeviceKind.Headset;
        return DeviceKind.Mouse;
    }

    private static byte[] FeatureBytes(ushort featureId) => new[] { (byte)(featureId >> 8), (byte)featureId };
}
