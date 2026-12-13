namespace SoGs.Core;

public enum CoarseLevel
{
    Empty = 0,
    Low = 1,
    Medium = 2,
    Full = 3,
}

public enum ConnectionKind
{
    Unknown = 0,
    Dongle = 1,
    Bluetooth = 2,
    Wired = 3,
}

public enum DeviceKind
{
    Unknown = 0,
    Headset = 1,
    Mouse = 2,
    Controller = 3,
    Keyboard = 4,
    Phone = 5,
}

public enum ReadingKind
{
    Ok = 0,
    WiredNoBattery = 1,
    NoData = 2,
    Disconnected = 3,
    NeedsPermission = 4,
}

public sealed record BatteryReading(
    ReadingKind Kind,
    int? Percent,
    CoarseLevel? Coarse,
    bool IsCharging,
    bool IsFull,
    ConnectionKind Connection,
    DateTime ReadUtc,
    string? Note = null)
{
    public bool HasLevel => Kind == ReadingKind.Ok && (Percent.HasValue || Coarse.HasValue);

    public bool IsLow(int threshold)
    {
        if (Kind != ReadingKind.Ok || IsCharging || IsFull) return false;
        if (Percent.HasValue) return Percent.Value <= threshold;
        if (Coarse.HasValue) return Coarse.Value is CoarseLevel.Empty or CoarseLevel.Low;
        return false;
    }

    public int DisplayFractionPercent()
    {
        if (Percent.HasValue) return Math.Clamp(Percent.Value, 0, 100);
        return Coarse switch
        {
            CoarseLevel.Empty => 5,
            CoarseLevel.Low => 18,
            CoarseLevel.Medium => 58,
            CoarseLevel.Full => 100,
            _ => 0,
        };
    }

    public static BatteryReading FromPercent(
        int percent,
        bool isCharging,
        ConnectionKind connection,
        DateTime readUtc,
        bool isFull = false,
        string? note = null)
    {
        int clamped = Math.Clamp(percent, 0, 100);
        bool full = isFull || (isCharging && clamped >= 100);
        return new BatteryReading(ReadingKind.Ok, clamped, null, isCharging && !full, full, connection, readUtc, note);
    }

    public static BatteryReading FromCoarse(
        CoarseLevel coarse,
        bool isCharging,
        ConnectionKind connection,
        DateTime readUtc,
        string? note = null) =>
        new(ReadingKind.Ok, null, coarse, isCharging, coarse == CoarseLevel.Full && isCharging, connection, readUtc, note);

    public static BatteryReading WiredConnected(DateTime readUtc, bool isCharging = true, string? note = null) =>
        new(ReadingKind.WiredNoBattery, null, null, isCharging, false, ConnectionKind.Wired, readUtc, note);

    public static BatteryReading NoData(ConnectionKind connection, DateTime readUtc, string? note = null) =>
        new(ReadingKind.NoData, null, null, false, false, connection, readUtc, note);

    public static BatteryReading Disconnected(ConnectionKind connection, DateTime readUtc, string? note = null) =>
        new(ReadingKind.Disconnected, null, null, false, false, connection, readUtc, note);

    public static BatteryReading NeedsPermission(ConnectionKind connection, DateTime readUtc, string? note = null) =>
        new(ReadingKind.NeedsPermission, null, null, false, false, connection, readUtc, note);
}

public sealed record DeviceReading(
    string RawKey,
    string CanonicalKey,
    string DefaultName,
    string HardwareId,
    string ProviderName,
    DeviceKind Kind,
    BatteryReading Reading,
    bool IsConnected,
    int TransportPriority = 0,
    bool IsLive = false);

public sealed record MergedDevice(
    string CanonicalKey,
    string DisplayName,
    string DefaultName,
    string HardwareId,
    DeviceKind Kind,
    BatteryReading Reading,
    bool IsConnected,
    bool IsStaleCache,
    bool IsPinned,
    int? CustomLowThreshold,
    DateTime LastSeenUtc,
    string? SecondaryNote = null,
    bool IsLive = false)
{
    public int EffectiveLowThreshold(int globalThreshold) => CustomLowThreshold ?? globalThreshold;
    public bool NeedsPermission => Reading.Kind == ReadingKind.NeedsPermission;

    public string? VendorHex
    {
        get
        {
            int idx = HardwareId.IndexOf(':');
            return idx == 4 ? HardwareId[..4].ToUpperInvariant() : null;
        }
    }
}

/// <summary>
/// Connected wireless/USB device that currently reports no battery telemetry (shown in collapsed "Other devices" drawer).
/// </summary>
public sealed record OtherDeviceInfo(
    string Key,
    string DisplayName,
    string HardwareId,
    DeviceKind Kind,
    ConnectionKind Connection,
    string ReasonKey);
