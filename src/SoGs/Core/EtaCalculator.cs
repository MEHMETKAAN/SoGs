namespace SoGs.Core;

public sealed record EtaResult(TimeSpan Remaining, bool IsCharging);

public static class EtaCalculator
{
    private const int MinSamples = 3;
    private const int MinDistinctLevels = 3;
    private const int MinDischargeDelta = 5;
    private const int MinChargeDelta = 3;
    private static readonly TimeSpan LookbackWindow = TimeSpan.FromHours(6);
    private static readonly TimeSpan MinSpan = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan MaxReasonableEta = TimeSpan.FromHours(72);

    public static EtaResult? Estimate(IReadOnlyList<HistorySample> samples, DateTime nowUtc)
    {
        if (samples is null || samples.Count < MinSamples) return null;

        var latest = samples[^1];
        if ((nowUtc - latest.TimestampUtc) > TimeSpan.FromMinutes(45)) return null;
        if (latest.IsCharging && latest.Percent >= 100) return null;
        if (!latest.IsCharging && latest.Percent <= 0) return null;

        var cutoff = latest.TimestampUtc - LookbackWindow;
        var maxSampleGap = TimeSpan.FromMinutes(120);
        var segment = new List<HistorySample>();

        // Walk backwards keeping contiguous samples in the same charging direction AND connection mode,
        // breaking across long PC sleep / powered-off gaps (>45m) so idle hours never inflate active ETA.
        DateTime prevTs = latest.TimestampUtc;
        for (int i = samples.Count - 1; i >= 0; i--)
        {
            var s = samples[i];
            if (s.TimestampUtc < cutoff) break;
            if (s.IsCharging != latest.IsCharging) break;
            if (s.Connection != latest.Connection) break;
            if (segment.Count > 0 && (prevTs - s.TimestampUtc) > maxSampleGap) break;
            segment.Add(s);
            prevTs = s.TimestampUtc;
        }

        if (segment.Count < MinSamples) return null;
        segment.Reverse();

        // When discharging from a saturated 100% ceiling, trim older flat 100% samples
        // (keep only the last 100% point right before discharge actually dropped below 100%).
        if (!latest.IsCharging && segment[0].Percent == 100)
        {
            int lastFullIdx = 0;
            while (lastFullIdx + 1 < segment.Count && segment[lastFullIdx + 1].Percent == 100)
                lastFullIdx++;
            if (lastFullIdx > 0)
                segment = segment.GetRange(lastFullIdx, segment.Count - lastFullIdx);
        }

        if (segment.Count < MinSamples) return null;

        // Require at least 3 distinct battery levels (2+ real step transitions) so 5%-step / 10%-step devices
        // (like Aerox 100% -> 95% or DualSense 75% -> 65%) never extrapolate a wild ETA from a single tick.
        int distinctLevels = segment.Select(s => s.Percent).Distinct().Count();
        if (distinctLevels < MinDistinctLevels) return null;

        var first = segment[0];
        var span = latest.TimestampUtc - first.TimestampUtc;
        if (span < MinSpan) return null;

        int delta = latest.Percent - first.Percent;
        if (latest.IsCharging && delta < MinChargeDelta) return null;
        if (!latest.IsCharging && -delta < MinDischargeDelta) return null;

        // Ordinary least squares slope (% per minute)
        double meanX = 0, meanY = 0;
        var xs = new double[segment.Count];
        for (int i = 0; i < segment.Count; i++)
        {
            xs[i] = (segment[i].TimestampUtc - first.TimestampUtc).TotalMinutes;
            meanX += xs[i];
            meanY += segment[i].Percent;
        }
        meanX /= segment.Count;
        meanY /= segment.Count;

        double num = 0, den = 0;
        for (int i = 0; i < segment.Count; i++)
        {
            double dx = xs[i] - meanX;
            num += dx * (segment[i].Percent - meanY);
            den += dx * dx;
        }

        if (den <= 0.0001) return null;
        double slopePerMin = num / den;

        if (latest.IsCharging)
        {
            if (slopePerMin <= 0.01) return null;
            double minsLeft = (100.0 - latest.Percent) / slopePerMin;
            if (minsLeft < 1 || minsLeft > MaxReasonableEta.TotalMinutes) return null;
            return new EtaResult(TimeSpan.FromMinutes(minsLeft), IsCharging: true);
        }
        else
        {
            if (slopePerMin >= -0.005) return null;
            double minsLeft = latest.Percent / (-slopePerMin);
            if (minsLeft < 1 || minsLeft > MaxReasonableEta.TotalMinutes) return null;
            return new EtaResult(TimeSpan.FromMinutes(minsLeft), IsCharging: false);
        }
    }
}
