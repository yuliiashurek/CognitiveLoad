namespace CognitiveLoad.Application.Metrics;

// Engineering inclusion criteria, not a validated cognitive-load scale.
public sealed record CaptureQuality(double Coverage, double? P90IntervalMs, bool Eligible)
{
	public const string PolicyVersion = "capture-quality-v3-observed-segments";
	// Coverage describes representativeness; it must not discard usable recorded segments.
	public const double MinimumGazeCoverage = 0;
	public const double StandardGazeCoverage = .7;
	public const int MinimumGazeUsableSamples = 30;
	public const double MinimumGazeObservedTimeMs = 1000;
	public bool LimitedCoverage => Eligible && Coverage < StandardGazeCoverage;
	public int UsableSamples { get; init; }
	public double? MaximumObservedGapMs { get; init; }
	public double ObservedDurationMs { get; init; }
	public double DwellDurationMs { get; init; }
	public int DwellCount { get; init; }
	public double MaximumSupportedGapMs { get; init; } = 250;
	public double? MedianIntervalMs { get; init; }
	public static CaptureQuality Gaze(IReadOnlyList<GazeMetricSample> samples, DateTimeOffset start, DateTimeOffset end,
		IReadOnlyList<CalculatedInterval>? focusIntervals = null, MetricProtocol? protocol = null)
	{
		var focus = focusIntervals ?? [];
		var ordered = MetricCalculator.OrderGazeSamples(samples.Where(x => x.Timestamp >= start && x.Timestamp <= end).ToArray());
		var pairs = ordered.Zip(ordered.Skip(1)).ToArray();
		var gaps = pairs.Select(x => (x.Second.Timestamp - x.First.Timestamp).TotalMilliseconds).Where(x => x > 0).Order().ToArray();
		double? p90 = gaps.Length == 0 ? null : gaps[(int)Math.Ceiling(gaps.Length * .9) - 1];
		bool Valid(GazeMetricSample s) => MetricCalculator.UsableGazeSample(s)
			&& !focus.Any(x => x.StartedAt <= s.Timestamp && x.FinishedAt >= s.Timestamp);
		var sampling = MetricCalculator.GazeSampling(ordered);
		var observed = pairs.Where(x => Valid(x.First) && Valid(x.Second)
			&& !focus.Any(interval => interval.StartedAt < x.Second.Timestamp && interval.FinishedAt > x.First.Timestamp))
			.Select(x => (x.Second.Timestamp - x.First.Timestamp).TotalMilliseconds)
			.Where(x => x > 0 && x <= sampling.MaximumGapMs).Sum();
		var duration = (end - start).TotalMilliseconds;
		var coverage = duration > 0 ? Math.Clamp(observed / duration, 0, 1) : 0;
		var usable = ordered.Count(Valid);
		var dwell = MetricCalculator.GazeDwells(ordered, protocol ?? new(null, null, 3000, false), focus);
		return new(coverage, p90, duration > 0 && usable >= MinimumGazeUsableSamples
			&& observed >= MinimumGazeObservedTimeMs && dwell.Count > 0)
		{
			UsableSamples = usable,
			MaximumObservedGapMs = gaps.Length > 0 ? gaps[^1] : null,
			ObservedDurationMs = observed,
			DwellDurationMs = dwell.Sum(x => x.DurationMs),
			DwellCount = dwell.Count,
			MaximumSupportedGapMs = sampling.MaximumGapMs,
			MedianIntervalMs = sampling.MedianIntervalMs
		};
	}
	public static double ScreenCoverage(IEnumerable<DateTimeOffset> heartbeats, DateTimeOffset start,
		DateTimeOffset end)
	{
		var times = heartbeats.Where(x => x >= start && x <= end).Distinct().Order().ToArray();
		// Observe only bounded intervals between two health events, never extrapolate.
		var observed = times.Zip(times.Skip(1)).Select(x => (x.Second - x.First).TotalMilliseconds)
			.Where(x => x is > 0 and <= 3000).Sum();
		return end > start ? Math.Clamp(observed / (end - start).TotalMilliseconds, 0, 1) : 0;
	}
}
