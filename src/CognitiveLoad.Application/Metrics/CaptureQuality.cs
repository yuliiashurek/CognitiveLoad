namespace CognitiveLoad.Application.Metrics;

// Технічні критерії придатності вимірювань; вони не є валідованою шкалою когнітивного навантаження.
public sealed record CaptureQuality(double Coverage, double? P90IntervalMs, bool Eligible)
{
	public const string PolicyVersion = "capture-quality-v3-observed-segments";
	// Покриття характеризує повноту спостереження, але не відкидає придатні записані відрізки.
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


	#region Публічні методи

	/// <summary>
	/// Обробляє вимірювання погляду.
	/// </summary>
	public static CaptureQuality Gaze(IReadOnlyList<GazeMetricSample> samples, DateTimeOffset start, DateTimeOffset end,
		IReadOnlyList<CalculatedInterval>? focusIntervals = null, MetricProtocol? protocol = null)
	{
		var focus = focusIntervals ?? [];
		var ordered = MetricCalculator.OrderGazeSamples(samples.Where(x => x.Timestamp >= start
			&& x.Timestamp <= end).ToArray());
		var pairs = ordered.Zip(ordered.Skip(1)).ToArray();
		var gaps = pairs.Select(GetTotalMilliseconds).Where(WhereGaze).Order().ToArray();
		double? p90 = gaps.Length == 0 ? null : gaps[(int)Math.Ceiling(gaps.Length * .9) - 1];
		var sampling = MetricCalculator.GazeSampling(ordered);
		var observed = pairs.Where(x => GazeValid(focus, x.First) && GazeValid(focus, x.Second)
			&& !focus.Any(interval => interval.StartedAt < x.Second.Timestamp
			&& interval.FinishedAt > x.First.Timestamp)).Select(GetTotalMilliseconds).Where(x => x > 0
			&& x <= sampling.MaximumGapMs).Sum();
		var duration = (end - start).TotalMilliseconds;
		var coverage = duration > 0 ? Math.Clamp(observed / duration, 0, 1) : 0;
		var usable = ordered.Count((s) => GazeValid(focus, s));
		var dwell = MetricCalculator.GazeDwells(ordered, protocol ?? new(null, null, 3000, false), focus);
		return new(coverage, p90,
			duration > 0 && usable >= MinimumGazeUsableSamples && observed >= MinimumGazeObservedTimeMs
				&& dwell.Count > 0)
		{
			UsableSamples = usable,
			MaximumObservedGapMs = gaps.Length > 0 ? gaps[^1] : null,
			ObservedDurationMs = observed,
			DwellDurationMs = dwell.Sum(GetDurationMs),
			DwellCount = dwell.Count,
			MaximumSupportedGapMs = sampling.MaximumGapMs,
			MedianIntervalMs = sampling.MedianIntervalMs
		};
	}

	/// <summary>
	/// Визначає покриття спостереження за станами інтерфейсу.
	/// </summary>
	public static double ScreenCoverage(IEnumerable<DateTimeOffset> heartbeats, DateTimeOffset start,
		DateTimeOffset end)
	{
		var times = heartbeats.Where(x => x >= start && x <= end).Distinct().Order().ToArray();
		// Враховуємо лише інтервали між двома подіями стану збору; не екстраполюємо спостереження.
		var observed = times.Zip(times.Skip(1)).Select(GetTotalMilliseconds3).Where(WhereScreenCoverage).Sum();
		return end > start ? Math.Clamp(observed / (end - start).TotalMilliseconds, 0, 1) : 0;
	}

	#endregion


	#region Приватні методи

	private static double GetTotalMilliseconds((GazeMetricSample First, GazeMetricSample Second) x)
	{
		return (x.Second.Timestamp - x.First.Timestamp).TotalMilliseconds;
	}

	private static bool WhereGaze(double x)
	{
		return x > 0;
	}

	private static bool GazeValid(IReadOnlyList<CalculatedInterval> focus, GazeMetricSample s)
	{
		return MetricCalculator.UsableGazeSample(s) && !focus.Any(x => x.StartedAt <= s.Timestamp
			&& x.FinishedAt >= s.Timestamp);
	}

	private static double GetDurationMs(CalculatedInterval x)
	{
		return x.DurationMs;
	}

	private static double GetTotalMilliseconds3((DateTimeOffset First, DateTimeOffset Second) x)
	{
		return (x.Second - x.First).TotalMilliseconds;
	}

	private static bool WhereScreenCoverage(double x)
	{
		return x is> 0 and <= 3000;
	}

	#endregion
}
