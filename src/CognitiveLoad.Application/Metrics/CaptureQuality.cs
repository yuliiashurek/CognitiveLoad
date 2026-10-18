namespace CognitiveLoad.Application.Metrics;

// Protocol v1 engineering inclusion criteria, not a validated cognitive-load scale.
public sealed record CaptureQuality(double Coverage, double? P90IntervalMs, bool Eligible)
{
    public static CaptureQuality Gaze(IReadOnlyList<GazeMetricSample> samples, DateTimeOffset start, DateTimeOffset end)
    {
        var ordered = samples.Where(x => x.Timestamp >= start && x.Timestamp <= end).OrderBy(x => x.Timestamp).ToArray();
        var pairs = ordered.Zip(ordered.Skip(1)).ToArray();
        var gaps = pairs.Select(x => (x.Second.Timestamp - x.First.Timestamp).TotalMilliseconds).Order().ToArray();
        double? p90 = gaps.Length == 0 ? null : gaps[(int)Math.Ceiling(gaps.Length * .9) - 1];
        static bool Valid(GazeMetricSample s) => s.IsValid && s.IsInsideMeasuredArea && s.X is >= 0 and <= 1 && s.Y is >= 0 and <= 1;
        var observed = pairs.Where(x => Valid(x.First) && Valid(x.Second))
            .Select(x => (x.Second.Timestamp - x.First.Timestamp).TotalMilliseconds).Where(x => x is > 0 and <= 250).Sum();
        var duration = (end - start).TotalMilliseconds;
        var coverage = duration > 0 ? Math.Clamp(observed / duration, 0, 1) : 0;
        return new(coverage, p90, ordered.Length >= 30 && p90 is > 0 and <= 250 && coverage >= .7
            && MetricCalculator.GazeSampling(ordered).MedianIntervalMs is > 0 and <= 200);
    }
    public static double ScreenCoverage(IEnumerable<DateTimeOffset> heartbeats, DateTimeOffset start, DateTimeOffset end)
    {
        var times = heartbeats.Where(x => x >= start && x <= end).Distinct().Order().ToArray();
        // Observe only bounded intervals between two health events, never extrapolate.
        var observed = times.Zip(times.Skip(1)).Select(x => (x.Second - x.First).TotalMilliseconds)
            .Where(x => x is > 0 and <= 3000).Sum();
        return end > start ? Math.Clamp(observed / (end - start).TotalMilliseconds, 0, 1) : 0;
    }
}
